//! Standalone cross-revision probe built by Test-PreConversion.ps1.
//! No user profiles or mobile device needed. Do not link the legacy crate into a game.
use current::{
    arena::*,
    content::{Content, MAPS},
    simulation::Simulation,
};
use std::{env, fs, path::Path};

// Mirror dev72 MainActivity.onCreate's bank ordering independently of Content::load.
fn old_data(root: &Path, map: &str, dm: bool) -> (legacy::Scene, legacy::arena::Rules) {
    let scene =
        legacy::Scene::decode(&fs::read(root.join(map).join("scene.dhs")).unwrap()).unwrap();
    let read = |m: &str| fs::read_to_string(root.join(m).join("rules.tsv")).unwrap();
    let mut text = read(map);
    if dm {
        let shared = |line: &&str| line.starts_with("weapon\t") || line.starts_with("skinoptic\t");
        let mut lines: Vec<String> = text
            .lines()
            .filter(|l| !shared(l))
            .map(String::from)
            .collect();
        let mut beacon = None;
        for area in ["bunker", "colditz"] {
            for line in read(area).lines().filter(shared) {
                if line.starts_with("weapon\tbunker_beacon70\t") {
                    beacon = Some(line.to_owned());
                } else {
                    lines.push(line.to_owned());
                }
            }
        }
        lines.push(beacon.unwrap());
        text = lines.join("\n");
    }
    if !text.ends_with('\n') {
        text.push('\n');
    }
    text.push_str(&fs::read_to_string(root.join("armory.tsv")).unwrap());
    let rules = legacy::arena::Rules::decode(&scene, &text).unwrap();
    (scene, rules)
}

fn input(t: usize, seat: usize) -> Input {
    let sign = if seat == 0 { 1. } else { -1. };
    Input {
        forward: if t < 100 { 0.8 } else { -0.5 },
        strafe: 0.23 * sign,
        look: 0.011 * sign,
        pitch: if t % 30 < 15 { 0.003 } else { -0.003 },
        buttons: match (t + 7 * seat) % 240 {
            0..=16 | 22..=28 => FIRE | ADS,
            31 => RELOAD,
            45..=62 => RUN,
            70 => JUMP,
            86 => USE,
            94..=115 => CROUCH,
            121 => MELEE,
            136 => THROW,
            164 => SWITCH,
            190..=205 => FIRE,
            214 => VIEW,
            222 => HEAL,
            _ => 0,
        },
    }
}

fn main() {
    use legacy::arena as old;
    let args: Vec<_> = env::args_os().collect();
    let mut cases = 0;
    let mut events = 0;
    assert_eq!(MAPS.len(), 9);
    for map in MAPS {
        for (mode, old_mode, label) in [
            (Mode::Survival, old::Mode::Survival, "survival"),
            (Mode::Competitive, old::Mode::Competitive, "competitive"),
            (Mode::Deathmatch, old::Mode::Deathmatch, "mp"),
        ] {
            let dm = mode == Mode::Deathmatch;
            if !dm && !matches!(map, "bunker" | "colditz") {
                continue;
            }
            let (scene, rules) = old_data(Path::new(&args[1]), map, dm);
            let data = Content::load(Path::new(&args[2]), map, mode).unwrap();
            assert!(
                rules
                    .weapons
                    .iter()
                    .map(|w| &w.id)
                    .eq(data.rules.weapons.iter().map(|w| &w.id))
            );
            for rule in 0..=if dm { 3 } else { 0 } {
                for split in [false, true] {
                    // Crew formation changed deliberately; test it in the current engine's crew tests.
                    let bots = if dm { 3 } else { 0 };
                    let gun = if dm {
                        (cases * 7) % rules.weapons.len()
                    } else {
                        0
                    };
                    let seed = 1729 + cases as u32;
                    let mut a =
                        old::Match::seeded(&scene, &rules, old_mode, split, bots, gun, seed, false);
                    let mut b = Match::seeded(
                        &data.scene,
                        &data.rules,
                        mode,
                        split,
                        bots,
                        gun,
                        seed,
                        false,
                    );
                    a.competitive_rules(rule);
                    b.competitive_rules(rule);
                    let mut sim = Simulation::new();
                    for t in 0..240 {
                        let samples = [input(t, 0), input(t, 1)];
                        a.step(
                            &samples.map(|i| old::Input {
                                buttons: i.buttons,
                                forward: i.forward,
                                strafe: i.strafe,
                                look: i.look,
                                pitch: i.pitch,
                            }),
                            1. / 60.,
                        );
                        for (seat, i) in samples.into_iter().enumerate() {
                            sim.input(seat, i);
                        }
                        sim.advance(&mut b, 1. / 60., false);
                        macro_rules! same {
                            ($left:ident, $right:ident, $($field:ident $( ( $($arg:expr),* ) )?),+ ) => {
                                $(assert_eq!($left.$field $(($($arg),*))?, $right.$field $(($($arg),*))?,
                                    "{map}/{label}/{rule}, split={split}, tick {t}, {}", stringify!($field));)+
                            };
                        }
                        same!(
                            a,
                            b,
                            seconds,
                            finished,
                            doors_open,
                            power,
                            wave,
                            search_hud(),
                            hardpoint_hud(),
                            team_score(),
                            match_feed()
                        );
                        assert_eq!(a.players.len(), b.players.len());
                        assert_eq!(a.enemies.len(), b.enemies.len(), "{map} {t}");
                        for (i, (p, q)) in a.players.iter().zip(&b.players).enumerate() {
                            same!(a, b, support_hud(i), interaction(i));
                            same!(
                                p,
                                q,
                                xy,
                                z,
                                yaw,
                                pitch,
                                stance,
                                hp,
                                armor,
                                weapon,
                                ammunition(),
                                ads,
                                reload,
                                fire_flash,
                                hit_feedback,
                                stamina,
                                sprinting,
                                score,
                                points,
                                kills,
                                deaths,
                                xp,
                                xp_notice,
                                upgrades,
                                dots,
                                items,
                                third_person
                            );
                        }
                        for (p, q) in a.enemies.iter().zip(&b.enemies) {
                            same!(p, q, xy, class, hp, record, weapon, attack);
                        }
                        assert_eq!(a.actions.len(), b.actions.len());
                        for (p, q) in a.actions.drain(..).zip(b.actions.drain(..)) {
                            // Wall time differs between executions. Event order and simulation time must not.
                            same!(p, q, seat, tick_ms, kind, detail);
                            events += 1;
                        }
                    }
                    cases += 1;
                }
            }
        }
        println!("Matched {map}: {cases} cumulative cases");
    }
    assert_eq!(cases, 80);
    assert!(events > cases);
    println!(
        "Matched {cases} cases, {} ticks, {events} events",
        cases * 240
    );
}
