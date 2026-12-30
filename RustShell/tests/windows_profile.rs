//! Opt-in compatibility test. Accepts only the two disposable owner IDs from
//! Test-ProfileRoundTrip.ps1; never opens the installed profile store.
#![cfg(feature = "unified")]
use death_hand_lite_shell::{
    arena::{FIRE, Input, Match, Mode},
    career::{earned_xp, write_actions},
    content::Content,
    windows_profile::{Gain, LevelTable, credit},
};
use std::{fs, io::Write, path::PathBuf};

#[test]
#[ignore = "requires the shipped map, level table and a disposable C# profile directory"]
fn old_windows_profiles_accept_rust_match_and_restart() {
    let root = PathBuf::from(std::env::var_os("DHLITE_MOBILE_DATA").unwrap());
    let scratch = PathBuf::from(std::env::var_os("DHLITE_PROFILE_FIXTURE").unwrap());
    assert_eq!(
        fs::read_to_string(scratch.join("DISPOSABLE")).unwrap(),
        "Lite.Profile.Test.1"
    );
    let profiles = scratch.join("profiles");
    let out = scratch.join("next");
    fs::create_dir(&out).unwrap();
    let table = LevelTable::read(&fs::read_to_string(root.join("levels.txt")).unwrap()).unwrap();
    let c = Content::load(&root, "bunker", Mode::Survival).unwrap();
    let mut game = Match::new(&c.scene, &c.rules, Mode::Survival, true, 0, 0);
    let mut history = Vec::new();
    for seat in 0..2 {
        let before = game.players[seat].ammunition().0;
        let mut inputs = [Input::default(); 2];
        inputs[seat].buttons = FIRE;
        game.step(&inputs, 1. / 60.);
        assert_eq!(game.players[seat].ammunition().0, before - 1);
        // The second drain is deliberately at the final tick, without a delay.
        write_actions(&mut game.actions, &mut history, usize::MAX).unwrap();
    }
    let path = out.join("last-action.tsv");
    fs::File::create_new(&path)
        .unwrap()
        .write_all(&history)
        .unwrap();
    let readback = fs::read_to_string(&path).unwrap();
    let mut stamps = Vec::new();
    for row in readback.lines() {
        let f: Vec<_> = row.splitn(5, '\t').collect();
        assert_eq!(f.len(), 5);
        if f[3] == "shot" {
            assert!(f[2].parse::<u64>().unwrap() > 0);
            assert!(f[4].starts_with(&c.rules.weapons[0].id));
            stamps.push((f[0], f[1]));
        }
    }
    assert_eq!(stamps, [("0", "17"), ("1", "33")]);
    for (seat, id) in ["rust_one", "rust_two"].iter().enumerate() {
        let file = format!("{id}.txt");
        let source = fs::read_to_string(profiles.join(&file)).unwrap();
        // Known scores drive the rounding boundary; these are not earned kills.
        let gain = Gain {
            xp: earned_xp([101, 103][seat], 7, 3),
            kills: seat as i32 + 1,
            score: [101, 103][seat],
            wave: 2,
        };
        let updated = credit(&source, id, gain, &table).unwrap();
        fs::File::create_new(out.join(&file))
            .unwrap()
            .write_all(updated.as_bytes())
            .unwrap();
        assert_eq!(fs::read_to_string(profiles.join(&file)).unwrap(), source);
    }
}
