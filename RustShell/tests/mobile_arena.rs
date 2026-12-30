use death_hand_lite_shell::{
    Scene,
    arena::{ADS, FIRE, Input, Match, Mode, RELOAD, USE, distance},
};
use std::{fs, path::Path};

#[test]
fn windows_pose_priority_and_pistol_art() {
    use death_hand_lite_shell::arena::player_pose as pose;
    assert_eq!(pose(0, 1, 2, 1., 0., 0.), None);
    for skin in 0..3 {
        assert_eq!(pose(0, 2, skin, 1., 0., 0.), Some(5 + skin));
    }
    for (stance, reload, knife, throwing, frame) in [
        (1, 0., 0., 0., 0),
        (2, 0., 0., 0., 1),
        (2, 1., 0., 0., 2),
        (0, 1., 0., 1., 4),
        (0, 1., 1., 1., 3),
    ] {
        assert_eq!(pose(3, stance, 0, reload, knife, throwing), Some(frame));
    }
}

fn replay(root: &Path, name: &str) {
    let folder = root.join(name);
    let scene = Scene::decode(&fs::read(folder.join("scene.dhs")).unwrap()).unwrap();
    let config = fs::read_to_string(folder.join("rules.tsv")).unwrap();
    let rules = death_hand_lite_shell::arena::Rules::decode(&scene, &config).unwrap();
    assert_eq!(rules.facade_uvs.len(), scene.facades.len());
    if name == "colditz" {
        assert!(rules.facade_uvs.len() > 100 && rules.facade_uvs.windows(2).any(|pair| pair[0] != pair[1]));
        assert!(death_hand_lite_shell::arena::Rules::decode(&scene, &config.replacen("facadeUV\t0\t", "facadeUV\t1\t", 1)).is_err());
    } else { assert!(rules.facade_uvs.is_empty()); }
    // Exercise both independent inputs in each real map, with no outside AI damage.
    {
        use death_hand_lite_shell::arena::{CROUCH, PRONE, RUN, SLIDE, SLOT_ONE};
        let mut game = Match::new(&scene, &rules, Mode::Deathmatch, true, 0, 0);
        let step = |game: &mut Match, buttons, forward| game.step(&[
            Input::default(), Input { buttons, forward, ..Input::default() }
        ], 1. / 60.);
        let normal_eye = game.players[1].eye();
        step(&mut game, SLIDE, 0.);
        assert_eq!(game.players[1].stamina, 100., "{name}: stationary slide");
        step(&mut game, 0, 0.);
        step(&mut game, RUN | SLIDE, 1.);
        assert!((81.9..83.).contains(&game.players[1].stamina));
        assert!(game.players[1].eye() < normal_eye - 0.04);
        for _ in 0..30 { step(&mut game, SLIDE, 0.); }
        assert!(game.players[1].stamina > 83.);
        assert_eq!(game.players[1].eye(), normal_eye);
        step(&mut game, CROUCH, 0.);
        assert_eq!(game.players[1].stance, 1);
        step(&mut game, PRONE, 0.);
        assert_eq!(game.players[1].stance, 2);
        let primary = game.players[1].weapon;
        step(&mut game, SLOT_ONE, 0.);
        assert_eq!(game.players[1].weapon, 0);
        step(&mut game, SLOT_ONE << 5, 0.);
        assert_eq!(game.players[1].weapon, 0, "{name}: equipped an unowned gun");
        step(&mut game, SLOT_ONE << primary, 0.);
        assert_eq!(game.players[1].weapon, primary);
        assert_eq!(game.players[0].stamina, 100.);
        assert_eq!(game.players[0].stance, 0);
        assert_eq!(game.players[0].weapon, primary);
    }
    let mut solo = Match::new(&scene, &rules, Mode::Survival, false, 0, 0);
    assert!(!rules.props.is_empty() && !rules.panels.is_empty());
    assert!(rules.stations.iter().any(|s| s.kind == "trap"));
    for (count, dir, prefix) in [
        (
            config.lines().filter(|l| l.starts_with("enemy\t")).count(),
            &folder,
            "dir-",
        ),
        (24, &root.to_owned(), "actor-"),
        (24, &root.to_owned(), "pose-"),
    ] {
        for j in 0..count {
            let png = fs::read(dir.join(format!("{prefix}{j}.png"))).unwrap();
            assert_eq!(u32::from_be_bytes(png[16..20].try_into().unwrap()), 2048);
            assert_eq!(u32::from_be_bytes(png[20..24].try_into().unwrap()), 320);
        }
    }
    assert_eq!(solo.players[0].xy, [scene.spawn[0], scene.spawn[1]]);
    assert_eq!(
        &rules.weapons[solo.players[0].weapon].name,
        if name == "bunker" {
            "Pistol"
        } else {
            "Webley Mk VI"
        }
    );
    let original = solo.players[0].ammunition();
    solo.step(
        &[Input {
            buttons: FIRE,
            ..Input::default()
        }],
        1. / 60.,
    );
    assert_eq!(solo.players[0].ammunition(), (original.0 - 1, original.1));
    assert!(solo.players[0].fire_flash > 0.);
    for _ in 0..150 {
        solo.step(
            &[Input {
                buttons: RELOAD,
                ..Input::default()
            }],
            1. / 60.,
        );
    }
    assert_eq!(solo.players[0].ammunition(), (original.0, original.1 - 1));
    let spawn = solo.players[0].xy;
    for _ in 0..35 {
        solo.step(
            &[Input {
                forward: 1.,
                buttons: ADS,
                ..Input::default()
            }],
            1. / 60.,
        );
    }
    assert!(distance(solo.players[0].xy, spawn) > 0.5);
    assert!(solo.players[0].ads > 0.95);
    assert!(
        solo.enemies.iter().any(|entity| entity.hp > 0.),
        "{name}: no first-wave opponent"
    );

    let mut split = Match::new(&scene, &rules, Mode::Competitive, true, 0, 0);
    let (sin, cos) = scene.spawn[2].sin_cos();
    let dx = split.players[1].xy[0] - scene.spawn[0];
    let dy = split.players[1].xy[1] - scene.spawn[1];
    if name == "bunker" {
        assert!(dx < 0., "P2 should be on the free side of the bunker spawn, not inside the ammo case");
    }
    assert!(
        (dx * cos + dy * sin).abs() < 1e-6,
        "{name}: second seat must spawn beside P1, not in front"
    );
    assert!(
        (dx.hypot(dy) - 0.55).abs() < 1e-6,
        "{name}: unexpected Windows shoulder spacing"
    );
    let view_input = [
        Input::default(),
        Input {
            buttons: death_hand_lite_shell::arena::VIEW,
            ..Input::default()
        },
    ];
    for seat in 0..2 {
        let mut p = split.players[seat].clone();
        let peer = split.players[1 - seat].xy;
        assert_eq!(split.camera_xy(&p), p.xy);
        p.third_person = true;
        let cam = split.camera_xy(&p);
        assert!(
            distance(cam, p.xy) > 0.32 && distance(cam, p.xy) < 0.45,
            "{name} shoulder should still exist beside a partner"
        );
        assert!(
            death_hand_lite_shell::arena::peer_canvas(
                cam,
                p.yaw,
                std::f64::consts::FRAC_PI_3,
                640. / 720.,
                peer
            )
            .is_none(),
            "{name}: adjacent body centered in the shoulder cone"
        );
    }
    split.step(&view_input, 1. / 60.);
    split.step(&view_input, 1. / 60.);
    assert!(!split.players[0].third_person && split.players[1].third_person);
    let mut probe = split.players[1].clone();
    let (mut open, mut blocked) = (false, false);
    for y in 1..scene.height - 1 {
        for x in 1..scene.width - 1 {
            if split.grid.tile_at(x as i32, y as i32) != 0 {
                continue;
            }
            probe.yaw = 0.;
            probe.xy = [x as f64 + 0.5, y as f64 + 0.5];
            let camera = split.camera_xy(&probe);
            assert_eq!(
                split
                    .grid
                    .tile_at(camera[0].floor() as i32, camera[1].floor() as i32),
                0
            );
            if distance(camera, probe.xy) > 0.94 {
                open = true;
            }
            if split.grid.tile_at(x as i32 - 1, y as i32) > 0 {
                probe.xy[0] = x as f64 + 0.28;
                assert_eq!(
                    split.camera_xy(&probe),
                    probe.xy,
                    "camera crossed a wall at {x},{y}"
                );
                blocked = true;
            }
        }
    }
    assert!(
        open && blocked,
        "{name}: tested open and occluded shoulder cameras"
    );
    split.step(&[Input::default(); 2], 1. / 60.);
    split.step(&view_input, 1. / 60.);
    assert!(!split.players[1].third_person);
    assert_eq!(split.players.len(), 2);
    assert!(distance(split.players[0].xy, split.players[1].xy) > 0.4);
    let p1 = split.players[0].ammunition();
    let p2 = split.players[1].ammunition();
    let p1_yaw = split.players[0].yaw;
    split.step(
        &[
            Input::default(),
            Input {
                buttons: FIRE,
                look: 0.35,
                ..Input::default()
            },
        ],
        1. / 60.,
    );
    assert_eq!(split.players[0].ammunition(), p1);
    assert_eq!(split.players[1].ammunition().0, p2.0 - 1);
    assert_eq!(split.players[0].yaw, p1_yaw);
    use death_hand_lite_shell::arena::{
        CROUCH, CYCLE_ITEM, HEAL, JUMP, MELEE, PRONE, SMART_USE, STANCE, THROW,
    };
    let mut trial = Match::new(&scene, &rules, Mode::Survival, true, 0, 0);
    trial.players[1].hp = 40.;
    let input = |buttons| {
        [
            Input::default(),
            Input {
                buttons,
                ..Input::default()
            },
        ]
    };
    trial.step(&input(HEAL), 0.05);
    assert_eq!(trial.players[1].healed > 0., name == "colditz");
    assert_eq!(trial.players[0].energy, 100.);
    let mut trial = Match::new(&scene, &rules, Mode::Deathmatch, true, 0, 0);
    let idx = rules.weapons.iter().position(|w| death_hand_lite_shell::arena::can_mount_red_dot(&w.id)).unwrap();
    let start = trial.players[1].weapon;
    let mut xp = vec![0; rules.weapons.len()];
    xp[idx] = 301;
    trial.deploy(1, -1, -1, [-1; 4], &xp, 1 << idx);
    assert!(trial.players[1].dots[idx] && !trial.players[0].dots[idx]);
    for (index,w) in rules.weapons.iter().enumerate() {
        if death_hand_lite_shell::arena::can_mount_red_dot(&w.id) {continue;}
        xp[index]=10000;
        trial.deploy(1,-1,-1,[-1;4],&xp,1<<index);
        assert!(!trial.players[1].dots[index],"fixed sights accepted a legacy red dot: {}",w.id);
    }
    trial.players[1].hp = 40.;
    trial.step(&input(HEAL | JUMP), 0.05);
    assert!(
        trial.players[1].z > 0. && trial.players[1].heal == 0. && trial.players[1].energy == 100.
    );
    for _ in 0..14 {
        trial.step(&input(0), 0.05);
    }
    assert_eq!(trial.players[1].z, 0.);
    trial.step(&input(STANCE | MELEE), 0.05);
    assert!(trial.players[1].eye() < trial.players[0].eye() && trial.players[1].knife > 0.);
    trial.step(&input(THROW), 0.05);
    assert_eq!(trial.players[1].items[0], 0);
    assert_eq!(trial.players[0].items[0], 1);
    for _ in 0..11 {
        trial.step(&input(0), 0.05);
    }
    trial.step(&input(PRONE | CYCLE_ITEM | THROW), 0.02);
    assert_eq!(
        (trial.players[1].stance, trial.players[1].selected_item),
        (2, 1)
    );
    assert_eq!(
        (trial.players[0].stance, trial.players[0].selected_item),
        (0, 0)
    );
    trial.players[1].items = [2, 0, 1];
    trial.step(&input(0), 0.02);
    trial.step(&input(THROW | CROUCH), 0.02);
    assert_eq!(
        trial.players[1].items,
        [2, 0, 1],
        "An empty selection must not spend another item"
    );
    assert_eq!(trial.players[1].stance, 1);
    trial.step(&input(0), 0.02);
    trial.step(&input(CYCLE_ITEM | THROW), 0.02);
    assert_eq!(trial.players[1].items, [2, 0, 0]);
    let target = (1..scene.height - 1)
        .flat_map(|y| (1..scene.width - 1).map(move |x| [x as f64 + 0.5, y as f64 + 0.5]))
        .find(|&p| {
            (0..9).all(|i| {
                !trial
                    .grid
                    .blocks_radius([p[0] + 0.1 * i as f64, p[1]], 0.22)
            })
        })
        .unwrap();
    trial.players[0].xy = target;
    trial.players[1].hp = 4.;
    trial.players[1].xy = [target[0] + 0.8, target[1]];
    trial.players[0].yaw = 0.;
    trial.step(
        &[
            Input {
                buttons: MELEE,
                ..Input::default()
            },
            Input::default(),
        ],
        0.02,
    );
    assert_eq!(trial.players[1].hp, 0.);
    assert_eq!(trial.players[0].kills, 1);
    assert_eq!(trial.drops.len(), 2);
    assert_eq!(trial.replay(1).unwrap().0, 0);
    assert!(trial.replay(0).is_none());
    trial.step(&input(USE), 0.05);
    assert!(trial.replay(1).is_none());
    for _ in 0..64 {
        trial.step(&input(0), 0.05);
    }
    assert_eq!(trial.players[1].weapon, start);
    assert!(trial.players[1].hp > 0.);

    let d = &scene.doors[0];
    let center = [
        d.x as f64 + d.width as f64 / 2.,
        d.y as f64 + d.height as f64 / 2.,
    ];
    let near = [
        [-0.8, 0.],
        [0.8, 0.],
        [0., -0.8],
        [0., 0.8],
        [-1.3, 0.],
        [1.3, 0.],
        [0., -1.3],
        [0., 1.3],
    ]
    .into_iter()
    .map(|delta| [center[0] + delta[0], center[1] + delta[1]])
    .find(|&p| !split.grid.blocks_radius(p, 0.22))
    .expect("door has a reachable side");
    split.players[1].xy = near;
    split.players[1].points = 10000;
    assert!(split.interaction(1).is_some());
    split.step(
        &[
            Input::default(),
            Input {
                buttons: SMART_USE,
                ..Input::default()
            },
        ],
        1. / 60.,
    );
    assert!(split.doors_open[0]);
    assert_eq!(split.players[0].points, 500);
    assert!(split.players[1].points < 10000);

    let mut dm = Match::new(&scene, &rules, Mode::Deathmatch, false, 11, 1);
    assert_eq!(dm.enemies.len(), 11);
    assert!(dm.doors_open.iter().all(|&open| open));
    assert!(dm.interaction(0).is_none());
    let origin = dm.players[0].xy;
    assert!(!dm.grid.blocks_radius(origin, 0.22));
    let p0 = dm.players[0].ammunition().0;
    dm.step(
        &[Input {
            buttons: FIRE,
            ..Input::default()
        }],
        1. / 60.,
    );
    assert_eq!(dm.players[0].ammunition().0, p0 - 1);
    dm.message = "Wave / other informational text".into();
    dm.message_time = 2.;
    dm.step(
        &[Input {
            buttons: SMART_USE,
            ..Input::default()
        }],
        0.02,
    );
    assert!(
        dm.players[0].reload > 0.,
        "A status toast is not an interactable"
    );
    dm.players[0].hp = 0.;
    dm.players[0].respawn = 0.05;
    for _ in 0..6 {
        dm.step(&[Input::default()], 1. / 60.);
    }
    assert!(dm.players[0].hp > 0.);
    assert_eq!(dm.players[0].ammunition().0, p0);
    println!(
        "{name}: spawn, fire, reload, movement, seat-local input and points, doors, deathmatch respawn passed"
    );
}

#[test]
#[ignore = "needs an exported DHLITE_MOBILE_DATA directory"]
fn mobile_match_uses_authored_maps() {
    let path = std::env::var("DHLITE_MOBILE_DATA").unwrap();
    for name in ["bunker", "colditz"] {
        replay(Path::new(&path), name);
    }
}

#[test]
#[ignore="needs exported DHLITE_MOBILE_DATA"]
fn two_seat_matches_finish_without_injecting_a_result(){
    let root=std::env::var("DHLITE_MOBILE_DATA").unwrap();
    for map in ["bunker","colditz"] {
        let d=Path::new(&root).join(map);
        let scene=Scene::decode(&fs::read(d.join("scene.dhs")).unwrap()).unwrap();
        let rules=death_hand_lite_shell::arena::Rules::decode(&scene,&fs::read_to_string(d.join("rules.tsv")).unwrap()).unwrap();
        for (name,mode) in [("Survival",Mode::Survival),("Competitive",Mode::Competitive),("Deathmatch",Mode::Deathmatch)] {
            let mut m=Match::seeded(&scene,&rules,mode,true,if mode==Mode::Deathmatch{5}else{0},0,1234,false);
            for _ in 0..36_100 {m.step(&[Input::default();2],1./60.);if m.finished{break}}
            assert!(m.finished,"{map} {name} failed to end: hp={}/{} time={} wave={}",m.players[0].hp,m.players[1].hp,m.seconds,m.wave);
            if mode!=Mode::Deathmatch{assert!(m.players.iter().all(|p|p.hp==0.));}
            eprintln!("{map} {name}: finished in {:.1} simulation seconds",m.seconds);
        }
    }
}
