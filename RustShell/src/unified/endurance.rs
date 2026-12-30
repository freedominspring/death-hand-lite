//! Full Windows match loops with real rules, bot decisions and durable results.
//! Opt in explicitly: these are not short unit tests or a GPU benchmark.
use super::*;
use death_hand_lite_shell::{arena::USE, content::MAPS, match_report};
use std::{fs, path::PathBuf};

#[test]
#[ignore = "long: needs exported maps and a fresh disposable profile directory"]
fn windows_endurance_rematches_reopen_and_restore() {
    let assets = PathBuf::from(std::env::var_os("DHLITE_MOBILE_DATA").unwrap());
    let base = PathBuf::from(std::env::var_os("DHLITE_PROFILE_FIXTURE").unwrap());
    assert_eq!(
        fs::read_to_string(base.join("DISPOSABLE")).unwrap(),
        "Lite.Profile.Test.1"
    );
    let parent = base.join("endurance");
    fs::create_dir(&parent).unwrap();
    let saves = parent.join("LiteRust-v1");
    let table = records::levels(&assets).unwrap();
    let mut opts = lobby::Options::default();
    // Interleave rule changes, swapped profiles, split/solo and rotating crews.
    for (n, (map, id, split)) in [
        ("dry_dock", 2, false),
        ("colditz", 3, true),
        ("brass_arcade", 4, true),
        ("bunker", 5, false),
        ("bunker", 0, false),
        ("colditz", 1, true),
    ]
    .into_iter()
    .enumerate()
    {
        let (mode, rule) = lobby::mode(id);
        let seed = 20261227 + n as u32;
        let humans = 1 + usize::from(split);
        let bots = if mode == Mode::Deathmatch {
            12 - humans
        } else {
            2
        };
        let lineup = records::bot_lineup(mode, seed, bots);
        let before = records::read(&saves).unwrap();
        let bank = Content::load(&assets, map, mode).unwrap();
        opts.owners = if n % 2 == 0 { [2, 0] } else { [0, 2] };
        opts.rule = id;
        opts.split = split;
        opts.map = MAPS.iter().position(|m| *m == map).unwrap();
        opts.bots = bots;
        let mut game = Match::seeded(
            &bank.scene,
            &bank.rules,
            mode,
            split,
            bots,
            usize::from(mode == Mode::Deathmatch),
            seed,
            false,
        );
        game.competitive_rules(rule);
        opts.apply(&mut game, &bank, &before, &table, &lineup);
        let pending = records::Pending::begin(&saves).unwrap();
        let mut journal = journal::Journal::open(
            Some(&pending.receipt()),
            map,
            lobby::RULES[id],
            humans,
            bots,
        )
        .unwrap();
        let mut sim = Simulation::new();
        let mut silent = audio::Mixer::default();
        let mut ticks = 0usize;
        let mut first_bot_shot = None;
        let limit = match id {
            4 => 750,
            2 | 3 | 5 => 601,
            _ => 90,
        };
        let start = Instant::now();
        while !game.finished && ticks < 60 * limit {
            if ticks % 1771 == 700 {
                let clock = game.seconds;
                let rows = match_report::rows(&game);
                sim.advance(&mut game, 0.08, true);
                journal.collect(&mut game, true).unwrap();
                assert_eq!(clock, game.seconds);
                assert_eq!(rows, match_report::rows(&game));
            }
            for seat in 0..humans {
                let step = ticks + seat * 19;
                sim.input(
                    seat,
                    Input {
                        forward: if step % 300 < 200 { 0.8 } else { -0.35 },
                        strafe: if step % 180 < 90 { 0.38 } else { -0.38 },
                        look: if seat == 0 { 0.009 } else { -0.013 },
                        buttons: match step % 360 {
                            0..=95 | 130..=165 if step % 13 < 8 => FIRE | ADS,
                            170 => RELOAD,
                            190..=315 => USE,
                            _ => 0,
                        },
                        ..Input::default()
                    },
                );
            }
            sim.advance(&mut game, 1. / 60., false);
            if first_bot_shot.is_none() && game.actions.iter().any(|a| a.seat >= humans && a.kind == "shot") {
                first_bot_shot = Some(game.seconds);
            }
            silent.update(&mut game, audio::Mix::from_percent(0));
            journal.collect(&mut game, false).unwrap();
            ticks += 1;
            if ticks % 60 == 0 {
                assert!(
                    game.players
                        .iter()
                        .all(|p| p.xy.iter().all(|c| c.is_finite()) && p.hp.is_finite())
                );
                assert!(
                    game.enemies
                        .iter()
                        .all(|e| e.xy.iter().all(|c| c.is_finite()) && e.hp.is_finite())
                );
            }
        }
        let rows = match_report::rows(&game);
        let scores = match_report::contest(&game);
        let kills: i32 = rows.iter().map(|p| p[0]).sum();
        let deaths: i32 = rows.iter().map(|p| p[1]).sum();
        println!(
            "Endurance {map} {}: ticks={ticks}, simulated={:.1}s, finished={}, {scores:?}, kills={kills}, deaths={deaths}, elapsed={:?}",
            lobby::RULES[id],
            game.seconds,
            game.finished,
            start.elapsed()
        );
        if mode == Mode::Deathmatch {
            println!("First bot shot {map}: {first_bot_shot:?} simulated seconds");
            if id == 3 {
                assert!(first_bot_shot.is_some_and(|s| s <= 60.), "Colditz teams remained isolated");
            }
            assert!(game.finished, "{map} never finished");
            assert!(
                kills > 0 && deaths >= kills,
                "{map}: missing bot combat or duplicate kill credit"
            );
            game.step(&[Input::default(); 2], 1. / 60.);
            assert_eq!(rows, match_report::rows(&game));
        }
        let activity = journal.finish(&mut game).unwrap();
        let places = match_report::standings(scores, humans, !game.finished, &rows);
        let recap = pending
            .commit(&game, opts.owners, &before, &lineup, &activity)
            .unwrap();
        assert_eq!(recap.len(), if game.finished { rows.len() } else { 0 });
        let after = records::read(&saves).unwrap();
        assert_eq!(before[1], after[1]);
        for (slot, r) in rows.iter().enumerate() {
            let owner = if slot < humans {
                opts.owners[slot]
            } else {
                before.humans() + lineup[slot - humans]
            };
            let (old, new) = (&before[owner], &after[owner]);
            assert_eq!(
                (
                    new.games - old.games,
                    new.kills - old.kills,
                    new.deaths - old.deaths
                ),
                (1, r[0], r[1])
            );
            assert_eq!(new.score - old.score, i64::from(r[2] + places[slot].bonus));
            if game.finished {
                let result = &recap[slot];
                assert_eq!(
                    (result.owner, result.outcome, result.xp, result.shots),
                    (
                        owner,
                        places[slot].outcome,
                        new.xp - old.xp,
                        activity[slot].shots
                    )
                );
                assert_eq!(result.points, r[3] + result.bonus);
            }
        }
    }
    let file = base.join("rematches.dhlsave");
    transfer::export(&parent, &file).unwrap();
    let copy = base.join("reopened");
    transfer::restore(&file, &copy).unwrap();
    let original = records::read(&saves).unwrap();
    assert_eq!(original, records::read(&copy.join("LiteRust-v1")).unwrap());
    // Solo Hardpoint is profile 0, while solo FFA and Survival are profile 2.
    // Both participate in the three split sessions; profile 1 never plays.
    assert_eq!([original[0].games, original[1].games, original[2].games], [4, 0, 5]);
    println!(
        "Six consecutive runs restored: XP, credits, achievements, mastery and roster identical"
    );
}
