//! Resolve the Windows scene exports in the same order as the Android roster.
//! Never use a merged weapon index to look up a map-local sprite.
use crate::{
    Scene,
    arena::{Match, Mode, Rules, WEAPON_CAP},
};
use std::{
    collections::BTreeSet,
    fs,
    io::{self, ErrorKind},
    path::Path,
};

pub const MAPS: [&str; 9] = [
    "bunker",
    "colditz",
    "dry_dock",
    "lantern_row",
    "alpine_switch",
    "ochre_court",
    "midway",
    "painted_steps",
    "brass_arcade",
];
const BEACON: &str = "bunker_beacon70";

pub struct Content {
    pub scene: Scene,
    pub rules: Rules,
    pub textures: Vec<(usize, String)>,
}

fn invalid(msg: &str) -> io::Error {
    io::Error::new(ErrorKind::InvalidData, msg)
}

fn weapon(line: &str) -> Option<&str> {
    line.strip_prefix("weapon\t")?.split('\t').next()
}

/// Weapon positions persist in profiles. Both hosts must append the Beacon
/// after the two base multiplayer rosters and before the shared armory.
pub fn compose(authored: &str, banks: [&str; 2], extras: &str, dm: bool) -> io::Result<String> {
    let mut result = String::with_capacity(authored.len() + extras.len() + 1);
    let shared = |l: &str| weapon(l).is_some() || l.starts_with("skinoptic\t");
    for row in authored.lines().filter(|l| !dm || !shared(l)) {
        result.push_str(row);
        result.push('\n');
    }
    if dm {
        let mut beacon = None;
        for line in banks.into_iter().flat_map(str::lines).filter(|l| shared(l)) {
            if weapon(line) == Some(BEACON) {
                beacon = Some(line);
                continue;
            }
            result.push_str(line);
            result.push('\n');
        }
        result.push_str(beacon.ok_or_else(|| invalid("Beacon missing"))?);
        result.push('\n');
    }
    result.push_str(extras);
    Ok(result)
}

impl Content {
    pub fn load(root: &Path, name: &str, mode: Mode) -> io::Result<Self> {
        let dm = mode == Mode::Deathmatch;
        let cold = name == "colditz";
        let classic = cold || name == "bunker";
        if !MAPS.contains(&name) || (!classic && !dm) {
            return Err(invalid("Invalid map or mode"));
        }
        let read = |file: &str| fs::read_to_string(root.join(file));
        let authored = read(&format!("{name}/rules.tsv"))?;
        let bank_data = |id: &str| -> io::Result<std::borrow::Cow<'_, str>> {
            if !dm || id == name {
                Ok(std::borrow::Cow::Borrowed(&authored))
            } else {
                Ok(std::borrow::Cow::Owned(read(&format!("{id}/rules.tsv"))?))
            }
        };
        let bunker = bank_data("bunker")?;
        let castle = bank_data("colditz")?;
        let data = compose(&authored, [&bunker, &castle], &read("armory.tsv")?, dm)?;
        let scene = Scene::decode(&fs::read(root.join(name).join("scene.dhs"))?)?;
        let rules = Rules::decode(&scene, &data)?;
        if dm && rules.weapons.len() != WEAPON_CAP {
            return Err(invalid("Incomplete multiplayer armory"));
        }

        let mut files = BTreeSet::new();
        for dir in ["bunker", "colditz"] {
            if dm || name == dir {
                for file in fs::read_dir(root.join(dir))? {
                    if let Some(file) = file?.file_name().to_str() {
                        files.insert(format!("{dir}/{file}"));
                    }
                }
            }
        }
        let textures = texture_plan(name, mode, &rules, &files)?;
        Ok(Self {
            scene,
            rules,
            textures,
        })
    }
}

/// Assets are indexed once at load time. Only optional variants (e.g. reload
/// frames) depend on the file listing; missing mandatory art fails at upload.
pub fn texture_plan(
    name: &str,
    mode: Mode,
    rules: &Rules,
    files: &BTreeSet<String>,
) -> io::Result<Vec<(usize, String)>> {
    let dm = mode == Mode::Deathmatch;
    let cold = name == "colditz";
    let classic = cold || name == "bunker";
    if !MAPS.contains(&name) || (!classic && !dm) {
        return Err(invalid("Invalid map or mode"));
    }
    let bank = if cold { "colditz" } else { "bunker" };
    let mut textures = vec![];
    let mut bind = |s: usize, path: String| textures.push((s, path));
    bind(0, format!("{name}/textureAtlas.png"));
    if cold {
        for (i, t) in ["Stone", "Roof", "Gate"].iter().enumerate() {
            bind(1 + i, format!("colditz/castle{t}Texture.png"));
        }
    }
    for f in [0, 1, 5] {
        bind(501 + f, format!("hip-optic-{f}.png"));
    }
    for (i, t) in [
        "smg",
        "diesel",
        "carbine",
        "arcadeheavy",
        "flash",
        "hands",
        "sighted",
    ]
    .iter()
    .enumerate()
    {
        bind(507 + i, format!("armory/{t}.png"));
    }
    bind(514, "integrated-hip.png".into());
    // compose preserves the order inside each bank. Beacon has standalone
    // files; neither it nor the shared atlas consumes a numbered gun.
    let mut next = [0; 2];
    for (i, w) in rules.weapons.iter().enumerate() {
        if w.atlas.is_some() {
            continue;
        }
        if w.id == BEACON {
            for f in 0..6 {
                bind(495 + f, format!("bunker/beacon-{f}.png"));
            }
        } else {
            let idx = if w.id.starts_with("bunker_") {
                0
            } else if w.id.starts_with("ww2_") {
                1
            } else {
                return Err(invalid("Missing bank entry"));
            };
            let dir = MAPS[idx];
            let local = next[idx];
            next[idx] += 1;
            for f in 0..4 {
                bind(10 + i * 4 + f, format!("{dir}/weapon-{local}-{f}.png"));
                if w.id == "ww2_thompson_m1a1" {
                    bind(418 + f, format!("colditz/thompson-reload-{f}.png"));
                } else {
                    let path = format!("{dir}/reload-{local}-{f}.png");
                    if files.contains(&path) {
                        bind(422 + i * 4 + f, path);
                    }
                }
            }
            bind(240 + i, format!("{dir}/optic-{local}.png"));
        }
        if !dm {
            let panel = format!("panel-{}.png", w.id);
            if !rules.panel_art.contains(&w.id) {
                return Err(invalid("Missing or mismatched wall art"));
            }
            bind(483 + i, format!("{bank}/{panel}"));
        }
    }
    for i in 0..rules.enemy_count() {
        bind(80 + 2 * i, format!("{bank}/enemy-{i}.png"));
        let attack = format!("{bank}/enemy-attack-{i}.png");
        if files.contains(&attack) {
            bind(81 + 2 * i, attack);
        }
        bind(270 + i, format!("{bank}/dir-{i}.png"));
    }
    for i in 0..24 {
        bind(300 + i, format!("actor-{i}.png"));
        bind(384 + i, format!("pose-{i}.png"));
    }
    for i in 0..8 {
        bind(409 + i, format!("blast-{i}.png"));
    }
    bind(417, "impacts.png".into());
    bind(130, format!("{bank}/player.png"));
    bind(474, format!("{bank}/station-cases.png"));
    if classic {
        bind(
            175,
            format!("{bank}/{}.png", if cold { "furniture" } else { "wood" }),
        );
        let prefix = format!("{bank}/prop-");
        for file in files {
            let Some(i) = file
                .strip_prefix(&prefix)
                .and_then(|s| s.strip_suffix(".png"))
                .and_then(|s| s.parse::<usize>().ok())
            else {
                continue;
            };
            if i >= 50 {
                return Err(invalid("Unexpected prop slot"));
            }
            bind(180 + i, format!("{bank}/prop-{i}.png"));
        }
    }
    if !dm {
        for (i, t) in [
            (361, "perk-0"),
            (475, "perk-1"),
            (476, "power-off"),
            (477, "power-on"),
            (478, "trap-off"),
            (479, "trap-on"),
            (408, "corpses"),
        ] {
            bind(i, format!("{bank}/{t}.png"));
        }
        for f in 0..3 {
            bind(362 + f, format!("{bank}/breach-{f}.png"));
        }
    }
    for i in 0..(if cold && !dm { 12 } else { 11 }) {
        bind(340 + i, format!("{bank}/loot-{i}.png"));
    }
    for i in 0..3 {
        bind(480 + i, format!("{bank}/loot-{}.png", i + 3));
    }
    if !cold {
        for f in 0..6 {
            bind(355 + f, format!("bunker/throw-{f}.png"));
        }
    }
    for f in 0..4 {
        bind(230 + f, format!("{bank}/knifeMeleeSheet{f}.png"));
        if cold {
            bind(234 + f, format!("colditz/amuletHealSheet{f}.png"));
        }
    }
    if !cold || dm {
        for (skin, t) in ["pink", "red"].iter().enumerate() {
            for f in 0..4 {
                bind(150 + skin * 4 + f, format!("bunker/{t}-pistol-{f}.png"));
                let path = format!("bunker/{t}-pistol-{}.png", 4 + f);
                if files.contains(&path) {
                    bind(466 + skin * 4 + f, path);
                }
            }
            bind(252 + skin, format!("bunker/optic-skin-{}.png", skin + 1));
        }
    }
    textures.sort_by_key(|t| t.0);
    if textures.windows(2).any(|w| w[0].0 == w[1].0) {
        return Err(invalid("Two assets claim the same texture slot"));
    }
    Ok(textures)
}

/// Choose only sheets this match can display, including dead combatants and
/// their replays. A context restore must not depend on who is alive right now.
pub fn match_textures(plan: &[(usize, String)], game: &Match<'_>) -> Vec<(usize, String)> {
    let mut human = [false; 3];
    let mut bot = [false; 3];
    for player in &game.players {
        human[player.character] = true;
    }
    let dm = game.mode == Mode::Deathmatch;
    for e in &game.enemies {
        if dm || e.crew {
            // Survival rotates the crew; its position in the roster isn't its avatar.
            bot[e.avatar()] = true;
        }
    }
    plan.iter()
        .filter(|(slot, _)| match *slot {
            300..324 => {
                let row = (slot - 300) / 8;
                human[row] || bot[row]
            }
            384..408 => {
                let row = (slot - 384) / 8;
                // Bot reload and melee are both used live and in kill cams.
                human[row] || (bot[row] && matches!((slot - 384) % 8, 2 | 3))
            }
            80..130 | 270..300 => !dm,
            _ => true,
        })
        .cloned()
        .collect()
}
