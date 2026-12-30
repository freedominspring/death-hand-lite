use super::*;

// Frozen v1 weapon indices from the Android map banks. Keep the test against
// the authored banks when adding weapons; never reuse a retired position.
fn weapons(map: usize, dm: bool) -> Vec<&'static str> {
    let bunker = [
        "bunker_pistol",
        "bunker_shotgun",
        "bunker_smg",
        "bunker_rifle",
        "bunker_ak47",
    ];
    let cold = [
        "ww2_webley_mk_vi",
        "ww2_sten_mk_ii",
        "ww2_captured_mp40",
        "ww2_lee_enfield_no4",
        "ww2_captured_kar98k",
        "ww2_thompson_m1a1",
    ];
    let mut ids = vec![];
    if dm || map == 0 {
        ids.extend(bunker)
    }
    if dm || map == 1 {
        ids.extend(cold)
    }
    if dm || map == 0 {
        ids.push("bunker_beacon70")
    }
    ids.extend([
        "dm_m9",
        "dm_mp5",
        "dm_m4a1",
        "dm_r870",
        "dm_usp45",
        "dm_ump45",
        "dm_svd",
        "dm_m1014",
        "dm_mp7",
        "dm_scar_h",
        "dm_glock18",
        "dm_l96a1",
        "dm_famas_f1",
        "dm_vector",
        "dm_deagle",
        "dm_aa12",
        "dm_m82",
    ]);
    ids
}

// Decode an exact owner once per setting, including keyboard.v1.<id>.
// The middle of a class key may contain several unrelated numbers.
fn owner_field(key: &str) -> Option<(i64, std::ops::Range<usize>)> {
    let (start, digits) = match key.split_once(':') {
        Some((prefix @ ("class" | "pad" | "portable"), rest)) => {
            (prefix.len() + 1, rest.split_once(':')?.0)
        }
        Some(("character", rest)) => ("character:".len(), rest),
        Some(_) => return None,
        None => {
            let (prefix, rest) = key.rsplit_once('.')?;
            if !matches!(
                prefix,
                "keyboard.v1"
                    | "menuScale"
                    | "padHints"
                    | "splitQuality"
                    | "guardSubtitles"
                    | "persistentCorpses"
                    | "diagnostics"
                    | "fps"
                    | "reducedMotion"
                    | "reducedFlashes"
                    | "worldVolume"
                    | "combatVolume"
                    | "uiVolume"
                    | "reducedShake"
                    | "fxVolume"
                    | "voiceVolume"
            ) {
                return None;
            }
            (prefix.len() + 1, rest)
        }
    };
    if (digits.len() > 1 && digits.starts_with('0'))
        || !digits.as_bytes().iter().all(u8::is_ascii_digit)
    {
        return None;
    }
    Some((digits.parse().ok()?, start..start + digits.len()))
}

pub(super) fn partition(all: Settings, owners: &mut BTreeMap<i64, Owner>) -> Settings {
    let mut globals = Settings::new();
    for (mut key, value) in all {
        if let Some((id, field)) = owner_field(&key)
            && let Some(person) = owners.get_mut(&id)
        {
            key.replace_range(field, "0");
            person.settings.insert(key, value);
        } else {
            globals.insert(key, value);
        }
    }
    globals
}
pub(super) fn import(local: &mut Settings, combat: &mut V) -> io::Result<String> {
    let mut list = vec![];
    let mut selected = json!({});
    for (map, name) in MAPS.iter().enumerate() {
        for (suffix, mode) in [("dm", "deathmatch"), ("z", "horde_survival")] {
            let base = format!("class:0:{map}:{suffix}:");
            if !local.keys().any(|k| k.starts_with(&base)) {
                continue;
            }
            let bank = weapons(map, suffix == "dm");
            let active = local
                .get(&format!("{base}active"))
                .and_then(V::as_i64)
                .unwrap_or(0);
            require((0..=5).contains(&active))?;
            selected[format!("{mode}:{name}")] = json!(active.to_string());
            // Zero is the Android quick kit, separate from all five named
            // classes. It can be active even if no weapon was ever changed.
            for slot in 0..=5 {
                let prefix = format!("{base}{slot}:");
                if active != slot && !local.keys().any(|k| k.starts_with(&prefix)) {
                    continue;
                }
                let get = |s: &str| local.get(&format!("{prefix}{s}"));
                let mut dots = vec![];
                let mut gun = |s: &str, default| -> io::Result<&str> {
                    let i = get(s).map(num).transpose()?.unwrap_or(default) as usize;
                    let firearm = *bank.get(i).ok_or_else(bad)?;
                    if get(&format!("optic{i}")).and_then(V::as_bool) == Some(true) {
                        dots.push(firearm)
                    }
                    Ok(firearm)
                };
                let map_starters =
                    suffix == "z" && (slot == 0 || get("mapStarters") == Some(&V::Bool(true)));
                let (main, side) = if map_starters {
                    if get("optic0") == Some(&V::Bool(true)) {
                        dots.push(bank[0]);
                    }
                    ("", bank[0])
                } else {
                    (gun("main", 1)?, gun("side", 0)?)
                };
                let mut perks = vec![];
                for idx in 0..2 {
                    let k = if slot == 0 {
                        -1
                    } else {
                        get(&format!("perk{idx}")).and_then(V::as_i64).unwrap_or(-1)
                    };
                    require((-1..=3).contains(&k))?;
                    perks.push(import::PERKS.get(k as usize).copied().unwrap_or(""));
                }
                let label = get("label").and_then(V::as_str).unwrap_or("");
                list.push(
                    json!({"id":slot.to_string(),"mapId":name,"mode":mode,"primaryId":main,
                    "sidearmId":side,"perkIds":perks,"redDotWeaponIds":dots,"name":label,
                    "allUnlockedSights":slot!=0 && get("allUnlockedSights")==Some(&V::Bool(true))}),
                );
            }
        }
    }
    combat["classes"] = V::Array(list);
    combat["selected"] = selected;
    let character = local.get("character:0").and_then(V::as_u64).unwrap_or(0);
    let toggle = local
        .get("pad:0:toggleAds")
        .and_then(V::as_bool)
        .unwrap_or(true);
    let sensitivity = local
        .get("pad:0:sensitivity")
        .and_then(V::as_f64)
        .unwrap_or(1.);
    let accel = local
        .get("pad:0:mouseAccel")
        .and_then(V::as_f64)
        .unwrap_or(0.35);
    let gain = |k: &str, channel: &str| {
        let step = local.get(k).and_then(V::as_u64).unwrap_or(10).min(10);
        // An older phone may have edited just the ten-step slider.
        local
            .get(&format!("portable:0:{channel}1000"))
            .and_then(V::as_u64)
            .filter(|&n| n <= 1000 && (n + 50) / 100 == step)
            .unwrap_or(step * 100)
    };
    let subtitles = local
        .get("guardSubtitles.0")
        .and_then(V::as_bool)
        .unwrap_or(true);
    Ok(format!(
        "Character={character}\nAimMode={}\nSensitivity={sensitivity}\nMouseAcceleration={accel}\nEffectsVolume={}\nVoiceVolume={}\nGuardSubtitles={subtitles}\nMasterVolume={}\n",
        if toggle { "toggle" } else { "hold" },
        gain("fxVolume.0", "effects"),
        gain("voiceVolume.0", "voice"),
        gain("portable:0:master", "master")
    ))
}
pub(super) fn export(all: &mut Settings, o: &Options, i: usize, original: &V) -> io::Result<()> {
    let id = i + 1;
    if let Some(old) = original["portableSettings"].as_object() {
        for (k, v) in old {
            if let Some((0, field)) = owner_field(k) {
                let mut name = k.clone();
                name.replace_range(field, &id.to_string());
                all.insert(name, v.clone());
            }
        }
    }
    all.insert(format!("character:{id}"), json!(o.character(i)));
    let layout = o.layout_for(i);
    layout.write_mobile_bindings(all, id);
    // Keep the exact PC mapping alongside the phone-readable subset.
    all.insert(
        format!("portable:{id}:bindings"),
        json!(serde_json::to_string(&layout)?),
    );
    let display = o.display_for(i);
    all.insert(
        format!("portable:{id}:display"),
        json!(serde_json::to_string(&display)?),
    );
    display.write_shared(all, id);
    all.insert(
        format!("pad:{id}:vertical"),
        json!(
            super::super::bindings::VERTICAL
                .iter()
                .position(|v| *v == layout.vertical)
                .unwrap_or(2)
        ),
    );
    all.insert(format!("pad:{id}:invert"), json!(layout.invert));
    let mix = o.mix_for(i);
    all.insert(format!("portable:{id}:mute"), json!(mix.muted));
    for (name, value) in [
        ("master", mix.master),
        ("effects", mix.effects),
        ("voice", mix.voice),
    ] {
        all.insert(format!("portable:{id}:{name}1000"), json!(value));
    }
    all.insert(format!("guardSubtitles.{id}"), json!(mix.subtitles));
    all.insert(format!("fxVolume.{id}"), json!((mix.effects + 50) / 100));
    all.insert(format!("voiceVolume.{id}"), json!((mix.voice + 50) / 100));
    all.insert(
        format!("portable:{id}:master"),
        json!((mix.master + 50) / 100),
    );
    all.insert(format!("pad:{id}:toggleAds"), json!(layout.toggle));
    all.insert(
        format!("pad:{id}:sensitivity"),
        json!(layout.sensitivity as f64 / 100.),
    );
    all.insert(
        format!("pad:{id}:mouseAccel"),
        json!(layout.accel as f64 / 100.),
    );
    for (map, name) in MAPS.iter().enumerate() {
        for mode in ["dm", "z"] {
            let base = format!("class:{id}:{map}:{mode}:");
            let context = format!("{i}:{name}:{mode}");
            let selected = o.selected.get(&context).copied();
            if let Some(slot) = selected {
                all.insert(format!("{base}active"), json!(slot));
            }
            for slot in 0..=5 {
                let lookup = if slot == 1 {
                    context.clone()
                } else {
                    format!("{context}:{slot}")
                };
                // Selecting an untouched Windows slot is also a choice. In
                // Zombies this keeps the authored inventory and starting ammo.
                let blank;
                let v = if let Some(kit) = o.saved.get(&lookup) {
                    kit
                } else if selected == Some(slot) {
                    blank = json!([null, null, [0, 0], 0, ""]);
                    &blank
                } else {
                    continue;
                };
                let bank = weapons(map, mode == "dm");
                let prefix = format!("{base}{slot}:");
                let optic = if v[3] == true {
                    4
                } else {
                    v[3].as_u64().unwrap_or(0)
                };
                let map_starters =
                    mode == "z" && (slot == 0 || v[0].as_str().unwrap_or("").is_empty());
                all.insert(format!("{prefix}mapStarters"), json!(map_starters));
                all.insert(
                    format!("{prefix}allUnlockedSights"),
                    json!(slot != 0 && optic == 4),
                );
                for (k, field) in ["main", "side"].iter().enumerate() {
                    let index = match v[k].as_str() {
                        Some(s) if !s.is_empty() => {
                            bank.iter().position(|id| *id == s).ok_or_else(bad)?
                        }
                        _ => 1 - k,
                    };
                    all.insert(format!("{prefix}{field}"), json!(index));
                    all.insert(
                        format!("{prefix}optic{index}"),
                        json!((!map_starters || k == 1) && (optic == 4 || optic & (1 << k) != 0)),
                    );
                    all.insert(
                        format!("{prefix}perk{k}"),
                        json!(v[2][k].as_i64().unwrap_or(0) - 1),
                    );
                }
                all.insert(format!("{prefix}label"), json!(v[4].as_str().unwrap_or("")));
                let key = format!("{base}active");
                all.entry(key).or_insert(json!(1));
            }
        }
    }
    Ok(())
}
#[cfg(test)]
#[test]
fn portable_key_owner_is_a_complete_field() {
    for (field, owner, expected) in [
        ("class:1:1:dm:2:optic10", 1, "class:0:1:dm:2:optic10"),
        ("pad:10:fireDrag", 10, "pad:0:fireDrag"),
        ("portable:101:padMirror", 101, "portable:0:padMirror"),
        ("keyboard.v1.1", 1, "keyboard.v1.0"),
        ("fps.10", 10, "fps.0"),
        ("character:1000", 1000, "character:0"),
    ] {
        let (id, range) = owner_field(field).unwrap();
        assert_eq!(id, owner);
        let mut key = field.to_owned();
        key.replace_range(range, "0");
        assert_eq!(key, expected);
    }
    for field in [
        "map",
        "renderScale",
        "pad:01:keys",
        "pad:1",
        "class::0",
        "pad:+1:keys",
        "character:1:10",
        "unknown.10",
        "fps.9999999999999999999",
        "fps.-1",
        "keyboard.v1.",
    ] {
        assert!(owner_field(field).is_none(), "{field}");
    }
}

#[cfg(test)]
#[test]
fn v1_indices_match_real_shared_banks() {
    use death_hand_lite_shell::{arena::Mode, content::Content};
    let Some(root) = std::env::var_os("DHLITE_MOBILE_DATA") else {
        return;
    };
    for (map, name) in MAPS.iter().enumerate() {
        for dm in [true, false] {
            if !dm && map > 1 {
                continue;
            }
            let game = Content::load(
                Path::new(&root),
                name,
                if dm { Mode::Deathmatch } else { Mode::Survival },
            )
            .unwrap();
            assert_eq!(
                weapons(map, dm),
                game.rules
                    .weapons
                    .iter()
                    .map(|w| w.id.as_str())
                    .collect::<Vec<_>>()
            );
        }
    }
}
