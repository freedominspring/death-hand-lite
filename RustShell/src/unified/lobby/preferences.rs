//! Store weapon IDs, not array offsets: the multiplayer bank is a merge of
//! both campaign rosters. A map or profile switch must not retarget a class.
use super::*;
use serde_json::{Value, json};
use std::{
    fs,
    io::{self, Write},
};

fn invalid() -> io::Error {
    io::Error::new(
        io::ErrorKind::InvalidData,
        "Invalid Rust lobby settings; file left unchanged",
    )
}
fn number(v: &Value, end: usize) -> io::Result<usize> {
    v.as_u64()
        .and_then(|n| usize::try_from(n).ok())
        .filter(|n| *n < end)
        .ok_or_else(invalid)
}
impl Options {
    // Android stores Zombies and multiplayer choices independently. Only a
    // complete library transfer carries global match setup between devices.
    pub(in super::super) fn write_shared_lobby(
        &self,
        settings: &mut serde_json::Map<String, Value>,
    ) {
        let [survival, multiplayer] = self.maps();
        for (key, value) in [
            ("map", survival),
            ("deathmatchMap", multiplayer),
            ("mode", self.rule.min(2)),
            ("competitiveRule", self.mp_rule()),
            ("bots", self.bots),
            ("skill", self.skill),
            ("zBots", self.saved_counts[0]),
            ("dmBots", self.saved_counts[1]),
        ] {
            settings.insert(key.into(), value.into());
        }
        settings.insert("Survival revives".into(), self.revives.into());
        settings.insert("Survival loot".into(), self.loot.into());
        settings.insert("lastSplit".into(), (self.split && !self.forced_split).into());
    }
    fn read_shared_lobby(&mut self, settings: &serde_json::Map<String, Value>) {
        let index = |k: &str, max: usize, fallback| {
            settings
                .get(k)
                .and_then(Value::as_u64)
                .map(|v| v.min(max as u64) as usize)
                .unwrap_or(fallback)
        };
        let enabled =
            |k: &str, fallback| settings.get(k).and_then(Value::as_bool).unwrap_or(fallback);
        let mode = index("mode", 2, 0);
        let survival = index("map", 1, 0);
        self.saved_maps = [survival, index("deathmatchMap", MAPS.len() - 1, survival)];
        self.last_mp_rule = index(
            "competitiveRule",
            3,
            usize::from(enabled("teamDeathmatch", false)),
        );
        self.rule = if mode == 2 {
            2 + self.last_mp_rule
        } else {
            mode
        };
        self.map = self.saved_maps[self.active_count()];
        self.split = enabled("lastSplit", false);
        self.forced_split = false;
        self.skill = index("skill", 3, 0);
        self.revives = enabled("Survival revives", true);
        self.loot = enabled("Survival loot", true);
        let last = index("bots", 11, 0);
        self.saved_counts = [
            index("zBots", 3, if mode == 2 { 0 } else { last.min(3) }),
            index("dmBots", 11, if mode == 2 { last } else { 0 }),
        ];
        self.select_count();
    }
    pub(in super::super) fn has_personal_settings(&self, owner: usize) -> bool {
        // layout_for and mix_for fall back to the first player's defaults.
        // Inherited defaults must not turn reserved split seats into profiles.
        self.layouts.contains_key(&owner)
            || self.displays.contains_key(&owner)
            || self.mixes.contains_key(&owner)
            || self.characters.contains_key(&owner)
            || {
                // Picking an untouched slot changes selected without creating a
                // custom kit. Match the entire owner field (e.g. 1, not 10).
                let prefix = format!("{owner}:");
                self.selected
                    .range(prefix.clone()..)
                    .next()
                    .is_some_and(|(key, _)| key.starts_with(&prefix))
                    || self
                        .saved
                        .range(prefix.clone()..)
                        .next()
                        .is_some_and(|(key, _)| key.starts_with(&prefix))
            }
    }
    pub(in super::super) fn mix_for(&self, id: usize) -> audio::Mix {
        self.mixes
            .get(&id)
            .copied()
            .unwrap_or_else(|| audio::Mix::from_percent(self.volume))
    }
    pub(in super::super) fn character(&self, id: usize) -> usize {
        self.characters.get(&id).copied().unwrap_or(0)
    }
    pub(in super::super) fn display_for(&self, id: usize) -> display::Settings {
        self.displays.get(&id).cloned().unwrap_or_default()
    }
    pub(in super::super) fn layout_for(&self, id: usize) -> bindings::Layout {
        self.layouts
            .get(&id)
            .cloned()
            .unwrap_or_else(|| bindings::Layout {
                sensitivity: self.sensitivity,
                toggle: self.toggle,
                ..Default::default()
            })
    }
    pub(in super::super) fn legacy(bytes: &[u8]) -> io::Result<Self> {
        let doc: Value =
            serde_json::from_slice(bytes.strip_prefix(&[239, 187, 191]).unwrap_or(bytes))?;
        let mut o = Self::default();
        if let Some(prefs) = doc["World"]["portableSettings"].as_object() {
            o.read_shared_lobby(prefs);
        }
        for (owner, p) in doc["Profiles"]
            .as_array()
            .ok_or_else(invalid)?
            .iter()
            .enumerate()
        {
            let data = p["Data"].as_str().ok_or_else(invalid)?;
            let field = |key: &str| data.lines().find_map(|l| l.strip_prefix(key));
            let mut layout = bindings::Layout::legacy(data);
            let mut display = display::Settings::import(data);
            if let Some(prefs) = p["portableSettings"].as_object() {
                if let Some(encoded) = prefs.get("portable:0:bindings").and_then(Value::as_str) {
                    let saved: bindings::Layout = serde_json::from_str(encoded)?;
                    if !saved.valid() {
                        return Err(invalid());
                    }
                    layout.keys = saved.keys;
                    layout.pad = saved.pad;
                    layout.device = saved.device;
                }
                layout.read_mobile_bindings(prefs);
                if let Some(encoded) = prefs.get("portable:0:display").and_then(Value::as_str) {
                    let raw: Value = serde_json::from_str(encoded)?;
                    let mut saved: display::Settings = serde_json::from_value(raw.clone())?;
                    saved.recover_missing(&raw, &display);
                    display = saved;
                    if !display.valid() {
                        return Err(invalid());
                    }
                }
                display.apply_shared(prefs);
                let vertical = prefs
                    .get("pad:0:vertical")
                    .and_then(Value::as_u64)
                    .unwrap_or(2);
                layout.vertical = *bindings::VERTICAL
                    .get(vertical as usize)
                    .ok_or_else(invalid)?;
                layout.invert = prefs
                    .get("pad:0:invert")
                    .and_then(Value::as_bool)
                    .unwrap_or(false);
            }
            o.layouts.insert(owner, layout);
            o.displays.insert(owner, display);
            let gain = |key: &str| {
                field(key)
                    .and_then(|s| s.trim().parse::<i32>().ok())
                    .unwrap_or(1000)
                    .clamp(0, 1000) as u32
            };
            o.mixes.insert(
                owner,
                audio::Mix {
                    muted: p["portableSettings"]["portable:0:mute"] == true,
                    master: gain("MasterVolume="),
                    effects: gain("EffectsVolume="),
                    voice: gain("VoiceVolume="),
                    subtitles: !field("GuardSubtitles=")
                        .is_some_and(|s| s.trim().eq_ignore_ascii_case("false")),
                },
            );
            if let Some(c) = field("Character=")
                .and_then(|n| n.parse::<usize>().ok())
                .filter(|&n| n < OPERATORS.len())
            {
                o.characters.insert(owner, c);
            }
            if owner == 0 {
                o.toggle = o.layouts[&owner].toggle;
                if let Some(v) = field("Sensitivity=")
                    .and_then(|s| s.parse::<f64>().ok())
                    .filter(|v| v.is_finite())
                {
                    o.sensitivity = (v.clamp(0.5, 2.) * 10.).round() as u32 * 10;
                }
                if let Some(v) = field("MasterVolume=").and_then(|s| s.parse::<u32>().ok()) {
                    o.volume = ((v.min(1000) + 50) / 100) * 10;
                }
            }
            let Some(s) = field("CombatProgression=") else {
                continue;
            };
            let combat: Value = serde_json::from_str(s)?;
            let offline = &combat["offline"];
            let Some(list) = offline["classes"].as_array() else {
                continue;
            };
            for c in list {
                let s = |key: &str| c[key].as_str().ok_or_else(invalid);
                let map = s("mapId")?;
                let mode = s("mode")?;
                let suffix = match mode {
                    "deathmatch" => "dm",
                    "horde_survival" => "z",
                    _ => continue,
                };
                if !MAPS.contains(&map) {
                    continue;
                }
                let slot = s("id")?
                    .parse::<usize>()
                    .ok()
                    .filter(|v| *v <= 5 && (*v != 0 || p["portableSettings"].is_object()))
                    .ok_or_else(invalid)?;
                let context = format!("{owner}:{map}:{suffix}");
                let primary = s("primaryId")?;
                let side = s("sidearmId")?;
                let mut perks = [0; 2];
                for (value, perk) in perks
                    .iter_mut()
                    .zip(c["perkIds"].as_array().ok_or_else(invalid)?)
                {
                    *value = import::PERKS
                        .iter()
                        .position(|&v| perk == v)
                        .map_or(0, |v| v + 1);
                }
                let dots = c["redDotWeaponIds"].as_array().ok_or_else(invalid)?;
                let optic = if c["allUnlockedSights"] == true {
                    4
                } else {
                    u8::from(dots.iter().any(|v| v == primary))
                        + 2 * u8::from(dots.iter().any(|v| v == side))
                };
                if offline["selected"][format!("{mode}:{map}")] == c["id"] {
                    o.selected.insert(context.clone(), slot);
                }
                let key = Self::slot_key(context, slot);
                if o.saved
                    .insert(key, json!([primary, side, perks, optic, s("name")?]))
                    .is_some()
                {
                    return Err(invalid());
                }
            }
        }
        Ok(o)
    }
    fn context(&self, seat: usize) -> String {
        format!(
            "{}:{}:{}",
            self.owners[seat],
            MAPS[self.map],
            if self.rule < 2 { "z" } else { "dm" }
        )
    }
    fn slot(&self, seat: usize) -> usize {
        self.selected.get(&self.context(seat)).copied().unwrap_or(1)
    }
    fn slot_key(context: String, n: usize) -> String {
        if n == 1 {
            context
        } else {
            format!("{context}:{n}")
        }
    }
    fn key(&self, seat: usize) -> String {
        Self::slot_key(self.context(seat), self.slot(seat))
    }
    pub(super) fn class_label(&self, seat: usize) -> String {
        let n = self.slot(seat);
        if n == 0 {
            return "DEFAULT".into();
        }
        let name = self
            .saved
            .get(&self.key(seat))
            .and_then(|v| v[4].as_str())
            .unwrap_or("");
        format!("{n} / 5  {name}")
    }
    pub(super) fn change_class(&mut self, seat: usize, delta: isize) {
        let n = match self.slot(seat) {
            0 if delta < 0 => 5,
            0 => 1,
            n => cycle(n - 1, delta, 5) + 1,
        };
        self.selected.insert(self.context(seat), n);
    }
    pub(super) fn quick_kit(&self, seat: usize) -> bool {
        self.slot(seat) == 0
    }
    pub(super) fn select_default(&mut self, seat: usize) {
        self.selected.insert(self.context(seat), 0);
    }
    pub(super) fn remember(&mut self, bank: &Content) {
        let weapon = |i: Option<usize>| {
            i.and_then(|i| bank.rules.weapons.get(i))
                .map(|w| w.id.as_str())
        };
        for seat in 0..2 {
            let k = self.kits[seat];
            // A transient level gate must not erase a loaded but locked kit.
            if self.recalled[seat] == Some(k) {
                continue;
            }
            let key = self.key(seat);
            let name = self
                .saved
                .get(&key)
                .and_then(|v| v[4].as_str())
                .unwrap_or("");
            let payload = json!([weapon(k.main), weapon(k.side), k.perks, k.optic, name]);
            self.saved.insert(key, payload);
            self.recalled[seat] = Some(k);
        }
    }
    pub(super) fn recall(&mut self, bank: &Content, roster: &Roster, levels: &LevelTable) {
        let gates: Vec<_> = bank
            .rules
            .weapons
            .iter()
            .enumerate()
            .map(|(i, w)| {
                if self.rule < 2 && w.unlock > 0 {
                    return 0;
                }
                let required = required(bank, i) as i32;
                if w.sidearm { -required } else { required }
            })
            .collect();
        self.kits = std::array::from_fn(|seat| {
            let Some(v) = self.saved.get(&self.key(seat)) else {
                return Kit::default();
            };
            let lv = levels.level(roster[self.owners[seat]].xp);
            let resolve = |side: bool| {
                let id = v[side as usize].as_str()?;
                let index = bank
                    .rules
                    .weapons
                    .iter()
                    .position(|w| w.id == id && w.sidearm == side)?;
                Some(index as i32)
            };
            let perk = |k: usize| number(&v[2][k], 5).unwrap_or(0) as i32 - 1;
            let [weapon, pistol, first, second] = classes::player(
                &gates,
                lv,
                [
                    resolve(false).unwrap_or(-1),
                    resolve(true).unwrap_or(-1),
                    perk(0),
                    perk(1),
                ],
            );
            let mut optic = if v[3] == true {
                4
            } else {
                number(&v[3], 5).unwrap_or_default() as u8
            };
            // A saved weapon unavailable on this map must not donate its optic to the default gun.
            if optic != 4 {
                if weapon < 0 && v[0].is_string() {
                    optic &= !1;
                }
                if pistol < 0
                    && v[1].is_string()
                    && !(self.rule < 2
                        && v[0].as_str().unwrap_or("").is_empty()
                        && resolve(true) == Some(0))
                {
                    optic &= !2;
                }
            }
            Kit {
                main: usize::try_from(weapon).ok(),
                side: usize::try_from(pistol).ok(),
                perks: [(first + 1) as usize, (second + 1) as usize],
                optic,
            }
        });
        self.recalled = self.kits.map(Some);
    }
    pub(in super::super) fn load(root: &Path) -> io::Result<Self> {
        let path = root.join("preferences.json");
        if !path.try_exists()? {
            let base = root.join("base.dhlsave");
            if base.try_exists()? {
                return Self::legacy(&import::bytes(&base)?);
            }
            return Ok(Self::default());
        }
        if fs::metadata(&path)?.len() > 64 * 1024 * 1024 {
            return Err(invalid());
        }
        Self::settings_with_base(&fs::read(&path)?, || {
            let base = root.join("base.dhlsave");
            if base.try_exists()? {
                import::bytes(&base).map(Some)
            } else {
                Ok(None)
            }
        })
    }
    #[cfg(test)]
    fn parse_settings(bytes: &[u8]) -> io::Result<Self> {
        Self::settings_with_base(bytes, || Ok(None::<&[u8]>))
    }
    pub(in super::super) fn settings_with_base<B: AsRef<[u8]>>(
        bytes: &[u8],
        load_base: impl FnOnce() -> io::Result<Option<B>>,
    ) -> io::Result<Self> {
        let doc: Value = serde_json::from_slice(bytes).map_err(|_| invalid())?;
        if doc["format"] != "DeathHandLite.Lobby.1" {
            return Err(invalid());
        }
        let mut o = Self {
            owners: [
                number(&doc["owners"][0], MAX_PROFILES)?,
                number(&doc["owners"][1], MAX_PROFILES)?,
            ],
            split: doc["split"].as_bool().ok_or_else(invalid)?,
            rule: number(&doc["rule"], RULES.len())?,
            map: MAPS
                .iter()
                .position(|s| doc["map"] == *s)
                .ok_or_else(invalid)?,
            bots: number(&doc["bots"], 12)?,
            revives: doc
                .get("revives")
                .map(|v| v.as_bool().ok_or_else(invalid))
                .transpose()?
                .unwrap_or(true),
            loot: doc
                .get("loot")
                .map(|v| v.as_bool().ok_or_else(invalid))
                .transpose()?
                .unwrap_or(true),
            skill: number(&doc["skill"], 4)?,
            volume: number(&doc["volume"], 101)? as u32,
            mixes: doc
                .get("mixes")
                .map(|v| serde_json::from_value(v.clone()))
                .transpose()
                .map_err(|_| invalid())?
                .unwrap_or_default(),
            sensitivity: number(&doc["sensitivity"], 201)? as u32,
            toggle: doc["toggle"].as_bool().ok_or_else(invalid)?,
            characters: doc
                .get("characters")
                .map(|v| serde_json::from_value(v.clone()))
                .transpose()
                .map_err(|_| invalid())?
                .unwrap_or_default(),
            displays: doc
                .get("displays")
                .map(|v| serde_json::from_value(v.clone()))
                .transpose()
                .map_err(|_| invalid())?
                .unwrap_or_default(),
            layouts: doc
                .get("controls")
                .map(|v| serde_json::from_value(v.clone()))
                .transpose()
                .map_err(|_| invalid())?
                .unwrap_or_default(),
            saved: serde_json::from_value(doc["classes"].clone()).map_err(|_| invalid())?,
            selected: doc
                .get("selected")
                .map(|v| serde_json::from_value(v.clone()))
                .transpose()
                .map_err(|_| invalid())?
                .unwrap_or_default(),
            ..Self::default()
        };
        if o.owners[0] == o.owners[1]
            || o.mixes
                .iter()
                .any(|(&id, mix)| id >= MAX_PROFILES || !mix.valid())
            || o.characters
                .iter()
                .any(|(&id, &c)| id >= MAX_PROFILES || c >= OPERATORS.len())
            || o.displays
                .iter()
                .any(|(&id, d)| id >= MAX_PROFILES || !d.valid())
            || o.layouts
                .iter()
                .any(|(&id, layout)| id >= MAX_PROFILES || !layout.valid())
            || o.sensitivity < 50
            || o.sensitivity % 10 != 0
            || o.volume % 10 != 0
            || o.saved.len() > MAX_PROFILES * MAPS.len() * 2 * 6
            || o.selected.len() > MAX_PROFILES * MAPS.len() * 2
            || o.selected.values().any(|n| *n > 5)
        {
            return Err(invalid());
        }
        if let Some(maps) = doc.get("modeMaps") {
            o.saved_maps = [number(&maps[0], 2)?, number(&maps[1], MAPS.len())?];
        } else {
            // Old preferences have one active map only.
            o.saved_maps = [if o.map < 2 { o.map } else { 0 }, o.map];
        }
        o.last_mp_rule = doc
            .get("lastMpRule")
            .map(|v| number(v, 4))
            .transpose()?
            .unwrap_or(0);
        if let Some(counts) = doc.get("botCounts") {
            o.saved_counts = [number(&counts[0], 4)?, number(&counts[1], 12)?];
            o.select_count();
        } else {
            o.constrain();
            let group = o.active_count();
            o.saved_counts[group] = o.bots;
        }
        // Older preview preferences defaulted these fields even when the original
        // Windows or phone archive held explicit choices. Read the original only
        // if needed; do not materialize the potentially large match journal.
        let absent = |value: &Value| {
            ["split_quality", "diagnostics", "text_percent", "controller_hints"]
                .iter().any(|&key| value.get(key).is_none())
        };
        let displays = doc["displays"].as_object();
        if displays.is_none_or(|m| m.is_empty() || m.values().any(absent))
            && let Some(base) = load_base()?
        {
            #[derive(serde::Deserialize)]
            struct DisplaySource {
                #[serde(rename = "Data")]
                data: String,
                #[serde(rename = "portableSettings", default)]
                shared: Value,
            }
            #[derive(serde::Deserialize)]
            struct Source {
                #[serde(rename = "Profiles")]
                profiles: Vec<DisplaySource>,
            }
            let raw = base.as_ref();
            let source: Source =
                serde_json::from_slice(raw.strip_prefix(b"\xef\xbb\xbf").unwrap_or(raw))?;
            if source.profiles.len() > MAX_PROFILES {
                return Err(invalid());
            }
            for (id, p) in source.profiles.into_iter().enumerate() {
                let row = &doc["displays"][id.to_string()];
                if !absent(row) {
                    continue;
                }
                let mut prior = display::Settings::import(&p.data);
                if let Some(shared) = p.shared.as_object() {
                    prior.apply_shared(shared);
                }
                let display = o.displays.entry(id).or_default();
                display.recover_missing(row, &prior);
            }
        }
        Ok(o)
    }
    pub(in super::super) fn store(&mut self, root: &Path, bank: &Content) -> io::Result<()> {
        self.remember(bank);
        self.save_settings(root)
    }
    pub(in super::super) fn save_subset(mut self, root: &Path, ids: &[usize]) -> io::Result<()> {
        let rename = |key: &str| {
            let (slot, tail) = key.split_once(':')?;
            let id = slot.parse::<usize>().ok()?;
            ids.iter()
                .position(|&n| n == id)
                .map(|n| format!("{n}:{tail}"))
        };
        self.characters = ids
            .iter()
            .enumerate()
            .map(|(n, &id)| (n, self.character(id)))
            .collect();
        self.mixes = ids
            .iter()
            .enumerate()
            .map(|(n, &id)| (n, self.mix_for(id)))
            .collect();
        self.displays = ids
            .iter()
            .enumerate()
            .map(|(n, &id)| (n, self.display_for(id)))
            .collect();
        self.layouts = ids
            .iter()
            .enumerate()
            .map(|(n, &id)| (n, self.layout_for(id)))
            .collect();
        self.saved = self
            .saved
            .into_iter()
            .filter_map(|(k, v)| Some((rename(&k)?, v)))
            .collect();
        self.selected = self
            .selected
            .into_iter()
            .filter_map(|(k, v)| Some((rename(&k)?, v)))
            .collect();
        self.owners = [0, 1];
        if ids.len() == 1 {
            self.split = false;
            if self.rule == 1 {
                self.rule = 0;
            }
        }
        self.constrain();
        self.save_settings(root)
    }
    fn save_settings(&self, root: &Path) -> io::Result<()> {
        let bytes = serde_json::to_vec(&json!({
            "format":"DeathHandLite.Lobby.1","owners":self.owners,"rule":self.rule,"map":MAPS[self.map],
            "bots":self.bots,"skill":self.skill,"volume":self.volume,"toggle":self.toggle,
            "controls":self.layouts,
            "mixes":self.mixes,
            "displays":self.displays,
            "characters":self.characters,
            "botCounts":self.saved_counts,"revives":self.revives,"loot":self.loot,
            "modeMaps":self.maps(),"lastMpRule":self.mp_rule(),
            "sensitivity":self.sensitivity,"split":self.split && !self.forced_split,"classes":self.saved,"selected":self.selected
        }))?;
        fs::create_dir_all(root)?;
        let path = root.join("preferences.json");
        if path.try_exists()? && fs::read(&path)? == bytes {
            return Ok(());
        }
        let tmp = root.join(format!(
            ".options-{}-{}",
            std::process::id(),
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap_or_default()
                .as_nanos()
        ));
        let mut f = fs::File::create_new(&tmp)?;
        f.write_all(&bytes)?;
        f.sync_all()?;
        drop(f);
        fs::rename(tmp, path)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn portable_selection_only_keeps_the_owner_not_reserved_seats() {
        let root = std::env::temp_dir().join(format!(
            "lite-class-owner-{}-{}",
            std::process::id(),
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap()
                .as_nanos()
        ));
        let mut o = Options::default();
        o.selected.insert("10:bunker:z".into(), 4);
        assert!(!o.has_personal_settings(1));
        o.selected.clear();
        o.change_class(1, 1);
        o.select_default(0);
        assert!(o.saved.is_empty());
        o.save_settings(&root).unwrap();
        let bytes = portable::encode(&root, &["preferences.json".into()]).unwrap();
        let snapshot: Value = serde_json::from_slice(&bytes).unwrap();
        let people = snapshot["tables"]["person"].as_array().unwrap();
        let humans: Vec<_> = people.iter().filter(|row| row[2] == 0).collect();
        assert_eq!(humans.len(), 2);
        assert_eq!(humans[0][1], "PROFILE 1");
        assert_eq!(humans[1][1], "PROFILE 2");
        assert_eq!(snapshot["settings"]["class:2:0:z:2:mapStarters"], true);
        let returned = Options::legacy(&portable::decode(&bytes).unwrap()).unwrap();
        assert!(returned.quick_kit(0));
        assert_eq!(returned.slot(1), 2);
        assert!(!returned.has_personal_settings(2));
    }

    #[test]
    fn maps_and_bot_limits_follow_their_modes_after_restart() {
        let mut opts = Options::default();
        opts.map = 1;
        opts.change_rule(-1);
        assert_eq!((opts.rule, opts.map, opts.bots), (5, 0, 11));
        opts.map = 8;
        opts.change_rule(1);
        assert_eq!((opts.rule, opts.map, opts.bots), (0, 1, 2));
        let dir = std::env::temp_dir().join(format!(
            "mode-maps-{}-{}",
            std::process::id(),
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap()
                .as_nanos()
        ));
        opts.save_settings(&dir).unwrap();
        let mut copy = Options::load(&dir).unwrap();
        assert_eq!((copy.map, copy.mp_rule()), (1, 3));
        copy.change_rule(-1);
        assert_eq!((copy.map, copy.rule), (8, 5));
        copy.change_rule(2);
        assert_eq!((copy.map, copy.rule, copy.split), (1, 1, true));
        copy.save_settings(&dir).unwrap();
        let mut resumed = Options::load(&dir).unwrap();
        assert!(resumed.split);
        resumed.change_rule(1);
        assert_eq!((resumed.map, resumed.rule, resumed.split, resumed.bots), (8, 2, false, 11));
        let mut older = Options::default();
        older.read_shared_lobby(
            json!({"mode":2,"bots":11,"map":1,"teamDeathmatch":true})
                .as_object()
                .unwrap(),
        );
        assert_eq!(
            (older.rule, older.saved_counts, older.maps()),
            (3, [0, 11], [1, 1])
        );
    }

    #[test]
    fn old_mix_follows_the_selected_profile_and_legacy_rust_volume_is_a_fallback() {
        let old = Options::legacy(
            &serde_json::to_vec(&json!({"Profiles":[
                {"Data":"MasterVolume=300\nEffectsVolume=0"},
                {"Data":"MasterVolume=744\nEffectsVolume=500\nVoiceVolume=0\nGuardSubtitles=False"}
            ]}))
            .unwrap(),
        )
        .unwrap();
        assert_eq!(
            old.mix_for(0),
            audio::Mix {
                muted: false,
                master: 300,
                effects: 0,
                voice: 1000,
                subtitles: true
            }
        );
        let expected = audio::Mix {
            muted: false,
            master: 744,
            effects: 500,
            voice: 0,
            subtitles: false,
        };
        assert_eq!(old.mix_for(1), expected);
        let dir = std::env::temp_dir().join(format!(
            "mix-{}-{}",
            std::process::id(),
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap()
                .as_nanos()
        ));
        old.save_subset(&dir, &[1]).unwrap();
        let saved = Options::load(&dir).unwrap();
        assert_eq!(saved.mix_for(0), expected);
        assert_eq!(saved.mixes.len(), 1);
        let mut doc: Value =
            serde_json::from_slice(&fs::read(dir.join("preferences.json")).unwrap()).unwrap();
        doc["mixes"]["0"]["voice"] = json!(1001);
        assert!(Options::parse_settings(&serde_json::to_vec(&doc).unwrap()).is_err());
        doc.as_object_mut().unwrap().remove("mixes");
        assert_eq!(
            Options::parse_settings(&serde_json::to_vec(&doc).unwrap())
                .unwrap()
                .mix_for(0),
            audio::Mix::from_percent(30)
        );
    }
    #[test]
    fn old_preview_only_recovers_unknown_settings_before_remapping_owners() {
        let base=serde_json::to_vec(&json!({"Profiles":[
            {"Data":"SplitScreenQuality=performance\nDiagnosticOverlay=true\nTextScale=1.30\nControllerHints=false"},
            {"Data":"SplitScreenQuality=quality\nTextScale=1.25\nControllerHints=false", "portableSettings":{"splitQuality.0":2,"diagnostics.0":true}}
        ]})).unwrap();
        let dir = std::env::temp_dir().join(format!(
            "preview-display-{}-{}",
            std::process::id(),
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap()
                .as_nanos()
        ));
        let mut options = Options::default();
        // P1 explicitly chose Balanced and disabled diagnostics. Only P2
        // still has an old preview record with independent PC-only settings.
        options.displays.insert(0, display::Settings::default());
        options
            .displays
            .insert(1, display::Settings::import("FpsCap=120\nRenderScale=90"));
        options.save_settings(&dir).unwrap();
        let path = dir.join("preferences.json");
        let mut old: Value = serde_json::from_slice(&fs::read(&path).unwrap()).unwrap();
        let player = old["displays"]["1"].as_object_mut().unwrap();
        player.remove("diagnostics");
        player.remove("split_quality");
        player.remove("text_percent");
        player.remove("controller_hints");
        let bytes = serde_json::to_vec(&old).unwrap();
        fs::write(&path, &bytes).unwrap();
        fs::write(dir.join("base.dhlsave"), &base).unwrap();
        let restored = Options::load(&dir).unwrap();
        assert_eq!(restored.display_for(0), display::Settings::default());
        let second = restored.display_for(1);
        assert!(second.diagnostics);
        assert_eq!(second.text_scale(), 1.25);
        assert!(!second.controller_hints);
        assert_eq!(second.limit(), 120);
        assert_eq!(second.match_presentation(1).0, 90);
        assert_eq!(second.match_presentation(2).0, 67);
        let subset = dir.join("subset");
        Options::settings_with_base(&bytes, || Ok(Some(base.as_slice())))
            .unwrap()
            .save_subset(&subset, &[1])
            .unwrap();
        assert_eq!(Options::load(&subset).unwrap().display_for(0), second);
        let updated = fs::read(subset.join("preferences.json")).unwrap();
        Options::settings_with_base::<&[u8]>(&updated, || {
            panic!("new preferences must not reopen the original")
        })
        .unwrap();
        assert_eq!(fs::read(path).unwrap(), bytes);
        assert_eq!(fs::read(dir.join("base.dhlsave")).unwrap(), base);
    }
    #[test]
    fn legacy_display_follows_remapped_owner_and_old_rust_files_load() {
        let old=Options::legacy(&serde_json::to_vec(&json!({"Profiles":[
            {"Data":"DisplayMode=windowed\nFpsCap=30"},
            {"Data":"DisplayResolution=1600x900\nDisplayMode=borderless\nVSync=false\nFpsCap=120\nCharacter=2\nReduceScreenShake=True\nReduceMotion=True\nPersistentCorpses=False"}
        ]})).unwrap()).unwrap();
        let expected = old.display_for(1);
        assert_eq!(old.display_for(0).limit(), 30);
        assert_eq!(expected.limit(), 120);
        assert_eq!(expected.comfort(), 7);
        assert_eq!(old.display_for(0).comfort(), 0);
        let dir = std::env::temp_dir().join(format!(
            "display-{}-{}",
            std::process::id(),
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap()
                .as_nanos()
        ));
        old.save_subset(&dir, &[1]).unwrap();
        let saved = Options::load(&dir).unwrap();
        assert_eq!(saved.display_for(0), expected);
        assert_eq!((saved.character(0), saved.character(1)), (2, 0));
        let mut doc: Value =
            serde_json::from_slice(&fs::read(dir.join("preferences.json")).unwrap()).unwrap();
        doc["displays"]["0"]["fps"] = json!(800000);
        assert!(Options::parse_settings(&serde_json::to_vec(&doc).unwrap()).is_err());
        doc.as_object_mut().unwrap().remove("displays");
        assert_eq!(
            Options::parse_settings(&serde_json::to_vec(&doc).unwrap())
                .unwrap()
                .display_for(0),
            display::Settings::default()
        );
    }
    #[test]
    fn pad_choice_is_optional_and_portable_by_owner() {
        use bindings::{Device, Layout};
        let old = json!(Layout::default());
        assert!(old.get("device").is_none());
        assert_eq!(serde_json::from_value::<Layout>(old).unwrap().device, Device::Auto);
        assert_eq!(Layout::legacy("ControllerEnabled=false\nControllerSlot=-1").device, Device::Keyboard);
        assert_eq!(Layout::legacy("ControllerSlot=2\nControllerEnabled=true").device, Device::Pad3);
        assert_eq!(Layout::legacy("ControllerEnabled=true\nControllerSlot=4").device, Device::Auto);
        let mut o = Options::default();
        o.layouts.entry(0).or_default().device = Device::Pad4;
        o.layouts.entry(1).or_default().device = Device::Pad1;
        o.displays.insert(1, display::Settings::import("TextScale=1.35\nControllerHints=false"));
        let root = std::env::temp_dir().join(format!("lite-pads-{}-{}", std::process::id(),
            std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).unwrap().as_nanos()));
        o.save_settings(&root).unwrap();
        let local = Options::load(&root).unwrap();
        let bytes = portable::encode(&root, &["preferences.json".into()]).unwrap();
        let returned = Options::legacy(&portable::decode(&bytes).unwrap()).unwrap();
        for saved in [local, returned] {
            assert_eq!(saved.layout_for(0).device, Device::Pad4);
            assert_eq!(saved.layout_for(1).device, Device::Pad1);
            assert_eq!(saved.display_for(0), display::Settings::default());
            assert!(!saved.display_for(1).controller_hints);
            assert_eq!(saved.display_for(1).text_scale(), 1.35);
        }
    }

    #[test]
    fn windows_audit_toggle_default_and_saved_hold_survive_profile_load() {
        let defaults = Options::default();
        assert!(defaults.layout_for(0).toggle && defaults.layout_for(1).toggle);
        let old = Options::legacy(&serde_json::to_vec(&json!({"Profiles":[
            {"Data":"AimMode=Hold\r\n"}, {"Data":"AimMode=toggle\n"}, {"Data":""}
        ]})).unwrap()).unwrap();
        assert!(!old.toggle && !old.layout_for(0).toggle);
        assert!(old.layout_for(1).toggle && old.layout_for(2).toggle);
        let stored = serde_json::to_vec(&old.layout_for(0)).unwrap();
        assert!(!serde_json::from_slice::<bindings::Layout>(&stored).unwrap().toggle);
    }
    #[test]
    fn old_bindings_are_imported_independently_and_conflicts_are_resolved() {
        let o=Options::legacy(&serde_json::to_vec(&json!({"Profiles":[
            {"Data":"AimMode=toggle\nMouseAcceleration=0.18\nSensitivity=1.75\nBind_moveForward=I\nBind_interact=E\nBind_leanRight=E\nBind_amuletHeal=T\nBind_cycleThrowable=T\nBind_fire=Escape"},
            {"Data":"AimMode=hold\nSensitivity=0.45\nBind_wallSight=Y\nBind_jump=J\nBind_sprint=ShiftKey"}
        ]})).unwrap()).unwrap();
        let a = o.layout_for(0);
        let b = o.layout_for(1);
        assert!(a.valid() && b.valid() && a.toggle && !b.toggle);
        assert_eq!((a.sensitivity, b.sensitivity, a.accel), (175, 45, 18));
        assert_eq!(
            (a.keys[0], a.keys[15], a.keys[21]),
            (KeyCode::KeyI, KeyCode::KeyE, KeyCode::KeyT)
        );
        assert_eq!((b.keys[24], b.keys[12]), (KeyCode::KeyY, KeyCode::KeyJ));
        let mut bound = b.clone();
        assert!(!bound.rekey(0, KeyCode::Escape));
        assert!(bound.rekey(0, KeyCode::KeyJ));
        assert_eq!(bound.keys[12], KeyCode::KeyW);
        assert_eq!(
            serde_json::from_value::<bindings::Layout>(json!(bound)).unwrap(),
            bound
        );
    }
    #[test]
    #[ignore = "requires both game banks"]
    fn default_and_custom_kits_keep_authored_inventory_and_start_with_pistol() {
        let path = std::path::PathBuf::from(std::env::var_os("DHLITE_MOBILE_DATA").unwrap());
        let table = records::levels(&path).unwrap();
        for map in 0..=1 {
            let bank = Content::load(&path, MAPS[map], Mode::Survival).unwrap();
            let mut roster = Roster::default();
            let starter = &bank.rules.weapons[0].id;
            for i in 0..2 {
                roster[i].mastery.insert(starter.clone(), DOT_XP);
            }
            let mut o = Options {
                split: true,
                map,
                owners: [1, 0],
                ..Options::default()
            };
            o.select_default(0);
            let k = o.key(0);
            o.saved.insert(k, json!(["", starter, [0, 0], 2, ""]));
            let k = o.key(1);
            o.saved.insert(k, json!(["", starter, [1, 0], 2, "Medic"]));
            o.recall(&bank, &roster, &table);
            assert_eq!(o.class_label(0), "DEFAULT");
            assert_eq!(o.class_label(1), "1 / 5  Medic");
            let mut g = Match::seeded(
                &bank.scene,
                &bank.rules,
                Mode::Survival,
                true,
                0,
                0,
                721,
                false,
            );
            let mut original = [0; 32];
            g.players[0].wheel_inventory(&mut original);
            assert_eq!(
                (original[0], original[1], original[2], original[5]),
                (2, 0, 0, 1)
            );
            o.apply(&mut g, &bank, &roster, &table, &[]);
            for (seat, p) in g.players.iter().enumerate() {
                let mut wheel = [0; 32];
                p.wheel_inventory(&mut wheel);
                assert_eq!(wheel, original, "map {map}, seat {seat}");
                assert!(p.dots[0]);
                assert_eq!(p.perks[0] >= 0, seat == 1);
            }
            o.change_class(0, -1);
            assert_eq!(o.slot(0), 5);
            assert_eq!(o.slot(1), 1);
        }
    }

    #[test]
    #[ignore = "requires Windows class fixture and content"]
    fn five_old_classes_and_weapon_specific_optic() {
        let dir = std::path::PathBuf::from(std::env::var_os("DHLITE_PROFILE_FIXTURE").unwrap());
        let copy = dir.join("classes-only");
        import::migrate(&dir.join("farm.dhlsave"), &copy).unwrap();
        let base = copy.join("LiteRust-v1");
        let roster = records::read(&base).unwrap();
        let owner = roster.iter().position(|p| p.name == "rust_one").unwrap();
        let data = std::env::var_os("DHLITE_MOBILE_DATA").unwrap();
        let table = records::levels(Path::new(&data)).unwrap();
        let bank = Content::load(Path::new(&data), MAPS[0], Mode::Deathmatch).unwrap();
        let mut o = Options::load(&base).unwrap();
        o.rule = 2;
        let peer = roster.iter().position(|p| p.name == "rust_two").unwrap();
        assert_eq!(o.display_for(owner).comfort(), 3);
        assert_eq!(o.display_for(peer).comfort(), 6);
        assert_eq!(o.display_for(owner).presentation(), (75, true));
        assert_eq!(o.display_for(peer).presentation(), (67, false));
        assert!(!o.display_for(owner).mobile_hud);
        assert!(o.display_for(peer).mobile_hud);
        o.recall(&bank, &roster, &table);
        assert_eq!(o.class_label(owner), "4 / 5  Loadout 4");
        let kit = o.kits[owner];
        assert_eq!(kit.perks, [1, 0]);
        assert_eq!(bank.rules.weapons[kit.main.unwrap()].id, "bunker_shotgun");
        assert_eq!(kit.dot_mask(true), 1 << kit.main.unwrap());
        assert_eq!(kit.dot_mask(true) & (1 << kit.side.unwrap()), 0);
        for slot in [5, 1, 2, 3, 4] {
            o.change_class(owner, 1);
            o.recall(&bank, &roster, &table);
            assert_eq!(o.class_label(owner), format!("{slot} / 5  Loadout {slot}"));
        }
        o.store(&base, &bank).unwrap();
        let mut o = Options::load(&base).unwrap();
        o.recall(&bank, &roster, &table);
        assert_eq!(o.kits[owner], kit);
        assert_eq!(o.slot(owner), 4);
        assert_eq!(o.display_for(owner).comfort(), 3);
        assert_eq!(o.display_for(peer).comfort(), 6);
        assert_eq!(o.display_for(owner).presentation(), (75, true));
        assert_eq!(o.display_for(peer).presentation(), (67, false));
        assert!(!o.display_for(owner).mobile_hud);
        assert!(o.display_for(peer).mobile_hud);
    }
    #[test]
    #[ignore = "needs Windows exports"]
    fn retained_across_seat_map_mode_and_restart() {
        let data = std::env::var_os("DHLITE_MOBILE_DATA").unwrap();
        let root = Path::new(&data);
        let table = records::levels(root).unwrap();
        let bank = Content::load(root, MAPS[0], Mode::Deathmatch).unwrap();
        let dir = std::env::temp_dir().join(format!(
            "lite-kit-{}-{}",
            std::process::id(),
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap()
                .as_nanos()
        ));
        fs::create_dir(&dir).unwrap();
        let mut roster = Roster::default();
        roster[2].xp = 1_000_000_000;
        let mut o = Options {
            rule: 2,
            owners: [2, 0],
            toggle: true,
            sensitivity: 140,
            ..Default::default()
        };
        let kit = Kit {
            main: Some(1),
            side: Some(0),
            perks: [1, 4],
            optic: 4,
        };
        o.kits[0] = kit;
        o.store(&dir, &bank).unwrap();
        o.volume = 30;
        o.store(&dir, &bank).unwrap();
        let mut o = Options::load(&dir).unwrap();
        assert_eq!((o.toggle, o.volume, o.sensitivity), (true, 30, 140));
        let selected = dir.join("selected");
        let mut prior = Options::load(&dir).unwrap();
        let mut layout = prior.layout_for(2);
        layout.sensitivity = 180;
        prior.layouts.insert(2, layout);
        prior.save_subset(&selected, &[2]).unwrap();
        let mut one = Options::load(&selected).unwrap();
        let mut people = Roster::default();
        people[0] = roster[2].clone();
        one.recall(&bank, &people, &table);
        assert_eq!(one.kits, [kit, Kit::default()]);
        assert_eq!(one.layout_for(0).sensitivity, 180);
        assert_eq!(one.layout_for(1).sensitivity, 140);
        assert!(!one.split);
        let settings = dir.join("preferences.json");
        let mut legacy: Value = serde_json::from_slice(&fs::read(&settings).unwrap()).unwrap();
        for k in ["botCounts", "revives", "loot"] {
            legacy.as_object_mut().unwrap().remove(k);
        }
        legacy["bots"] = json!(7);
        fs::write(&settings, serde_json::to_vec(&legacy).unwrap()).unwrap();
        let old = Options::load(&dir).unwrap();
        assert_eq!(old.saved_counts, [2, 7]);
        assert!(old.revives && old.loot);
        o.rule = 0;
        o.recall(&bank, &roster, &table);
        assert_eq!(o.kits[0], Kit::default());
        o.rule = 3;
        o.map = 1;
        o.recall(&bank, &roster, &table);
        assert_eq!(o.kits[0], Kit::default());
        o.map = 0;
        o.owners.swap(0, 1);
        o.recall(&bank, &roster, &table);
        assert_eq!(o.kits, [Kit::default(), kit]);
        roster[2].xp = 0;
        o.recall(&bank, &roster, &table);
        assert_eq!(o.kits[1].perks, [1, 0]);
        fs::write(dir.join("preferences.json"), b"{}").unwrap();
        assert!(Options::load(&dir).is_err());
    }
}
