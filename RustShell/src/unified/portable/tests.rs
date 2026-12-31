use super::super::{pin::Pin, transfer};
use super::*;

fn android() -> Document {
    let mut t = Tables::default();
    let pin = Pin::create(b"0123").unwrap().verifier().unwrap();
    t.person = serde_json::from_value(json!([
        [9, "Morgan Blake", 1, null, null, 0, 0, 220, 180, 0],
        [80, "Nova", 0, pin.0, pin.1, 0, 1, 9000, 143, 120000007],
        [17, "Ray", 0, null, null, 0, 0, 100, 32, 0]
    ]))
    .unwrap();
    t.run = serde_json::from_value(json!([
        [
            "abc",
            80,
            1,
            2,
            11,
            3,
            700,
            130,
            1,
            1799999999123i64,
            2,
            0,
            "Won",
            3,
            2
        ],
        [
            "abc",
            17,
            1,
            2,
            1,
            2,
            30,
            9,
            1,
            1799999999123i64,
            2,
            1,
            "Lost",
            0,
            0
        ],
        [
            "abc",
            9,
            1,
            2,
            2,
            2,
            100,
            22,
            1,
            1799999999123i64,
            2,
            1,
            "Lost",
            0,
            0
        ]
    ]))
    .unwrap();
    t.run_action = serde_json::from_value(json!([
        ["abc", 80, 1, 1799999999100i64, 11, "reload", "shotgun"],
        ["abc", 17, 2, 1799999999111i64, 12, "shot", "miss\tpistol"],
        ["partial", 17, 3, 1800000000011i64, 1, "shot", "hit"]
    ]))
    .unwrap();
    t.mastery = serde_json::from_value(json!([
        [80, "perk:1", 55],
        [80, "dm_mp5", 66],
        [9, "dm_m9", 78]
    ]))
    .unwrap();
    t.award = serde_json::from_value(json!([[80, 7], [9, 2]])).unwrap();
    t.card = serde_json::from_value(json!([[1, 9, 80, 1], [0, 3, 17, 0]])).unwrap();
    t.miner = serde_json::from_value(json!([["mine", 80, 0, farm::POWER[0]]])).unwrap();
    t.listing = serde_json::from_value(json!([[10, 80, "mine", 1200], [15, 17, "card:0:3", 5500]]))
        .unwrap();
    t.chain = serde_json::from_value(json!([[1, 99, 1799999999123i64, 120000010, 3]])).unwrap();
    t.ledger = serde_json::from_value(json!([[75, 17, "transfer", 2, null, null]])).unwrap();
    let run_details = serde_json::from_value(json!([
        ["abc", 80, 350, 122930, 4375, 1250, 2, 1, 2, 4570, 3],
        ["abc", 17, 55, 122930, null, 9600, 1, 0, null, null, null]
    ]))
    .unwrap();
    Document{format:FORMAT.into(),exported:17,tables:t,run_details,settings:serde_json::from_value(json!({
       "class:80:1:dm:active":2,"class:80:1:dm:2:main":13,"class:80:1:dm:2:side":0,
       "class:80:1:dm:2:optic13":true,"class:80:1:dm:2:perk0":1,"character:80":1,
       "portable:80:kills":7,"portable:80:games":4,"portable:9:games":3,
       "pad:80:toggleAds":true,"pad:17:fireDrag":false,"pad:80:sensitivity":1.25,"guardSubtitles.17":true
    })).unwrap()}
}
fn temp() -> std::path::PathBuf {
    let dir = std::env::temp_dir().join(format!(
        "portable-{}",
        SystemTime::now()
            .duration_since(UNIX_EPOCH)
            .unwrap()
            .as_nanos()
    ));
    fs::create_dir(&dir).unwrap();
    dir
}
fn swap_jump_and_move_with_i(doc: &mut Document, id: i64) {
    doc.settings
        .insert(format!("pad:{id}:keys"), json!("3120596784"));
    doc.settings.insert(format!("keyboard.v1.{id}"),json!("37,47,29,32,59,31,54,62,21,22,19,20,46,33,34,45,50,48,35,36,135,61,68,43,44,113,8,9,10,11,12,13,38,40,39"));
}
#[test]
fn physical_bindings_follow_the_imported_owner() {
    use super::super::bindings::PAD;
    use winit::keyboard::KeyCode::*;
    let mut doc = android();
    // The phone profile predates the per-platform bindings mirror.
    swap_jump_and_move_with_i(&mut doc, 17);
    let bytes = decode(&serde_json::to_vec(&doc).unwrap()).unwrap();
    let tmp = temp();
    import::Preview::from_data(bytes)
        .unwrap()
        .save(&tmp, Some(&[false, true]))
        .unwrap();
    let root = tmp.join("LiteRust-v1");
    let o = Options::load(&root).unwrap();
    let layout = o.layout_for(0);
    assert_eq!(layout.keys[0], KeyI);
    assert_eq!(layout.pad[0], PAD[3].2);
    assert_eq!(layout.pad[3], PAD[0].2);
    assert_eq!(layout.pad[4], PAD[4].2);
    assert_eq!(o.layout_for(1).keys[0], KeyW);
    let mut out: Document = serde_json::from_slice(&encode(&root, &[]).unwrap()).unwrap();
    assert_eq!(out.settings["pad:1:keys"], doc.settings["pad:17:keys"]);
    assert_eq!(
        out.settings["keyboard.v1.1"],
        doc.settings["keyboard.v1.17"]
    );
    if let Some(path) = std::env::var_os("DHLITE_INPUT_PROBE") {
        let dir = Path::new(&path);
        let keys = out.settings["keyboard.v1.1"].as_str().unwrap();
        let pad = out.settings["pad:1:keys"].as_str().unwrap();
        fs::write(dir.join("input-pc.txt"), format!("{keys}\n{pad}\n")).unwrap();
        let returned = dir.join("input-phone.txt");
        if returned.try_exists().unwrap() {
            let edits = fs::read_to_string(returned).unwrap();
            let mut lines = edits.lines();
            out.settings
                .insert("keyboard.v1.1".into(), json!(lines.next().unwrap()));
            out.settings
                .insert("pad:1:keys".into(), json!(lines.next().unwrap()));
            assert!(lines.next().is_none());
            let changed =
                Options::legacy(&decode(&serde_json::to_vec(&out).unwrap()).unwrap()).unwrap();
            assert_eq!(changed.layout_for(0).keys[0], KeyB);
            assert_eq!(changed.layout_for(0).pad[1], PAD[0].2);
            assert_eq!(changed.layout_for(0).pad[3], PAD[1].2);
            assert_eq!(changed.layout_for(1).pad[1], PAD[1].2);
            println!("PASS actual Android keyboard and pad edits read back after selective import");
        }
    }
    // Reset on the phone removes the keys, not the PC-specific preference blob.
    out.settings.remove("keyboard.v1.1");
    out.settings.remove("pad:1:keys");
    let again = Options::legacy(&decode(&serde_json::to_vec(&out).unwrap()).unwrap()).unwrap();
    assert_eq!(again.layout_for(0).keys[0], KeyW);
    assert_eq!(again.layout_for(0).pad[0], PAD[0].2);
}

#[test]
fn quick_kits_and_empty_slots_do_not_replace_custom_loadouts() {
    let mut doc = android();
    for (k, v) in [
        ("class:80:0:dm:0:main", json!(13)),
        ("class:80:0:dm:0:side", json!(12)),
        ("class:80:0:dm:1:main", json!(3)),
        ("class:80:0:dm:1:side", json!(0)),
        ("class:80:0:dm:1:allUnlockedSights", json!(true)),
        ("class:80:0:dm:active", json!(0)),
        ("class:17:0:z:0:optic0", json!(true)),
        ("class:17:0:z:1:main", json!(1)),
        ("class:17:0:z:1:side", json!(0)),
    ] {
        doc.settings.insert(k.into(), v);
    }
    let bytes = decode(&serde_json::to_vec(&doc).unwrap()).unwrap();
    let o = Options::legacy(&bytes).unwrap();
    assert_eq!(o.selected["0:bunker:dm"], 0);
    assert_eq!(
        o.saved["0:bunker:dm:0"],
        json!(["dm_mp5", "dm_m9", [0, 0], 0, ""])
    );
    assert_eq!(
        o.saved["0:bunker:dm"],
        json!(["bunker_rifle", "bunker_pistol", [0, 0], 4, ""])
    );
    assert_eq!(o.selected["1:bunker:z"], 0);
    assert_eq!(
        o.saved["1:bunker:z:0"],
        json!(["", "bunker_pistol", [0, 0], 2, ""])
    );
    assert_eq!(o.saved["1:bunker:z"][0], "bunker_shotgun");
    let mut selected = Settings::new();
    classes::export(&mut selected, &o, 1, &V::Null).unwrap();
    assert_eq!(selected["class:2:0:z:active"], 0);
    assert_eq!(selected["class:2:0:z:0:optic0"], true);
    assert_eq!(selected["class:2:0:z:0:mapStarters"], true);
    let mut fresh = Options::default();
    fresh.selected.insert("0:colditz:z".into(), 3);
    classes::export(&mut selected, &fresh, 0, &V::Null).unwrap();
    assert_eq!(selected["class:1:1:z:active"], 3);
    assert_eq!(selected["class:1:1:z:3:mapStarters"], true);
    let tmp = temp();
    let preview = import::Preview::from_data(bytes).unwrap();
    preview.save(&tmp, Some(&[false, true])).unwrap();
    let out: Document =
        serde_json::from_slice(&encode(&tmp.join("LiteRust-v1"), &[]).unwrap()).unwrap();
    assert_eq!(out.settings["class:1:0:z:0:optic0"], true);
    assert_eq!(out.settings["class:1:0:z:active"], 0);
    assert_eq!(out.settings["class:1:0:z:1:main"], 1);
    assert!(!out.settings.contains_key("class:1:0:dm:0:main"));
}

#[test]
fn portable_settings_follow_owner_and_lobby_without_conflating_devices() {
    let mut doc = android();
    let s = &mut doc.settings;
    for (key, value) in [
        ("map", json!(1)),
        ("deathmatchMap", json!(8)),
        ("competitiveRule", json!(3)),
        ("mode", json!(2)),
        ("zBots", json!(2)),
        ("dmBots", json!(11)),
        ("lastSplit", json!(true)),
        ("skill", json!(3)),
        ("Survival loot", json!(false)),
        ("Survival revives", json!(false)),
        ("sensitivity", json!(2.0)),
        ("toggleAds", json!(false)),
        ("volume", json!(3)),
        ("mute", json!(true)),
        ("portable:80:mute", json!(false)),
        ("portable:80:master", json!(7)),
        ("portable:80:master1000", json!(744)),
        ("fxVolume.80", json!(4)),
        ("portable:80:effects1000", json!(405)),
        ("voiceVolume.80", json!(0)),
        ("portable:80:voice1000", json!(8)),
        ("reducedMotion.80", json!(true)),
        ("reducedShake.80", json!(false)),
        ("fps.80", json!(90)),
        ("diagnostics.80", json!(true)),
        ("splitQuality.80", json!(2)),
        ("splitQuality.17", json!(1)),
        ("persistentCorpses.17", json!(false)),
        ("fps.17", json!(120)),
        ("renderScale", json!(3)),
    ] {
        s.insert(key.into(), value);
    }
    let data = decode(&serde_json::to_vec(&doc).unwrap()).unwrap();
    let o = Options::legacy(&data).unwrap();
    assert_eq!(
        (o.rule, o.map, o.bots, o.skill, o.split),
        (5, 8, 10, 3, true)
    );
    assert_eq!(
        (o.layout_for(0).sensitivity, o.layout_for(1).sensitivity),
        (125, 200)
    );
    assert!(o.layout_for(0).toggle && !o.layout_for(1).toggle);
    let p1 = o.mix_for(0);
    assert_eq!(
        (p1.master, p1.effects, p1.voice, p1.muted),
        (744, 405, 8, false)
    );
    assert_eq!((o.mix_for(1).master, o.mix_for(1).muted), (300, true));
    assert_eq!(
        (o.display_for(0).comfort(), o.display_for(0).limit()),
        (3, 90)
    );
    assert_eq!(
        (o.display_for(1).comfort(), o.display_for(1).limit()),
        (4, 120)
    );
    assert_eq!(o.display_for(0).presentation().0, 100);
    assert_eq!(o.display_for(0).match_presentation(2).0, 67);
    assert!(o.display_for(0).diagnostics);
    assert!(!o.display_for(1).diagnostics);
    let root = temp();
    import::install(&data, &root).unwrap();
    let exported = encode(&root.join("LiteRust-v1"), &["base.dhlsave".into()]).unwrap();
    let mut restored: Document = serde_json::from_slice(&exported).unwrap();
    for key in [
        "mode",
        "map",
        "deathmatchMap",
        "competitiveRule",
        "dmBots",
        "zBots",
        "skill",
        "lastSplit",
        "Survival loot",
        "Survival revives",
        "renderScale",
    ] {
        assert_eq!(restored.settings[key], doc.settings[key], "{key}");
    }
    assert_eq!(restored.settings["pad:2:sensitivity"], 2.0);
    assert_eq!(restored.settings["portable:1:mute"], false);
    assert_eq!(restored.settings["portable:1:master1000"], 744);
    assert_eq!(restored.settings["portable:2:mute"], true);
    assert_eq!(restored.settings["portable:2:master"], 3);
    restored.settings.insert("voiceVolume.1".into(), json!(4));
    assert_eq!(restored.settings["reducedShake.1"], false);
    assert_eq!(restored.settings["persistentCorpses.2"], false);
    assert_eq!(restored.settings["diagnostics.1"], true);
    assert_eq!(restored.settings["diagnostics.2"], false);
    assert_eq!(restored.settings["splitQuality.1"], 2);
    assert_eq!(restored.settings["splitQuality.2"], 1);
    // Newer mobile choices override the preserved Windows display envelope.
    restored.settings.insert("fps.1".into(), json!(30));
    restored
        .settings
        .insert("diagnostics.1".into(), json!(false));
    restored.settings.insert("splitQuality.1".into(), json!(0));
    restored
        .settings
        .insert("reducedMotion.1".into(), json!(false));
    let back = Options::legacy(&decode(&serde_json::to_vec(&restored).unwrap()).unwrap()).unwrap();
    assert_eq!(
        (back.display_for(0).comfort(), back.display_for(0).limit()),
        (0, 30)
    );
    assert_eq!(back.layout_for(1).sensitivity, 200);
    assert!(!back.display_for(0).diagnostics);
    assert_eq!(back.display_for(0).match_presentation(2).0, 100);
    assert_eq!(back.mix_for(0).voice, 400);
    assert_eq!(back.mix_for(0).effects, 405);
    assert_eq!(back.mix_for(0).master, 744);
    assert!(back.mix_for(1).muted);
}

#[test]
fn phone_pc_phone_retains_owners_loadouts_actions_and_net_wallet() {
    let test = temp();
    let mut doc = android();
    doc.settings.insert("portable:80:bestScore".into(), json!(8000));
    doc.settings.insert("portable:80:bestWave".into(), json!(23));
    swap_jump_and_move_with_i(&mut doc, 80);
    let data = serde_json::to_vec(&doc).unwrap();
    let mut snapshot: V = serde_json::from_slice(&decode(&data).unwrap()).unwrap();
    // Legacy Windows FinishSplitCombatRun(true) kept P2's shot and action
    // arrays but did not credit a result. Even a retry must not duplicate them.
    let quit = json!({
        "runId":"left","profileId":"local2","username":"Ray","status":"finished",
        "rewardCredited":false,"matchOutcome":"quit","score":9000,"kills":8,
        "shotEvents":[{"timestamp":"2027-01-15T08:00:00.0170000Z","runTimeMs":17,
            "weapon":"Pistol","hit":false}],
        "actionEvents":[{"timestamp":"2027-01-15T08:00:00.0500000Z","runTimeMs":50,
            "type":"reload_started","detail":"bunker_pistol"}]
    });
    let other = json!({
        "runId":"left","profileId":"local1","username":"Nova","status":"abandoned",
        "actionEvents":[{"timestamp":"2027-01-15T08:00:00.0330000Z","runTimeMs":33,
            "type":"jump","detail":""}]
    });
    snapshot["World"]["runs"]
        .as_array_mut()
        .unwrap()
        .extend([quit.clone(), other, quit]);
    let bytes = serde_json::to_vec(&snapshot).unwrap();
    let match_rows = &snapshot["World"]["runs"];
    assert_eq!(match_rows[0]["xp"], 350);
    assert_eq!(match_rows[0]["durationSeconds"], 122.93);
    assert_eq!(match_rows[0]["damageDealt"], 43.75);
    assert_eq!(match_rows[0]["healAmount"], 45.7);
    assert_eq!(match_rows[1]["revives"], 0);
    assert!(match_rows[1]["heals"].is_null());
    let preview = import::Preview::from_data(bytes).unwrap();
    assert_eq!(preview.people, [("Nova".into(), 9000), ("Ray".into(), 100)]);
    preview.save(&test, None).unwrap();
    let root = test.join("LiteRust-v1");
    let roster = records::read(&root).unwrap();
    assert!(roster[0].pin.as_ref().unwrap().verify(b"0123"));
    assert_eq!(
        (roster[0].kills, roster[1].deaths, roster[4].xp),
        (18, 2, 220)
    );
    assert_eq!((roster[0].awards, roster[4].awards), (128, 4));
    assert_eq!((roster[0].best_score, roster[0].prior_wave), (8000, 23));
    let prefs = Options::load(&root).unwrap();
    assert_eq!(prefs.selected["0:colditz:dm"], 2);
    assert_eq!(
        prefs.saved["0:colditz:dm:2"],
        json!(["dm_mp5", "bunker_pistol", [2, 0], 1, ""])
    );
    let posted = encode(&root, &["base.dhlsave".into()]).unwrap();
    let result: Document = serde_json::from_slice(&posted).unwrap();
    assert_eq!(result.settings["portable:1:padMirror"], "3120596784");
    assert_eq!(
        result.settings["portable:1:keyMirror"],
        doc.settings["keyboard.v1.80"]
    );
    assert_eq!(result.settings["pad:2:fireDrag"], false);
    assert_eq!(result.settings["portable:1:kills"], 7);
    assert_eq!(result.settings["portable:1:games"], 4);
    assert_eq!(result.settings["portable:1:bestScore"], 8000);
    assert_eq!(result.settings["portable:1:bestWave"], 23);
    assert_eq!(result.settings["portable:5:games"], 3);
    assert_eq!(result.settings["pad:1:sensitivity"], 1.25);
    assert_eq!(result.settings["class:1:1:dm:2:optic13"], true);
    assert_eq!(result.tables.person[0][8], 143);
    assert_eq!(result.tables.person[0][9], 120000007);
    assert_eq!(result.tables.person.iter().filter(|p| p[2] == 0).count(), 2);
    assert_eq!(result.tables.person[2][8], 180);
    assert_eq!(result.tables.ledger[0][1], 2);
    assert_eq!(result.tables.listing.len(), 2);
    assert_eq!(result.tables.miner[0][0], "mine");
    assert!(
        result
            .tables
            .listing
            .iter()
            .any(|r| r[2] == "mine" && r[1] == 1 && r[3] == 1200)
    );
    assert_eq!(result.tables.chain, doc.tables.chain);
    assert_eq!(result.tables.run.len(), 3);
    assert_eq!(result.tables.run_action.len(), 6);
    assert!(!result.tables.run.iter().any(|r| r[0] == "left"));
    assert_eq!(result.tables.run_action[3][3], 1800000000017i64);
    assert_eq!(result.tables.run_action[4][5], "reload_started");
    assert_eq!(result.tables.run_action[5][1], 1);
    assert_eq!(result.tables.run_action[1][1], 2);
    assert_eq!(result.tables.run_action[1][3], 1799999999111i64);
    assert_eq!(result.tables.run_action[1][6], "miss\tpistol");
    let next = decode(&posted).unwrap();
    let r = import::parse(&next).unwrap();
    assert_eq!(r[0], roster[0]);
    assert_eq!(r[1], roster[1]);
    assert_eq!(r[4], roster[4]);
    let active = test.join("active");
    preview.save(&active, Some(&[true, false])).unwrap();
    let crew: Document =
        serde_json::from_slice(&encode(&active.join("LiteRust-v1"), &[]).unwrap()).unwrap();
    assert_eq!(crew.tables.person[0][1], "Nova");
    assert_eq!(crew.settings["portable:1:bestWave"], 23);
    assert_eq!(crew.tables.person[0][6], 1);
    assert_eq!(crew.tables.person[0][8], 143);
    assert_eq!(crew.tables.person[0][9], 0);
    assert!(crew.tables.miner.is_empty() && crew.tables.card.is_empty());
    assert!(crew.tables.listing.is_empty() && crew.tables.ledger.is_empty());
    let folder = test.join("only");
    preview.save(&folder, Some(&[false, true])).unwrap();
    let only = folder.join("LiteRust-v1");
    let selected: Document = serde_json::from_slice(&encode(&only, &[]).unwrap()).unwrap();
    assert_eq!(
        selected.tables.person.iter().filter(|p| p[2] == 0).count(),
        1
    );
    assert_eq!(selected.tables.run.len(), 1);
    assert_eq!(selected.run_details.len(), 1);
    assert_eq!(selected.run_details[0][1], 1);
    assert_eq!(selected.run_details[0][2], 55);
    assert_eq!(selected.run_details[0][5], 9600);
    assert_eq!(selected.tables.person[0][1], "Ray");
    assert_eq!(selected.settings["portable:1:bestScore"], 30);
    assert!(!selected.settings.contains_key("portable:1:bestWave"));
    assert_eq!(selected.tables.person[0][6], 0);
    assert_eq!(selected.tables.person[0][8], 32);
    assert_eq!(selected.tables.run_action.len(), 4);
    assert_eq!(selected.tables.run_action[0][1], 1);
    let events = &selected.tables.run_action[2..];
    assert!(events.iter().all(|r| r[0] == "left" && r[1] == 1));
    assert_eq!(events[0][5], "shot");
    assert_eq!(events[1][5], "reload_started");
    assert_eq!(events[1][3], 1800000000050i64);
    assert_eq!(events[1][4], 50);
    assert_eq!(serde_json::from_str::<V>(events[0][6].as_str().unwrap()).unwrap()["hit"], false);
    assert!(
        selected.tables.miner.is_empty()
            && selected.tables.ledger.is_empty()
            && selected.tables.card.is_empty()
    );
    let desktop = test.join("PC.dhlsave");
    transfer::export(&test, &desktop).unwrap();
    let restored = test.join("restored");
    transfer::restore(&desktop, &restored).unwrap();
    assert_eq!(
        fs::read(restored.join("LiteRust-v1/base.dhlsave")).unwrap(),
        fs::read(root.join("base.dhlsave")).unwrap()
    );
    if let Some(dst) = std::env::var_os("DHLITE_PORTABLE_PROBE") {
        let dst = Path::new(&dst);
        fs::copy(&desktop, dst.join("windows.dhlsave")).unwrap();
        fs::write(dst.join("android.json"), data).unwrap();
    }
}

#[test]
fn legacy_android_json_is_identified_by_format_not_byte_prefix() {
    let tmp = temp();
    let file = tmp.join("earlier.dhlsave");
    let mut doc = serde_json::to_value(android()).unwrap();
    let mut raw = b"\xef\xbb\xbf \r\n".to_vec();
    raw.extend(serde_json::to_vec_pretty(&doc).unwrap());
    fs::write(&file, &raw).unwrap();
    let preview = import::Preview::open(&file).unwrap();
    assert_eq!(preview.people, [("Nova".into(), 9000), ("Ray".into(), 100)]);
    let selected = tmp.join("selected");
    preview.save(&selected, Some(&[false, true])).unwrap();
    let roster = records::read(&selected.join("LiteRust-v1")).unwrap();
    assert_eq!((roster[0].name.as_str(), roster[0].xp), ("Ray", 100));
    assert_eq!(fs::read(&file).unwrap(), raw);
    doc["format"] = json!("DeathHandLite.Android.Save.99");
    let future = tmp.join("unknown.dhlsave");
    fs::write(&future, serde_json::to_vec(&doc).unwrap()).unwrap();
    assert!(import::Preview::open(&future).is_err());
    assert!(import::migrate(&future, &tmp.join("failed")).is_err());
    assert!(!tmp.join("failed").exists());
}

#[test]
#[ignore = "requires both files written by Android/tests/PortableSaveTest.java"]
fn android_writer_files_open_in_windows_import_picker() {
    let probe = std::env::var_os("DHLITE_JAVA_PROBE").expect("Run PortableSaveTest first");
    for name in ["android", "returned"] {
        let file = Path::new(&probe).join(format!("{name}.dhlsave"));
        assert!(transfer::is_backup(&file).unwrap());
        let mut b = transfer::Backup::open(&file).unwrap();
        assert_eq!(b.people, [("Nova".into(), 9000), ("Ray".into(), 100)]);
        let tmp = temp();
        let dir = tmp.join("all");
        transfer::restore(&file, &dir).unwrap();
        let data = dir.join("LiteRust-v1");
        let players = records::read(&data).unwrap();
        assert!(players[0].pin.as_ref().unwrap().verify(b"0123"));
        assert_eq!((players[0].best_score, players[0].prior_wave), (8000, 23));
        assert_eq!(players[4].xp, 220);
        assert_eq!(
            farm::Farm::load(&data, &players).unwrap().state.wallets[0].gold,
            120000007
        );
        assert!(transfer::restore(&file, &dir).is_err());
        let only = tmp.join("one");
        b.save(&only, Some(&[false, true])).unwrap();
        let profile = records::read(&only.join("LiteRust-v1")).unwrap();
        assert_eq!(profile[0].name, "Ray");
        assert_eq!(profile[1].xp, 0);
        let mut broken = fs::read(&file).unwrap();
        broken.pop();
        let path = tmp.join("truncated.dhlsave");
        fs::write(&path, broken).unwrap();
        assert!(transfer::Backup::open(&path).is_err());
    }
}
// The guest runner writes this *after* a new Android game. Check ownership
// after a second Windows export, not just the size of the returned archive.
#[test]
#[ignore = "requires an actual Android SQLite export from Test-CareerRollback.ps1 -Portable"]
fn android_sqlite_round_trip() {
    let file = std::env::var_os("DHLITE_GUEST_RETURN").expect("Specify the guest return archive");
    let tmp = temp();
    let file = Path::new(&file);
    let preview = transfer::Backup::open(file).unwrap();
    assert_eq!(preview.people[1], ("Ray".into(), 155));
    transfer::restore(file, &tmp).unwrap();
    let root = tmp.join("LiteRust-v1");
    let roster = records::read(&root).unwrap();
    assert_eq!((roster[0].best_score, roster[0].prior_wave), (8000, 23));
    assert_eq!(roster[1].best_score, 103);
    assert!(roster[0].pin.as_ref().unwrap().verify(b"0123"));
    assert_eq!(
        (
            roster[0].kills,
            roster[0].games,
            roster[1].kills,
            roster[4].games
        ),
        (21, 6, 5, 4)
    );
    let returned: Document = serde_json::from_slice(&encode(&root, &[]).unwrap()).unwrap();
    let t = returned.tables;
    assert_eq!(t.run.len(), 5);
    assert_eq!(t.run_action.len(), 8);
    assert_eq!(t.run_action.iter().filter(|r| r[0] == "left").count(), 3);
    assert!(!t.run.iter().any(|r| r[0] == "left"));
    assert!(t.run_action.iter().any(|r| r[0] == "left" && r[1] == 2
        && r[3] == 1800000000050i64 && r[5] == "reload_started"));
    for (owner, utc, weapon) in [(1, 100017, "bunker_shotgun"), (2, 100033, "bunker_pistol")] {
        assert!(
            t.run_action
                .iter()
                .any(|r| r[0] == "guest" && r[1] == owner && r[3] == utc && r[6] == weapon)
        );
    }
    assert_eq!(t.person[0][8], 5144);
    assert_eq!(t.person[1][8], 135);
    assert_eq!(t.listing.len(), 2);
    assert_eq!(t.miner[0][0], "mine");
    assert_eq!(returned.settings["portable:1:kills"], 7);
    assert_eq!(returned.settings["pad:2:fireDrag"], false);
    assert_eq!(returned.settings["class:1:1:dm:2:optic13"], true);
    // Inspect the actual Android export, not the PC re-export which always
    // writes mirrors. Retained guest archives predate the binding fixture.
    let before: V = serde_json::from_slice(&fs::read(root.join("base.dhlsave")).unwrap()).unwrap();
    if before["Profiles"][0]["portableSettings"]["portable:0:keyMirror"].is_string() {
        use super::super::bindings::PAD;
        let opts = Options::load(&root).unwrap();
        assert_eq!(opts.layout_for(0).keys[0], winit::keyboard::KeyCode::KeyB);
        assert_eq!(opts.layout_for(0).pad[1], PAD[0].2);
        assert_eq!(opts.layout_for(0).pad[3], PAD[1].2);
        assert_eq!(opts.layout_for(1).keys[0], winit::keyboard::KeyCode::KeyW);
        assert_eq!(returned.settings["pad:1:keys"], "1320596784");
        println!("PASS guest-edited keyboard and pad bindings persisted through Windows restart");
    } else {
        println!("Legacy guest archive: no evidence of cross-device remaps");
    }
    println!("PASS actual guest return, both seats, legacy counters, assets, XP, class and PIN");
}

#[test]
#[ignore = "requires the current Android display-edit fixture, not a historical return file"]
fn android_sqlite_round_trip_display_owners() {
    let file = std::env::var_os("DHLITE_GUEST_RETURN").expect("Specify the guest return archive");
    let tmp = temp();
    transfer::restore(Path::new(&file), &tmp).unwrap();
    let root = tmp.join("LiteRust-v1");
    let opts = Options::load(&root).unwrap();
    let returned: Document = serde_json::from_slice(&encode(&root, &[]).unwrap()).unwrap();
    for (slot, name, quality, scale, enabled) in
        [(0, "Nova", 2, 67, true), (1, "Ray", 1, 100, false)]
    {
        assert_eq!(returned.tables.person[slot][1], name);
        let display = opts.display_for(slot);
        assert_eq!(display.diagnostics, enabled);
        assert_eq!(display.match_presentation(2).0, scale);
        let id = slot + 1;
        assert_eq!(returned.settings[format!("splitQuality.{id}").as_str()], quality);
        assert_eq!(returned.settings[format!("diagnostics.{id}").as_str()], enabled);
    }
    println!("PASS guest split quality and diagnostics follow both owners after Windows re-export");
}

#[test]
#[ignore = "requires the old Windows engine's disposable farm export"]
fn old_engine_detail_matches_after_two_portable_transfers() {
    let fixture = std::env::var_os("DHLITE_PROFILE_FIXTURE").unwrap();
    let root = Path::new(&fixture);
    assert_eq!(
        fs::read_to_string(root.join("DISPOSABLE")).unwrap(),
        "Lite.Profile.Test.1"
    );
    let mut input = fs::read(root.join("farm.dhlsave")).unwrap();
    let old: V =
        serde_json::from_slice(input.strip_prefix(&[239, 187, 191]).unwrap_or(&input)).unwrap();
    for _ in 0..2 {
        let dir = temp();
        import::install(&input, &dir).unwrap();
        let payload = encode(&dir.join("LiteRust-v1"), &[]).unwrap();
        input = decode(&payload).unwrap();
        let returned: V = serde_json::from_slice(&input).unwrap();
        assert_eq!(import::parse(&input).unwrap()[0].prior_wave, 5);
        let rows = returned["World"]["runs"].as_array().unwrap();
        assert_eq!(rows.len(), 2);
        for run in rows {
            let source = old["World"]["runs"]
                .as_array()
                .unwrap()
                .iter()
                .find(|r| r["runId"] == run["runId"])
                .unwrap();
            for (field, _) in runs::FIELDS {
                assert_eq!(source[field].as_f64(), run[field].as_f64(), "{field}");
            }
        }
        let human = rows.iter().find(|r| r["score"] == 2521).unwrap();
        assert_eq!(human["durationSeconds"], 30.25);
        assert_eq!(human["damageDealt"], 84.75);
        assert_eq!(human["healAmount"], 11.5);
        assert_eq!(human["revives"], 1);
        assert_eq!(human["xp"], 1260);
        assert_eq!(rows.iter().find(|r| r["score"] == 600).unwrap()["xp"], 1500);
    }
}

#[test]
fn portable_maximum_keeps_the_last_human_separate_from_bots() {
    let mut d = android();
    for n in 2..records::MAX_PROFILES {
        d.settings
            .insert(format!("pad:{}:fireDrag", 1000 + n), json!(n % 2 == 0));
        d.settings
            .insert(format!("menuScale.{}", 1000 + n), json!(100 + 5 * (n % 8)));
        d.tables.person.push(vec![
            json!(1000 + n),
            json!(format!("User{n}")),
            json!(0),
            V::Null,
            V::Null,
            json!(0),
            json!(0),
            json!(n),
            json!(0),
            json!(0),
        ]);
    }
    let root = temp();
    let data = decode(&serde_json::to_vec(&d).unwrap()).unwrap();
    import::install(&data, &root).unwrap();
    let bytes = encode(&root.join("LiteRust-v1"), &[]).unwrap();
    let snapshot: Document = serde_json::from_slice(&bytes).unwrap();
    for n in 2..records::MAX_PROFILES {
        assert_eq!(
            snapshot.settings[&format!("pad:{}:fireDrag", n + 1)],
            json!(n % 2 == 0)
        );
        assert_eq!(
            snapshot.settings[&format!("menuScale.{}", n + 1)],
            json!(100 + 5 * (n % 8))
        );
    }
    assert_eq!(snapshot.settings["pad:2:fireDrag"], false);
    assert!(!snapshot.settings.contains_key("pad:1999:fireDrag"));
    let result = import::parse(&decode(&bytes).unwrap()).unwrap();
    assert_eq!(result.humans(), 1000);
    assert_eq!(result[999].label(999), "User999");
    assert_eq!(result[1000].label(1000), "BOT Morgan Blake");
    assert_eq!(records::identity_file("operator-999.json"), Some(999));
    d.tables.person.push(vec![
        json!(3000),
        json!("TooMany"),
        json!(0),
        V::Null,
        V::Null,
        json!(0),
        json!(0),
        json!(0),
        json!(0),
        json!(0),
    ]);
    assert!(decode(&serde_json::to_vec(&d).unwrap()).is_err());
}
#[test]
fn absent_log_and_missing_date_are_not_zero_shots_or_a_1970_match() {
    let mut doc = android();
    doc.tables.run[1][7] = json!(0);
    doc.tables.run[1][10] = V::Null;
    doc.tables.run[2][7] = V::Null;
    doc.tables.run[2][9] = json!(0);
    doc.tables.run[2].truncate(10);
    let bytes = decode(&serde_json::to_vec(&doc).unwrap()).unwrap();
    let parsed: V = serde_json::from_slice(&bytes).unwrap();
    let rows = &parsed["World"]["runs"];
    assert_eq!(rows[0]["gameMode"], "search");
    assert_eq!(rows[1]["gameMode"], "deathmatch");
    assert_eq!(rows[2]["gameMode"], "deathmatch");
    assert_eq!(rows[0]["points"], 130);
    assert_eq!(rows[1]["points"], 0);
    assert!(rows[2]["points"].is_null());
    assert_eq!(rows[0]["shotEventsLogged"], 0);
    assert_eq!(rows[1]["shotEventsLogged"], 1);
    assert!(rows[2]["shotEventsLogged"].is_null());
    assert!(rows[2]["finishedAt"].is_null());
    let tmp = temp();
    import::install(&bytes, &tmp).unwrap();
    let raw = encode(&tmp.join("LiteRust-v1"), &[]).unwrap();
    let again: Document = serde_json::from_slice(&raw).unwrap();
    assert_eq!(again.tables.run[0][7], 130);
    assert_eq!(again.tables.run[1][7], 0);
    assert!(again.tables.run[1][10].is_null());
    assert!(again.tables.run[2][7].is_null());
    assert_eq!(again.tables.run[2][9], 0);
    assert_eq!(again.tables.run[2].len(), 10);
    doc.tables.run[1][10] = json!(0);
    doc.tables.run[1][11] = V::Null;
    let explicit = decode(&serde_json::to_vec(&doc).unwrap()).unwrap();
    let exported: V = serde_json::from_slice(&explicit).unwrap();
    assert_eq!(exported["World"]["runs"][1]["gameMode"], "dm");
    doc.tables.run[1][13] = json!(1.25);
    assert!(decode(&serde_json::to_vec(&doc).unwrap()).is_err());
}
#[test]
fn imported_names_cannot_block_activating_and_exporting_empty_seats() {
    let mut doc = android();
    doc.tables.person[1][1] = json!("profile 3");
    doc.tables.person[2][1] = json!("PROFILE 3-2");
    let root = temp();
    let bytes = decode(&serde_json::to_vec(&doc).unwrap()).unwrap();
    import::Preview::from_data(bytes).unwrap().save(&root, None).unwrap();
    let dir = root.join("LiteRust-v1");
    let mut roster = records::read(&dir).unwrap();
    assert_eq!(roster[2].label(2), "PROFILE 3-3");
    let before: Document = serde_json::from_slice(&encode(&dir, &[]).unwrap()).unwrap();
    assert_eq!(before.tables.person.iter().filter(|p| p[2] == 0).count(), 2);
    roster.edit(&dir, 2, None, Some(Pin::create(b"4567").unwrap())).unwrap();
    let after = encode(&dir, &["operator-002.json".into()]).unwrap();
    let back = import::parse(&decode(&after).unwrap()).unwrap();
    assert_eq!((back[0].label(0), back[0].xp), ("profile 3".into(), 9000));
    assert_eq!((back[1].label(1), back[1].xp), ("PROFILE 3-2".into(), 100));
    assert_eq!((back[2].label(2), back[2].xp), ("PROFILE 3-3".into(), 0));
    assert!(back[0].pin.as_ref().unwrap().verify(b"0123"));
    assert!(back[2].pin.as_ref().unwrap().verify(b"4567"));
}
#[test]
fn native_selection_recomputes_placeholder_after_moving_a_profile() {
    let mut doc = android();
    doc.tables.person[1][1] = json!("profile 3");
    let root = temp();
    import::install(&decode(&serde_json::to_vec(&doc).unwrap()).unwrap(), &root).unwrap();
    let dir = root.join("LiteRust-v1");
    let mut roster = records::read(&dir).unwrap();
    roster.edit(&dir, 2, None, Some(Pin::create(b"4567").unwrap())).unwrap();
    assert_eq!(roster[2].label(2), "PROFILE 3-2");

    let archive = root.join("native.dhlsave");
    transfer::export(&root, &archive).unwrap();
    let mut backup = transfer::Backup::open(&archive).unwrap();
    let dest = root.join("selected");
    backup.save(&dest, Some(&[false, false, true, false])).unwrap();
    let mut restored = records::read(&dest.join("LiteRust-v1")).unwrap();
    assert_eq!(restored[0].label(0), "PROFILE 1");
    assert!(restored[0].pin.as_ref().unwrap().verify(b"4567"));
    restored[0].xp += 1;
    assert!(!roster[2].same_saved_data(&restored[0]));
}
#[test]
fn portable_names_keep_sqlite_ownership_on_full_and_selected_restore() {
    let mut doc = android();
    doc.tables.person[1][1] = json!("\u{00c9}va");
    doc.tables.person[2][1] = json!("\u{00e9}va");
    let bytes = decode(&serde_json::to_vec(&doc).unwrap()).unwrap();
    let preview = import::Preview::from_data(bytes).unwrap();
    let root = temp();
    preview.save(&root, None).unwrap();
    let dir = root.join("LiteRust-v1");
    let exported = encode(&dir, &[]).unwrap();
    let back = import::parse(&decode(&exported).unwrap()).unwrap();
    assert_eq!((back[0].xp, back[1].xp), (9000, 100));
    assert!(back[0].pin.as_ref().unwrap().verify(b"0123"));
    assert!(back[1].pin.is_none());
    let out: Document = serde_json::from_slice(&exported).unwrap();
    assert_eq!(out.tables.person[0][9], 120000007);
    assert_eq!(out.tables.person[1][9], 0);
    assert!(
        out.tables
            .listing
            .iter()
            .any(|r| r[1] == 1 && r[2] == "mine")
    );
    assert!(
        out.tables
            .listing
            .iter()
            .any(|r| r[1] == 2 && r[2] == "card:0:3")
    );
    let only = root.join("one");
    preview.save(&only, Some(&[false, true])).unwrap();
    let selected = encode(&only.join("LiteRust-v1"), &[]).unwrap();
    let out: Document = serde_json::from_slice(&selected).unwrap();
    assert_eq!(out.tables.person[0][1], "\u{00e9}va");
    assert_eq!(out.tables.person[0][8], 32);
    assert_eq!(out.tables.run.len(), 1);
    assert_eq!(out.tables.run_action.len(), 2);
    assert_eq!(out.tables.run_action[0][6], "miss\tpistol");
    doc.tables.person[2][1] = json!("\u{00c9}VA");
    assert!(decode(&serde_json::to_vec(&doc).unwrap()).is_err());
}

#[test]
fn portable_bot_display_name_cannot_claim_another_players_history() {
    let mut doc = android();
    doc.tables.person[2][1] = json!("Morgan Blake [Bot]");
    let bytes = decode(&serde_json::to_vec(&doc).unwrap()).unwrap();
    let root = temp();
    let preview = import::Preview::from_data(bytes).unwrap();
    preview.save(&root, None).unwrap();
    let dir = root.join("LiteRust-v1");
    let roster = records::read(&dir).unwrap();
    assert_eq!(roster[1].career_score(), 30);
    assert_eq!(roster[roster.humans()].career_score(), 100);
    let exported = encode(&dir, &[]).unwrap();
    let out: Document = serde_json::from_slice(&exported).unwrap();
    assert_eq!(out.tables.run[2][1], 5);
    let only = root.join("only");
    preview.save(&only, Some(&[false, true])).unwrap();
    let selected = encode(&only.join("LiteRust-v1"), &[]).unwrap();
    let out: Document = serde_json::from_slice(&selected).unwrap();
    assert_eq!(out.tables.run.len(), 1);
    assert_eq!(out.tables.run[0][6], 30);
}

#[test]
fn mined_gold_award_follows_the_earning_wallet_on_export() {
    let mut doc = android();
    doc.tables.award[0][1] = json!(0); // Nova has a match award but has never mined.
    doc.tables.listing.clear();
    doc.tables.chain[0][2] = json!(1_600_000_000_000i64);
    let tmp = temp();
    import::install(&decode(&serde_json::to_vec(&doc).unwrap()).unwrap(), &tmp).unwrap();
    let dir = tmp.join("LiteRust-v1");
    let mut roster = records::read(&dir).unwrap();
    let mut shop = farm::Farm::load(&dir, &roster).unwrap();
    assert_eq!(roster[0].awards, 1);
    // Ray refreshes the farm, but only Nova owns a miner.
    shop.trade(1, farm::Action::Settle).unwrap();
    shop.state.apply_mining_awards(&mut roster);
    assert_eq!(roster[0].awards, 1 | 128);
    assert_eq!(roster[1].awards, 0);

    let bytes = encode(&dir, &["trade-00000000000000000001.json".into()]).unwrap();
    let restored = import::parse(&decode(&bytes).unwrap()).unwrap();
    assert_eq!(restored[0].awards, 1 | 128);
    assert_eq!(restored[1].awards, 0);
}
#[test]
fn portable_ledger_keeps_sparse_ids_signs_and_blocks_without_replaying_them() {
    let mut doc = android();
    doc.tables.ledger = serde_json::from_value(json!([
        [85, 80, "Purchase", -125000005, null, null],
        [17, 17, "Mining", 200000000, 41, 3],
        [38, 9, "Note", 0, null, null],
        [20, null, "System", 0, null, null]
    ]))
    .unwrap();
    let data = decode(&serde_json::to_vec(&doc).unwrap()).unwrap();
    let tmp = temp();
    import::install(&data, &tmp).unwrap();
    let dir = tmp.join("LiteRust-v1");
    let roster = records::read(&dir).unwrap();
    let mut shop = farm::Farm::load(&dir, &roster).unwrap();
    assert_eq!(shop.ledger_len(), 4);
    assert!(shop.history.is_empty());
    assert_eq!(
        shop.receipt(0),
        Some("85   Nova   Purchase   -1.25000005 GOLD")
    );
    assert_eq!(shop.receipt(1), Some("38   BOT Morgan Blake   Note"));
    assert_eq!(shop.receipt(2), Some("20   SYSTEM   System"));
    assert_eq!(
        shop.receipt(3),
        Some("17   Ray   Mining   2 GOLD   BLOCKS 41-43")
    );
    assert_eq!(shop.receipt(4), None);
    assert_eq!(shop.state.wallets[0].gold, 120000007);
    // Use a real local journal write; imported ledger IDs must never shift it.
    shop.trade(1, farm::Action::Activate).unwrap();
    let file = "trade-00000000000000000001.json";
    assert!(dir.join(file).is_file());
    let loaded = farm::Farm::load(&dir, &roster).unwrap();
    assert_eq!(loaded.state, shop.state);
    assert_eq!(loaded.ledger_len(), 5);
    assert_eq!(
        loaded.receipt(1),
        Some("85   Nova   Purchase   -1.25000005 GOLD")
    );
    let mobile = encode(&dir, &[file.into()]).unwrap();
    let encoded: Document = serde_json::from_slice(&mobile).unwrap();
    assert_eq!(encoded.tables.ledger.len(), 5);
    assert_eq!(encoded.tables.ledger[0][0], 85);
    assert_eq!(encoded.tables.ledger[1][0], 17);
    assert_eq!(encoded.tables.ledger[2][1], 5);
    assert_eq!(encoded.tables.ledger[4][0], 86);
    assert_eq!(encoded.tables.ledger[4][1], 2);
    assert_eq!(encoded.tables.person[0][9], 120000007);
    assert!(decode(&mobile).is_ok());
    doc.tables.ledger[1][0] = json!(85);
    assert!(decode(&serde_json::to_vec(&doc).unwrap()).is_err());
}
#[test]
fn portable_retries_keep_all_seats_but_only_one_copy_of_each_receipt() {
    let mut saved: V =
        serde_json::from_slice(&decode(&serde_json::to_vec(&android()).unwrap()).unwrap()).unwrap();
    let runs = saved["World"]["runs"].as_array_mut().unwrap();
    let retry = runs[1].clone();
    runs.push(retry);
    let root = temp();
    let original = serde_json::to_vec(&saved).unwrap();
    import::install(&original, &root).unwrap();
    let dir = root.join("LiteRust-v1");
    let raw = encode(&dir, &[]).unwrap();
    let out: Document = serde_json::from_slice(&raw).unwrap();
    assert_eq!(out.tables.run.len(), 3);
    assert_eq!(out.run_details.len(), 2);
    assert_eq!(out.tables.run_action.len(), 3);
    let again = import::parse(&decode(&raw).unwrap()).unwrap();
    assert_eq!(
        (again[0].career_score(), again[1].career_score()),
        (700, 30)
    );
    assert_eq!(again[again.humans()].career_score(), 100);
    assert_eq!(fs::read(dir.join("base.dhlsave")).unwrap(), original);

    // Even a discrepancy confined to a detail must not be silently lost.
    saved["World"]["runs"][3]["damageTaken"] = json!(77);
    let conflict = temp();
    let bytes = serde_json::to_vec(&saved).unwrap();
    import::install(&bytes, &conflict).unwrap();
    let target = conflict.join("conflict.dhlsave");
    let err = transfer::export(&conflict, &target).unwrap_err();
    assert!(
        err.to_string().contains("Conflicting match records"),
        "{err}"
    );
    assert!(!target.exists());
    assert_eq!(
        fs::read(conflict.join("LiteRust-v1/base.dhlsave")).unwrap(),
        bytes
    );
}
#[test]
fn rejects_damaged_transfer_without_authorizing_new_balances() {
    let mut damaged = android();
    damaged.run_details.push(damaged.run_details[0].clone());
    assert!(decode(&serde_json::to_vec(&damaged).unwrap()).is_err());
    damaged.run_details[2][0] = json!("missing match");
    assert!(decode(&serde_json::to_vec(&damaged).unwrap()).is_err());
    let mut result = android();
    result.tables.chain[0][3] = json!(120000011);
    assert!(decode(&serde_json::to_vec(&result).unwrap()).is_err());
    result.tables.chain[0][3] = json!(120000010);
    result.tables.listing[0][1] = json!(17);
    assert!(decode(&serde_json::to_vec(&result).unwrap()).is_err());
    result.tables.listing[0][1] = json!(80);
    result
        .tables
        .run_action
        .push(result.tables.run_action[0].clone());
    assert!(decode(&serde_json::to_vec(&result).unwrap()).is_err());
}
#[test]
fn blue_history_survives_two_selective_restores_and_a_mobile_transfer() {
    for (suffix, expected) in [
        ("", "finished"),
        ("\t1\t2\tWon\t1\t42", "Won"),
        (
            "\t1\t2\tWon\t1\t42\tstats1\t8475\t1225\t2\t1\t3\t5234\t1",
            "Won",
        ),
    ] {
        let tmp = temp();
        let run = "run-1800000000000000000-10";
        let folder = tmp.join("LiteRust-v1").join(run);
        fs::create_dir_all(&folder).unwrap();
        fs::write(
            folder.join("results.tsv"),
            "DeathHandLite.Rust.1\t2\n0\t50\t1\t0\t100\t0\n1\t30\t0\t1\t60\t0\nend\n",
        )
        .unwrap();
        fs::write(folder.join("actions.tsv"),format!("#DeathHandLite.Match.1\tbunker\tsearch\t2\t0\n#player\t0\t2\t1\t0\t100\t5\t50\n#player\t1\t3\t0\t1\t60\t4\t30{suffix}\n#end\t1\tfinished\t120\n")).unwrap();
        let mut src = tmp.clone();
        for pass in 0..2 {
            let archive = tmp.join(format!("select-{pass}.dhlsave"));
            transfer::export(&src, &archive).unwrap();
            let mut backup = transfer::Backup::open(&archive).unwrap();
            let mut flags = [false; 4];
            flags[1 - pass] = true;
            src = tmp.join(format!("pass{pass}"));
            backup.save(&src, Some(&flags)).unwrap();
            let raw = encode(&src.join("LiteRust-v1"), &[format!("{run}/results.tsv")]).unwrap();
            let copy: V = serde_json::from_slice(&decode(&raw).unwrap()).unwrap();
            let result = &copy["World"]["runs"][0];
            assert_eq!(result["gameMode"], "search");
            assert_eq!(result["team"], 1);
            assert_eq!(result["matchOutcome"], expected);
            assert_eq!(result["xp"], 30);
            assert_eq!(result["durationSeconds"], 120.0);
            if suffix.contains("stats1") {
                assert_eq!(result["damageDealt"], 84.75);
                assert_eq!(result["damageTaken"], 12.25);
                assert_eq!(result["downs"], 2);
                assert_eq!(result["revives"], 1);
                assert_eq!(result["heals"], 3);
                assert_eq!(result["healAmount"], 52.34);
                assert_eq!(result["wavesSurvived"], 1);
            } else {
                assert!(result["damageDealt"].is_null());
                assert_eq!(
                    result["healAmount"],
                    if suffix.is_empty() {
                        V::Null
                    } else {
                        json!(42.0)
                    }
                );
            }
            assert_eq!(result["headshots"].is_null(), suffix.is_empty());
        }
    }
}
#[test]
fn rust_match_after_phone_import_tracks_swapped_seats_and_later_bot_ids() {
    let tmp = temp();
    let data = decode(&serde_json::to_vec(&android()).unwrap()).unwrap();
    import::install(&data, &tmp).unwrap();
    let root = tmp.join("LiteRust-v1");
    let mut roster = records::read(&root).unwrap();
    assert_eq!(roster.create(&root, "FIVE").unwrap(), 4);
    let dir = root.join("run-1800000000000000000-8");
    fs::create_dir(&dir).unwrap();
    fs::write(dir.join("results.tsv"),"DeathHandLite.Rust.1\t3\n15\t88\t2\t0\t222\t0\n0\t90\t1\t0\t77\t0\n4\t12\t0\t1\t23\t0\nend\n").unwrap();
    fs::write(dir.join("actions.tsv"),"#DeathHandLite.Match.1\tbrass_arcade\tsearch\t2\t1\n0\t10\t1800000000010\tshot\tfirst\n1\t70\t1800000000070\tshot\tsecond\n#player\t0\t1\t2\t0\t222\t10\t88\n#player\t1\t1\t1\t0\t77\t20\t90\n#bot\t2\t0\t1\t23\t30\n#end\t1\tfinished\t5\n").unwrap();
    let data = encode(&root, &["run-1800000000000000000-8/results.tsv".into()]).unwrap();
    let snap: Document = serde_json::from_slice(&data).unwrap();
    assert_eq!(snap.tables.run[3][1], 5);
    assert_eq!(snap.tables.run[3][2], 8);
    assert_eq!(snap.tables.run[3][10], 2);
    assert_eq!(snap.tables.run[4][1], 1);
    assert_eq!(snap.tables.run[5][1], 6);
    assert_eq!(snap.run_details.last().unwrap()[1], 6);
    assert_eq!(snap.run_details.last().unwrap()[2], 12);
    assert_eq!(snap.tables.run_action.last().unwrap()[1], 1);
    assert_eq!(snap.tables.person[0][8], 220);
    let b = decode(&data).unwrap();
    let r = import::parse(&b).unwrap();
    // Reserved seats are not profiles. FIVE is now the third person; test
    // ownership by name and receipt, not the old display slot.
    let five = r.iter().find(|p| p.name == "FIVE").unwrap();
    let morgan = &r[r.humans()];
    assert_eq!(morgan.label(r.humans()), "BOT Morgan Blake");
    assert_eq!((r[0].xp, five.xp, morgan.xp), (9090, 88, 232));
    assert_eq!((five.kills, five.games, five.career_score()), (2, 1, 222));
    assert_eq!(
        (morgan.kills, morgan.games, morgan.career_score()),
        (2, 5, 123)
    );
    assert_eq!(r[3], records::Profile::default());

    // Both views of this one archive must carry the same match exactly once.
    // Windows has reserved seats before FIVE, mobile compacts the empty seats.
    let mut shop = farm::Farm::load(&root, &records::read(&root).unwrap()).unwrap();
    shop.trade(0, farm::Action::SendGold(4, 50_000_000))
        .unwrap();
    shop.trade(4, farm::Action::Activate).unwrap();
    assert_eq!(shop.trades, 2);
    assert_eq!(shop.history.len(), 3);
    let archive = tmp.join("mixed.dhlsave");
    transfer::export(&tmp, &archive).unwrap();
    let native = tmp.join("native");
    transfer::restore(&archive, &native).unwrap();
    check_mixed(&native, 4);
    if let Some(dst) = std::env::var_os("DHLITE_PORTABLE_PROBE") {
        fs::copy(archive, Path::new(&dst).join("mixed.dhlsave")).unwrap();
    }
}

fn check_mixed(parent: &Path, fifth: usize) {
    let root = parent.join("LiteRust-v1");
    let roster = records::read(&root).unwrap();
    assert_eq!(roster[fifth].label(fifth), "FIVE");
    assert_eq!(
        (roster[0].xp, roster[fifth].xp, roster[roster.humans()].xp),
        (9090, 88, 232)
    );
    assert_eq!((roster[0].games, roster[fifth].games), (6, 1));
    let farm = farm::Farm::load(&root, &roster).unwrap();
    assert_eq!(
        (
            farm.state.wallets[0].points,
            farm.state.wallets[fifth].points
        ),
        (220, 222)
    );
    assert_eq!(farm.state.wallets[0].gold, 69_000_007);
    assert_eq!(farm.state.wallets[fifth].gold, 50_000_000);
    assert!(farm.state.wallets[fifth].crew);
    assert_eq!(farm.state.pool, 1_000_003);
    assert_eq!(farm.ledger_len(), 4);
    let journal = "run-1800000000000000000-8/results.tsv";
    let files = if root.join(journal).is_file() {
        vec![
            journal.to_owned(),
            "trade-00000000000000000001.json".into(),
            "trade-00000000000000000002.json".into(),
        ]
    } else {
        vec![]
    };
    let result: Document = serde_json::from_slice(&encode(&root, &files).unwrap()).unwrap();
    assert_eq!(result.tables.run.len(), 6);
    assert_eq!(result.tables.run_action.len(), 5);
    let entries = &result.tables.ledger;
    assert_eq!(entries.len(), 4);
    for (entry, (id, owner, delta)) in entries.iter().zip([
        (75, 2, 2),
        (76, fifth + 1, 50_000_000),
        (77, 1, -51_000_000),
        (78, fifth + 1, 0),
    ]) {
        assert_eq!(entry[0], id);
        assert_eq!(entry[1], owner);
        assert_eq!(entry[3], delta);
    }
    for (owner, utc, detail) in [
        (fifth + 1, 1800000000010i64, "first"),
        (1, 1800000000070, "second"),
    ] {
        assert_eq!(
            result
                .tables
                .run_action
                .iter()
                .filter(|row| row[1] == owner
                    && row[3] == utc
                    && row[5] == "shot"
                    && row[6] == detail)
                .count(),
            1
        );
    }
}

#[test]
#[ignore = "requires the mixed native + mobile archive returned by PortableSaveTest.java"]
fn mobile_view_of_mixed_archive_credits_each_match_once() {
    let dir = std::env::var_os("DHLITE_JAVA_PROBE").unwrap();
    let root = temp();
    transfer::restore(&Path::new(&dir).join("mixed-return.dhlsave"), &root).unwrap();
    check_mixed(&root, 2);
}
