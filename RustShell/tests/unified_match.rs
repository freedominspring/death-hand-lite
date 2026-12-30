use death_hand_lite_shell::{
    arena::{FIRE, Input, Match, Mode, WEAPON_CAP},
    content::{Content, MAPS, compose, match_textures},
    simulation::Simulation,
};
use std::path::PathBuf;

#[test]
#[ignore = "needs the shipped scenes in DHLITE_MOBILE_DATA"]
fn minimaps_match_every_original_tile() {
    let root = PathBuf::from(std::env::var_os("DHLITE_MOBILE_DATA").unwrap());
    for map in MAPS {
        let bytes = std::fs::read(root.join(map).join("scene.dhs")).unwrap();
        let scene = death_hand_lite_shell::Scene::decode(&bytes).unwrap();
        let (w, h) = (scene.width, scene.height);
        let mut pixels = vec![0; w * h + 2];
        assert_eq!(scene.write_minimap(&mut pixels[..w * h + 1]), None);
        assert_eq!(scene.write_minimap(&mut pixels), Some(w * h + 2));
        assert_eq!(pixels[..2], [w as i32, h as i32]);
        let plan = scene.minimap();
        assert!(std::ptr::eq(plan, scene.minimap()));
        let mut painted = vec![0; w * h];
        for &[x, y, width, height] in &plan.floors {
            assert!(width > 0 && height > 0);
            assert!(x + width <= w as u16 && y + height <= h as u16);
            for row in y..y + height {
                for col in x..x + width {
                    painted[row as usize * w + col as usize] += 1;
                }
            }
        }
        let mut runs = 0;
        for (i, cell) in scene.cells.iter().enumerate() {
            let floor = cell.tile == 0;
            if floor && (i % w == 0 || scene.cells[i - 1].tile != 0) {
                runs += 1;
            }
            assert_eq!(painted[i], i32::from(floor), "{map} tile {i}");
            let expected = if floor { 0xff65717a } else { 0xff202930 };
            assert_eq!(pixels[i + 2] as u32, expected, "{map} pixel {i}");
        }
        assert!(plan.floors.len() <= runs);
        println!(
            "{map} {} tiles: {runs} runs -> {} quads",
            w * h,
            plan.floors.len()
        );
    }
}

#[test]
#[ignore = "needs the shipped rules in DHLITE_MOBILE_DATA"]
fn original_weapon_and_skin_order() {
    // Freeze the save-visible slots independently of either host's composer.
    let bunker = "skin:1 skin:2 bunker_pistol bunker_shotgun bunker_smg bunker_rifle bunker_ak47";
    let castle = "ww2_webley_mk_vi ww2_sten_mk_ii ww2_captured_mp40 ww2_lee_enfield_no4 \
                  ww2_captured_kar98k ww2_thompson_m1a1";
    let extra = "dm_m9 dm_mp5 dm_m4a1 dm_r870 dm_usp45 dm_ump45 dm_svd dm_m1014 dm_mp7 \
                 dm_scar_h dm_glock18 dm_l96a1 dm_famas_f1 dm_vector dm_deagle dm_aa12 dm_m82";
    let root = PathBuf::from(std::env::var_os("DHLITE_MOBILE_DATA").unwrap());
    let read = |map: &str| std::fs::read_to_string(root.join(map).join("rules.tsv")).unwrap();
    let (base, cold) = (read("bunker"), read("colditz"));
    let armory = std::fs::read_to_string(root.join("armory.tsv")).unwrap();
    for map in MAPS {
        let authored = read(map);
        for dm in [false, true] {
            let expected = match (dm, map) {
                (true, _) => format!("{bunker} {castle} bunker_beacon70 {extra}"),
                (false, "bunker") => format!("{bunker} bunker_beacon70 {extra}"),
                (false, "colditz") => format!("{castle} {extra}"),
                _ => continue,
            };
            let data = compose(&authored, [&base, &cold], &armory, dm).unwrap();
            let mut slots = Vec::new();
            for row in data.lines() {
                let mut cols = row.split('\t');
                match cols.next() {
                    Some("weapon") => slots.push(cols.next().unwrap().to_owned()),
                    Some("skinoptic") => slots.push(format!("skin:{}", cols.next().unwrap())),
                    _ => (),
                }
            }
            assert_eq!(slots.join(" "), expected, "{map} multiplayer={dm}");
        }
    }
}

#[test]
#[ignore = "needs the shipped scenes in DHLITE_MOBILE_DATA"]
fn every_operator_has_all_action_sheets() {
    let root = PathBuf::from(std::env::var_os("DHLITE_MOBILE_DATA").unwrap());
    for map in MAPS {
        for mode in [Mode::Survival, Mode::Deathmatch] {
            if mode != Mode::Deathmatch && !matches!(map, "bunker" | "colditz") {
                continue;
            }
            let c = Content::load(&root, map, mode).unwrap();
            for sheet in 0..24 {
                for (base, name) in [(300, "actor"), (384, "pose")] {
                    let path = format!("{name}-{sheet}.png");
                    assert!(root.join(&path).is_file(), "{map}: missing {path}");
                    assert!(
                        c.textures.contains(&(base + sheet, path)),
                        "{map}: slot {}",
                        base + sheet
                    );
                }
            }
            for (seats, bots) in [(1, 0), (2, 0), (1, 1), (2, 3), (1, 11)] {
                if bots > 3 && mode != Mode::Deathmatch {
                    continue;
                }
                let mut g = Match::new(&c.scene, &c.rules, mode, seats == 2, bots, 1);
                for (i, p) in g.players.iter_mut().enumerate() {
                    p.character = 2 - i;
                }
                let plan = match_textures(&c.textures, &g);
                let has = |s| plan.iter().any(|(slot, _)| *slot == s);
                for row in 0..3 {
                    let human = row >= 3 - seats;
                    for col in 0..8 {
                        let bot = g.enemies.iter().any(|e| e.avatar() == row && (e.crew || mode == Mode::Deathmatch));
                        assert_eq!(has(300 + 8 * row + col), human || bot);
                        assert_eq!(has(384 + 8 * row + col), human || bot && matches!(col, 2 | 3));
                    }
                }
                assert_eq!(has(270), mode != Mode::Deathmatch);
                g.players[0].hp = 0.;
                for e in &mut g.enemies {
                    e.hp = 0.;
                }
                assert_eq!(plan, match_textures(&c.textures, &g));
            }
        }
    }
}

#[test]
#[ignore = "needs the shipped scene, armory and texture exports in DHLITE_MOBILE_DATA"]
fn real_content_and_equivalent_ticks() {
    let root = PathBuf::from(std::env::var_os("DHLITE_MOBILE_DATA").unwrap());
    for map in MAPS {
        for mode in [Mode::Survival, Mode::Competitive, Mode::Deathmatch] {
            let content = Content::load(&root, map, mode);
            if mode != Mode::Deathmatch && !matches!(map, "bunker" | "colditz") {
                assert!(content.is_err());
                continue;
            }
            let c = content.unwrap_or_else(|e| panic!("{map}: {e}"));
            for (slot, file) in &c.textures {
                assert!(
                    *slot < 515 && root.join(file).is_file(),
                    "{map} slot {slot}: {file}"
                );
            }
            let dm = mode == Mode::Deathmatch;
            if dm {
                assert_eq!(c.rules.weapons.len(), WEAPON_CAP);
                assert_eq!(c.rules.weapons[11].id, "bunker_beacon70");
                assert_eq!(c.rules.weapons[10].id, "ww2_thompson_m1a1");
            } else {
                for (_, id) in &c.rules.panels {
                    assert!(c.textures.contains(&(
                        483 + id,
                        format!("{map}/panel-{}.png", c.rules.weapons[*id].id)
                    )));
                }
            }
            for rule in 0..=if dm { 3 } else { 0 } {
                for split in [false, true] {
                    let create = || {
                        let mut g = Match::new(&c.scene, &c.rules, mode, split, 2, usize::from(dm));
                        g.competitive_rules(rule);
                        g
                    };
                    let (mut a, mut b) = (create(), create());
                    let mut sim = Simulation::new();
                    let seat = usize::from(split);
                    let start = a.players[seat].ammunition();
                    let mut inputs = [Input::default(); 2];
                    inputs[seat] = Input {
                        buttons: FIRE,
                        forward: 0.25,
                        look: 0.01,
                        ..Input::default()
                    };
                    for turn in 0..10 {
                        if turn == 1 {
                            inputs[seat].buttons = 0;
                        }
                        for _ in 0..2 {
                            a.step(&inputs, 1. / 60.);
                        }
                        sim.input(
                            seat,
                            Input {
                                look: inputs[seat].look * 2.,
                                ..inputs[seat]
                            },
                        );
                        sim.advance(&mut b, 1. / 30., false);
                    }
                    assert!(
                        b.players[seat].ammunition().0 < start.0,
                        "{map} {rule} {seat}"
                    );
                    for (u, v) in a.players.iter().zip(&b.players) {
                        assert_eq!(
                            (u.xy, u.yaw, u.ammunition(), u.hp, u.points),
                            (v.xy, v.yaw, v.ammunition(), v.hp, v.points)
                        );
                    }
                    assert_eq!(a.enemies.len(), b.enemies.len());
                    assert_eq!(a.team_score(), b.team_score());
                    assert_eq!(
                        a.actions
                            .iter()
                            .map(|e| (e.tick_ms, e.seat, e.kind, &e.detail))
                            .collect::<Vec<_>>(),
                        b.actions
                            .iter()
                            .map(|e| (e.tick_ms, e.seat, e.kind, &e.detail))
                            .collect::<Vec<_>>()
                    );
                }
            }
        }
    }
}
