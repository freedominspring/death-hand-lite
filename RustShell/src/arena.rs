use crate::{Scene, geometry::WallGrid, hardpoint::Hardpoint};
mod crew;
use crew::Offer;
use std::{collections::VecDeque, f64::consts::PI, io, time::{SystemTime, UNIX_EPOCH}};

#[derive(Clone, Copy, PartialEq, Eq)]
pub enum Mode {
    Survival,
    Competitive,
    Deathmatch,
}

pub const FIRE: u32 = 1;
pub const ADS: u32 = 2;
pub const RELOAD: u32 = 4;
pub const USE: u32 = 8;
pub const SWITCH: u32 = 16;
pub const RUN: u32 = 32;
pub const MELEE: u32 = 64;
pub const HEAL: u32 = 128;
pub const SIGHT: u32 = 512;
pub const THROW: u32 = 1024;
pub const JUMP: u32 = 2048;
pub const STANCE: u32 = 4096;
pub const SMART_USE: u32 = 1 << 14;
pub const CROUCH: u32 = 1 << 15;
pub const PRONE: u32 = 1 << 16;
pub const CYCLE_ITEM: u32 = 1 << 17;
pub const VIEW: u32 = 1 << 18;
pub const SLIDE: u32 = 1 << 19;
pub const SLOT_ONE: u32 = 1 << 20;
pub const LEAN_LEFT: u32 = 1 << 26;
pub const LEAN_RIGHT: u32 = 1 << 27;
pub const SUPPORT: u32 = 1 << 28;
pub const TOUCH_REPEAT: u32 = 1 << 29;
pub const WHEEL_SELECT: u32 = 1 << 30;

const SUPPORT_NAMES: [&str; 3] = ["UAV", "Airstrike", "Helicopter"];
const SUPPORT_THRESHOLDS: [u8; 3] = [5, 7, 9];

#[derive(Default)]
struct StreakInventory {
    kills: u8,
    earned: usize,
    spent: usize,
    scan_until: f64,
    cursor: Option<[f64;2]>,
    scanned_at: f64,
    contacts: Vec<(Target,[f64;2],f64)>,
}

impl StreakInventory {
    fn credit(&mut self) {
        self.kills = (self.kills + 1).min(SUPPORT_THRESHOLDS[2]);
        while self.earned < 3 && self.kills >= SUPPORT_THRESHOLDS[self.earned] {
            self.earned += 1;
        }
    }
    fn ready(&self) -> Option<usize> { (self.spent < self.earned).then_some(self.spent) }
    fn next(&self) -> u8 { SUPPORT_THRESHOLDS.get(self.earned).map_or(0, |n| n - self.kills) }
    fn reset_life(&mut self) { self.kills=0;self.earned=0;self.spent=0;self.cursor=None; }
}

const AIR_HP:f64=1500.;
const AIR_PASSES:u8=16;
const AIR_INTERVAL:f64=1.35;
const AIR_REACH:f64=6.5;
const AIR_POWER:f64=42.;
#[derive(Default)]
struct AirPatrol {
    last:f64, turn_until:f64, scanned:bool, lock:Option<Target>,
}
struct SupportEffect {
    flight:AirPatrol,
    owner: usize,
    kind: usize,
    pulses: u8,
    xy: [f64; 2],
    due: f64,
    hp: f64, z:f64, yaw:f64, rotor_at:f64,
}

fn append_match_action(actions: &mut Vec<MatchAction>, seconds: f64, seat: usize, kind: &'static str, detail: String) {
    let utc_ms = SystemTime::now().duration_since(UNIX_EPOCH).map_or(0, |t| t.as_millis() as u64);
    actions.push(MatchAction { seat, tick_ms:(seconds*1000.).round() as u64, utc_ms, kind, detail });
}

#[derive(Clone, Copy, Default)]
pub struct Input {
    pub forward: f64,
    pub strafe: f64,
    pub look: f64,
    pub pitch: f64,
    pub buttons: u32,
}

#[derive(Debug)]
pub struct Weapon {
    pub art_slot: usize,
    pub atlas: Option<[usize; 11]>,
    pub id: String,
    pub art_group: usize,
    pub reload_commit: f64,
    pub optic: [f64; 3],
    pub hip_mounts: Option<[[f64;5];7]>,
    // Atlas cell (pixels), lens and muzzle (normalised to that cell). Base, pink, red.
    pub illustrated_hip: Vec<[f64;8]>,
    pub name: String,
    pub sound: String,
    pub unlock: i32,
    pub sidearm: bool,
    role: BotWeapon,
    magazine: i32,
    ammo: i32,
    reserve: i32,
    owned: bool,
    damage: f64,
    fire_rate: f64,
    reload: f64,
    spread: f64,
    pellets: usize,
    price: i32,
    ammo_price: i32,
    ads_spread: f64,
    head: f64,
    automatic: bool,
    range: [f64; 3], // slope, floor, close multiplier
    zones: [f64; 2], // armor, limb (survival only)
    kick: [f64; 4], // view scale, return fraction, delay, recovery speed
    pattern: Vec<[f64; 2]>,
    presentation: [f64;4],
    sway: [f64;5], // x, y, angle, speed, original map slot (sway phase)
    pub hip: [f64; 3],
    pub ads: [f64; 3],
    pub barrel: [[f64;2];2],
}

impl Weapon {
    pub fn magazine_capacity(&self) -> i32 { self.magazine }

    pub fn magnification(&self) -> f64 {
        match self.id.as_str() {
            "ww2_lee_enfield_no4" => 1.48, "ww2_captured_kar98k" => 1.70,
            "bunker_rifle" => 1.24, "dm_svd" => 1.65, "dm_l96a1" => 2.35,
            "dm_m82" => 2.75, _ => 1.,
        }
    }
}

#[derive(Clone, Copy, Debug, PartialEq)]
enum GuardRole { Pistol, Officer, Smg, Mg, Rifle }
impl GuardRole {
    fn identify(castle: bool, key: &str, name: &str) -> Option<Self> {
        if !castle || key.starts_with("colditz_zombie_") { return None; }
        let text = format!("{key} {name}").to_lowercase();
        let has = |terms: &[&str]| terms.iter().any(|t| text.contains(t));
        if has(&["baton","melee"]) { None }
        else if has(&["mp40","smg"]) { Some(Self::Smg) }
        else if has(&["mg","heavy"]) { Some(Self::Mg) }
        else if has(&["patrol","raider"]) { Some(Self::Smg) }
        else if has(&["kar","rifle","marksman","sentry","watchman"]) { Some(Self::Rifle) }
        else if has(&["officer","sergeant","command"]) { Some(Self::Officer) }
        else { Some(Self::Pistol) }
    }
    // Range, preferred distance, shot interval, category base damage, base hit probability, sound ID.
    fn stats(self) -> (f64,f64,f64,f64,f64,i32) {
        match self {
            Self::Pistol => (6.4,4.4,1.05,5.9,0.36,-1),
            Self::Officer => (7.2,5.6,0.98,7.6,0.42,-1),
            Self::Smg => (8.8,4.8,0.40,4.9,0.31,-2),
            Self::Mg => (15.5,9.2,0.28,5.7,0.37,-3),
            Self::Rifle => (13.5,7.4,1.48,13.,0.53,-4),
        }
    }
    fn hit(self, distance:f64, speed:f64, stance:u8, wave:u32) -> f64 {
        let (range,_,_,_,base,_) = self.stats();
        (base - (distance/range).clamp(0.,1.)*if self==Self::Rifle {0.26} else {0.34}
            - (speed/5.2).clamp(0.,1.)*0.16 - match stance {1=>0.04, 2=>0.10, _=>0.}
            + (wave.saturating_sub(3) as f64*0.011).min(0.11)).clamp(0.07,0.68)
    }
}

struct EnemyClass {
    key: String,
    armored: bool,
    flank: f64,
    avoid: f64,
    frame: usize,
    guard: Option<GuardRole>,
    rare: bool,
    chance: [f64; 3],
    ramp: f64,
    growth_weight: f64,
    late_hp: f64,
    damage_every: f64,
    infected: bool,
    wave: u32,
    weight: f64,
    hp: f64,
    hp_growth: f64,
    speed: f64,
    speed_growth: f64,
    damage: f64,
    radius: f64,
    size: f64,
    score: i32,
    points: i32,
}

static DEATHMATCH_ACTOR: std::sync::LazyLock<EnemyClass> = std::sync::LazyLock::new(|| EnemyClass {
    key:String::new(), armored:false, flank:0., avoid:0., frame:0,
    guard:None, rare:false, chance:[0.;3],ramp:1.,growth_weight:0.,late_hp:0.,
    damage_every:1., infected:false,wave:1,weight:0.,hp:100.,hp_growth:0.,speed:0.,
    speed_growth:0.,damage:0.,radius:0.24,size:0.93,score:0,points:0,
});

pub struct Rules {
    crawler: Vec<[f64;2]>,
    pub facade_uvs: Vec<[f64; 4]>,
    pub stations: Vec<Station>,
    pub skin_optics: [[f64; 3]; 2],
    pub props: Vec<Prop>,
    pub windows: Vec<Window>,
    pub breaches: Vec<Breach>,
    pub corpse_sizes: Vec<[f64; 2]>,
    pub ammo_case: [f64; 4],
    pub mystery_case: [f64; 4],
    pub panels: Vec<([[f64; 3]; 4], usize)>,
    pub(crate) panel_art: Vec<String>,
    pub perk_panels: Vec<([[f64; 3]; 4], usize)>,
    pub weapons: Vec<Weapon>,
    doors: Vec<(i32, String, usize)>,
    spawns: Vec<([f64; 2], usize)>,
    arena: Vec<[f64; 2]>,
    solo_starts: Vec<[f64; 2]>,
    sites: Vec<[f64; 2]>,
    wall_buys: Vec<([f64; 2], usize)>,
    enemies: Vec<EnemyClass>,
    start_room: usize,
}

impl EnemyClass {
    fn spawn_weight(&self, wave: u32, infected: bool) -> f64 {
        if self.infected != infected || self.wave > wave { return 0.; }
        let age = (wave - self.wave) as f64;
        if self.rare {
            let [base, growth, cap] = self.chance;
            (base + age * growth).max(0.).min(if cap > 0. { cap } else { base })
        } else {
            self.weight * ((age + 1.) / self.ramp.max(0.1)).min(1.) + age * self.growth_weight
        }
    }
    fn health(&self, wave: u32) -> f64 {
        (self.hp + self.hp_growth * wave.saturating_sub(1) as f64 + self.late_hp * wave.saturating_sub(10) as f64).round_ties_even()
    }
}

fn choose_enemy(enemies: &[EnemyClass], wave: u32, infected: bool, castle: bool, rng: &mut u32) -> Option<usize> {
    let mut totals = [0.; 2];
    for e in enemies { totals[e.rare as usize] += e.spawn_weight(wave, infected); }
    let cap = if castle && wave >= 8 { 0.28 } else if castle && wave >= 5 { 0.23 } else { 0.18 };
    let rare = totals[1] > 0. && (totals[0] <= 0. || roll(rng) < totals[1].min(cap));
    let mut pick = roll(rng) * totals[rare as usize];
    enemies.iter().position(|e| {
        if e.rare != rare { return false; }
        let weight = e.spawn_weight(wave, infected);
        pick -= weight;
        weight > 0. && pick <= 0.
    })
}

pub struct Prop {
    pub jumpable: bool,
    pub room: Option<usize>,
    pub grounded: bool,
    pub xy: [f64; 2],
    pub angle: f64,
    pub key: String,
    pub frame: usize,
    pub h: f64,
    pub w: f64,
    pub l: f64,
    pub flat: bool,
    pub radius: f64,
    pub max_hp: f64,
    hit_radius: f64,
    through: bool,
    blast: [f64; 2],
    cracked: Option<usize>,
    replacement: Option<usize>,
    pub debris_flat: bool,
    pub debris_size: [f64; 3],
    debris_radius: f64,
}
pub struct Breach {
    pub xy: [f64; 2],
    room: usize,
    pub initial: f64,
    pub max: f64,
    label: String,
}
pub struct Window {
    pub cell: [i32; 2],
    pub x_side: bool,
    pub high: bool,
    pub offsets: [f64; 2],
    pub xy: [f64; 2],
    initial: f64,
    max: f64,
    frames: [Option<usize>; 3],
}
pub struct Station {
    pub kind: String,
    pub xy: [f64; 2],
    cost: i32,
    name: String,
    pub room: Option<usize>,
    factor: f64,
}

impl Rules {
    pub(crate) fn enemy_count(&self) -> usize {
        self.enemies.len()
    }

    pub fn decode(scene: &Scene, data: &str) -> io::Result<Self> {
        let invalid = || io::Error::new(io::ErrorKind::InvalidData, "invalid Windows arena export");
        let mut lines = data.lines();
        if lines.next() != Some("DHA1") {
            return Err(invalid());
        }
        let room = |id: &str| scene.rooms.iter().position(|r| r == id).ok_or_else(invalid);
        let mut result = Self {
            skin_optics: [[0.5, 0.365, 0.088]; 2],
            stations: vec![],
            facade_uvs: vec![],
            props: vec![],
            windows: vec![],
            breaches: vec![],
            corpse_sizes: vec![],
            ammo_case: [0.; 4],
            mystery_case: [0.; 4],
            panels: vec![],
            panel_art: vec![],
            perk_panels: vec![],
            weapons: vec![],
            doors: vec![],
            spawns: vec![],
            arena: vec![],
            solo_starts: vec![],
            sites: vec![],
            wall_buys: vec![],
            enemies: vec![],
            start_room: usize::MAX,
            crawler: Vec::new(),
        };
        for line in lines {
            let row: Vec<_> = line.split('\t').collect();
            let field = |i: usize| -> io::Result<&str> { row.get(i).copied().ok_or_else(invalid) };
            let i = |index| field(index)?.parse::<i32>().map_err(|_| invalid());
            let n = |index| -> io::Result<f64> {
                field(index)?
                    .parse::<f64>()
                    .ok()
                    .filter(|v| v.is_finite())
                    .ok_or_else(invalid)
            };
            let xy = || -> io::Result<[f64; 2]> {
                let pos = [n(1)?, n(2)?];
                if pos[0] < 0.
                    || pos[0] >= scene.width as f64
                    || pos[1] < 0.
                    || pos[1] >= scene.height as f64
                {
                    return Err(invalid());
                }
                Ok(pos)
            };
            match row[0] {
                "facadeUV" => {
                    let idx = result.facade_uvs.len();
                    let uv = [n(3)?, n(4)?, n(5)?, n(6)?];
                    if i(1)? != idx as i32 || scene.facades.get(idx).map(|f| f.material as i32) != Some(i(2)?)
                        || uv.iter().any(|v| !(0.0..=1.0).contains(v)) || uv[2] <= uv[0] || uv[3] <= uv[1] {
                        return Err(invalid());
                    }
                    result.facade_uvs.push(uv);
                }
                "corpse" => {
                    let size = [n(1)?, n(2)?];
                    if result.corpse_sizes.len() >= 16
                        || size.iter().any(|v| !(0.05..=4.).contains(v))
                    {
                        return Err(invalid());
                    }
                    result.corpse_sizes.push(size);
                }
                "ammocase" => result.ammo_case = [n(1)?, n(2)?, n(3)?, n(4)?],
                "mysterycase" => result.mystery_case = [n(1)?, n(2)?, n(3)?, n(4)?],
                "panelart" => {
                    let id = field(1)?;
                    if row.len()!=4 || !id.bytes().all(|c| c.is_ascii_alphanumeric() || c==b'_')
                        || field(2)?!=format!("panel-{id}.png") || field(3)?.is_empty()
                        || result.panel_art.iter().any(|other|other==id) {
                        return Err(invalid());
                    }
                    result.panel_art.push(id.to_owned());
                }
                "breach" => {
                    let max = n(5)?.max(1.);
                    result.breaches.push(Breach {
                        xy: xy()?,
                        room: room(field(3)?)?,
                        initial: n(4)?.clamp(0., max),
                        max,
                        label: field(6)?.into(),
                    });
                }
                "window" => {
                    let cell = [i(3)?, i(4)?];
                    let pos = xy()?;
                    let x_side = i(5)? == 1;
                    let axis = if x_side { 0 } else { 1 };
                    result.windows.push(Window {
                        cell,
                        xy: pos,
                        x_side,
                        high: pos[axis] > cell[axis] as f64 + 0.5,
                        offsets: [n(6)?, n(7)?],
                        initial: if i(13)? != 0 { 0. } else { n(8)? },
                        max: n(9)?,
                        frames: [env_frame(i(10)?), env_frame(i(11)?), env_frame(i(12)?)],
                    });
                }
                "start" => result.start_room = room(field(1)?)?,
                "station" => {
                    let r = field(6)?;
                    result.stations.push(Station {
                        kind: field(1)?.into(),
                        xy: [n(2)?, n(3)?],
                        cost: i(4)?,
                        name: field(5)?.into(),
                        room: if r.is_empty() { None } else { Some(room(r)?) },
                        factor: n(7)?,
                    });
                }
                "prop" => {
                    let frame = usize::try_from(i(5)?).map_err(|_| invalid())?;
                    if frame >= 48 {
                        return Err(invalid());
                    }
                    result.props.push(Prop {
                        jumpable: i(23)? != 0,
                        room: if field(24)?.is_empty() { None } else { Some(room(field(24)?)?) },
                        grounded: row.get(25).is_some_and(|s| *s == "1"),
                        xy: xy()?,
                        angle: n(3)?,
                        key: field(4)?.to_ascii_lowercase(),
                        frame,
                        h: n(6)?,
                        w: n(7)?,
                        l: n(8)?,
                        flat: i(9)? != 0,
                        radius: n(10)?,
                        max_hp: n(11)?.max(0.),
                        hit_radius: n(12)?.max(0.14),
                        through: i(13)? != 0,
                        blast: [n(14)?, n(15)?],
                        cracked: env_frame(i(16)?),
                        replacement: env_frame(i(17)?),
                        debris_flat: i(18)? != 0,
                        debris_size: [n(19)?, n(20)?, n(21)?],
                        debris_radius: n(22)?,
                    });
                }
                "panel" | "perkpanel" => {
                    let (x, y, lo, hi, bot, top) = (n(1)?, n(2)?, n(4)?, n(5)?, n(6)?, n(7)?);
                    let (a, b) = match field(3)? {
                        "west" => ([x - 0.01, y + lo], [x - 0.01, y + hi]),
                        "east" => ([x + 1.01, y + hi], [x + 1.01, y + lo]),
                        "north" => ([x + hi, y - 0.01], [x + lo, y - 0.01]),
                        "south" => ([x + lo, y + 1.01], [x + hi, y + 1.01]),
                        _ => return Err(invalid()),
                    };
                    let verts = [
                            [a[0], a[1], top],
                            [b[0], b[1], top],
                            [b[0], b[1], bot],
                            [a[0], a[1], bot],
                        ];
                    if row[0] == "panel" {
                        result.panels.push((verts,usize::try_from(i(8)?).map_err(|_| invalid())?));
                    } else {
                        result.perk_panels.push((verts,room(field(8)?)?));
                    }
                }
                "door" => result
                    .doors
                    .push((i(1)?.max(0), field(2)?.to_owned(), room(field(3)?)?)),
                "spawn" => result.spawns.push((xy()?, room(field(3)?)?)),
                "arena" => result.arena.push(xy()?),
                "solo" => result.solo_starts.push(xy()?),
                "site" => {
                    let at=xy()?;
                    if result.sites.len()>=2 || scene.cells[at[1] as usize*scene.width+at[0] as usize].tile!=0 {
                        return Err(invalid());
                    }
                    result.sites.push(at);
                }
                "buy" => result
                    .wall_buys
                    .push((xy()?, usize::try_from(i(3)?).map_err(|_| invalid())?)),
                "weapon" => {
                    let index = result.weapons.len();
                    if index >= WEAPON_CAP { return Err(invalid()); }
                    let atlas = if row.len() == 56 {
                        if index < 6 || !field(1)?.starts_with("dm_") || !(1..=100).contains(&i(55)?) {
                            return Err(invalid());
                        }
                        let coords: [usize; 11] = field(54)?.split(',').map(str::parse)
                            .collect::<Result<Vec<_>,_>>().map_err(|_|invalid())?
                            .try_into().map_err(|_|invalid())?;
                        if coords[0] >= 4 || coords[1..].iter().any(|v| *v == 0 || *v > 4096) {
                            return Err(invalid());
                        }
                        Some(coords)
                    } else {
                        if index >= 12 { return Err(invalid()); }
                        None
                    };
                    let magazine = i(5)?.clamp(1, 500);
                    let mut pattern = Vec::new();
                    for point in field(39)?.split(';') {
                        let (x,y) = point.split_once(',').ok_or_else(invalid)?;
                        let value = |s:&str| s.parse::<f64>().ok().filter(|v|v.is_finite()).ok_or_else(invalid);
                        pattern.push([value(x)?,value(y)?]);
                    }
                    result.weapons.push(Weapon {
                        art_slot:index, atlas,
                        id: field(1)?.to_owned(),
                        reload_commit: if row.len() > 28 {
                            n(28)?.clamp(0.35, 0.88)
                        } else if row.get(27) == Some(&"1") {
                            0.70
                        } else {
                            0.64
                        },
                        art_group: if row.len() > 27 {
                            i(27)?.clamp(0, 5) as usize
                        } else {
                            0
                        },
                        optic: if row.len() >= 27 {
                            [n(24)?, n(25)?, n(26)?]
                        } else {
                            [0.5, 0.36, 0.09]
                        },
                        hip_mounts: match row.get(49) {
                            None | Some(&"-") => None,
                            Some(table) => {
                                let mut mounts=[[0.;5];7];
                                let poses:Vec<_>=table.split('|').next().unwrap_or_default().split(';').collect();
                                if poses.len()!=mounts.len(){return Err(invalid())}
                                for (dst,pose) in mounts.iter_mut().zip(poses){
                                    let v:Vec<_>=pose.split(',').map(|s|s.parse::<f64>().ok().filter(|v|v.is_finite()).ok_or_else(invalid)).collect::<Result<_,_>>()?;
                                    if v.len()!=5 || !(0.0..=1.0).contains(&v[0]) || !(0.0..=1.0).contains(&v[1]) || !(0.01..0.5).contains(&v[2]) || !(0.0..=22.).contains(&v[3]) || v[3].fract()!=0.{return Err(invalid())}
                                    dst.copy_from_slice(&v);
                                }
                                Some(mounts)
                            }
                        },
                        illustrated_hip: {
                            let mut cells=Vec::new();
                            for descriptor in row.get(49).copied().unwrap_or_default().split('|').skip(1) {
                                let mut values=descriptor.split(',');
                                let mut cell=[0.;8];
                                for v in &mut cell {
                                    *v=values.next().and_then(|s|s.parse::<f64>().ok()).filter(|n|n.is_finite()).ok_or_else(invalid)?;
                                }
                                if values.next().is_some() || cells.len()>=(if field(1)?=="bunker_shotgun"{4}else{3}) ||
                                    cell[..4].iter().any(|n|*n<0. || n.fract()!=0.) ||
                                    cell[2]<2. || cell[3]<2. || cell[0]+cell[2]>2048. || cell[1]+cell[3]>2048. ||
                                    cell[4..].iter().any(|n|!(0.0..=1.0).contains(n)) {return Err(invalid())}
                                cells.push(cell);
                            }
                            cells
                        },
                        name: field(2)?.to_owned(),
                        sidearm: field(3)? == "pistol",
                        role: BotWeapon::from_role(field(3)?),
                        sound: field(4)?.to_owned(),
                        unlock: if row.len()==56 { i(55)?.max(0) } else { 0 },
                        magazine,
                        ammo: i(6)?.clamp(0, magazine),
                        reserve: i(7)?.max(0),
                        owned: i(8)? == 1,
                        damage: n(9)?.max(0.),
                        fire_rate: n(10)?.max(0.025),
                        reload: n(11)?.max(0.1),
                        spread: n(12)?.clamp(0., 1.),
                        pellets: i(13)?.clamp(1, 32) as usize,
                        price: i(14)?.max(0),
                        ammo_price: i(15)?.max(0),
                        ads_spread: n(16)?.clamp(0., 1.),
                        head: n(17)?.clamp(1., 5.),
                        automatic: i(29)? == 1,
                        range: [n(30)?,n(31)?,n(32)?],
                        zones: [n(33)?,n(34)?],
                        kick: [n(35)?,n(36)?,n(37)?,n(38)?],
                        pattern,
                        presentation:[n(40)?,n(41)?,n(42)?,n(43)?], sway:[n(44)?,n(45)?,n(46)?,n(47)?,n(48)?],
                        hip: [n(18)?, n(19)?, n(20)?],
                        ads: [n(21)?, n(22)?, n(23)?],
                        barrel: if row.len()==50 {[[0.35,0.4];2]} else {
                            let uv=[[n(50)?,n(51)?],[n(52)?,n(53)?]];
                            if uv.iter().flatten().any(|v|!(0.0..=1.0).contains(v)){return Err(invalid());}
                            uv
                        },
                    });
                }
                "crawler" => {
                    if i(1)? as usize!=result.crawler.len() || n(3)?<=n(2)? {return Err(invalid());}
                    result.crawler.push([n(2)?,n(3)?]);
                }
                "skinoptic" => {
                    let k = i(1)?;
                    if !(1..=2).contains(&k) {
                        return Err(invalid());
                    }
                    result.skin_optics[(k - 1) as usize] = [n(2)?, n(3)?, n(4)?];
                }
                "enemy" => {
                    let key = field(1)?;
                    result.enemies.push(EnemyClass {
                        key:key.into(), armored:key.contains("armored"), flank:n(22)?,avoid:n(23)?,frame:i(24)?.max(0) as usize,
                        guard: GuardRole::identify(!scene.facades.is_empty(),key,row.get(21).copied().unwrap_or("")),
                        rare: i(13)? != 0,
                        chance: [n(14)?, n(15)?, n(16)?],
                        ramp: n(17)?, growth_weight: n(18)?, late_hp: n(19)?, damage_every: n(20)?,
                        infected: key.starts_with("colditz_zombie_"),
                        wave: i(2)?.max(1) as u32,
                        weight: n(3)?.max(0.),
                        hp: n(4)?,
                        hp_growth: n(5)?,
                        speed: n(6)?,
                        speed_growth: n(7)?,
                        damage: n(8)?,
                        radius: n(9)?,
                        size: n(10)?,
                        score: i(11)?,
                        points: i(12)?,
                    });
                }
                _ => return Err(invalid()),
            }
        }
        if (scene.arena_sky.is_none() && scene.facades.is_empty() && result.crawler.len()!=8) || result.start_room == usize::MAX
            || result.facade_uvs.len() != scene.facades.len()
            || result.doors.len() != scene.doors.len()
            || !result.weapons.iter().any(|w| w.owned)
            || (scene.arena_sky.is_none() && result.enemies.is_empty())
            || result.arena.is_empty()
            || (!result.sites.is_empty() && (result.sites.len()!=2 ||
                distance(result.sites[0],result.sites[1])<8. ||
                result.sites.iter().any(|&p|result.arena.iter().any(|&q|distance(p,q)<8.))))
            || (scene.arena_sky.is_none() && result.spawns.is_empty())
            || result
                .wall_buys
                .iter()
                .any(|&(_, w)| w >= result.weapons.len())
        {
            return Err(invalid());
        }
        Ok(result)
    }
}

#[derive(Clone)]
struct Ammo {
    owned: bool,
    clip: i32,
    reserve: i32,
}

fn ammo_pickup(inventory: &mut [Ammo], weapons: &[Weapon], full: bool) {
    for (a, w) in inventory.iter_mut().zip(weapons) {
        if !a.owned { continue; }
        if full {
            a.clip = w.magazine;
            a.reserve = a.reserve.max(w.reserve);
        } else {
            a.reserve += w.magazine;
        }
    }
}

const KNIFE_REACH: f64 = 1.55;
const KNIFE_DAMAGE: f64 = 72.;
const KNIFE_RECOVERY: f64 = 0.72;
const KNIFE_TIME: f64 = 0.38;

#[derive(Clone)]
pub struct Player {
    quick: f64,
    velocity: [f64; 2],
    slide_left: f64,
    slide_cooldown: f64,
    vault: Option<Vault>,
    vault_cooldown: f64,
    lean: f64,
    travel: f64,
    pub stride: f64,
    pub stance: u8,
    pub z: f64,
    pub third_person: bool,
    vz: f64,
    pub upgrades: Vec<u8>,
    hold_buy: Option<(usize, f64)>,
    pub armor: f64,
    pub energy_max: f64,
    pub items: [u8; 3],
    pub selected_item: usize,
    pub holiday_notice: f64,
    smart_action: u32,
    pub throw_anim: f64,
    boosts: [f64; 3],
    pub character: usize,
    pub xp: Vec<i32>,
    pub dots: Vec<bool>,
    pub base_wxp: Vec<i32>,
    pub perks: [i32; 4],
    pub perk_gain: i32,
    pub stamina: f64,
    pub xy: [f64; 2],
    pub yaw: f64,
    pub pitch: f64,
    pub hp: f64,
    pub score: i32,
    pub points: i32,
    pub kills: i32,
    pub headshots: i32,
    pub buys: i32,
    pub skin: usize,
    pub knife: f64,
    pub heal: f64,
    pub energy: f64,
    pub healed: f64,
    pub contact_xp:i32,
    pub xp_notice:(i32,f64),
    pub upgrade_notice:Option<(usize,u8,f64)>,
    melee_wait: f64,
    regen_wait: f64,
    pub deaths: i32,
    pub weapon: usize,
    pub ads: f64,
    pub damage_flash: f64,
    pub body_hit: CombatantHit,
    pub hit_feedback: [f64; 4],
    pub fire_flash: f64,
    pub sound_flags: u32,
    pub nearby_shot: (i32, f64),
    pub reload: f64,
    pub reload_length: f64,
    pub respawn: f64,
    inventory: Vec<Ammo>,
    prev: u32,
    finger_weapon: Option<usize>,
    fire_delay: f64,
    recoil_step: Vec<usize>,
    view_guns:Vec<[f64;5]>, // firing envelope, hold, x and y displacement, pump
    pub bob:f64,
    pub sprint_pose:f64,
    pub sprinting:bool,
    pending_frag:bool,
    recovery: [f64; 4], // remaining pitch, yaw, delay, speed
    reload_committed: bool,
    spawn_weapons: [usize; 2],
}

#[derive(Clone, Copy)]
struct Vault {
    from: [f64; 2],
    to: [f64; 2],
    via: usize,
    elapsed: f64,
}

impl Player {
    pub fn has_loaded_alternative(&self) -> bool {
        self.inventory.iter().enumerate().any(|(i, a)| i != self.weapon && a.owned && a.clip > 0)
    }

    pub fn wheel_inventory(&self, out:&mut [i32]) {
        out.fill(0);
        if self.hp<=0. || out.len()<2 {return;}
        out[1]=self.weapon as i32;
        for (id,a) in self.inventory.iter().take(64).enumerate() {
            if !a.owned { continue; }
            let at=2+3*out[0] as usize;
            if at+3>out.len() {break;}
            out[at..at+3].copy_from_slice(&[id as i32,a.clip,a.reserve]);
            out[0]+=1;
        }
    }

    pub fn magazine_remaining(&self) -> i32 {
        self.inventory[self.weapon].clip
    }
    pub fn quick_reload_active(&self) -> bool {
        self.quick < 1.
    }
    pub fn eye(&self) -> f64 {
        [0.52, 0.36, 0.21][self.stance as usize] + self.z
            - 0.13 * (self.slide_left / 0.08).clamp(0., 1.)
            + self.vault.map_or(0., |v| 0.16 * (PI * v.elapsed / 0.34).sin())
    }
    pub fn ammunition(&self) -> (i32, i32) {
        let item = &self.inventory[self.weapon];
        (item.clip, item.reserve)
    }

    fn new(spawn: [f64; 3], weapons: &[Weapon], mode: Mode, selection: usize) -> Self {
        let sidearm = weapons.iter().position(|w| w.sidearm).unwrap_or(0);
        let primary = weapons
            .get(selection)
            .filter(|w| !w.sidearm)
            .map(|_| selection)
            .or_else(|| weapons.iter().position(|w| !w.sidearm))
            .unwrap_or(sidearm);
        let mut player = Self {
            quick: 1.,
            velocity: [0.; 2],
            slide_left: 0.,
            slide_cooldown: 0.,
            vault: None,
            vault_cooldown: 0.,
            lean: 0.,
            stance: 0,
            z: 0.,
            third_person: false,
            travel: 0.,
            stride: 0.,
            vz: 0.,
            upgrades: vec![0; weapons.len()],
            hold_buy: None,
            armor: 0.,
            energy_max: 100.,
            selected_item: 0,
            holiday_notice: 0.,
            smart_action: 0,
            items: if mode == Mode::Deathmatch {
                [1, 0, 0]
            } else {
                [0; 3]
            },
            throw_anim: 0.,
            boosts: [0.; 3],
            character: 0,
            xp: vec![0; weapons.len()],
            base_wxp: vec![0; weapons.len()],
            dots: vec![false; weapons.len()],
            perks: [-1; 4],
            perk_gain: 0,
            stamina: 100.,
            xy: [spawn[0], spawn[1]],
            yaw: spawn[2],
            pitch: 0.,
            hp: 100.,
            score: 0,
            points: 500,
            kills: 0,
            headshots: 0,
            buys: 0,
            skin: 0,
            knife: 0.,
            heal: 0.,
            energy: 100.,
            healed: 0.,
            contact_xp:0,xp_notice:(0,0.),upgrade_notice:None,
            melee_wait: 0.,
            regen_wait: 0.,
            deaths: 0,
            weapon: 0,
            ads: 0.,
            damage_flash: 0.,
            body_hit: CombatantHit::default(),
            hit_feedback: [0.; 4],
            fire_flash: 0.,
            sound_flags: 0,
            nearby_shot: (0, 0.),
            reload: 0.,
            reload_length: 0.,
            respawn: 0.,
            inventory: vec![],
            prev: 0,
            finger_weapon: None,
            fire_delay: 0.,
            recoil_step: vec![0; weapons.len()],
            view_guns:vec![[0.;5];weapons.len()],bob:0.,sprint_pose:0.,sprinting:false,pending_frag:false,
            recovery: [0.; 4],
            reload_committed: false,
            spawn_weapons: [primary, sidearm],
        };
        player.arm(weapons, mode);
        player
    }

    fn arm(&mut self, weapons: &[Weapon], mode: Mode) {
        self.inventory = weapons
            .iter()
            .enumerate()
            .map(|(i, w)| {
                if mode == Mode::Deathmatch {
                    let owned = self.spawn_weapons.contains(&i);
                    Ammo {
                        owned,
                        clip: if owned { w.magazine } else { 0 },
                        reserve: if owned {
                            w.reserve.max(w.magazine * 3)
                        } else {
                            0
                        },
                    }
                } else {
                    Ammo {
                        owned: w.owned,
                        clip: w.ammo,
                        reserve: w.reserve,
                    }
                }
            })
            .collect();
        self.weapon = if mode == Mode::Deathmatch {
            self.spawn_weapons[0]
        } else {
            self.inventory.iter().position(|w| w.owned).unwrap_or(0)
        };
        self.stance = 0;
        self.velocity = [0.; 2];
        self.slide_left = 0.;
        self.slide_cooldown = 0.;
        self.vault = None;
        self.vault_cooldown = 0.;
        self.lean = 0.;
        self.stamina = 100.;
        self.travel = 0.;
        self.stride = 0.;
        self.z = 0.;
        self.vz = 0.;
        self.hold_buy = None;
        self.fire_delay = 0.;
        self.finger_weapon=None;
        self.recoil_step.fill(0);
        self.view_guns.fill([0.;5]);self.bob=0.;self.sprint_pose=0.;self.pending_frag=false;
        self.throw_anim=0.;self.fire_flash=0.;self.damage_flash=0.;self.pitch=0.;
        self.hit_feedback.fill(0.);self.sprinting=false;
        self.recovery = [0.; 4];
        self.reload_committed = false;
        self.reload = 0.;
        self.ads = 0.;
        self.knife = 0.;
        self.heal = 0.;
        self.melee_wait = 0.;
        self.regen_wait = 0.;
        self.body_hit = CombatantHit::default();
    }
    fn perk(&self, k: usize) -> f64 {
        if self.perks[k] < 0 {
            return 0.;
        }
        let lv = mastery(self.perks[k] + self.perk_gain, 150, 10) - 1;
        if k < 2 {
            0.08 + 0.01 * lv as f64
        } else {
            0.1 + 0.015 * lv as f64
        }
    }
}
fn mastery(xp: i32, scale: i32, max: i32) -> i32 {
    let mut lv = 1;
    while lv < max && xp >= scale * (lv + 1) * lv / 2 {
        lv += 1;
    }
    lv
}

pub struct Opponent {
    // Match slot determines targeting and rewards. This persistent index
    // determines the persona and avatar even when the crew rotates.
    identity: usize,
    air_credit_base:i32,
    pub body_hit: CombatantHit,
    mind: BotMind,
    focus: Option<Target>,
    scan_wait: f64,
    reaction: f64,
    memory: f64,
    mixed_tier: usize,
    holiday_rookie: bool,
    persona: Persona,
    last_seen: [f64; 2],
    revive: f64,
    primary: usize,
    spawn_primary: usize,
    sidearm: usize,
    career: Option<BotCareer>,
    patience: f64,
    courage: f64,
    lane: f64,
    side_clip: i32,
    side_reserve: i32,
    pub yaw: f64,
    pub weapon: usize,
    clip: i32,
    reserve: i32,
    regen_wait: f64,
    pub record: [i32; 4], // kills, deaths, cumulative score, spendable points
    pub xy: [f64; 2],
    pub class: usize,
    pub hp: f64,
    pub max_hp: f64,
    pub size: f64,
    pub attack: f64,
    pub hurt: f64,
    pub crew: bool,
    wait: f64,
}

struct BotCareer {
    weapon_xp: [i32; WEAPON_CAP],
    earned: [i32; WEAPON_CAP + 1],
    perks: [i32; 4],
}

impl Opponent {
    pub fn avatar(&self) -> usize {
        self.identity % 3
    }
    fn career_perk(&self, index: usize) -> f64 {
        let Some(c) = &self.career else {return 0.};
        if c.perks[index] < 0 {return 0.}
        let lv = (mastery(c.perks[index] + c.earned[WEAPON_CAP], 150, 10) - 1) as f64;
        if index < 2 {0.08 + lv * 0.01} else {0.1 + lv * 0.015}
    }
    fn career_damage(&self) -> f64 {
        let Some(c) = &self.career else {return 1.};
        let i = self.weapon;
        if i >= WEAPON_CAP {return 1.}
        1. + (mastery(c.weapon_xp[i] + c.earned[i], 100, 20) - 1) as f64 * 0.01
    }
    fn career_elimination(&mut self, head: Option<bool>) {
        if let Some(c) = &mut self.career {
            if let Some(head) = head && self.weapon < WEAPON_CAP {
                c.earned[self.weapon] += if head {35} else {25};
            }
            c.earned[WEAPON_CAP] += 15;
        }
    }
    pub fn equipped_perks(&self)->[i32;4]{
        self.career.as_ref().map_or([-1;4],|c|c.perks)
    }
    pub fn career_gains(&self) -> [i32; WEAPON_CAP + 1] {
        self.career.as_ref().map_or([0; WEAPON_CAP + 1], |c| c.earned)
    }
}

// Shared with the Java class buffers and JNI bridge, including the last mastery slot.
pub const WEAPON_CAP: usize = 29;

pub fn can_mount_red_dot(id: &str) -> bool {
    !matches!(id, "bunker_beacon70" | "ww2_lee_enfield_no4" | "ww2_captured_kar98k" | "dm_svd" | "dm_l96a1" | "dm_m82")
}

#[derive(Default)]
struct BotMind {
    reviving_seat: Option<usize>,
    knife: f64,
    check_bearing: Option<(f64,f64)>,
    armor: f64,
    upgrade: u8,
    evade: Option<([f64;2],f64)>,
    supply_check: f64,
    next_door: f64,
    next_box: f64,
    sweep: Option<([f64;2],f64)>,
    searched: [Option<[f64;2]>; 3],
    sweep_check: f64,
    next_shop: f64,
    supply_goal: Option<[f64;2]>,
    recovery_probe:Option<([f64;2],f64)>,
    crew_anchor: Option<([f64; 2], f64)>,
    detour_until: f64,
    blocked_time:f64,
    bypass: Option<([f64;2],f64)>,
    unstick_side:f64,
    hit_pose:[f64;4], // time left, duration, direction, reaction strength class
    slow_left:f64,
    slow:f64,
    pressure:f64,
    tactic: HordeTactic,
    tactic_until: f64,
    phase: f64,
    next_decision: f64,
    flank: Option<([f64; 2], Target, f64)>,
    next_mistake: f64,
    hesitate_until: f64,
    loot_check: f64,
    next_swap: f64,
    loot_goal: Option<[f64; 2]>,
    travel: f64,
    stride: f64,
    aim: BotAim,
    burst: u8,
    heard: u64,
    estimate: Option<([f64; 2], f64)>,
    patrol: Option<([f64; 2], f64)>,
    cover: Option<Cover>,
    cover_check: f64,
    reload_until: f64,
}
#[derive(Clone, Copy)]
enum Cover {
    Withdraw {
        at: [f64; 2],
        threat: [f64; 2],
        until: f64,
    },
    Recover {
        at: [f64; 2],
        threat: [f64; 2],
        until: f64,
    },
    Peek {
        at: [f64; 2],
        until: f64,
    },
}
#[derive(Clone, Copy)]
struct ShotCue {
    serial: u64,
    source: Target,
    xy: [f64; 2],
    until: f64,
}
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
enum Target {
    Player(usize),
    Enemy(usize),
}

pub struct Body {
    pub class: usize,
    pub size: f64,
    fall_time: f64,
    fall_to: [f64; 2],
    fall_turn: f64,
    side: f64,
    pub xy: [f64; 2],
    pub yaw: f64,
    pub born: f64,
    pub frame: usize,
    end: [f64; 2],
    turn: f64,
    spin: f64,
    style: usize,
}

#[derive(Clone,Copy,Default)]
pub struct CombatantHit { until:f64, angle:f64 }
impl CombatantHit {
    fn new(now:f64,xy:[f64;2],facing:f64,origin:Option<[f64;2]>)->Self {
        Self{until:now+0.24,angle:origin.map_or(facing+PI,|o|(xy[1]-o[1]).atan2(xy[0]-o[0]))}
    }
    pub fn pose(self,now:f64,view:f64)->[f64;2] {
        let t=(1.-(self.until-now)/0.24).clamp(0.,1.);
        let pulse=if t<0.22 {t/0.22} else {((1.-t)/0.78).powi(2)};
        [0.14*(self.angle-view).sin()*pulse,1.-0.08*pulse]
    }
}
pub struct FallenCombatant {pub xy:[f64;2],pub facing:f64,pub tilt:f64,pub born:f64,pub avatar:usize,pub group:usize,pub height:f64,pub reach:f64}
pub struct Impact {
    pub xy: [f64; 2],
    pub z: f64,
    pub column: usize,
    pub size: f64,
    pub born: f64,
}

impl Body {
    pub fn falling(&self, now:f64)->Option<([f64;2], f64, f64, f64)> {
        let t=((now-self.born)/self.fall_time).max(0.);
        if t>=1. {return None;}
        let ease=1.-(1.-t).powf(2.2);
        let xy=std::array::from_fn(|i| self.xy[i]+(self.fall_to[i]-self.xy[i])*ease);
        let lean=self.side*ease*match self.style {1=>-0.92,2=>1.35,_=>1.08};
        Some((xy,self.yaw+self.fall_turn*ease,ease,lean))
    }
    pub fn pose(&self, now: f64, reduced_motion: bool) -> ([f64; 2], f64, f64, f64) {
        let (duration, w, l) = [
            (0.34, 0.62, 0.22),
            (0.4, 0.7, 0.3),
            (0.48, 0.72, 0.34),
            (0.72, 0.82, 0.28),
        ][self.style];
        let rest = if reduced_motion {
            0.
        } else {
            (1. - ((now - self.born - self.fall_time) / duration).clamp(0., 1.)).powi(3)
        };
        let at = [
            self.end[0] + (self.fall_to[0] - self.end[0]) * rest,
            self.end[1] + (self.fall_to[1] - self.end[1]) * rest,
        ];
        (
            at,
            self.yaw + self.turn * (1. - rest) + self.spin * rest * rest,
            1. - (1. - w) * rest,
            1. - (1. - l) * rest,
        )
    }
}

pub struct MatchAction {
    pub seat: usize,
    pub tick_ms: u64,
    pub utc_ms: u64,
    pub kind: &'static str,
    pub detail: String,
}

/// Stable match slots are humans followed by roster bots, never spawned
/// enemies. Keep totals across respawns, but never feed these back into XP.
#[derive(Default, Clone, Copy)]
struct CombatTotals {
    dealt: f64,
    taken: f64,
    downs: i32,
    revives: i32,
    heals: i32,
    restored: f64,
    cleared: i32,
}
impl CombatTotals {
    fn pickup(&mut self, hp: &mut f64) {
        let before = *hp;
        *hp = (*hp + 32.).min(100.);
        if *hp > before {
            self.heals += 1;
            self.restored += *hp - before;
        }
    }
}

pub struct Match<'a> {
    totals: [CombatTotals; 12],
    pub actions: Vec<MatchAction>,
    streaks: [StreakInventory; 2],
    support: Vec<SupportEffect>,
    hardpoint: Option<Hardpoint>,
    shot_serial: u64,
    cues: VecDeque<ShotCue>,
    prop_hp: Vec<f64>,
    pub scenery_revision: u64,
    window_hp: Vec<f64>,
    pub breach_hp: Vec<f64>,
    pub power: bool,
    station_wait: Vec<f64>,
    history: VecDeque<(f64, Vec<ReplayActor>)>,
    replay_clock: f64,
    replays: [Option<(usize, Vec<(f64, Vec<ReplayActor>)>)>; 2],
    pub skill: i32,
    pub revives: bool,
    pub bot_loot: bool,
    // Zombie allies occupy the first stable enemy slots, including while down.
    crew_packs: Vec<Player>,
    crew_routes: std::collections::HashMap<(i32, i32), Vec<u16>>,
    routes: std::collections::HashMap<(i32, i32), Vec<u16>>,
    pub loot: Vec<([f64; 2], usize, f64)>,
    pub corpses: VecDeque<Body>,
    pub fallen: VecDeque<FallenCombatant>,
    pub blasts: VecDeque<([f64; 2], f64, f64)>,
    pub tracers: VecDeque<(usize,u8,f64,usize,[f64;3])>,
    pub impacts: VecDeque<Impact>,
    pub missiles: Vec<Missile>,
    pub drops: Vec<Drop>,
    pub scene: &'a Scene,
    pub rules: &'a Rules,
    pub grid: WallGrid<'a>,
    pub players: Vec<Player>,
    pub enemies: Vec<Opponent>,
    pub mode: Mode,
    pub team_deathmatch: bool,
    team_zones: Option<crate::team_deployment::Zones>,
    tdm_posts: Option<[[f64; 2]; 2]>,
    feed: VecDeque<(usize,usize,f64)>,
    spectator_yaw: [Option<(usize,f64)>;2],
    watching: [Option<usize>;2],
    listeners: [Option<[f64;2]>;2],
    search: Option<crate::search::Search>,
    search_action: Option<(usize,usize,[f64;2],f64)>,
    pub wave: u32,
    pub intermission: f64,
    rush_until:f64,
    next_rush:f64,
    next_pack:f64,
    pub seconds: f64,
    pub finished: bool,
    pub message: String,
    pub message_time: f64,
    pub doors_open: Vec<bool>,
    rooms: Vec<bool>,
    spawn_left: u32,
    spawn_cooldown: f64,
    spawn_turn: u32,
    spawn_used: Vec<u32>,
    spawn_room_used: Vec<u32>,
    spawn_rng: u32,
    guard_voice_after: f64,
    path: Vec<Vec<u16>>,
    path_sources: Vec<Option<(i32, i32)>>,
    path_timer: f64,
    random: u32,
}
pub struct Drop {
    pub xy: [f64; 2],
    pub weapon: usize,
    clip: i32,
    reserve: i32,
    ttl: f64,
}

// Separate the two pickups along the short edge of the cases. Choose space
// once at elimination, keeping rendering, use prompts and scavenging in sync.
fn drop_pair(grid: &WallGrid<'_>, at: [f64; 2]) -> [[f64; 2]; 2] {
    let [x,y] = at;
    for (dx,dy) in [(0.17,0.), (0.,0.22), (0.16,0.14), (0.16,-0.14)] {
        let pair = [[x-dx,y-dy], [x+dx,y+dy]];
        if pair.iter().all(|&p| !grid.blocks_radius(p,0.20)) {return pair}
    }
    for (dx,dy) in [(0.34,0.),(-0.34,0.),(0.,0.44),(0.,-0.44)] {
        let other = [x+dx,y+dy];
        if !grid.blocks_radius(other,0.20) {return [at,other]}
    }
    [at,at]
}
pub struct Missile {
    pub xy: [f64; 2],
    pub kind: usize,
    owner: usize,
    velocity: [f64; 2],
    time: f64,
    pulse: f64,
    pub active: bool,
}

pub fn player_pose(
    group: usize,
    stance: u8,
    skin: usize,
    reload: f64,
    melee: f64,
    throwing: f64,
) -> Option<usize> {
    if melee > 0. {
        return Some(3);
    }
    if throwing > 0. {
        return Some(4);
    }
    if reload > 0. && group != 0 {
        return Some(2);
    }
    if stance == 2 {
        return Some(if group == 0 { 5 + skin.min(2) } else { 1 });
    }
    if stance == 1 && group != 0 {
        return Some(0);
    }
    None
}

#[derive(Clone, Copy)]
pub struct ReplayActor {
    life:i32,
    timers:[f64;4],
    gun_motion:[f64;5],
    bob:f64,
    dot:bool,
    pub action: [f64; 3],
    pub stride: f64,
    pub xy: [f64; 2],
    pub z: f64,
    pub stance: u8,
    pub pose: Option<usize>,
    pub yaw: f64,
    pub pitch: f64,
    pub hp: f64,
    pub weapon: usize,
    pub ads: f64,
    pub shot: f64,
    pub avatar: usize,
    pub skin: usize,
}

#[derive(Clone,Copy)]
pub struct ReplayFrame<'a>(&'a [ReplayActor], &'a [ReplayActor], f64);
impl ReplayFrame<'_> {
    pub fn iter(&self)->impl Iterator<Item=ReplayActor> + '_ {(0..self.0.len()).map(|i|self.actor(i))}
    pub fn actor(&self,i:usize)->ReplayActor {
        let mut a=self.0[i];
        if let Some(b)=self.1.get(i).filter(|b|b.life==a.life && distance(a.xy,b.xy)<=3.) {
            let t=self.2;
            for j in 0..2 {a.xy[j]+=(b.xy[j]-a.xy[j])*t;}
            a.yaw+=wrap(b.yaw-a.yaw)*t;a.pitch+=(b.pitch-a.pitch)*t;a.z+=(b.z-a.z)*t;
            a.ads+=(b.ads-a.ads)*t;a.bob+=(b.bob-a.bob)*t;
        }
        a
    }
}
impl ReplayActor {
    pub fn apply_camera(&self,p:&mut Player){
        p.xy=self.xy;p.yaw=self.yaw;p.pitch=self.pitch;p.z=self.z;p.stance=self.stance;
        p.weapon=self.weapon;p.skin=self.skin;p.ads=self.ads;p.fire_flash=self.shot;
        [p.reload,p.reload_length,p.knife,p.throw_anim]=self.timers;
        p.dots[self.weapon]=self.dot;p.view_guns[self.weapon]=self.gun_motion;p.bob=self.bob;
        p.third_person=false;p.velocity=[0.;2];p.sprint_pose=0.;p.heal=0.;p.vault=None;p.slide_left=0.;p.lean=0.;
    }
}

impl<'a> Match<'a> {
    /// Both hosts persist the same integer hundredths, rounded once per match.
    pub fn combat_totals(&self, slot: usize) -> [i32; 7] {
        let t = self.totals[slot];
        let scaled = |v: f64| (100. * v).round() as i32;
        [scaled(t.dealt), scaled(t.taken), t.downs, t.revives, t.heals, scaled(t.restored), t.cleared]
    }

    pub fn competitive_rules(&mut self, rule: i32) {
        self.team_deathmatch = self.mode==Mode::Deathmatch && matches!(rule,1..=3);
        let objectives=||{
            let mut r=crate::search::Search::new(&self.rules.arena,self.scene.width,self.scene.height)?;
            if let [a,b]=self.rules.sites[..] {r.sites=[a,b];}
            Some(r)
        };
        // Neutral landmarks, not enemy positions. Resolve the authored or
        // fallback sites once, without enabling an objective or its HUD.
        self.tdm_posts = if self.team_deathmatch && rule == 1 {
            objectives().map(|layout| layout.sites)
        } else { None };
        self.hardpoint=if self.team_deathmatch && rule==3 {
            objectives().map(|s| Hardpoint::new(s.sites))
        } else {None};
        self.search=if self.team_deathmatch && rule==2 {
            objectives()
        }else{None};
        self.search_action=None;
        self.team_zones = if self.team_deathmatch {
            crate::team_deployment::build(&self.rules.arena,self.scene.width,self.scene.height,
                |xy| self.spawn_clear(xy),
                |a,b|clear(&self.grid,a,b))
        } else {None};
        if self.team_deathmatch { self.reset_team_lives(); }
    }
    pub fn search_hud(&self) -> [i32;15] {
        let Some(r)=&self.search else{return [0;15]};
        [r.round as i32+1,r.attack() as i32,r.wins[0],r.wins[1],
            r.time.ceil() as i32,r.intermission.ceil() as i32,r.winner as i32,r.armed.map_or(-1,|i|i as i32),
            (r.sites[0][0]*1000.).round() as i32,(r.sites[0][1]*1000.).round() as i32,
            (r.sites[1][0]*1000.).round() as i32,(r.sites[1][1]*1000.).round() as i32,
            (r.bomb[0]*1000.).round() as i32,(r.bomb[1]*1000.).round() as i32,r.carrier.map_or(-1,|i|i as i32)]
    }
    // Stable sectors: switching the operator must not move every teammate into the same lane.
    fn post(&self, center:[f64;2], slot:usize, hill:bool) -> [f64;2] {
        let angle=slot as f64*2.39996323;
        for turn in [0.,0.52,-0.52,1.05,-1.05,1.57,-1.57,2.1,-2.1,3.14] {
            let (s,c)=(angle+turn).sin_cos();
            let radius=if hill {if slot%3==0 {1.05}else{1.63}}else{2.5+(slot%3) as f64};
            for d in [radius,radius*0.64,radius*0.38] {
                let p=[center[0]+c*d,center[1]+s*d];
                if !self.grid.blocks_radius(p,0.24) && clear(&self.grid,p,center)
                    && self.ammo_case_entry(p,[0.;2],0.24)==1.
                    && !self.rules.props.iter().enumerate().any(|(i,k)|{
                        let r=self.prop_radius(i); r>0. && distance(k.xy,p)<r+0.24
                    }) {return p;}
            }
        }
        center
    }
    fn search_goal(&self,index:usize) -> [f64;2] {
        let r=self.search.as_ref().unwrap();
        let attacking=self.bot_team(index)==r.attack();
        let id=Some(index+2);
        let slot=index/2;
        if attacking && r.loose() && r.courier==id {
            if r.priority()==0. || !self.players.get(r.attack()).is_some_and(|p|p.hp>0.) {return r.bomb;}
            let watch=self.post(r.bomb,slot,false);
            if distance(watch,r.bomb)>crate::search::REACH {return watch;}
            // In a tight spawn, take a normal escort post rather than block the case.
        }
        let mut n=r.armed.unwrap_or((r.round/2+if attacking {0} else {slot})%2);
        // Escort a human choice of site. Defenders only learn it when the plant completes.
        if attacking && r.armed.is_none() && r.carrier.is_some_and(|v|v<2) {
            let a=distance(r.bomb,r.sites[0]);let b=distance(r.bomb,r.sites[1]);
            if a.min(b)<8. {n=usize::from(b<a);}
        }
        if r.carrier==id || r.armed.is_some() && r.courier==id {return r.sites[n];}
        if attacking && r.armed.is_none() && slot%4==3 && r.time>25. {n=1-n;}
        self.post(r.sites[n],slot+6*(self.bot_team(index)+2*(r.round%2)),false)
    }
    fn can_take(&self,seat:usize) -> bool {
        self.search.as_ref().is_some_and(|r|r.loose() && r.attack()==seat &&
            self.players[seat].hp>0. && distance(self.players[seat].xy,r.bomb)<=crate::search::REACH &&
            clear(&self.grid,self.players[seat].xy,r.bomb))
    }
    fn tick_search(&mut self, dt:f64) {
        let Some(r)=&mut self.search else{return};
        let mut live=[0;2];
        for (i,p) in self.players.iter().enumerate(){if p.hp>0.{live[i]+=1;}}
        for (i,e) in self.enemies.iter().enumerate(){if e.hp>0.{live[(self.players.len()+i)&1]+=1;}}
        if r.tick(dt,live) {
            self.reset_team_lives();
            return;
        }
        if r.intermission>0. || r.complete(){return;}
        if let Some(actor)=r.carrier {
            let (at,hp)=if actor<2 {let p=&self.players[actor];(p.xy,p.hp)}
                else {let e=&self.enemies[actor-2];(e.xy,e.hp)};
            r.bomb=at;
            if hp<=0. {
                r.release();
                append_match_action(&mut self.actions,self.seconds,if actor<2{actor}else{actor-2+self.players.len()},"search_drop",String::new());
                self.search_action=None;
                return;
            }
        }
        // Reserve one retriever or defuser; replace a casualty without pulling the entire team back.
        if r.carrier.is_none() {
            let side=r.attack()^usize::from(r.armed.is_some());
            let eligible=|i:usize| (self.players.len()+i)&1==side && self.enemies[i].hp>0.;
            if !r.courier.is_some_and(|a|eligible(a-2)) {
                r.courier=(0..self.enemies.len()).filter(|&i|eligible(i)).min_by(|&a,&b|
                    distance(self.enemies[a].xy,r.bomb).total_cmp(&distance(self.enemies[b].xy,r.bomb))).map(|i|i+2);
            }
            if r.loose() && let Some(actor)=r.courier {
                let xy=self.enemies[actor-2].xy;
                let reserve=r.priority()>0. && self.players.get(side).is_some_and(|p|p.hp>0.);
                if !reserve && distance(xy,r.bomb)<=crate::search::REACH && clear(&self.grid,xy,r.bomb) && r.take(actor,side) {
                    r.bomb=xy;
                    append_match_action(&mut self.actions,self.seconds,self.players.len()+actor-2,"search_pickup",String::new());
                    return;
                }
            }
        }
        if let Some((seat,site,at,hp))=self.search_action {
            let p=&self.players[seat];
            if p.hp>0. && p.hp>=hp && distance(p.xy,at)<=0.35 && r.nearest(p.xy)==Some(site) && r.allowed(seat,seat,site) && clear(&self.grid,p.xy,r.sites[site]) {
                if r.work(seat,seat,site,dt) {
                    let event=if r.intermission>0. {"search_disarm"}else{"search_plant"};
                    self.search_action=None;
                    self.log_action(seat,event,if site==0{"A"}else{"B"}.into());
                }
                return;
            }
            self.search_action=None;
        }
        // Keep the operator until interrupted, even if a lower slot arrives.
        let first=r.actor.and_then(|slot|slot.checked_sub(2)).unwrap_or(0);
        for offset in 0..self.enemies.len() {
            let i=(first+offset)%self.enemies.len();
            let e=&self.enemies[i];
            let team=(self.players.len()+i)&1;
            let visible = e.focus.and_then(|target| match target {
                Target::Player(j) => self.players.get(j).filter(|p| p.hp>0.).map(|p|p.xy),
                Target::Enemy(j) => self.enemies.get(j).filter(|p| p.hp>0.).map(|p|p.xy),
            }).is_some_and(|at|clear(&self.grid,e.xy,at) && distance(e.xy,at)<=4.);
            if e.hp<=0. || e.hurt>0. || visible && r.time>5. || r.armed.is_some() && r.courier!=Some(i+2) {continue;}
            if let Some(site)=r.nearest(e.xy).filter(|&site|r.allowed(i+2,team,site) && clear(&self.grid,e.xy,r.sites[site])){
                if r.work(i+2,team,site,dt){
                    append_match_action(&mut self.actions,self.seconds,self.players.len()+i,
                        if r.intermission>0.{"search_disarm"}else{"search_plant"},if site==0{"A"}else{"B"}.into());
                }
                return;
            }
        }
        r.interrupt();
    }
    fn team_start(&self, team: usize, slot: usize) -> Option<[f64;2]> {
        let side = team ^ self.search.as_ref().map_or(0, |r| r.attack());
        self.team_zones.as_ref()?[side].get(slot).copied()
    }
    fn reset_team_lives(&mut self) {
        self.support.clear();
        self.feed.clear();self.spectator_yaw=[None;2];
        self.watching=[None;2];
        for s in &mut self.streaks { *s=Default::default(); }
        self.search_action=None;
        self.message_time=0.;
        self.drops.clear();
        self.missiles.clear();
        self.fallen.clear();
        self.tracers.clear();
        self.impacts.clear();
        self.blasts.clear();
        self.replays.fill(None);
        self.cues.clear();
        self.routes.clear();
        self.history.clear();
        for p in &mut self.players{p.hp=0.;}
        for e in &mut self.enemies{e.hp=0.;e.air_credit_base=e.record[0];e.attack=0.;}
        let mut slots=[0;2];
        for seat in 0..self.players.len(){
            let xy=self.team_start(seat,0).unwrap_or_else(||self.safe_spawn());
            slots[seat]=1;
            let facing=self.spawn_facing(xy);
            let p=&mut self.players[seat];
            p.xy=xy;p.hp=100.;p.respawn=0.;p.armor=0.;
            p.xp_notice=(0,0.);p.holiday_notice=0.;p.sound_flags=0;p.nearby_shot=(0,0.);
            p.items=[1,0,0];p.selected_item=0;p.arm(&self.rules.weapons,self.mode);
            if let Some(yaw)=facing{p.yaw=yaw;}
        }
        for i in 0..self.enemies.len(){
            let team=self.bot_team(i);
            let position=self.team_start(team,slots[team]);
            slots[team]+=1;
            self.respawn_bot(i,position);
        }
        if let Some(r)=&mut self.search {
            let side=r.attack();
            let start=self.players.get(side).map(|p|p.xy).or_else(||self.enemies.iter().enumerate()
                .find(|(i,_)|(self.players.len()+i)&1==side).map(|(_,e)|e.xy)).unwrap_or(r.deployment);
            let yaw=self.players.get(side).map(|p|p.yaw).unwrap_or_else(||
                (self.scene.height as f64*0.5-start[1]).atan2(self.scene.width as f64*0.5-start[0]));
            r.deployment=start;
            for drift in [0.,0.33,-0.33,0.58,-0.58] {
                let a=yaw+drift;
                let p=[start[0]+a.cos()*1.15,start[1]+a.sin()*1.15];
                if self.grid.blocks_radius(p,0.24) || !clear(&self.grid,start,p) ||
                    self.rules.props.iter().any(|k|distance(k.xy,p)<0.6) {continue;}
                r.deployment=p;
                if self.enemies.iter().all(|e|distance(e.xy,p)>0.4) {break;}
            }
            r.bomb=r.deployment;
        }
    }
    fn team(&self, target: Target) -> usize {
        match target { Target::Player(i) => i, Target::Enemy(i) => self.bot_team(i) }
    }
    pub fn bot_team(&self, slot: usize) -> usize { (self.players.len()+slot)&1 }
    pub fn actor_marker_visible(&self, from: [f64;2], to: [f64;2]) -> bool {
        distance(from,to) <= 45. && clear(&self.grid,from,to)
    }
    fn allies(&self, a: Target, b: Target) -> bool {
        self.team_deathmatch && self.mode == Mode::Deathmatch && self.team(a)==self.team(b)
    }
    pub fn team_score(&self) -> [i32;2] {
        if let Some(h) = &self.hardpoint { return h.score.map(|x| x as i32); }
        let mut scores=[self.players[0].kills,self.players.get(1).map_or(0,|p|p.kills)];
        for (i,e) in self.enemies.iter().enumerate() {
            scores[self.team(Target::Enemy(i))]+=e.record[0];
        }
        scores
    }
    pub fn hardpoint_hud(&self) -> [i32; 15] {
        let Some(h) = &self.hardpoint else { return [0;15]; };
        let at = h.point();
        [h.site as i32+1, h.owner.map_or(-1,|i|i as i32),h.score[0] as i32,h.score[1] as i32,
            h.time.ceil() as i32, i32::from(h.contested),0,-1,(at[0]*1000.) as i32,(at[1]*1000.) as i32,0,0,0,0,0]
    }
    fn inside_hardpoint(&self, at: [f64;2]) -> bool {
        self.hardpoint.as_ref().is_some_and(|h| distance(h.point(),at)<=crate::hardpoint::RADIUS && clear(&self.grid,h.point(),at))
    }
    fn hill_runner(&self,index:usize)->bool {
        self.hardpoint.as_ref().is_some_and(|h|(index/2+h.site as usize)%3!=2)
    }
    fn hardpoint_bot_goal(&self, index:usize) -> [f64;2] {
        let at=self.hardpoint.as_ref().unwrap().point();
        self.post(at,index,true)
    }
    fn tick_hardpoint(&mut self, dt:f64) {
        if self.hardpoint.is_none() { return; }
        let mut occupied=[false;2];
        for (i,p) in self.players.iter().enumerate() {
            if p.hp>0. && self.inside_hardpoint(p.xy) {occupied[i]=true;}
        }
        for (i,e) in self.enemies.iter().enumerate() {
            if occupied == [true,true] { break; }
            if e.hp>0. && self.inside_hardpoint(e.xy) {occupied[self.bot_team(i)]=true;}
        }
        self.hardpoint.as_mut().unwrap().tick(dt,occupied);
    }
    pub fn support_hud(&self, seat: usize) -> [i32; 4] {
        let Some(s) = self.streaks.get(seat) else { return [0; 4]; };
        if self.mode != Mode::Deathmatch || seat >= self.players.len() { return [0; 4]; }
        let incoming = self.support.iter().filter(|e| !self.air_allied(seat,e.owner))
            .map(|e|if e.flight.lock==Some(Target::Player(seat)){4}else{e.kind as i32+1}).max().unwrap_or(0);
        [s.ready().map_or(0, |k| k as i32 + 1), s.next() as i32,
         (s.scan_until - self.seconds).ceil().max(0.) as i32, incoming]
    }
    pub fn scan_markers(&self, seat: usize) -> impl Iterator<Item=[f64; 2]> + '_ {
        let active = self.mode == Mode::Deathmatch && self.streaks.get(seat).is_some_and(|s| s.scan_until > self.seconds);
        self.streaks.get(seat).into_iter().flat_map(|s|s.contacts.iter())
            .filter_map(move |(_,xy,t)|(active && self.seconds-t<3.).then_some(*xy))
    }
    pub fn support_cursor(&self,seat:usize)->Option<[f64;2]>{self.streaks.get(seat)?.cursor}
    pub fn scan_phase(&self,seat:usize)->f64 {
        let left=self.streaks[seat].scan_until-self.seconds;
        if left<=0. {-1.} else {((12.-left)/3.).rem_euclid(1.)}
    }
    fn tick_scans(&mut self){
        for seat in 0..self.players.len(){
            let s=&self.streaks[seat]; if s.scan_until<=self.seconds || self.seconds<=s.scanned_at {continue;}
            let start=s.scan_until-12.;
            let lo=(s.scanned_at-start)/3.;let hi=(self.seconds-start)/3.;
            for t in (0..self.players.len()).map(Target::Player).chain((0..self.enemies.len()).map(Target::Enemy)){
                if t==Target::Player(seat)||self.allies(Target::Player(seat),t){continue;}
                if let Some(xy)=self.live_target(t){
                    let u=xy[0]/self.scene.width as f64;
                    if (hi-u).floor()>(lo-u).floor() {
                        let v=&mut self.streaks[seat].contacts;
                        if let Some(c)=v.iter_mut().find(|c|c.0==t){*c=(t,xy,self.seconds);}
                        else {v.push((t,xy,self.seconds));}
                    }
                }
            }
            self.streaks[seat].scanned_at=self.seconds;
        }
    }
    pub fn mark_airstrike(&mut self,seat:usize,xy:[f64;2],confirm:bool){
        if self.support_cursor(seat).is_none() || !xy.iter().all(|n|n.is_finite()) {return;}
        let target=[xy[0].clamp(0.5,self.scene.width as f64-0.5),xy[1].clamp(0.5,self.scene.height as f64-0.5)];
        self.streaks[seat].cursor=Some(target);
        if !confirm || self.grid.tile_at(target[0] as i32,target[1] as i32)>0 || self.streaks[seat].ready()!=Some(1) {return;}
        self.streaks[seat].cursor=None;self.streaks[seat].spent+=1;
        self.log_action(seat,"streak_used",SUPPORT_NAMES[1].into());
        for (i,dx) in [-2.,0.,2.].into_iter().enumerate(){
            let at=[target[0]+dx,target[1]];
            if at[0]>=0. && at[0]<self.scene.width as f64 && self.grid.tile_at(at[0] as i32,at[1] as i32)==0 {
                self.support.push(SupportEffect{owner:seat,kind:1,pulses:1,xy:at,due:self.seconds+1.4+i as f64*0.2,hp:0.,z:0.,yaw:0.,rotor_at:0.,flight:AirPatrol::default()});
            }
        }
    }
    fn open_sky(&self,x:i32,y:i32)->bool {
        x>=0 && y>=0 && (x as usize)<self.scene.width && (y as usize)<self.scene.height
            && self.scene.cells[y as usize*self.scene.width+x as usize].exterior && self.grid.tile_at(x,y)==0
    }
    // Run only when support is called. A full rotor span must clear the roof line.
    fn deploy_aircraft(&mut self,owner:usize,from:[f64;2],yaw:f64)->bool {
        let aim=[from[0]+yaw.cos()*8.,from[1]+yaw.sin()*8.];
        let mut best=None;let mut cost=f64::INFINITY;
        for y in 1..self.scene.height as i32-1 {
            for x in 1..self.scene.width as i32-1 {
                if !self.open_sky(x,y){continue;}
                let xy=[x as f64+0.5,y as f64+0.5];
                let rank=distance(xy,aim)+(6.-distance(xy,from)).max(0.)*3.;
                if rank>=cost || self.support.iter().any(|e|e.kind==2 && distance(e.xy,xy)<2.5){continue;}
                if (-1..=1).all(|j|(-1..=1).all(|i|self.open_sky(x+i,y+j))) {
                    best=Some(xy);cost=rank;
                }
            }
        }
        let Some(xy)=best else{return false};
        self.support.push(SupportEffect{owner,kind:2,pulses:AIR_PASSES,xy,due:self.seconds+1.4,
            hp:AIR_HP,z:2.85,yaw,rotor_at:self.seconds,flight:AirPatrol{last:self.seconds,..Default::default()}});
        true
    }
    pub fn hostile_air_bars(&self,seat:usize)->impl Iterator<Item=([f64;2],f64,f64)>+'_ {
        self.support.iter().filter(move |e|e.kind==2 && !self.air_allied(seat,e.owner))
            .map(|e|(e.xy,e.z+0.38,e.hp/AIR_HP))
    }
    fn use_support(&mut self, seat: usize) {
        if self.mode != Mode::Deathmatch || self.players[seat].hp <= 0. { return; }
        let Some(kind) = self.streaks[seat].ready() else { return; };
        if kind==1 {self.streaks[seat].cursor=Some(self.players[seat].xy);return;}
        if kind==2 && !self.deploy_aircraft(seat,self.players[seat].xy,self.players[seat].yaw){
            self.notice("Airspace busy. Support retained.".into());return;
        }
        self.streaks[seat].spent += 1;
        self.log_action(seat, "streak_used", SUPPORT_NAMES[kind].into());
        if kind == 0 {
            self.streaks[seat].scan_until = self.seconds + 12.;
            self.streaks[seat].scanned_at=self.seconds;self.streaks[seat].contacts.clear();
            self.players[seat].sound_flags |= 32;
        }
    }
    pub fn aircraft(&self)->impl Iterator<Item=(usize,[f64;2],f64,f64)>+'_{
        self.support.iter().filter(|e|e.kind==2).map(|e|(e.owner,e.xy,e.z,e.yaw))
    }
    pub fn air_light(&self,owner:usize,xy:[f64;2])->bool {
        self.support.iter().any(|e|e.owner==owner && e.xy==xy && e.flight.lock.is_some())
    }
    fn air_allied(&self,seat:usize,owner:usize)->bool{seat==owner || self.team_deathmatch && (owner&1)==seat}
    fn bot_air_credit(&mut self,i:usize){
        let e=&self.enemies[i];
        if self.mode!=Mode::Deathmatch || e.record[0]-e.air_credit_base!=i32::from(SUPPORT_THRESHOLDS[2]) {return;}
        let owner=self.players.len()+i;
        if self.deploy_aircraft(owner,e.xy,e.yaw) {
            self.log_action(owner,"streak_used",SUPPORT_NAMES[2].into());
        }
    }
    fn air_contact(&self,seat:usize,origin:[f64;2],dir:[f64;2],eye:f64,slope:f64,mut nearest:f64)->Option<(usize,f64)>{
        let mut hit=None;
        for(i,e)in self.support.iter().enumerate(){
            if e.kind!=2||self.air_allied(seat,e.owner){continue;}
            let (x,y)=(e.xy[0]-origin[0],e.xy[1]-origin[1]);let d=x*dir[0]+y*dir[1];
            if d>0. && d<nearest && (x*dir[1]-y*dir[0]).abs()<0.52 && (eye+slope*d-e.z).abs()<0.205 && clear(&self.grid,origin,e.xy) && (e.z<1. || self.sky_lane(origin,e.xy)){
                nearest=d;hit=Some((i,d));
            }
        }
        hit
    }
    fn damage_aircraft(&mut self,seat:usize,i:usize,amount:f64){
        self.support[i].hp-=amount;self.players[seat].hit_feedback[0]=0.18;
        if self.support[i].hp<=0.{
            let craft=self.support.remove(i);self.blasts.push_back((craft.xy,self.seconds,0.85));
            self.players[seat].sound_flags|=256;
            self.log_action(seat,"support_destroyed","Helicopter".into());
        }
    }
    // Check the canopy between endpoints as well as the target cell. The small
    // footprint closes diagonal seams where a point sample could skip an eave.
    fn sky_lane(&self,a:[f64;2],b:[f64;2])->bool {
        let steps=(distance(a,b)*10.).ceil().max(1.) as usize;
        (0..=steps).all(|i|{
            let t=i as f64/steps as f64;
            let x=a[0]+t*(b[0]-a[0]);let y=a[1]+t*(b[1]-a[1]);
            self.sky_box(x,y,0.06)
        })
    }
    fn sky_box(&self,x:f64,y:f64,pad:f64)->bool {
        ((y-pad).floor() as i32..=(y+pad).floor() as i32).all(|j|
            ((x-pad).floor() as i32..=(x+pad).floor() as i32).all(|i|self.open_sky(i,j)))
    }
    fn air_visible(&self,xy:[f64;2],target:Target)->Option<([f64;2],f64)>{
        let at=self.live_target(target)?;
        let d=distance(xy,at);
        (d<AIR_REACH && self.sky_lane(xy,at) && self.crew_segment(xy,at,false)).then_some((at,d))
    }
    fn patrol(&mut self,i:usize) {
        let e=&self.support[i];
        let dt=(self.seconds-e.flight.last).clamp(0.,0.1);
        let yaw=e.yaw+dt*if self.seconds<e.flight.turn_until {1.9}else{0.18};
        let at=[e.xy[0]+yaw.cos()*dt*1.12,e.xy[1]+yaw.sin()*dt*1.12];
        let can_move=self.sky_box(at[0],at[1],1.12) && !self.support.iter().enumerate()
            .any(|(j,k)|i!=j && k.kind==2 && distance(k.xy,at)<2.5);
        let e=&mut self.support[i];
        e.flight.last=self.seconds;
        e.yaw=yaw;
        if can_move {e.xy=at;} else if self.seconds>=e.flight.turn_until {e.flight.turn_until=self.seconds+1.1;}
        e.z=2.85+0.065*(self.seconds*2.4+e.owner as f64).sin();
        if e.flight.scanned || e.due-self.seconds>0.70 {return;}
        let (seat,xy)=(e.owner,e.xy);
        let pilot=if seat<self.players.len(){Target::Player(seat)}else{Target::Enemy(seat-self.players.len())};
        let lock=(0..self.players.len()).map(Target::Player).chain((0..self.enemies.len()).map(Target::Enemy))
            .filter(|&t|t!=pilot && !self.allies(pilot,t))
            .filter_map(|t|self.air_visible(xy,t).map(|(_,d)|(t,d)))
            .min_by(|a,b|a.1.total_cmp(&b.1)).map(|v|v.0);
        self.support[i].flight.scanned=true;
        self.support[i].flight.lock=lock;
    }
    fn tick_support(&mut self) {
        self.tick_scans();
        for i in (0..self.support.len()).rev() {
            if self.support[i].kind==2 {self.patrol(i);}
            let e = &mut self.support[i];
            if e.kind==2 && e.rotor_at<=self.seconds{
                let seat=if e.owner<self.players.len(){e.owner}else{0};self.players[seat].sound_flags|=1<<30;e.rotor_at=self.seconds+1.;
            }
            if e.due > self.seconds { continue; }
            let (seat, kind, xy) = (e.owner,e.kind,e.xy);
            let lock=e.flight.lock.take();
            e.flight.scanned=false;
            e.pulses -= 1;
            if e.pulses == 0 { self.support.remove(i); }
            else { self.support[i].due = self.seconds + if kind==2 {AIR_INTERVAL} else {1.5}; }
            let (radius, power) = if kind==1 {(3.8,140.)} else {(AIR_REACH,AIR_POWER)};
            // A dodged pass is spent. Never transfer damage to an unwarned bystander.
            if kind==2 {
                let Some((at,_))=lock.and_then(|t|self.air_visible(xy,t)) else {continue;};
                self.blasts.push_back((at,self.seconds,0.42));
            } else {self.blasts.push_back((xy,self.seconds,radius));}
            let listener=if seat<self.players.len(){seat}else{0};
            self.players[listener].sound_flags |= if kind==2 {1<<31}else{256};
            let pilot=if seat<self.players.len(){Target::Player(seat)}else{Target::Enemy(seat-self.players.len())};
            for target in (0..self.players.len()).filter(|&j| j != seat).map(Target::Player)
                .chain((0..self.enemies.len()).map(Target::Enemy)) {
                if kind==2 && lock!=Some(target) || target==pilot || self.allies(pilot,target) { continue; }
                if let Some(at) = self.live_target(target) {
                    let d = distance(xy,at);
                    if d < radius && (kind==2 || clear(&self.grid,xy,at)) {
                        let falloff=if kind==2 {0.44}else{0.65};
                        let dealt=power*(1.-falloff*d/radius);
                        if let Target::Enemy(i)=pilot{
                            if self.participant_hit(seat,target,dealt,Some(xy),false) {
                                self.elimination(seat,target);
                                self.log_action(seat,"kill",format!("{target:?}\t{}",SUPPORT_NAMES[kind]));
                                let e=&mut self.enemies[i];
                                e.record[0]+=1;
                                e.air_credit_base+=1;
                                e.record[2]+=100;
                                e.record[3]+=100;
                                e.career_elimination(None);
                            }
                        }else{self.strike_with_credit(seat,target,dealt,false,false,false);}
                    }
                }
            }
        }
    }
    fn log_action(&mut self, seat: usize, kind: &'static str, detail: String) {
        append_match_action(&mut self.actions,self.seconds,seat,kind,detail);
    }
    // Return a global slot. Split Search seats are opponents; never show the
    // other seat there. Survival prefers a human teammate, then a living ally.
    fn elimination(&mut self,attacker:usize,target:Target) {
        if self.mode!=Mode::Deathmatch {return;}
        let victim=match target{Target::Player(i)=>i,Target::Enemy(i)=>i+self.players.len()};
        if attacker==victim {return;}
        if self.feed.len()==6 {self.feed.pop_back();}
        self.feed.push_front((attacker,victim,self.seconds));
    }
    pub fn match_feed(&self)->[i32;18] {
        let mut out=[0;18];
        for (row,&(a,b,when)) in self.feed.iter().enumerate() {
            let age=self.seconds-when;
            if age>=5. {break;}
            out[3*row..3*row+3].copy_from_slice(&[a as i32+1,b as i32+1,(age*1000.) as i32]);
        }
        out
    }
    fn update_listeners(&mut self,dt:f64){
        self.listeners=[None;2];
        for (seat,p) in self.players.iter().enumerate(){
            self.watching[seat]=self.observer(seat);
            if p.hp>0. {self.listeners[seat]=Some(p.xy);self.spectator_yaw[seat]=None;continue;}
            let Some(slot)=self.watching[seat] else{self.spectator_yaw[seat]=None;continue};
            if let Some(peer)=self.players.get(slot) {
                self.listeners[seat]=Some(peer.xy);
                self.spectator_yaw[seat]=None;
                continue;
            }
            let e=&self.enemies[slot-self.players.len()];
            self.listeners[seat]=Some(e.xy);
            let heading=match self.spectator_yaw[seat] {
                Some((id,old)) if id==slot && e.crew && e.attack<0.18 =>
                    wrap(old+wrap(e.yaw-old)*(1.-(-14.*dt).exp())),
                _=>e.yaw
            };
            self.spectator_yaw[seat]=Some((slot,heading));
        }
    }
    fn spectator_target(&self, seat:usize, from:usize, reverse:bool) -> Option<usize> {
        let humans=self.players.len();
        let dm=self.mode==Mode::Deathmatch;
        if self.players.get(seat)?.hp>0. || self.finished || dm && self.search.is_none() {return None;}
        let count=humans+if dm {self.enemies.len()} else {self.crew_packs.len()};
        (1..=count).map(|step|(from+if reverse {count-step} else {step})%count).find(|&slot|{
            if let Some(p)=self.players.get(slot) {return !dm && p.hp>0.;}
            let i=slot-humans;
            self.enemies.get(i).is_some_and(|e|e.hp>0. && if dm {self.bot_team(i)==seat} else {e.crew})
        })
    }
    pub fn observer(&self, seat:usize) -> Option<usize> {
        let start=self.watching.get(seat)?.unwrap_or(0);
        // Start on the selected slot, advancing automatically if it went down.
        let count=self.players.len()+if self.mode==Mode::Deathmatch {self.enemies.len()} else {self.crew_packs.len()};
        self.spectator_target(seat,if start==0 {count.saturating_sub(1)} else {start-1},false)
    }

    pub fn observer_camera(&self,seat:usize)->Option<Player>{
        let slot=self.observer(seat)?;
        if let Some(p)=self.players.get(slot){
            let mut v=p.clone();
            v.third_person=false;
            return Some(v);
        }
        let i=slot-self.players.len();
        let e=&self.enemies[i];
        let mut camera=self.players[seat].clone();
        self.bot_pose(e).apply_camera(&mut camera);
        camera.hp=e.hp;
        [camera.kills,camera.deaths,camera.score,camera.points]=e.record;
        camera.inventory[e.weapon] = Ammo {owned:true, clip:e.clip, reserve:e.reserve};
        camera.upgrades[e.weapon] = e.mind.upgrade;
        camera.armor=e.mind.armor;
        camera.damage_flash=e.hurt;
        camera.contact_xp=0;
        camera.xp_notice=(0,0.);
        camera.upgrade_notice=None;
        camera.holiday_notice=0.;
        camera.hit_feedback=[0.;4];
        camera.quick=1.;
        camera.items=[0;3];
        camera.selected_item=0;
        camera.respawn=0.;
        camera.healed=0.;
        camera.buys=0;
        camera.headshots=0;
        camera.energy=0.;
        camera.energy_max=100.;
        if let Some(pack) = self.crew_packs.get(i) {
            camera.heal = pack.heal;
            camera.energy = pack.energy;
            camera.energy_max = pack.energy_max;
            camera.quick = pack.quick;
            camera.dots[e.weapon] = pack.dots[e.weapon];
        }
        if self.enemies[i].attack<0.18 && let Some((id,yaw))=self.spectator_yaw[seat] && id==slot {camera.yaw=yaw;}
        Some(camera)
    }
    fn bot_pose(&self,e:&Opponent)->ReplayActor {
        let (pose, reload) = e.reload_pose(self.seconds, &self.rules.weapons[e.weapon]);
        ReplayActor {
                life:e.record[1],timers:[(e.mind.reload_until-self.seconds).max(0.),self.rules.weapons[e.weapon].reload,e.mind.knife,0.],
                gun_motion:[(e.attack/0.18).clamp(0.,1.),0.,0.,0.,0.],bob:e.mind.travel,dot:false,
                action: [reload,e.melee_phase(),0.],
                stride: e.mind.stride,
                xy: e.xy,
                z: 0.,
                stance: 0,
                pose,
                yaw: e.yaw,
                pitch: e.mind.aim.pitch,
                hp: e.hp,
                weapon: e.weapon,
                ads: 0.,
                shot: e.attack,
                avatar: e.avatar(),
                skin: 0,
        }
    }
    fn sample_replay(&mut self) {
        let frame = self
            .players
            .iter()
            .map(|p| ReplayActor {
                life:p.deaths, timers:[p.reload,p.reload_length,p.knife,p.throw_anim],
                gun_motion:p.view_guns[p.weapon],bob:p.bob,dot:p.dots[p.weapon],
                action: p.action_phase(),
                stride: p.stride,
                xy: p.xy,
                z: p.z,
                stance: p.stance,
                pose: player_pose(
                    self.rules.weapons[p.weapon].art_group,
                    p.stance,
                    if self.rules.weapons[p.weapon].id == "bunker_pistol" {
                        p.skin
                    } else {
                        0
                    },
                    p.reload,
                    p.knife,
                    p.throw_anim,
                ),
                yaw: p.yaw,
                pitch: p.pitch,
                hp: p.hp,
                weapon: p.weapon,
                ads: p.ads,
                shot: p.fire_flash,
                avatar: p.character,
                skin: p.skin,
            })
            .chain(self.enemies.iter().map(|e|self.bot_pose(e)))
            .collect();
        self.history.push_back((self.seconds, frame));
        while self.history.len() > 40 {
            self.history.pop_front();
        }
    }
    fn save_replay(&mut self, victim: usize, killer: usize) {
        if self.mode == Mode::Deathmatch && !self.history.is_empty() {
            self.sample_replay();
            let Some(last)=self.history.back().and_then(|(_,f)|f.get(killer)) else{return};
            let mut frames: Vec<_>=self.history.iter().rev().take_while(|(t,f)|self.seconds-*t<=2.2 && f.get(killer).is_some_and(|a|a.life==last.life)).cloned().collect();
            frames.reverse();
            if frames.len()>=2 && self.seconds-frames[0].0>=0.08 {
                let a=&mut frames.last_mut().unwrap().1[killer];
                if a.timers[2]<=0. && a.timers[3]<=0. {a.shot=0.09;}
                self.replays[victim]=Some((killer,frames));
            }else{self.replays[victim]=None;}
        }
    }
    pub fn replay(&self, seat: usize) -> Option<(usize, ReplayFrame<'_>)> {
        if self.search.is_some() { return None; }
        let (killer, frames) = self.replays.get(seat)?.as_ref()?;
        let p = &self.players[seat];
        let end = frames.last()?.0;
        let t = frames.first()?.0 + (3. - p.respawn);
        if p.hp > 0. || t >= end + 0.2 || 3.-p.respawn>=2.5 {
            return None;
        }
        let index = frames
            .partition_point(|(time, _)| *time <= t)
            .saturating_sub(1);
        let (lo,a)=&frames[index];let (hi,b)=&frames[(index+1).min(frames.len()-1)];
        Some((*killer,ReplayFrame(a,b,if hi>lo{((t-lo)/(hi-lo)).clamp(0.,1.)}else{0.})))
    }
    pub fn deploy(
        &mut self,
        seat: usize,
        primary: i32,
        side: i32,
        perks: [i32; 4],
        xp: &[i32],
        dots: i32,
    ) {
        let p = &mut self.players[seat];
        for (i, w) in p.base_wxp.iter_mut().enumerate() {
            *w = xp.get(i).copied().unwrap_or(0);
            p.dots[i] = can_mount_red_dot(&self.rules.weapons[i].id) && *w >= crate::classes::DOT_XP && (dots & (1 << i)) != 0;
        }
        p.perks = perks;
        if primary >= 0
            && side >= 0
            && self
                .rules
                .weapons
                .get(primary as usize)
                .is_some_and(|w| !w.sidearm)
            && self
                .rules
                .weapons
                .get(side as usize)
                .is_some_and(|w| w.sidearm)
        {
            p.spawn_weapons = [primary as usize, side as usize];
            p.arm(&self.rules.weapons, Mode::Deathmatch);
        }
    }
    pub fn deploy_bot(&mut self, slot: usize, primary: usize, sidearm: usize, perks: [i32; 4], weapon_xp: [i32; WEAPON_CAP]) {
        if !self.rules.weapons.get(primary).is_some_and(|w| !w.sidearm)
            || !self.rules.weapons.get(sidearm).is_some_and(|w| w.sidearm) { return; }
        if let Some(e) = self.enemies.get_mut(slot).filter(|e| e.crew || self.mode == Mode::Deathmatch) {
            let w = &self.rules.weapons[primary];
            e.primary = primary;
            e.spawn_primary = primary;
            e.weapon = primary;
            e.clip = w.magazine;
            e.reserve = w.reserve.max(w.magazine * 3);
            e.sidearm = sidearm;
            e.side_clip = self.rules.weapons[sidearm].magazine;
            e.side_reserve = self.rules.weapons[sidearm].reserve;
            if let Some(pack) = self.crew_packs.get_mut(slot) {
                // An explicit class replaces, rather than supplements, the story kit.
                pack.spawn_weapons = [primary, sidearm];
                pack.arm(&self.rules.weapons, Mode::Deathmatch);
                e.side_reserve = pack.inventory[sidearm].reserve;
            }
            e.career = Some(BotCareer { perks, weapon_xp, earned: [0; WEAPON_CAP + 1] });
        }
    }
    pub fn new(
        scene: &'a Scene,
        rules: &'a Rules,
        mode: Mode,
        split: bool,
        bots: usize,
        selected: usize,
    ) -> Self {
        Self::seeded(scene, rules, mode, split, bots, selected, 0xa94c19b1, false)
    }
    pub fn seeded(
        scene: &'a Scene,
        rules: &'a Rules,
        mode: Mode,
        split: bool,
        bots: usize,
        selected: usize,
        seed: u32,
        holiday: bool,
    ) -> Self {
        let mut game = Self {
            totals: [CombatTotals::default(); 12],
            team_deathmatch: false,
            team_zones: None,
            tdm_posts: None,
            feed:VecDeque::with_capacity(6),
            spectator_yaw:[None;2],listeners:[None;2],
            watching:[None;2],
            search:None,
            search_action:None,
            actions: Vec::new(),
            shot_serial: 0,
            cues: VecDeque::new(),
            prop_hp: rules.props.iter().map(|p| p.max_hp).collect(),
            scenery_revision: 0,
            window_hp: rules.windows.iter().map(|w| w.initial).collect(),
            breach_hp: rules.breaches.iter().map(|b| b.initial).collect(),
            power: false,
            station_wait: vec![0.; rules.stations.len()],
            history: VecDeque::with_capacity(35),
            replay_clock: 0.,
            replays: [None, None],
            skill: 0,
            revives: true,
            bot_loot: true,
            crew_packs: Vec::new(),
            crew_routes: std::collections::HashMap::new(),
            routes: std::collections::HashMap::new(),
            loot: vec![],
            corpses: VecDeque::new(),
            fallen: VecDeque::with_capacity(32),
            blasts: VecDeque::new(),
            tracers:VecDeque::new(),
            impacts: VecDeque::new(),
            missiles: vec![],
            drops: vec![],
            scene,
            rules,
            grid: WallGrid::new(scene, mode == Mode::Deathmatch),
            players: vec![],
            enemies: vec![],
            mode,
            wave: 1,
            intermission: 0.,
            rush_until:0.,next_rush:0.,next_pack:0.,
            streaks: Default::default(),
            support: Vec::new(),
            hardpoint: None,
            seconds: 0.,
            finished: false,
            message: String::new(),
            message_time: 0.,
            doors_open: vec![mode == Mode::Deathmatch; scene.doors.len()],
            rooms: vec![mode == Mode::Deathmatch; scene.rooms.len()],
            spawn_left: 0,
            spawn_cooldown: 0.,
            spawn_turn: 0,
            spawn_used: vec![0;rules.spawns.len()],
            spawn_room_used: vec![0;scene.rooms.len()],
            spawn_rng: seed ^ 0x71a5b9cd,
            guard_voice_after: 0.,
            path: vec![],
            path_sources: vec![],
            path_timer: 0.,
            random: if seed == 0 { 0xa94c19b1 } else { seed },
        };
        game.rooms[rules.start_room] = true;
        for seat in 0..(if split { 2 } else { 1 }) {
            let mut spawn = scene.spawn;
            if mode == Mode::Deathmatch {
                let xy = game.safe_spawn();
                spawn[..2].copy_from_slice(&xy);
                spawn[2]=game.arena_spawn_facing(xy).unwrap_or(spawn[2]);
            } else if seat == 1 {
                spawn[..2].copy_from_slice(&game.second_player_spawn());
            }
            game.players
                .push(Player::new(spawn, &rules.weapons, mode, selected));
        }
        if mode == Mode::Deathmatch {
            for index in 0..bots.min(12 - game.players.len()) {
                let xy = game.safe_spawn();
                let primaries: Vec<_> = rules
                    .weapons
                    .iter()
                    .enumerate()
                    .filter(|(_, w)| !w.sidearm)
                    .map(|(i, _)| i)
                    .collect();
                let weapon = primaries
                    .get(index % primaries.len().max(1))
                    .copied()
                    .unwrap_or(0);
                let w = &rules.weapons[weapon];
                let (mixed_tier, holiday_rookie) = dm_tier(roll(&mut game.random), holiday);
                game.enemies.push(Opponent {
                    identity: index,
                    mind: BotMind::default(),
                    focus: None,
                    scan_wait: 0.,
                    reaction: 0.,
                    memory: 0.,
                    last_seen: xy,
                    mixed_tier,
                    holiday_rookie,
                    persona: Persona::for_slot(index),
                    primary: weapon,
                    spawn_primary: weapon,
                    sidearm: rules.weapons.iter().position(|w| w.sidearm).unwrap_or(0),
                    career: None,
                    patience: bot_habit(index, 17),
                    courage: bot_habit(index, 29),
                    lane: if bot_habit(index, 43) < 0.5 { -1. } else { 1. },
                    side_clip: rules
                        .weapons
                        .iter()
                        .find(|w| w.sidearm)
                        .map_or(0, |w| w.magazine),
                    side_reserve: rules
                        .weapons
                        .iter()
                        .find(|w| w.sidearm)
                        .map_or(0, |w| w.reserve),
                    revive: 0.,
                    yaw: 0.,
                    weapon,
                    clip: w.magazine,
                    reserve: w.reserve.max(w.magazine * 3),
                    air_credit_base:0,record: [0; 4],
                    regen_wait: 0.,
                    xy,
                    class: index % rules.enemies.len().max(1), // New DM-only maps have no enemy roster.
                    hp: 100.,
                    size: 0.93,
                    max_hp:100.,
                    attack: 0.,
                    hurt: 0.,
                    body_hit: CombatantHit::default(),
                    crew: false,
                    wait: 1. + index as f64 * 0.11,
                });
            }
        } else {
            if !scene.facades.is_empty() {
                for xy in [
                    [36.4, 37.2],
                    [18.4, 31.4],
                    [34.55, 50.5], // Open floor beside the original Quarter's wall tile.
                    [51.2, 22.4],
                    [68.2, 26.8],
                    [73.2, 45.4],
                    [15.8, 48.5],
                    [66.8, 8.0],
                    [40.2, 10.0],
                ] {
                    game.loot.push((xy, 11, f64::INFINITY));
                }
            }
            for index in 0..bots.min(3) {
                let xy = game.crew_spawn();
                game.crew_packs.push(Player::new(scene.spawn, &rules.weapons, mode, 0));
                let identity = bot_identity(mode, seed, index);
                game.enemies.push(Opponent {
                    identity,
                    mind: BotMind::default(),
                    focus: None,
                    scan_wait: 0.,
                    reaction: 0.,
                    memory: 0.,
                    last_seen: xy,
                    mixed_tier: bot_tier(roll(&mut game.random)),
                    holiday_rookie: false,
                    persona: Persona::for_slot(identity),
                    primary: 0,
                    spawn_primary: 0,
                    sidearm: 0,
                    career: None,
                    patience: bot_habit(identity, 17),
                    courage: bot_habit(identity, 29),
                    lane: if bot_habit(identity, 43) < 0.5 { -1. } else { 1. },
                    side_clip: 0,
                    side_reserve: 0,
                    revive: 0.,
                    yaw: 0.,
                    weapon: 0,
                    clip: rules.weapons[0].magazine,
                    reserve: rules.weapons[0].reserve,
                    air_credit_base:0,record: [0, 0, 0, 500],
                    regen_wait: 0.,
                    xy,
                    class: index % rules.enemies.len(),
                    hp: 100.,
                    size: 0.93,
                    max_hp:100.,
                    attack: 0.,
                    hurt: 0.,
                    body_hit: CombatantHit::default(),
                    crew: true,
                    wait: 1.2,
                });
            }
            game.begin_wave();
        }
        game
    }

    fn near_occupied(&self, xy: [f64; 2], radius: f64) -> bool {
        self.players
            .iter()
            .any(|p| p.hp > 0. && distance(p.xy, xy) < radius)
            || self
                .enemies
                .iter()
                .any(|p| p.hp > 0. && distance(p.xy, xy) < radius)
    }

    fn second_player_spawn(&self) -> [f64; 2] {
        let [x, y, yaw] = self.scene.spawn;
        let (s, c) = yaw.sin_cos();
        for offset in [0.55, -0.55, 0.85, -0.85, 1.15, -1.15] {
            let xy = [x - s * offset, y + c * offset];
            if !self.grid.blocks_radius(xy, 0.23)
                && self.ammo_case_entry(xy, [0.; 2], 0.25) == 1.
                && !self.near_occupied(xy, 0.48)
                && !self.rules.props.iter().enumerate().any(|(i, p)| {
                    let r = self.prop_radius(i);
                    r > 0. && distance(p.xy, xy) < r + 0.23
                })
            {
                return xy;
            }
        }
        self.nearby_spawn()
    }

    fn crew_spawn(&self) -> [f64; 2] {
        // Form up behind the starting shoulders, not in either player's sights.
        let [x, y, yaw] = self.scene.spawn;
        let (s, c) = yaw.sin_cos();
        for back in [0.85, 1.55, 0.35] {
            for side in [-0.65, 0.65, 0., -1.35, 1.35] {
                let xy = [x - c*back - s*side, y - s*back + c*side];
                if !self.grid.blocks_radius(xy, 0.23)
                    && !self.near_occupied(xy, 0.60)
                    && self.ammo_case_entry(xy, [0.; 2], 0.25) == 1.
                    && self.crew_segment([x, y], xy, true)
                {
                    return xy;
                }
            }
        }
        self.nearby_spawn()
    }

    fn nearby_spawn(&self) -> [f64; 2] {
        let [x, y, _] = self.scene.spawn;
        for [dx, dy] in [
            [0.7, 0.],
            [-0.7, 0.],
            [0., 0.7],
            [0., -0.7],
            [0.7, 0.7],
            [-0.7, -0.7],
        ] {
            let p = [x + dx, y + dy];
            if !self.grid.blocks_radius(p, 0.23)
                && !self.near_occupied(p, 0.48)
                && self.ammo_case_entry(p, [0.; 2], 0.25) == 1.
            {
                return p;
            }
        }
        [x, y]
    }

    fn spawn_clear(&self, xy: [f64; 2]) -> bool {
        !self.grid.blocks_radius(xy, 0.23) && self.ammo_case_entry(xy,[0.;2],0.23)==1.
            && !self.rules.props.iter().enumerate().any(|(i,p)| {
                let radius=self.prop_radius(i);
                radius>0. && distance(p.xy,xy)<radius+0.23
            })
    }

    fn safe_spawn(&self) -> [f64; 2] {
        let separation = |xy| {
            let active=self.players
                .iter()
                .filter(|p| p.hp > 0.)
                .map(|p| distance(p.xy, xy))
                .chain(
                    self.enemies
                        .iter()
                        .filter(|p| p.hp > 0.)
                        .map(|p| distance(p.xy, xy)),
                );
            if self.scene.arena_sky.is_none() {return active.fold(80.0, f64::min);}
            let (closest,exposed) = self.players.iter().filter(|p|p.hp>0.).map(|p|p.xy)
                .chain(self.enemies.iter().filter(|e|e.hp>0.).map(|e|e.xy))
                .fold((80_f64,0_usize), |(nearest,seen),at|
                    (nearest.min(distance(at,xy)),seen+usize::from(clear(&self.grid,xy,at))));
            let crowd=if closest<0.6 {900.} else {0.};
            closest.min(18.) - exposed as f64*8. - crowd
        };
        let solo=if self.team_deathmatch {&[][..]}else{&self.rules.solo_starts[..]};
        self.rules
            .arena
            .iter()
            .chain(solo.iter())
            .copied()
            .filter(|&p| self.spawn_clear(p))
            .max_by(|&a, &b| separation(a).total_cmp(&separation(b)))
            .unwrap_or([self.scene.spawn[0], self.scene.spawn[1]])
    }

    fn arena_spawn_facing(&self,xy:[f64;2])->Option<f64>{
        self.scene.arena_sky?;
        self.spawn_facing(xy)
    }

    fn spawn_facing(&self,xy:[f64;2])->Option<f64>{
        let ray=|angle:f64,limit:f64| self.grid.cast_wall(xy,[angle.cos(),angle.sin()])
            .map_or(limit,|hit|hit.distance.min(limit));
        let mut best=(f64::NEG_INFINITY,0.);
        for i in 0..16 {
            let angle=i as f64*PI/8.;
            let score=ray(angle,22.)+0.3*(ray(angle-0.33,9.)+ray(angle+0.33,9.));
            if score>best.0 {best=(score,angle);}
        }
        Some(best.1)
    }

    fn begin_wave(&mut self) {
        let (budget,opening,_)=wave_pacing(!self.scene.facades.is_empty(),self.wave,0.);
        self.spawn_left=budget;
        self.spawn_cooldown=opening;
        self.rush_until=0.;
        self.next_rush=self.seconds+(10.5-0.3*self.wave as f64).clamp(5.8,10.5);
        if self.wave>1 {
            let mags = if self.wave<=3 {2} else {1};
            let refill = |p: &mut Player| {
                for (a,w) in p.inventory.iter_mut().zip(&self.rules.weapons) {
                    if a.owned {a.reserve += w.magazine * mags;}
                }
            };
            self.players.iter_mut().for_each(refill);
            for (e, pack) in self.enemies.iter_mut().zip(&mut self.crew_packs) {
                pack.inventory[e.weapon].reserve = e.reserve;
                refill(pack);
                e.reserve = pack.inventory[e.weapon].reserve;
            }
        }
        self.notice(format!("Wave {}", self.wave));
        self.players[0].sound_flags |= 4;
    }

    fn notice(&mut self, message: String) {
        self.message = message;
        self.message_time = 2.6;
    }

    fn refresh_paths(&mut self) -> usize {
        self.path_sources.resize(self.players.len(), None);
        self.path.resize_with(self.players.len(), Vec::new);
        let mut rebuilt = 0;
        for (i, p) in self.players.iter().enumerate() {
            let tile = (p.hp > 0.).then_some((p.xy[0] as i32, p.xy[1] as i32));
            if tile != self.path_sources[i] {
                self.path_sources[i] = tile;
                self.path[i] = if tile.is_some() {
                    rebuilt += 1;
                    build_field(&self.grid, self.scene, p.xy)
                } else {
                    vec![]
                };
            } else if tile.is_none() {
                self.path[i].clear();
            }
        }
        rebuilt
    }

    fn wave_entrance(&mut self)->Option<(usize,[f64;2])> {
        // The same cached navigation fields drive both entrance selection and pursuit.
        // Refresh immediately after a door opens, even when neither seat has moved.
        self.refresh_paths();
        // When every human is spectating, a living teammate can still clear
        // the wave. Keep these routes separate from the seat-indexed cache.
        let mut crew = Vec::new();
        if !self.players.iter().any(|p| p.hp > 0.) {
            for e in self.enemies.iter().filter(|e| e.crew && e.hp > 0.) {
                crew.push((e.xy, e.yaw, build_field(&self.grid, self.scene, e.xy)));
            }
        }
        let mut best=None;
        let mut high=f64::NEG_INFINITY;
        for (i,&(xy,room)) in self.rules.spawns.iter().enumerate() {
            if !self.rooms[room] || self.grid.blocks_radius(xy,0.28) || self.near_occupied(xy,0.8){continue;}
            let cell=xy[1] as usize*self.scene.width+xy[0] as usize;
            let steps = self.path.iter().chain(crew.iter().map(|(_, _, field)| field))
                .filter_map(|f| f.get(cell)).copied().min().unwrap_or(u16::MAX);
            if steps==u16::MAX {continue;}
            let mut seen=false;let mut closest=f64::INFINITY;
            let humans = self.players.iter().filter(|p| p.hp > 0.).map(|p| (p.xy, p.yaw));
            for (at, yaw) in humans.chain(crew.iter().map(|&(at, yaw, _)| (at, yaw))) {
                closest=closest.min(distance(at,xy));
                let angle=(xy[1]-at[1]).atan2(xy[0]-at[0]);
                seen|=wrap(angle-yaw).abs()<=0.72 && clear(&self.grid,at,xy);
            }
            if closest<3. {continue;}
            // Prefer nearby routes without forcing all spawns onto the nearest door.
            let room_age=if self.spawn_room_used[room]==0{8}else{(self.spawn_turn-self.spawn_room_used[room]).min(8)};
            let age=if self.spawn_used[i]==0{8}else{(self.spawn_turn-self.spawn_used[i]).min(8)};
            let score=room_age as f64*1.45+age as f64*0.55+roll(&mut self.spawn_rng)*4.
                -((steps as f64-13.).max(0.)*0.37).min(25.)-if seen && closest<=6.{100.}else if seen{50.}else{0.};
            if score>high {high=score;best=Some((i,xy));}
        }
        best
    }

    fn wave_spawn(&mut self) {
        let Some((entrance,xy)) = self.wave_entrance() else {
            self.spawn_cooldown = 0.45;
            return;
        };
        let infected = !self.scene.facades.is_empty()
            && self.wave >= 5
            && (self.wave >= 20 || roll(&mut self.random) < (self.wave - 4) as f64 / 16.);
        let Some(class) = choose_enemy(&self.rules.enemies, self.wave, infected, !self.scene.facades.is_empty(), &mut self.random) else {
            self.spawn_cooldown = 0.45;
            return;
        };
        let data = &self.rules.enemies[class];
        self.spawn_turn+=1;
        self.spawn_used[entrance]=self.spawn_turn;
        self.spawn_room_used[self.rules.spawns[entrance].1]=self.spawn_turn;
        let red=data.key=="red_eye_stalker";
        let mind=BotMind {tactic:initial_tactic(&data.key,self.wave,roll(&mut self.random)),
            tactic_until:self.seconds+if red {2.+1.4*roll(&mut self.random)} else {0.35+1.1*roll(&mut self.random)},
            phase:roll(&mut self.random)*2.*PI,..BotMind::default()};
        self.enemies.push(Opponent {
            identity: 0,
            mind,
            focus: None,
            scan_wait: 0.,
            reaction: 0.,
            memory: 0.,
            last_seen: xy,
            mixed_tier: 0,
            holiday_rookie: false,
            persona: Persona::Duelist,
            primary: 0,
            spawn_primary: 0,
            sidearm: 0,
            career: None,
            patience: 0.,
            courage: 0.,
            lane: if roll(&mut self.random)<0.5 {-1.} else {1.},
            side_clip: 0,
            side_reserve: 0,
            revive: 0.,
            yaw: 0.,
            weapon: 0,
            clip: 0,
            reserve: 0,
            air_credit_base:0,record: [0; 4],
            regen_wait: 0.,
            xy,
            class,
            hp: data.health(self.wave),
            max_hp:data.health(self.wave),
            size: data.size,
            attack: 0.,
            hurt: 0.,
            body_hit: CombatantHit::default(),
            crew: false,
            wait: 0.,
        });
        if red {self.notice("Red-Eye Stalker".into());self.message_time=0.95;self.players[0].sound_flags|=1<<29;}
        self.spawn_left -= 1;
        self.spawn_cooldown = wave_pacing(!self.scene.facades.is_empty(),self.wave,roll(&mut self.random)).2;
    }

    #[cfg(windows)]
    pub(crate) fn cancel_pad_hold(&mut self) {
        if let [player] = self.players.as_mut_slice()
            && player.prev & SMART_USE != 0
        {
            player.hold_buy = None;
        }
    }

    pub(crate) fn cancel_wall_holds(&mut self) {
        // Losing focus or a pad isn't an intentional release to buy ammunition.
        for player in &mut self.players {
            player.hold_buy = None;
        }
    }

    pub fn step(&mut self, inputs: &[Input], dt: f64) {
        if self.finished {
            return;
        }
        let dt = dt.clamp(0., 0.05);
        if self.search.as_ref().is_some_and(|r|r.intermission>0.) {
            self.tick_search(dt);
            self.finished=self.search.as_ref().is_some_and(|r|r.complete());
            return;
        }
        self.seconds += dt;
        while self.tracers.front().is_some_and(|t|self.seconds-t.2>=0.09){self.tracers.pop_front();}
        while self.fallen.front().is_some_and(|b| self.seconds-b.born>8.) {self.fallen.pop_front();}
        while self
            .impacts
            .front()
            .is_some_and(|p| self.seconds - p.born >= 0.30)
        {
            self.impacts.pop_front();
        }
        while self
            .blasts
            .front()
            .is_some_and(|b| self.seconds - b.1 >= 0.55)
        {
            self.blasts.pop_front();
        }
        for i in 0..self.station_wait.len() {
            tick(&mut self.station_wait[i], dt);
            let station = &self.rules.stations[i];
            if station.kind == "trap" && self.station_wait[i] > 13. {
                let room=station.room;
                for j in 0..self.enemies.len() {
                    let e=&self.enemies[j];
                    if !e.crew && e.hp>0. && Some(self.scene.cells[e.xy[1] as usize*self.scene.width+e.xy[0] as usize].room)==room {
                        self.damage(Target::Enemy(j),48.*dt);
                    }
                }
            }
        }
        if self.mode == Mode::Deathmatch {
            self.replay_clock -= dt;
            if self.replay_clock <= 0. {
                self.sample_replay();
                self.replay_clock = 1./12.;
            }
        }
        for drop in &mut self.drops {
            drop.ttl -= dt;
        }
        self.drops.retain(|d| d.ttl > 0. && d.clip + d.reserve > 0);
        tick(&mut self.message_time, dt);
        for seat in 0..self.players.len() {
            self.control(seat, inputs.get(seat).copied().unwrap_or_default(), dt);
        }
        for item in &mut self.loot {
            item.2 -= dt;
        }
        self.loot.retain(|e| e.2 > 0.);
        for i in (0..self.loot.len()).rev() {
            let (pos, k, _) = self.loot[i];
            if let Some(seat) = self.players.iter().position(|p| {
                p.hp > 0. && (k!=1 || p.hp<100.) && (k!=2 || p.armor<200.)
                    && distance(p.xy, pos) < 0.55 && clear(&self.grid, p.xy, pos)
            }) {
                let p = &mut self.players[seat];
                match k {
                    0 | 9 => ammo_pickup(&mut p.inventory, &self.rules.weapons, k == 9),
                    1 => self.totals[seat].pickup(&mut p.hp),
                    2 => p.armor = (p.armor + 42.).min(200.),
                    3..=5 => p.items[k - 3] = (p.items[k - 3] + 1).min([4, 3, 2][k - 3]),
                    6..=8 => p.boosts[k - 6] = [18., 12., 14.][k - 6],
                    10 => {
                        for e in &mut self.enemies {
                            if !e.crew {
                                e.hp = 0.;
                            }
                        }
                    }
                    11 => {
                        p.energy_max = (p.energy_max + 15.).min(200.);
                        p.energy = (p.energy + 15.).min(p.energy_max);
                    }
                    _ => {}
                }
                p.sound_flags |= 32;
                self.loot.swap_remove(i);
                self.log_action(seat, "pickup", format!("{k}\t{:.3}\t{:.3}", pos[0], pos[1]));
                self.notice(
                    [
                        "Ammo",
                        "Health",
                        "Armor",
                        "Grenade",
                        "Molotov",
                        "Decoy",
                        "Double points",
                        "Insta kill",
                        "Speed boost",
                        "Max ammo",
                        "Nuke",
                        "Amulet shard",
                    ][k]
                        .into(),
                );
            }
        }
        for i in (0..self.missiles.len()).rev() {
            let m = &mut self.missiles[i];
            m.time -= dt;
            let mut igniting = false;
            if !m.active {
                for axis in 0..2 {
                    let mut next = m.xy;
                    next[axis] += m.velocity[axis] * dt;
                    if self.grid.blocks_radius(next, 0.08) {
                        if m.kind == 1 { m.time = 0.; break; }
                        m.velocity[axis] *= -0.45;
                    } else {
                        m.xy = next;
                    }
                }
                if m.time > 0. {
                    continue;
                }
                m.active = true;
                igniting = m.kind == 1;
                if m.kind != 0 { self.players[m.owner].sound_flags |= 1 << (21 + m.kind); }
                m.time = [0., 5.8, 8.][m.kind];
                m.pulse = 0.;
            }
            m.pulse -= dt;
            let (pos, k, owner) = (m.xy, m.kind, m.owner);
            if m.pulse <= 0. && k != 2 {
                m.pulse = 0.6;
                let range = [2.55, 1.85][k];
                let dmg = if k == 0 {150.} else if igniting {36.} else {36.*0.6};
                if k == 0 || igniting {
                    if k == 0 { self.players[owner].sound_flags |= 256; }
                    if self.blasts.len() >= 24 {
                        self.blasts.pop_front();
                    }
                    self.blasts.push_back((pos, self.seconds, if igniting {1.05} else {1.35}));
                }
                let affected: Vec<_> = self
                    .enemies
                    .iter()
                    .enumerate()
                    .filter(|(_, e)| {
                        e.hp > 0.
                            && !e.crew
                            && clear(&self.grid, pos, e.xy)
                            && distance(e.xy, pos) < range
                    })
                    .map(|(i, e)| {
                        (
                            Target::Enemy(i),
                            dmg * (1. - 0.6 * distance(pos, e.xy) / range),
                        )
                    })
                    .collect();
                for (t, amount) in affected {
                    self.strike(owner, t, amount, false, false);
                }
                if k == 0 {
                    for j in 0..self.rules.props.len() {
                        let p = &self.rules.props[j];
                        if self.prop_hp[j] > 0.
                            && p.blast[0] > 0.
                            && distance(pos, p.xy) < range * 0.7
                            && clear(&self.grid, pos, p.xy)
                        {
                            self.damage_prop(owner, j, dmg * 0.65);
                        }
                    }
                    for (i, w) in self.rules.windows.iter().enumerate() {
                        if distance(pos, w.xy) < range * 0.85 {
                            self.window_hp[i] = (self.window_hp[i] - dmg * 0.45).max(0.);
                        }
                    }
                }
                for j in 0..self.players.len() {
                    let p = &self.players[j];
                    if (j == owner || self.mode == Mode::Deathmatch)
                        && p.hp > 0.
                        && clear(&self.grid, pos, p.xy)
                        && distance(pos, p.xy) < range
                    {
                        let damage =
                            dmg * (1. - 0.6 * distance(pos, p.xy) / range) * (1. - p.perk(3));
                        if j == owner {
                            self.impact(Target::Player(j), damage,Some(pos),false);
                        } else {
                            self.strike(owner, Target::Player(j), damage, false, false);
                        }
                    }
                }
            }
            if self.missiles[i].time <= 0. {
                self.missiles.swap_remove(i);
            }
        }
        self.path_timer -= dt;
        if self.path_timer <= 0. {
            self.path_timer = 0.2;
            self.refresh_paths();
        }
        if self.mode != Mode::Deathmatch {
            let before = self.enemies.len();
            self.enemies.retain(|e| e.hp > 0. || e.crew || e.hurt > 0.);
            // A compacted index can identify a completely different opponent.
            if self.enemies.len() != before {
                for e in self.enemies.iter_mut().filter(|e| e.crew) {
                    e.focus = None;
                    e.scan_wait = 0.;
                    e.mind.flank = None;
                }
            }
            let active=self.enemies.iter().filter(|e|!e.crew&&e.hp>0.).count();
            let wave=self.wave as f64;
            if self.seconds>=self.next_pack {
                let center=self.players[0].xy;
                let mut pack:Vec<_>=self.enemies.iter().enumerate().filter(|(_,e)|!e.crew && e.hp>0.)
                    .map(|(i,e)|(i,(e.xy[0]-center[0]).powi(2)+(e.xy[1]-center[1]).powi(2))).collect();
                pack.sort_unstable_by(|a,b|a.1.total_cmp(&b.1).then(a.0.cmp(&b.0)));
                for (rank,&(i,_)) in pack.iter().enumerate() {self.enemies[i].mind.pressure=(active-rank) as f64/active.max(3) as f64;}
                self.next_pack=self.seconds+if self.rush_until>self.seconds {0.7} else {(1.45-(wave-2.).max(0.)*0.04).clamp(0.85,1.45)};
            }
            let cap=(5.+wave*1.15+(wave-10.).max(0.)*0.25).clamp(6.,32.).round_ties_even() as usize;
            if self.wave>=5 && self.spawn_left>0 && active>=(6+(wave*0.38) as usize).min(12) && self.seconds>=self.next_rush {
                self.rush_until=self.seconds+(1.9+wave*0.12+active as f64*0.04).clamp(2.3,5.1);
                self.next_rush=self.seconds+(15.-wave*0.38).clamp(6.6,14.)+0.8+1.6*roll(&mut self.random);
                self.notice("Horde rush".into());self.message_time=0.85;self.players[0].sound_flags|=1<<29;
            }
            if self.spawn_left > 0 && active < cap
            {
                self.spawn_cooldown -= dt;
                if self.spawn_cooldown <= 0. {
                    self.wave_spawn();
                }
            } else if self.spawn_left == 0 && self.enemies.iter().all(|e| e.crew || e.hp <= 0.) {
                if self.intermission == 0. {
                    self.intermission = 5.;
                    let award=220+35*self.wave as i32;
                    for (i, p) in self.players.iter_mut().enumerate() {
                        p.score+=award;p.points+=award;
                        if p.hp > 0. { self.totals[i].cleared += 1; }
                    }
                    for (i, ally) in self.enemies.iter_mut().enumerate().filter(|(_,e)|e.crew && e.hp>0.) {
                        self.totals[self.players.len()+i].cleared += 1;
                        ally.record[2]+=award;
                        ally.record[3]+=award;
                    }
                    self.players[0].sound_flags |= 1 << 24;
                    self.notice(format!("Wave {} cleared", self.wave));
                }
                self.intermission = (self.intermission - dt).max(0.);
                if self.intermission == 0. {
                    self.wave += 1;
                    for seat in 0..self.players.len() {
                        if self.players[seat].hp <= 0. {
                            self.players[seat].xy = self.nearby_spawn();
                            self.players[seat].hp = 100.;
                        }
                    }
                    // Only downed teammates return. A living bot cannot heal for free.
                    for index in 0..self.enemies.len() {
                        if self.enemies[index].crew && self.enemies[index].hp<=0. {
                            let at=self.crew_spawn();
                            let e=&mut self.enemies[index];
                            e.xy=at;
                            e.hp=100.;
                            e.revive=0.;
                            e.focus=None;
                            e.scan_wait=0.;
                            e.memory=0.;
                            e.mind=BotMind {heard:self.shot_serial,..Default::default()};
                            let pack = &mut self.crew_packs[index];
                            e.mind.upgrade = pack.upgrades[e.weapon];
                            pack.hold_buy = None;
                            pack.heal = 0.;
                        }
                    }
                    self.begin_wave();
                }
            }
        }
        self.update_listeners(dt);
        for index in 0..self.enemies.len() {
            let before=self.enemies[index].mind.reload_until;
            self.update_opponent(index, dt);
            if before<=self.seconds && self.enemies[index].mind.reload_until>self.seconds &&
                self.spectator_yaw.iter().flatten().any(|(id,_)|*id==index+self.players.len()) {
                self.players[0].sound_flags|=2;
            }
        }
        self.tick_support();
        self.tick_hardpoint(dt);
        self.tick_search(dt);
        self.finished = if let Some(r)=&self.search {
            r.complete()
        } else if let Some(h)=&self.hardpoint {
            self.seconds>=600. || h.finished()
        } else if self.mode == Mode::Deathmatch && self.team_deathmatch {
            self.seconds >= 600. || self.team_score().into_iter().any(|kills| kills>=100)
        } else if self.mode == Mode::Deathmatch {
            self.seconds >= 600.
                || self.players.iter().any(|p| p.kills >= 30)
                || self.enemies.iter().any(|e| e.record[0] >= 30)
        } else {
            self.players.iter().all(|p| p.hp <= 0.)
                && !self.enemies.iter().any(|e| e.crew && e.hp > 0.)
        };
    }

    // Sweep the player's full footprint; the one authored obstacle being vaulted is the
    // only solid excluded. Recheck the route during motion in case another actor enters.
    fn vault_path_clear(&self, seat: usize, via: usize, from: [f64; 2], to: [f64; 2]) -> bool {
        let d = [to[0]-from[0], to[1]-from[1]];
        let r = 0.22;
        for y in (from[1].min(to[1])-r).floor() as i32..=(from[1].max(to[1])+r).floor() as i32 {
            for x in (from[0].min(to[0])-r).floor() as i32..=(from[0].max(to[0])+r).floor() as i32 {
                if self.grid.tile_at(x,y)>0 && swept_box(from,d,[x as f64-r,y as f64-r],[x as f64+1.+r,y as f64+1.+r])<1. {
                    return false;
                }
            }
        }
        self.ammo_case_entry(from,d,r)>=1.
            && !self.rules.props.iter().enumerate().any(|(i,p)| i!=via && self.prop_radius(i)>0.
                && swept_circle(from,d,p.xy,self.prop_radius(i)+0.19)<1.)
            && !self.players.iter().enumerate().any(|(i,p)| i!=seat && p.hp>0. && swept_circle(from,d,p.xy,0.42)<1.)
            && !self.enemies.iter().any(|e| e.hp>0. && swept_circle(from,d,e.xy,0.36)<1.)
    }

    fn vault_target(&self, seat: usize, yaw: f64) -> Option<Vault> {
        let p=&self.players[seat]; let (s,c)=yaw.sin_cos();
        self.rules.props.iter().enumerate().filter_map(|(i,prop)| {
            if !prop.jumpable || prop.radius<=0. || self.prop_broken(i) || prop.room.is_some_and(|r| !self.rooms[r]) { return None; }
            let dist=distance(p.xy,prop.xy);
            if dist>1.18+prop.radius*0.35 || (prop.xy[0]-p.xy[0])*c+(prop.xy[1]-p.xy[1])*s<0.2*dist.max(0.001) {return None;}
            let length=(prop.radius+0.56).max(0.86);
            let to=[prop.xy[0]+c*length,prop.xy[1]+s*length];
            self.vault_path_clear(seat,i,p.xy,to).then_some((dist,Vault{from:p.xy,to,via:i,elapsed:0.}))
        }).min_by(|a,b|a.0.total_cmp(&b.0)).map(|(_,v)|v)
    }

    fn control(&mut self, seat: usize, mut input: Input, dt: f64) {
        // Resolve X on the press, not from a toast or again when moving past a wall buy.
        if input.buttons & SMART_USE != 0 {
            if self.players[seat].prev & SMART_USE == 0 {
                self.players[seat].smart_action =
                    if self.players[seat].hp <= 0. || self.interaction(seat).is_some() {
                        USE
                    } else {
                        RELOAD
                    };
            }
            input.buttons |= self.players[seat].smart_action;
        }
        let held=input.buttons;
        let sustain_sprint=self.players[seat].sprinting;
        self.players[seat].sprinting=false;
        let mut new_press = held & !self.players[seat].prev;
        if self.players[seat].hp<=0. && let Some(current)=self.observer(seat) {
            if new_press & (FIRE | USE | JUMP) != 0 {
                let next=self.spectator_target(seat,current,new_press & FIRE == 0);
                self.watching[seat]=next;
                if next!=Some(current) {self.spectator_yaw[seat]=None;}
            }
            // Never deploy support or manipulate a living teammate's inventory.
            self.players[seat].prev=held;
            self.players[seat].finger_weapon=None;
            self.players[seat].hold_buy=None;
            self.players[seat].damage_flash=0.;
            self.players[seat].hit_feedback=[0.;4];
            self.players[seat].fire_flash=0.;
            return;
        }
        let marking=self.support_cursor(seat);
        if let Some(at)=marking {
            if new_press & (CROUCH|STANCE|ADS)!=0 {self.streaks[seat].cursor=None;}
            else {self.mark_airstrike(seat,[at[0]+input.strafe*dt*18.,at[1]-input.forward*dt*18.],new_press&(JUMP|USE|FIRE|SUPPORT)!=0);}
        } else if new_press & SUPPORT != 0 { self.use_support(seat); }
        if marking.is_some() || self.support_cursor(seat).is_some(){input=Input::default();new_press=0;}
        let actions = new_press & !(FIRE | USE | SUPPORT | TOUCH_REPEAT);
        if actions != 0 && self.players[seat].hp > 0. {
            self.log_action(seat, "control", actions.to_string());
        }
        let n = self.players.len();
        let previous=&self.players[seat];
        let vault_start=if new_press & JUMP != 0 && previous.hp>0. && previous.vault_cooldown<=0.
            && previous.slide_left<=0. && previous.stance!=2 && previous.z<=0.03 && previous.stamina>=12. {
            self.vault_target(seat,previous.yaw+input.look)
        }else{None};
        let vault_motion=vault_start.or(previous.vault).and_then(|mut v|{
            v.elapsed=(v.elapsed+dt).min(0.34);
            let t=v.elapsed/0.34;
            let blend=if t<0.5{2.*t*t}else{1.-2.*(1.-t)*(1.-t)};
            let next=[v.from[0]+(v.to[0]-v.from[0])*blend,v.from[1]+(v.to[1]-v.from[1])*blend];
            self.vault_path_clear(seat,v.via,previous.xy,next).then_some((v,next))
        });
        let p = &mut self.players[seat];
        p.prev = held;
        if input.buttons & TOUCH_REPEAT==0 || p.hp<=0. {p.finger_weapon=None;}
        else if new_press & FIRE!=0 {p.finger_weapon=Some(p.weapon);}
        tick(&mut p.holiday_notice, dt);
        for t in &mut p.boosts {
            tick(t, dt);
        }
        tick(&mut p.throw_anim, dt);
        if p.pending_frag && p.hp>0. && p.throw_anim<=0.46*(1.-0.46) {
            p.pending_frag=false;
            p.sound_flags|=1<<19;
            self.missiles.push(Missile{xy:p.xy,kind:0,owner:seat,velocity:[8.4*p.yaw.cos(),8.4*p.yaw.sin()],time:0.95,pulse:0.,active:false});
            append_match_action(&mut self.actions,self.seconds,seat,"throw","grenade".into());
        }
        for (pose,w) in p.view_guns.iter_mut().zip(&self.rules.weapons){
            tick(&mut pose[1],dt);
            tick(&mut pose[4],dt*3.2);
            let hold=if pose[1]>0. {0.38}else{1.};
            tick(&mut pose[0],dt*w.presentation[2]*hold);
            pose[2]*=1.-(dt*w.presentation[3]*hold).min(1.);
            pose[3]*=1.-(dt*w.presentation[3]*hold*0.84).min(1.);
        }
        for t in &mut p.hit_feedback { tick(t, dt); }
        tick(&mut p.fire_flash, dt);
        tick(&mut p.damage_flash, dt);
        if p.hp <= 0. {
            if self.mode == Mode::Deathmatch {
                if new_press & (USE | FIRE) != 0 {
                    self.replays[seat] = None;
                }
                tick(&mut p.respawn, dt);
                if p.respawn == 0. && self.search.is_none() {
                    let spawn = self.safe_spawn();
                    let facing = self.arena_spawn_facing(spawn);
                    let p = &mut self.players[seat];
                    p.xy = spawn;
                    if let Some(yaw)=facing {p.yaw=yaw;}
                    p.hp = 100.;
                    p.items = [1, 0, 0];
                    p.selected_item = 0;
                    p.armor = 0.;
                    p.arm(&self.rules.weapons, self.mode);
                }
            }
            return;
        }
        p.yaw = wrap(p.yaw + input.look);
        if new_press & VIEW != 0 {
            p.third_person = !p.third_person;
            p.ads = 0.;
        }
        p.pitch = (p.pitch + input.pitch).clamp(-0.27, 0.27);
        if p.recovery[2] > 0. {
            tick(&mut p.recovery[2],dt);
        } else {
            let t = 1. - (-dt*p.recovery[3]).exp();
            p.pitch = (p.pitch-p.recovery[0]*t).clamp(-0.27,0.27);
            p.yaw = wrap(p.yaw-p.recovery[1]*t);
            p.recovery[0] *= 1.-t;
            p.recovery[1] *= 1.-t;
        }
        tick(&mut p.vault_cooldown,dt);
        let lean_dir=((input.buttons&LEAN_RIGHT!=0) as i32-(input.buttons&LEAN_LEFT!=0) as i32) as f64;
        p.lean+=(lean_dir-p.lean)*(dt*12.).min(1.);
        if vault_start.is_some() {
            p.vault_cooldown=0.65;p.stamina-=12.;p.ads=0.;p.stance=0;p.velocity=[0.;2];p.vz=0.;p.z=0.;
        }
        if let Some((v,next))=vault_motion {
            p.xy=next;p.vault=(v.elapsed<0.34).then_some(v);
        }else if let Some(v)=p.vault.take() {
            // Never strand a player inside the obstacle if a moving peer blocks the far side.
            if distance(p.xy,self.rules.props[v.via].xy)<self.rules.props[v.via].radius+0.19 {
                p.xy=v.from;
            }
        }
        let vaulting=vault_motion.is_some();
        tick(&mut p.slide_cooldown, dt);
        let (sin, cos) = p.yaw.sin_cos();
        let wish = [cos * input.forward - sin * input.strafe, sin * input.forward + cos * input.strafe];
        let entry_speed = p.velocity[0].hypot(p.velocity[1]);
        if !vaulting && new_press & SLIDE != 0 && p.slide_cooldown <= 0. && p.reload <= 0. && p.z <= 0.03
            && p.stamina >= 18. && (entry_speed >= 3.2 || (input.buttons & RUN != 0 && input.forward > 0.35))
        {
            let dir = if entry_speed > 0.15 { p.velocity } else { wish };
            let length = dir[0].hypot(dir[1]).max(0.001);
            p.velocity = dir.map(|v| v * 6.4125 / length);
            p.slide_left = 0.44;
            p.slide_cooldown = 0.85;
            p.stamina -= 18.;
            p.ads = 0.;
            p.stance = 0;
        }
        let sliding = p.slide_left > 0.;
        if !vaulting && !sliding && p.z == 0. {
            if new_press & STANCE != 0 {
                p.stance = (p.stance + 1) % 3;
            } else if new_press & CROUCH != 0 {
                p.stance = if p.stance == 1 { 0 } else { 1 };
            } else if new_press & PRONE != 0 {
                p.stance = if p.stance == 2 { 0 } else { 2 };
            }
            if new_press & JUMP != 0 && p.stamina >= 8. {
                if p.stance != 0 {
                    p.stance -= 1;
                } else {
                    p.vz = 2.2;
                    p.z = 0.02;
                    p.stamina -= 8.;
                }
            }
        }
        if p.z > 0. || p.vz > 0. {
            p.vz -= 6.4 * dt;
            p.z = (p.z + p.vz * dt).max(0.);
            if p.z == 0. {
                p.vz = 0.;
            }
        }
        let moving=input.forward.hypot(input.strafe)>0.001;
        // Match desktop: recover enough stamina for a useful run, then
        // sustain the sprint until exhausted. Don't pulse ADS/reload at 2%.
        let intent=!vaulting && !sliding && input.buttons & RUN!=0 && input.forward>0.1
            && p.stamina>if sustain_sprint {2.} else {18.};
        if intent {p.stance=0;}
        let sprinting=intent && p.heal<=0. && p.z<0.08 && p.stance==0;
        p.sprinting=sprinting;
        let fire_cancel=new_press & FIRE!=0 && p.inventory[p.weapon].clip>0;
        if p.reload>0. && (sprinting || fire_cancel) {
            p.reload=0.;p.reload_length=0.;p.reload_committed=false;
            append_match_action(&mut self.actions,self.seconds,seat,"reload_cancelled",
                format!("{}\t{}",self.rules.weapons[p.weapon].id,if sprinting{"sprint"}else{"fire"}));
        }
        let aiming = !sprinting && !vaulting && !sliding && input.buttons & ADS != 0 && p.reload <= 0.;
        p.ads = if aiming {(p.ads+dt*9.5).min(1.)} else {(p.ads-dt*12.).max(0.)};
        p.stamina=(p.stamina+dt*if vaulting {0.} else if sliding {8.} else if sprinting {-32.*(1.-p.perk(2))} else if moving {18.} else {24.}).clamp(0.,100.);
        let old = p.xy;
        p.sprint_pose=(p.sprint_pose+dt*if sprinting{10.}else{-14.}).clamp(0.,1.);
        let gait=p.sprint_pose*p.sprint_pose*(3.-2.*p.sprint_pose);
        let scale = dt
            * (2.85+1.60*gait)
            * [1., 0.62, 0.34][p.stance as usize] * (1.-0.42*p.ads)
            * if p.boosts[2] > 0. { 1.12 } else { 1. }
            / input.forward.hypot(input.strafe).max(1.);
        let desired=if vaulting {[0.;2]} else if sliding {[p.velocity[0]*dt,p.velocity[1]*dt]} else {[wish[0]*scale,wish[1]*scale]};
        let grid = &self.grid;
        let enemy = &self.enemies;
        let new = move_xy(grid, old, desired, 0.22, |xy| {
            (0..n).any(|i| {
                i != seat && self.players[i].hp > 0. && distance(self.players[i].xy, xy) < 0.42
            }) || enemy.iter().any(|e| e.hp > 0. && distance(e.xy, xy) < 0.36)
                || (self.ammo_case_entry(xy, [0.; 2], 0.19) < 1.
                    && self.ammo_case_entry(old, [0.; 2], 0.19) == 1.)
                || self.rules.props.iter().enumerate().any(|(i, p)| {
                    let radius = self.prop_radius(i);
                    radius > 0.
                        && distance(p.xy, xy) < radius + 0.19
                        && distance(p.xy, xy) < distance(p.xy, old)
                })
        });
        let p = &mut self.players[seat];
        if sliding{
            tick(&mut p.slide_left,dt);
            let mut drag=(1.-dt*4.6).max(0.);
            if distance(old,new)<0.001{p.slide_left=p.slide_left.min(0.08);drag*=0.25;}
            for v in &mut p.velocity{*v*=drag;}
        }else if dt>0.{p.velocity=[(new[0]-old[0])/dt,(new[1]-old[1])/dt];}
        p.stride = advance_stride(&mut p.travel, distance(new, old), dt);
        if moving && !vaulting && !sliding {p.bob+=distance(old,new)*if sprinting{7.}else{5.};}
        p.xy = new;
        tick(&mut p.regen_wait, dt);
        if self.mode == Mode::Deathmatch && self.search.is_none() && p.regen_wait <= 0. {
            p.hp = (p.hp + dt * 7.).min(100.);
        }
        tick(&mut p.knife, dt);
        tick(&mut p.melee_wait, dt);
        if new_press & HEAL != 0
            && self.mode != Mode::Deathmatch
            && !self.scene.facades.is_empty()
            && p.hp < 99.5
            && p.energy > 0.
            && p.heal == 0.
        {
            p.hold_buy = None;
            p.heal = 3.25;
            self.totals[seat].heals += 1;
            append_match_action(&mut self.actions,self.seconds,seat,"heal_started","amulet".into());
            p.reload = 0.;
            p.ads = 0.;
            p.sound_flags |= 32;
        }
        if p.heal > 0. {
            let restored = crew::channel_amulet(&mut p.hp, &mut p.energy, &mut p.heal, dt);
            p.healed += restored;
            self.totals[seat].restored += restored;
            return;
        }
        p.energy = (p.energy + 8.5 * dt).min(p.energy_max);
        if new_press & CYCLE_ITEM != 0 {
            p.selected_item = (p.selected_item + 1) % p.items.len();
        }
        if new_press & THROW != 0 && p.throw_anim <= 0. {
            let k = p.selected_item;
            if p.items[k] > 0 {
                p.hold_buy = None;
                p.items[k] -= 1;
                if k==0 && self.scene.facades.is_empty() {
                    p.pending_frag=true;p.throw_anim=0.46;p.reload=0.;p.ads=0.;
                    return;
                }
                p.sound_flags |= 1 << (19 + k);
                append_match_action(&mut self.actions,self.seconds,seat,"throw",["grenade","molotov","decoy"][k].into());
                self.missiles.push(Missile {
                    xy: p.xy,
                    kind: k,
                    owner: seat,
                    velocity: [
                        p.yaw.cos() * [8.4, 7.2, 6.6][k],
                        p.yaw.sin() * [8.4, 7.2, 6.6][k],
                    ],
                    // Ground contact from the Windows bottle arc (z=.30, vz=1.2, g=4.2).
                    time: [0.95, 0.76, 0.36][k],
                    pulse: 0.,
                    active: false,
                });
                return;
            }
        }
        if p.throw_anim > 0. {
            return;
        }
        if new_press & MELEE != 0 && p.melee_wait == 0. {
            p.hold_buy = None;
            p.knife = KNIFE_TIME;
            p.melee_wait = KNIFE_RECOVERY;
            p.reload = 0.;
            p.ads = 0.;
            p.sound_flags |= 16;
            append_match_action(&mut self.actions,self.seconds,seat,"melee",self.rules.weapons[p.weapon].id.clone());
            let (origin, yaw) = (p.xy, p.yaw);
            let mut closest = KNIFE_REACH;
            let mut target = None;
            let mut consider = |other, id| {
                let d = distance(origin, other);
                if d < closest
                    && wrap((other[1] - origin[1]).atan2(other[0] - origin[0]) - yaw).abs() < 0.82
                    && clear(&self.grid, origin, other)
                {
                    closest = d;
                    target = Some(id);
                }
            };
            for (i, e) in self
                .enemies
                .iter()
                .enumerate()
                .filter(|(_, e)| e.hp > 0. && !e.crew)
            {
                consider(e.xy, Target::Enemy(i));
            }
            if self.mode == Mode::Deathmatch {
                for (i, p) in self
                    .players
                    .iter()
                    .enumerate()
                    .filter(|(i, p)| *i != seat && p.hp > 0.)
                {
                    consider(p.xy, Target::Player(i));
                }
            }
            if let Some(t) = target {
                self.strike(seat, t, KNIFE_DAMAGE, false, false);
            }
            return;
        }
        if p.knife > 0. {
            return;
        }
        tick(&mut p.fire_delay, dt);
        if p.reload > 0. {
            tick(&mut p.reload, dt);
            if !p.reload_committed && 1.-p.reload/p.reload_length >= self.rules.weapons[p.weapon].reload_commit {
                let magazine = self.rules.weapons[p.weapon].magazine;
                let ammo = &mut p.inventory[p.weapon];
                let load = (magazine - ammo.clip).min(ammo.reserve);
                ammo.clip += load;
                ammo.reserve -= load;
                p.reload_committed = true;
                if load > 0 {
                    append_match_action(&mut self.actions,self.seconds,seat,"reload_committed",format!("{}\t{load}",self.rules.weapons[p.weapon].id));
                }
            }
        }
        let old_weapon = p.weapon;
        let slots = (new_press / SLOT_ONE) & 63;
        // A direct wheel pick carries a numeric index, not six shortcut flags.
        if new_press & WHEEL_SELECT != 0 || slots != 0 {
            let index = if held & WHEEL_SELECT != 0 { ((held/SLOT_ONE)&63) as usize }
                        else {slots.trailing_zeros() as usize};
            if index != p.weapon && p.inventory.get(index).is_some_and(|a| a.owned) {
                p.weapon = index;
                p.reload = 0.;
                p.fire_delay = p.fire_delay.max(0.12);
            }
        } else if new_press & SWITCH != 0 {
            if let Some(index) = (1..p.inventory.len())
                .map(|offset| (p.weapon + offset) % p.inventory.len())
                .find(|&i| p.inventory[i].owned)
            {
                p.weapon = index;
                p.reload = 0.;
                p.fire_delay = p.fire_delay.max(0.12);
            }
        }
        if p.weapon != old_weapon {
            append_match_action(&mut self.actions,self.seconds,seat,"weapon_switched",self.rules.weapons[p.weapon].id.clone());
        }
        let buy = self.wall_offer(seat);
        let p = &mut self.players[seat];
        if let Some((target, mut time)) = p.hold_buy {
            if buy != Some(target) {
                p.hold_buy = None;
            } else if input.buttons & USE == 0 {
                p.hold_buy = None;
                if time < 2. {
                    self.interact(seat);
                }
            } else {
                let old = time;
                time += dt;
                p.hold_buy = Some((target, time));
                if old < 2. && time >= 2. && p.upgrades[target] < 10 {
                    self.checkout(seat, Offer::Upgrade(target));
                }
            }
        } else if new_press & USE != 0 {
            if let Some(w) = buy.filter(|&i| p.inventory[i].owned) {
                p.hold_buy = Some((w, 0.));
            } else {
                self.interact(seat);
            }
        }
        if new_press & SIGHT != 0 && self.mode != Mode::Deathmatch {
            if let Some(i) = self.wall_offer(seat) {
                self.checkout(seat, Offer::Sight(i));
            }
        }
        if new_press & RELOAD != 0 && !sprinting {
            self.reload(seat);
        }
        if input.buttons & FIRE != 0 {
            let finger=input.buttons & TOUCH_REPEAT!=0;
            let p=&mut self.players[seat];
            if finger && p.finger_weapon!=Some(p.weapon) {
                p.finger_weapon=None;
                return;
            }
            // Repeat only the firing request, never the edge for skipping,
            // cancelling reloads or confirming a support action.
            self.shoot(seat, new_press & FIRE != 0 || finger);
        }
    }

    fn reload(&mut self, seat: usize) {
        let p = &mut self.players[seat];
        let w = &self.rules.weapons[p.weapon];
        let ammo = &p.inventory[p.weapon];
        if p.reload == 0. && ammo.clip < w.magazine && ammo.reserve > 0 {
            let name=w.id.clone();
            let speed = if p.boosts[2] > 0. {0.58} else {1.};
            p.reload = w.reload * (p.quick*speed*(1.-p.perk(0))).clamp(0.42,1.);
            p.reload_committed = false;
            p.reload_length = p.reload;
            p.sound_flags |= 2;
            self.log_action(seat, "reload", name);
        }
    }

    pub fn interaction(&self, seat: usize) -> Option<String> {
        self.interaction_hint(seat).map(|(text, _)| text)
    }

    // A station can report its cooldown even though there's no purchase available.
    pub fn interaction_hint(&self, seat: usize) -> Option<(String, bool)> {
        let mut available = true;
        self.interaction_text(seat, &mut available).map(|text| (text, available))
    }

    fn interaction_text(&self, seat: usize, available: &mut bool) -> Option<String> {
        if self.mode == Mode::Deathmatch {
            if let Some(r)=&self.search {
                let p=&self.players[seat];
                if self.can_take(seat) {
                    return Some(if r.priority()>0. {format!("Pick up bomb | First pick {}s",r.priority().ceil() as i32)}
                        else {"Pick up bomb".into()});
                }
                if p.hp>0. && let Some(site)=r.nearest(p.xy).filter(|&site|r.allowed(seat,seat,site) && clear(&self.grid,p.xy,r.sites[site])) {
                    let armed=r.armed.is_some();
                    if r.actor==Some(seat) {
                        return Some(format!("{} {}%",if armed{"Defusing"}else{"Planting"},(r.progress*100./if armed{3.}else{2.}) as i32));
                    }
                    return Some(format!("{} Site {}",if armed{"Defuse"}else{"Plant"},if site==0{"A"}else{"B"}));
                }
            }
            return self
                .near_drop(seat)
                .map(|i| format!("Pick up {}", self.rules.weapons[self.drops[i].weapon].name));
        }
        let p = &self.players[seat];
        let buy = self.wall_offer(seat);
        if let Some(i) = self.closest_door(p.xy).filter(|_| buy.is_none()) {
            let (price, name, _) = &self.rules.doors[i];
            return Some(format!("Open {name}  |  {price} pts"));
        }
        buy
            .map(|i| {
                let w = &self.rules.weapons[i];
                if p.inventory[i].owned {
                    if p.upgrades[i] < 10 {
                        format!(
                            "{}: tap ammo {} / hold upgrade {} pts",
                            w.name,
                            w.ammo_price,
                            upgrade_cost(w, p.upgrades[i] + 1)
                        )
                    } else {
                        format!("{} ammo  |  {} pts", w.name, w.ammo_price)
                    }
                } else {
                    format!("{}  |  {} pts", w.name, w.price)
                }
            })
            .or_else(|| {
                if let Some(i) = self.repair_near(p.xy) {
                    let b = &self.rules.breaches[i];
                    return Some(format!(
                        "Repair {} | {:.0}/{:.0}",
                        b.label, self.breach_hp[i], b.max
                    ));
                }
                self.station_near(p.xy).map(|i| {
                    let s = &self.rules.stations[i];
                    if s.kind == "trap" && !self.power {
                        *available = false;
                        "Power required".into()
                    } else if self.station_wait[i] > 0. {
                        *available = false;
                        format!("{}: {}s", s.name, self.station_wait[i].ceil())
                    } else {
                        format!("{} | {} pts", s.name, s.cost)
                    }
                })
            })
    }
    fn station_near(&self, xy: [f64; 2]) -> Option<usize> {
        self.rules
            .stations
            .iter()
            .enumerate()
            .filter(|(_, s)| {
                s.room.is_none_or(|r| self.rooms[r]) && !(s.kind == "power" && self.power)
            })
            .filter_map(|(i, s)| {
                let d = distance(xy, s.xy);
                (d < 1.35 && clear(&self.grid, xy, s.xy)).then_some((
                    i,
                    d,
                    if !self.power && s.kind == "power" {
                        0
                    } else {
                        1
                    },
                ))
            })
            .min_by(|a, b| a.2.cmp(&b.2).then(a.1.total_cmp(&b.1)))
            .map(|v| v.0)
    }

    pub fn station_room_open(&self, room: Option<usize>) -> bool {
        room.is_none_or(|r| self.rooms.get(r).copied().unwrap_or(false))
    }

    pub fn trap_running(&self, i: usize) -> bool {
        self.station_wait.get(i).is_some_and(|&time| time > 13.)
    }
    fn repair_near(&self, xy: [f64; 2]) -> Option<usize> {
        self.rules
            .breaches
            .iter()
            .enumerate()
            .filter(|(i, b)| {
                self.rooms[b.room]
                    && self.breach_hp[*i] < b.max
                    && distance(xy, b.xy) < 1.2
                    && clear(&self.grid, xy, b.xy)
            })
            .min_by(|(_, a), (_, b)| distance(xy, a.xy).total_cmp(&distance(xy, b.xy)))
            .map(|(i, _)| i)
    }
    pub fn prop_broken(&self, i: usize) -> bool {
        self.rules.props[i].max_hp > 0. && self.prop_hp[i] <= 0.
    }
    fn prop_radius(&self, i: usize) -> f64 {
        let p = &self.rules.props[i];
        if self.prop_broken(i) {
            if p.replacement.is_some() {
                p.debris_radius
            } else {
                0.
            }
        } else {
            p.radius
        }
    }
    pub fn prop_frame(&self, i: usize) -> Option<usize> {
        let p = &self.rules.props[i];
        if self.prop_broken(i) {
            p.replacement
        } else if self.prop_hp[i] < p.max_hp * 0.58 {
            p.cracked.or(Some(p.frame))
        } else {
            Some(p.frame)
        }
    }
    pub fn window_frame(&self, i: usize) -> Option<usize> {
        let w = &self.rules.windows[i];
        if self.window_hp[i] <= 0. {
            w.frames[2]
        } else if self.window_hp[i] < w.max * 0.58 {
            w.frames[1].or(w.frames[0])
        } else {
            w.frames[0]
        }
    }

    fn closest_door(&self, xy: [f64; 2]) -> Option<usize> {
        self.scene
            .doors
            .iter()
            .enumerate()
            .filter(|(i, _)| !self.doors_open[*i])
            .filter_map(|(i, d)| {
                let dist = distance(
                    xy,
                    [
                        d.x as f64 + d.width as f64 * 0.5,
                        d.y as f64 + d.height as f64 * 0.5,
                    ],
                );
                (dist < 1.9).then_some((i, dist))
            })
            .min_by(|a, b| a.1.total_cmp(&b.1))
            .map(|(i, _)| i)
    }

    fn wall_offer(&self, seat: usize) -> Option<usize> {
        self.facing_panel(&self.players[seat])
    }
    fn facing_panel(&self, p: &Player) -> Option<usize> {
        if self.mode == Mode::Deathmatch || p.hp <= 0. {
            return None;
        }
        let camera = self.camera_xy(p);
        let (sin, cos) = p.yaw.sin_cos();
        self.rules
            .panels
            .iter()
            .filter_map(|(v, i)| {
                let (use_at, _) = self.rules.wall_buys.iter().find(|(_, w)| w == i)?;
                let dist = distance(p.xy, *use_at);
                if dist >= 1.45 {
                    return None;
                }
                let center = [(v[0][0] + v[2][0]) * 0.5, (v[0][1] + v[2][1]) * 0.5];
                let dx = center[0] - camera[0];
                let dy = center[1] - camera[1];
                let ahead = dx * cos + dy * sin;
                let side = (dy * cos - dx * sin).abs();
                let front = dx * (v[1][1] - v[0][1]) - dy * (v[1][0] - v[0][0]);
                // Match the camera's up/down projection and generously allow near misses.
                if front <= 0. || ahead <= 0. || side > ahead * 0.38
                    || v[0][2] < p.eye() + ahead * (p.pitch - 0.34)
                    || v[2][2] > p.eye() + ahead * (p.pitch + 0.34)
                    || !clear(&self.grid, camera, center)
                    || !clear(&self.grid, p.xy, *use_at)
                {
                    return None;
                }
                Some((*i, side / ahead, dist))
            })
            .min_by(|a, b| a.1.total_cmp(&b.1).then_with(|| a.2.total_cmp(&b.2)))
            .map(|(i, _, _)| i)
    }

    fn near_drop(&self, seat: usize) -> Option<usize> {
        let xy = self.players[seat].xy;
        self.drops
            .iter()
            .enumerate()
            .filter(|(_, d)| {
                let a=&self.players[seat].inventory[d.weapon];
                let w=&self.rules.weapons[d.weapon];
                let usable=d.reserve+d.clip>0 && (!a.owned || a.reserve<w.reserve.max(w.magazine*8));
                usable && d.ttl>0. && distance(xy,d.xy)<1.25 && clear(&self.grid,xy,d.xy)
            })
            .min_by(|(_, a), (_, b)| distance(xy, a.xy).total_cmp(&distance(xy, b.xy)))
            .map(|(i, _)| i)
    }
    fn interact(&mut self, seat: usize) {
        if self.mode == Mode::Deathmatch {
            if self.can_take(seat) {
                let r=self.search.as_mut().unwrap();
                r.take(seat,seat);
                r.bomb=self.players[seat].xy;
                self.log_action(seat,"search_pickup",String::new());
                return;
            }
            if let Some(r)=&self.search {
                let p=&self.players[seat];
                if p.hp>0. && let Some(site)=r.nearest(p.xy).filter(|&site|r.allowed(seat,seat,site) && clear(&self.grid,p.xy,r.sites[site])){
                    if !self.search_action.is_some_and(|(s,_,_,_)|s==seat) {self.search_action=Some((seat,site,p.xy,p.hp));}
                    return;
                }
            }
            if let Some(i) = self.near_drop(seat) {
                let d = &mut self.drops[i];
                let slot = d.weapon;
                let w = &self.rules.weapons[slot];
                let p = &mut self.players[seat];
                if p.inventory[slot].owned {
                    let item = &mut p.inventory[slot];
                    let take = (d.reserve + d.clip)
                        .min((w.reserve.max(w.magazine * 8) - item.reserve).max(0));
                    if take == 0 {
                        return;
                    }
                    item.reserve += take;
                    let r = take.min(d.reserve);
                    d.reserve -= r;
                    d.clip -= take - r;
                    if d.reserve + d.clip == 0 {
                        self.drops.swap_remove(i);
                    }
                    self.log_action(seat, "dropped_ammo", format!("{}\t{take}",w.id));
                } else {
                    let old = p
                        .inventory
                        .iter()
                        .enumerate()
                        .find(|(j, a)| a.owned && self.rules.weapons[*j].sidearm == w.sidearm)
                        .map(|(j, _)| j)
                        .unwrap_or(p.weapon);
                    let prev = p.inventory[old].clone();
                    p.inventory[old].owned = false;
                    p.inventory[slot] = Ammo {
                        owned: true,
                        clip: d.clip,
                        reserve: d.reserve,
                    };
                    p.weapon = slot;
                    p.reload = 0.;
                    p.ads = 0.;
                    *d = Drop {
                        xy: p.xy,
                        weapon: old,
                        clip: prev.clip,
                        reserve: prev.reserve,
                        ttl: 45.,
                    };
                    if prev.clip + prev.reserve == 0 {
                        self.drops.swap_remove(i);
                    }
                    self.log_action(seat, "dropped_weapon", w.id.clone());
                }
            }
            return;
        }
        let xy = self.players[seat].xy;
        let buy = self.wall_offer(seat);
        let door = self.closest_door(xy).filter(|_| buy.is_none());
        if door.is_none() && buy.is_none() {
            if let Some(i) = self.repair_near(xy) {
                self.breach_hp[i] = (self.breach_hp[i] + 18.).min(self.rules.breaches[i].max);
                self.players[seat].points += 10;
                self.players[seat].sound_flags |= 32;
                self.log_action(seat, "repair", i.to_string());
                self.notice("Breach repaired: +10 points".into());
                return;
            }
            if let Some(i) = self.station_near(xy) {
                self.checkout(seat, Offer::Station(i));
            }
        } else if let Some(i) = door {
            self.checkout(seat, Offer::Door(i));
        } else if let Some(i) = buy {
            self.checkout(seat, Offer::Wall(i));
        }
    }

    fn ammo_case_entry(&self, p: [f64; 2], v: [f64; 2], radius: f64) -> f64 {
        let [angle, w, l, _] = self.rules.ammo_case;
        if self.mode == Mode::Deathmatch || w <= 0. || l <= 0. {
            return 1.;
        }
        let Some(station) = self.rules.stations.iter().find(|s| s.kind == "ammo") else {
            return 1.;
        };
        let d = [p[0] - station.xy[0], p[1] - station.xy[1]];
        if d[0].abs().max(d[1].abs()) > w.max(l) + radius + v[0].abs() + v[1].abs() {
            return 1.;
        }
        let (s, c) = angle.sin_cos();
        let local = |a: [f64; 2]| [-s * a[0] + c * a[1], c * a[0] + s * a[1]];
        swept_box(
            local(d),
            local(v),
            [-w / 2. - radius, -l / 2. - radius],
            [w / 2. + radius, l / 2. + radius],
        )
    }

    pub fn camera_xy(&self, p: &Player) -> [f64; 2] {
        if !p.third_person {
            let offset=p.lean*0.16;
            if offset.abs()>0.01 {
                let (s,c)=p.yaw.sin_cos(); let peek=[p.xy[0]-s*offset,p.xy[1]+c*offset];
                if !self.grid.blocks_radius(peek,0.12)
                    && self.ammo_case_entry(peek,[0.;2],0.12)>=1.
                    && !self.rules.props.iter().enumerate().any(|(i,prop)|self.prop_radius(i)>0. && distance(prop.xy,peek)<self.prop_radius(i)+0.12){
                    return peek;
                }
            }
            return p.xy;
        }
        let (s, c) = p.yaw.sin_cos();
        let back = 0.92 - 0.28 * p.ads;
        let side = 0.26 + 0.04 * p.ads;
        // In split survival a living partner can stand inside the camera boom.
        // Shorten it continuously; never hide the other player or move either body.
        let mut boom = 1.0_f64;
        for other in &self.players {
            if std::ptr::eq(other, p) || other.hp <= 0. || (other.z - p.z).abs() > 0.9 {
                continue;
            }
            let dx = other.xy[0] - p.xy[0];
            let dy = other.xy[1] - p.xy[1];
            if dx.hypot(dy) < 1e-6 {
                continue;
            }
            let t = ((dx.hypot(dy) - 0.55) / 0.85).clamp(0., 1.);
            let ahead = ((dx * c + dy * s - 0.12) / 0.38).clamp(0., 1.);
            boom = boom.min(
                1. - 0.60 * (1. - t * t * (3. - 2. * t)) * (1. - ahead * ahead * (3. - 2. * ahead)),
            );
        }
        let v = [(-c * back + s * side) * boom, (-s * back - c * side) * boom];
        let end = [p.xy[0] + v[0], p.xy[1] + v[1]];
        let radius = 0.12;
        let mut first = self.ammo_case_entry(p.xy, v, radius);
        for y in ((p.xy[1].min(end[1]) - radius).floor() as i32)
            ..=((p.xy[1].max(end[1]) + radius).floor() as i32)
        {
            for x in ((p.xy[0].min(end[0]) - radius).floor() as i32)
                ..=((p.xy[0].max(end[0]) + radius).floor() as i32)
            {
                if self.grid.tile_at(x, y) > 0 {
                    first = first.min(swept_box(
                        p.xy,
                        v,
                        [x as f64 - radius, y as f64 - radius],
                        [x as f64 + 1. + radius, y as f64 + 1. + radius],
                    ));
                }
            }
        }
        for (i, prop) in self.rules.props.iter().enumerate() {
            let r = self.prop_radius(i);
            if r > 0.
                && (prop.xy[0] - p.xy[0]).abs() < r + 1.2
                && (prop.xy[1] - p.xy[1]).abs() < r + 1.2
            {
                first = first.min(swept_circle(p.xy, v, prop.xy, r + radius));
            }
        }
        if first < 1. {
            first = (first - 0.002 / v[0].hypot(v[1])).max(0.);
        }
        if first * v[0].hypot(v[1]) <= 0.32 {
            return p.xy;
        }
        [p.xy[0] + v[0] * first, p.xy[1] + v[1] * first]
    }

    fn shot_angles(&self, seat: usize) -> (f64, f64) {
        let p = &self.players[seat];
        let camera = self.camera_xy(p);
        if camera == p.xy {
            return (p.yaw, p.pitch);
        }
        let dir = [p.yaw.cos(), p.yaw.sin()];
        let mut limit = self.grid.cast_wall(camera, dir).map_or(72., |h| h.distance);
        let eye = p.eye();
        for (i, prop) in self.rules.props.iter().enumerate() {
            if !prop.through && self.prop_radius(i) > 0. {
                if let Some((d, _)) = hit_actor(
                    camera,
                    dir,
                    p.pitch,
                    eye,
                    prop.xy,
                    prop.hit_radius.max(self.prop_radius(i)),
                    prop.h,
                    limit,
                ) {
                    limit = d;
                }
            }
        }
        for e in self.enemies.iter().filter(|e| e.hp > 0. && !e.crew) {
            if let Some((d,_))=self.hit_enemy(e,camera,camera,dir,p.pitch,eye,limit,p.ads*p.ads) {
                limit = d;
            }
        }
        if self.mode == Mode::Deathmatch {
            for (i, q) in self.players.iter().enumerate() {
                if i != seat && q.hp > 0. {
                    if let Some((d,_))=dm_reticle(camera,dir,p.pitch,q.xy,0.34,limit,p.ads*p.ads).filter(|_|clear(&self.grid,camera,q.xy)) {
                        limit = d;
                    }
                }
            }
        }
        let dx = camera[0] + dir[0] * limit - p.xy[0];
        let dy = camera[1] + dir[1] * limit - p.xy[1];
        if dx * dir[0] + dy * dir[1] <= 0.01 {
            return (p.yaw, p.pitch);
        }
        (
            dy.atan2(dx),
            (p.pitch * limit / dx.hypot(dy)).clamp(-0.27, 0.27),
        )
    }

    fn hit_enemy(&self,e:&Opponent,viewer:[f64;2],origin:[f64;2],dir:[f64;2],slope:f64,eye:f64,limit:f64,ads2:f64)->Option<(f64,bool)>{
        if self.mode==Mode::Deathmatch {
            return dm_reticle(origin,dir,slope,e.xy,0.36,limit,ads2).filter(|_|clear(&self.grid,origin,e.xy));
        }
        let class=&self.rules.enemies[e.class];
        let hit=hit_actor(origin,dir,slope,eye,e.xy,class.radius,e.size,limit)?;
        if self.mode==Mode::Deathmatch||class.key!="crawler"||self.rules.crawler.is_empty(){return Some(hit)}
        let facing=((((viewer[1]-e.xy[1]).atan2(viewer[0]-e.xy[0])-e.yaw)/(PI/4.)+0.5).floor() as i32 & 7) as usize;
        let [top,bottom]=self.rules.crawler[facing];
        let y=300.-(eye+slope*hit.0)*300./e.size;
        let head=top+22_f64.min((bottom-top)*0.16);
        (y>=top-2. && y<=bottom+2.).then_some((hit.0,(y-head).abs()/300.<0.16+0.075*ads2))
    }
    fn shoot(&mut self, seat: usize, edge: bool) {
        let p = &mut self.players[seat];
        let w = &self.rules.weapons[p.weapon];
        let ammo = &mut p.inventory[p.weapon];
        if (edge || w.automatic) && ammo.clip <= 0 && p.reload <= 0. && p.fire_delay <= 0. {
            if p.sprinting { return; }
            p.sound_flags |= 1 << 25;
            p.fire_delay = 0.2;
            self.reload(seat);
            return;
        }
        if p.reload > 0. || p.fire_delay > 0. || ammo.clip <= 0 || !edge && !w.automatic {
            return;
        }
        ammo.clip -= 1;
        p.fire_delay = w.fire_rate;
        p.fire_flash = 0.09;
        p.sound_flags |= 1;
        let (origin, ads, shoulder) = (p.xy, p.ads, p.third_person);
        record_shot(&mut self.cues,&mut self.shot_serial,self.seconds,Target::Player(seat),origin);
        let ads2 = ads * ads;
        let spread = player_spread(w.spread,w.ads_spread,ads2,p.stance,p.velocity[0].hypot(p.velocity[1]),p.z,p.perk(1));
        let kick = w.pattern[p.recoil_step[p.weapon] % w.pattern.len()];
        p.recoil_step[p.weapon] = p.recoil_step[p.weapon].wrapping_add(1);
        let scale = (1.-ads2*0.42)*[1.,0.82,0.64][p.stance as usize]*w.kick[0];
        let pose=&mut p.view_guns[p.weapon];
        pose[0]=1.-0.38*ads2;pose[1]=w.presentation[1];
        if matches!(w.role,BotWeapon::Shotgun){pose[4]=1.;}
        let control=(1.-ads2*0.42)*[1.,0.82,0.64][p.stance as usize];
        pose[2]+=kick[0]*control;pose[3]+=kick[1]*control;
        let pitch_kick = kick[1]*0.22*scale/540.;
        let yaw_kick = kick[0]*0.0008*scale;
        let [_,fraction,delay,speed] = w.kick;
        let range = w.range;
        let zones = w.zones;
        let eye = p.eye();
        let (pellets, damage, head) = (
            w.pellets,
            w.damage
                * (1. + p.upgrades[p.weapon] as f64 * 0.085)
                * (1.
                    + 0.01 * (mastery(p.base_wxp[p.weapon] + p.xp[p.weapon], 100, 20) - 1) as f64),
            w.head,
        );
        let viewer=self.camera_xy(&self.players[seat]);
        let (yaw, pitch) = self.shot_angles(seat);
        // Snapshot the trigger ray before disturbing the view for the next shot.
        let p = &mut self.players[seat];
        p.pitch = (p.pitch+pitch_kick).clamp(-0.27,0.27);
        p.yaw = wrap(p.yaw+yaw_kick);
        p.recovery[0] += pitch_kick*fraction*(1.+0.12*ads2);
        p.recovery[1] += yaw_kick*fraction*(1.+0.12*ads2);
        p.recovery[2] = p.recovery[2].max(delay);
        p.recovery[3] = speed;
        let weapon = p.weapon;
        let remaining = p.inventory[weapon].clip;
        let upgrade = p.upgrades[weapon];
        let weapon_id = self.rules.weapons[weapon].id.as_str();
        self.log_action(seat, "shot", format!("{weapon_id}\t{remaining}\t{upgrade}\t{:.3}\t{:.3}\t{yaw:.4}\t{pitch:.4}\t{ads:.3}", origin[0],origin[1]));
        for pellet in 0..pellets {
            let ray_yaw = yaw + (roll(&mut self.random) * 2. - 1.) * spread;
            let sight_pitch = pitch - (roll(&mut self.random) * 2. - 1.) * spread * (620./540.);
            let direction = [ray_yaw.cos(), ray_yaw.sin()];
            let wall = self.grid.cast_wall(origin, direction);
            let mut depth = wall.map_or(72., |h| h.distance);
            // The shoulder may see around cover; the actual shot must still clear the muzzle.
            if shoulder {
                for (i, p) in self.rules.props.iter().enumerate() {
                    if self.prop_hp[i] <= 0. && !p.through && self.prop_radius(i) > 0. {
                        if let Some((d, _)) = hit_actor(
                            origin,
                            direction,
                            sight_pitch,
                            eye,
                            p.xy,
                            self.prop_radius(i),
                            p.h,
                            depth,
                        ) {
                            depth = d;
                        }
                    }
                }
            }
            let mut best = (depth, None, false);
            for (id, e) in self
                .enemies
                .iter()
                .enumerate()
                .filter(|(_, e)| e.hp > 0. && !e.crew)
            {
                if let Some((d,h))=self.hit_enemy(e,viewer,origin,direction,sight_pitch,eye,best.0,ads2){
                    best=(d,Some(Target::Enemy(id)),h);
                }
            }
            if self.mode == Mode::Deathmatch {
                for (id, other) in self
                    .players
                    .iter()
                    .enumerate()
                    .filter(|(i, p)| *i != seat && p.hp > 0.)
                {
                    if let Some((d,h))=dm_reticle(origin,direction,sight_pitch,other.xy,0.34,best.0,ads2).filter(|_|clear(&self.grid,origin,other.xy)) {
                        best = (d, Some(Target::Player(id)), h);
                    }
                }
            }
            let craft=self.air_contact(seat,origin,direction,eye,sight_pitch,best.0);
            if let Some((_,d))=craft {best=(d,None,false);}
            let mut hits = Vec::new();
            for (i, p) in self.rules.props.iter().enumerate() {
                if self.prop_hp[i] <= 0. {
                    continue;
                }
                if let Some((d, _)) = hit_actor(
                    origin,
                    direction,
                    sight_pitch,
                    eye,
                    p.xy,
                    p.hit_radius,
                    p.h,
                    best.0,
                ) {
                    hits.push((d, i));
                }
            }
            hits.sort_unstable_by(|a, b| a.0.total_cmp(&b.0));
            let mut stopped = false;
            for (d, i) in hits {
                if self.prop_hp[i] <= 0. {
                    continue;
                }
                self.damage_prop(seat, i, damage);
                let prop = &self.rules.props[i];
                let material = if self.prop_hp[i] <= 0. {
                    4
                } else if ["terminal", "metal", "machine"]
                    .iter()
                    .any(|s| prop.key.contains(s))
                {
                    1
                } else {
                    2
                };
                self.shot_effect(origin, direction, d, eye + sight_pitch * d, material);
                if !self.rules.props[i].through {
                    best.0=d;
                    stopped = true;
                    break;
                }
            }
            if pellet<3 && self.mode!=Mode::Deathmatch && best.0>0.35 {
                let [c,s]=direction;let d=best.0;
                if self.tracers.len()>=48{self.tracers.pop_front();}
                self.tracers.push_back((seat,upgrade,self.seconds,weapon,
                    [origin[0]+d*c,origin[1]+d*s,(eye+d*sight_pitch).max(0.02)]));
            }
            if stopped {
                continue;
            }
            if let Some((i,_))=craft {self.damage_aircraft(seat,i,damage);continue;}
            if let Some(target) = best.1 {
                let (mut head_hit,mut zone,mut material,mut limb) = (best.2,1.,0,false);
                let xy = match target {Target::Player(i)=>self.players[i].xy,Target::Enemy(i)=>self.enemies[i].xy};
                let dist = distance(origin,xy);
                if let Target::Enemy(i) = target && self.mode != Mode::Deathmatch {
                    let e=&self.enemies[i];
                    let class=&self.rules.enemies[e.class];
                    let edge=((xy[0]-origin[0])*direction[1]-(xy[1]-origin[1])*direction[0]).abs()/class.radius.max(0.001);
                    let offset=0.5-(eye+sight_pitch*best.0)/e.size.max(0.001);
                    head_hit=edge<0.38+0.12*ads2 && if class.key=="crawler" && !self.rules.crawler.is_empty(){best.2}else{(offset+0.26).abs()<0.16+0.075*ads2};
                    if !head_hit && (offset>0.24 || edge>0.72) {zone=zones[1];limb=true;}
                    else if !head_hit && class.armored && offset> -0.20 && offset<0.24 {zone=zones[0];material=1;}
                }
                let dealt = damage * (range[2]-dist*range[0]).clamp(range[1],range[2]) * if head_hit {head} else {zone};
                if let Target::Enemy(i)=target && self.mode!=Mode::Deathmatch {
                    let e=&mut self.enemies[i];
                    let severity=(dealt/self.rules.enemies[e.class].health(self.wave).max(1.)).clamp(0.08,0.72);
                    let w=&self.rules.weapons[self.players[seat].weapon];
                    let shotgun=matches!(w.role,BotWeapon::Shotgun);let rifle=matches!(w.role,BotWeapon::Rifle);
                    let duration=0.15+severity*0.34+if shotgun{0.12}else if rifle{0.08}else{0.}+if head_hit{0.16}else if limb{0.1}else if material==1{0.04}else{0.};
                    let slow=0.28+severity*0.55+if shotgun{0.2}else if rifle{0.12}else{0.}+if head_hit{0.28}else if limb{0.34}else if material==1{-0.08}else{0.};
                    e.mind.slow=slow.clamp(0.18,if head_hit{0.86}else{0.72});
                    e.mind.slow_left=e.mind.slow_left.max((duration+0.08).clamp(0.18,0.58));
                    let time=duration.clamp(0.12,if head_hit{0.62}else{0.48});
                    let side=(direction[1]*e.yaw.cos()-direction[0]*e.yaw.sin()).clamp(-1.,1.);
                    let side=if side.abs()<0.12 {if roll(&mut self.random)<0.5 {-1.}else{1.}}else{side.signum()};
                    let kind=if head_hit||shotgun&&dealt>18.{3.}else if material==1{2.}else if limb{1.}
                        else if rifle||dealt>self.rules.enemies[e.class].health(self.wave)*0.22{2.}
                        else if roll(&mut self.random)<0.45{1.}else{0.};
                    e.mind.hit_pose=[time.max(e.mind.hit_pose[0]),time,side,kind];
                    let hurt=0.14+severity*0.22+if shotgun{0.08}else if rifle{0.05}else{0.}
                        +if head_hit{0.08}else if limb{0.04}else if material==1{0.02}else{0.};
                    e.hurt=e.hurt.max(hurt.clamp(0.12,0.42));
                    let push=(0.012+severity*0.08+if shotgun{0.045}else if rifle{0.025}else{0.}
                        +if head_hit{0.035}else if limb{0.02}else{0.})*if material==1{0.55}else{1.};
                    if dealt<e.hp && self.players[seat].boosts[1]<=0. {
                        let r=self.rules.enemies[e.class].radius.max(0.18);
                        let scale=push*(1.15-dist/13.).clamp(0.24,1.);
                        let after=move_xy(&self.grid,xy,direction.map(|v|v*scale),r,|at|
                            self.players.iter().any(|p|p.hp>0.&&distance(p.xy,at)<0.31)
                            || self.enemies.iter().enumerate().any(|(j,o)|j!=i&&o.hp>0.&&distance(o.xy,at)<0.32)
                            || self.rules.props.iter().enumerate().any(|(j,p)|{let pr=self.prop_radius(j);pr>0.&&distance(p.xy,at)<pr+r}));
                        self.enemies[i].xy=after;
                    }
                }
                self.strike(seat, target, dealt, head_hit, true);
                self.shot_effect(origin, direction, best.0, eye + sight_pitch * best.0, material);
            } else if let Some(w) = wall.filter(|w| w.distance <= depth) {
                let z = eye + sight_pitch * w.distance;
                let mut material = if matches!(w.tile, 2 | 4) { 1 } else { 2 };
                if (0.15..=0.87).contains(&z) {
                    for (i, pane) in self.rules.windows.iter().enumerate() {
                        let axis = if pane.x_side { 0 } else { 1 };
                        if pane.cell == w.cell
                            && pane.x_side == w.x_side
                            && pane.high == (direction[axis] < 0.)
                            && (pane.offsets[0]..=pane.offsets[1]).contains(&w.offset)
                        {
                            if self.window_hp[i] > 0. {
                                material = 3;
                            }
                            if self.window_hp[i] > 0. && damage >= self.window_hp[i] {
                                self.players[seat].sound_flags |= 128;
                            }
                            self.window_hp[i] = (self.window_hp[i] - damage).max(0.);
                            break;
                        }
                    }
                }
                if (0.0..=1.).contains(&z) {
                    self.shot_effect(origin, direction, w.distance, z, material);
                }
            }
        }
    }

    fn shot_effect(&mut self, origin: [f64; 2], dir: [f64; 2], d: f64, z: f64, column: usize) {
        if !(0.05..=55.).contains(&d) {
            return;
        }
        if self.impacts.len() >= 48 {
            self.impacts.pop_front();
        }
        self.impacts.push_back(Impact {
            xy: [
                origin[0] + dir[0] * (d - 0.045),
                origin[1] + dir[1] * (d - 0.045),
            ],
            z,
            column,
            size: [0.30, 0.43, 0.50, 0.54, 0.5][column],
            born: self.seconds,
        });
    }

    fn damage_prop(&mut self, seat: usize, index: usize, damage: f64) {
        let mut pending = vec![(index, damage)];
        while let Some((i, amount)) = pending.pop() {
            if self.prop_hp[i] <= 0. {
                continue;
            }
            let p = &self.rules.props[i];
            let [radius, blast] = p.blast;
            let pos = p.xy;
            self.prop_hp[i] =
                (self.prop_hp[i] - amount * if radius > 0. { 1.08 } else { 1. }).max(0.);
            if self.prop_hp[i] > 0. {
                continue;
            }
            self.scenery_revision += 1;
            self.crew_routes.clear();
            if radius > 0. {
                if self.blasts.len() >= 24 {
                    self.blasts.pop_front();
                }
                self.blasts
                    .push_back((pos, self.seconds, (radius * 0.55).clamp(0.8, 2.4)));
            }
            self.players[seat].sound_flags |= if radius > 0. {
                256
            } else if p.replacement.is_some() {
                128
            } else {
                64
            };
            if radius <= 0. {
                if p.replacement.is_none()
                    && self.mode != Mode::Deathmatch
                    && roll(&mut self.random) < 0.16
                {
                    let k = if roll(&mut self.random) < 0.62 { 0 } else { 1 };
                    self.loot.push((pos, k, 35.));
                }
                continue;
            }
            for j in 0..self.enemies.len() {
                let e = &self.enemies[j];
                let d = distance(e.xy, pos);
                if e.hp > 0. && !e.crew && d < radius && clear(&self.grid, pos, e.xy) {
                    self.strike(
                        seat,
                        Target::Enemy(j),
                        blast * (1. - d / radius).max(0.22),
                        false,
                        false,
                    );
                }
            }
            for j in 0..self.players.len() {
                let p = &self.players[j];
                let d = distance(p.xy, pos);
                if p.hp > 0. && d < radius && clear(&self.grid, pos, p.xy) {
                    let amount = blast * 0.38 * (1. - d / radius) * (1. - p.perk(3));
                    if self.mode == Mode::Deathmatch && j != seat {
                        self.strike(seat, Target::Player(j), amount, false, false);
                    } else {
                        self.impact(Target::Player(j), amount,Some(pos),false);
                    }
                }
            }
            for (j, prop) in self.rules.props.iter().enumerate() {
                if self.prop_hp[j] > 0.
                    && prop.blast[0] > 0.
                    && distance(pos, prop.xy) < radius * 0.7
                    && clear(&self.grid, pos, prop.xy)
                {
                    pending.push((j, blast * 0.65));
                }
            }
            for (j, w) in self.rules.windows.iter().enumerate() {
                if distance(pos, w.xy) < radius * 0.85 {
                    self.window_hp[j] = (self.window_hp[j] - blast * 0.45).max(0.);
                }
            }
        }
    }

    fn strike(
        &mut self,
        seat: usize,
        target: Target,
        dealt: f64,
        headshot: bool,
        weapon_credit: bool,
    ) {
        self.strike_with_credit(seat,target,dealt,headshot,weapon_credit,true);
    }

    fn strike_with_credit(&mut self, seat:usize, target:Target, dealt:f64, headshot:bool, weapon_credit:bool, streak_credit:bool) {
        if dealt <= 0. || self.live_target(target).is_none() || self.allies(Target::Player(seat),target) { return; }
        let shooter = self.players[seat].xy;
        let killed = self.participant_hit(
            seat,
            target,
            if self.mode != Mode::Deathmatch && self.players[seat].boosts[1] > 0. {
                f64::MAX
            } else {
                dealt
            },
            Some(shooter),
            headshot,
        );
        if killed {self.elimination(seat,target);}
        let kind = (killed as usize) + 2 * (headshot as usize);
        let target_id = match target {
            Target::Player(i) => format!("player:{i}"),
            Target::Enemy(i) if self.mode == Mode::Deathmatch => format!("bot:{i}"),
            Target::Enemy(i) => format!("{}:{i}", self.rules.enemies[self.enemies[i].class].key),
        };
        self.log_action(seat, if killed { "kill" } else { "hit" }, format!("{target_id}\t{dealt:.2}\t{headshot}"));
        let p = &mut self.players[seat];
        p.hit_feedback[kind] = [0.18, 0.35, 0.50, 0.62][kind];
        p.contact_xp+=1;
        p.xp_notice=(if p.xp_notice.1>self.seconds {p.xp_notice.0+1}else{1},self.seconds+0.85);
        p.sound_flags |= 1 << (12 + kind);
        if let Target::Enemy(i) = target {
            if self.mode != Mode::Deathmatch && !self.enemies[i].crew && !self.scene.facades.is_empty() {
                if self.rules.enemies[self.enemies[i].class].infected {
                    if killed { p.sound_flags |= 1 << 26; }
                } else { p.sound_flags |= 1 << if killed { 27 } else { 28 }; }
            }
        }
        if killed {
            let (score, points) = if self.mode == Mode::Deathmatch {
                let base=if matches!(target, Target::Player(_)){200}else{100};
                let reward=if headshot {base+base/2}else{base};
                (reward,reward)
            } else if let Target::Enemy(id) = target {
                let data = &self.rules.enemies[self.enemies[id].class];
                (data.score, data.points)
            } else {
                (0, 0)
            };
            if let Target::Player(v) = target {
                self.save_replay(v, seat);
            }
            let p = &mut self.players[seat];
            if weapon_credit {
                p.xp[p.weapon] += if headshot { 35 } else { 25 };
            }
            p.perk_gain += 15;
            p.kills += 1;
            if streak_credit && self.mode == Mode::Deathmatch { self.streaks[seat].credit(); }
            if self.skill == 0
                && self.mode == Mode::Deathmatch
                && matches!(target,Target::Enemy(i) if self.enemies[i].holiday_rookie)
            {
                p.holiday_notice = 1.7;
            }
            if headshot {
                p.headshots += 1;
            }
            let scale = if p.boosts[0] > 0. { 2 } else { 1 };
            p.score += scale * score;
            p.xp_notice.0 += crate::career::score_xp(p.score) - crate::career::score_xp(p.score-scale*score);
            p.points += scale * points;
        }
    }

    // Trap, self and world damage have no attacker. Count only the HP that
    // actually disappeared, including pellets that hit after an earlier one.
    fn participant_hit(&mut self, slot: usize, target: Target, dealt: f64, origin: Option<[f64; 2]>, head: bool) -> bool {
        let hp = |g: &Self| match target {
            Target::Player(i) => g.players[i].hp,
            Target::Enemy(i) => g.enemies[i].hp,
        };
        let before = hp(self);
        let killed = self.impact(target, dealt, origin, head);
        self.totals[slot].dealt += (before - hp(self)).max(0.);
        killed
    }

    fn damage(&mut self, target: Target, dealt: f64) -> bool {
        self.impact(target, dealt, None, false)
    }

    fn impact(&mut self, target: Target, dealt: f64, origin: Option<[f64; 2]>, head: bool) -> bool {
        self.impact_armor(target,dealt,origin,head,0.65)
    }
    fn impact_armor(&mut self,target:Target,dealt:f64,origin:Option<[f64;2]>,head:bool,armor_share:f64)->bool{
        if dealt<=0. {return false;}
        let fallen=match target {
            Target::Player(i) if self.players[i].hp>0.=>{
                let p=&mut self.players[i];p.body_hit=CombatantHit::new(self.seconds,p.xy,p.yaw,origin);
                let w=&self.rules.weapons[p.weapon];
                (dealt-p.armor.min(dealt*armor_share)>=p.hp).then_some((p.xy,p.yaw,p.body_hit.angle,p.character,
                    if w.id=="bunker_pistol" && p.skin>0{5+p.skin}else{w.art_group},match p.stance{2=>0.31,1=>0.69,_=>0.96}))
            }
            Target::Enemy(i) if self.enemies[i].hp>0. && (self.mode==Mode::Deathmatch || self.enemies[i].crew)=>{
                let e=&mut self.enemies[i];e.body_hit=CombatantHit::new(self.seconds,e.xy,e.yaw,origin);
                (dealt - (if e.crew{e.mind.armor.min(dealt*0.55)}else{0.}) >= e.hp).then_some((e.xy,e.yaw,e.body_hit.angle,e.avatar(),self.rules.weapons[e.weapon].art_group,e.size))
            }
            _=>None
        };
        if let Some((xy,facing,tilt,avatar,group,height))=fallen {
            let mut reach=0.94;
            while reach>0.1 {let end=[xy[0]+tilt.cos()*reach,xy[1]+tilt.sin()*reach];
                if !self.grid.blocks_radius(end,0.16) && clear(&self.grid,xy,end){break;}reach-=0.12;}
            if self.fallen.len()==32{self.fallen.pop_front();}
            self.fallen.push_back(FallenCombatant{xy,facing,tilt,avatar,group,height,reach:reach.max(0.06),born:self.seconds});
        }
        match target {
            Target::Player(id) => {
                let p = &mut self.players[id];
                if p.hp <= 0. {
                    return false;
                }
                let shield = p.armor.min(dealt * armor_share);
                p.sound_flags |= if shield > 0. { 1 << 16 } else { 1 << 17 };
                p.armor -= shield;
                self.totals[id].taken += p.hp.min(dealt - shield);
                p.hp = (p.hp - (dealt - shield)).max(0.);
                p.damage_flash = 0.25;
                p.regen_wait = 4.25;
                if p.hp <= 0. {
                    append_match_action(&mut self.actions,self.seconds,id,"death",String::new());
                    p.deaths += 1;
                    if self.mode != Mode::Deathmatch { self.totals[id].downs += 1; }
                    self.streaks[id].reset_life();
                    p.respawn = 3.;
                    p.pending_frag=false;p.throw_anim=0.;p.finger_weapon=None;
                    p.vault=None;p.hold_buy=None;p.sprinting=false;p.fire_flash=0.;
                    p.velocity=[0.;2];p.slide_left=0.;p.vz=0.;p.z=0.;
                    p.heal = 0.;
                    p.knife = 0.;
                    p.reload = 0.;
                    p.ads = 0.;
                    if self.mode == Mode::Deathmatch {
                        let pair = drop_pair(&self.grid, p.xy);
                        for (j, a) in p.inventory.iter().enumerate().filter(|(_, a)| a.owned && a.clip + a.reserve > 0) {
                            self.drops.push(Drop {
                                xy: pair[self.rules.weapons[j].sidearm as usize],
                                weapon: j,
                                clip: a.clip,
                                reserve: a.reserve,
                                ttl: 45.,
                            });
                        }
                    }
                }
                p.hp == 0.
            }
            Target::Enemy(id) => {
                let p = &mut self.enemies[id];
                if p.hp <= 0. {
                    return false;
                }
                let absorbed=if p.crew {p.mind.armor.min(dealt*0.55)}else{0.};
                p.mind.armor-=absorbed;
                if p.crew && let Some(at)=origin {
                    p.mind.check_bearing=Some(((at[1]-p.xy[1]).atan2(at[0]-p.xy[0]),self.seconds+0.65));
                    p.scan_wait=0.;
                }
                if self.mode == Mode::Deathmatch || p.crew {
                    let stats = &mut self.totals[self.players.len()+id];
                    stats.taken += p.hp.min(dealt - absorbed);
                    if p.crew && dealt - absorbed >= p.hp { stats.downs += 1; }
                }
                p.hp = (p.hp - (dealt-absorbed)).max(0.);
                p.hurt = if p.hp > 0. && p.mind.hit_pose[0]>0. {p.hurt} else if p.hp > 0. { 0.17 } else { 0.32 };
                p.regen_wait = 4.25;
                if p.hp == 0. {
                    p.wait = 3.;
                    p.record[1] += 1;
                    p.air_credit_base=p.record[0];
                    if self.mode==Mode::Deathmatch || p.crew {
                        append_match_action(&mut self.actions,self.seconds,self.players.len()+id,"death",String::new());
                    }
                    if self.mode != Mode::Deathmatch && !p.crew {
                        let castle = !self.scene.facades.is_empty();
                        let count = self.rules.corpse_sizes.len();
                        if count > 0 {
                            let infected = self.rules.enemies[p.class].infected;
                            let frame = if castle && infected && count > 4 {
                                4 + p.class.saturating_sub(16) % (count - 4)
                            } else {
                                let variations = if castle { count.min(4) } else { count };
                                (self.seconds.to_bits().rotate_left(26) as usize ^ id ^ p.class)
                                    % variations
                            };
                            if self.corpses.len() >= 128 {
                                self.corpses.pop_front();
                            }
                            // The visual roll must not alter ammo drops or bot decisions.
                            let mut seed = (self.seconds.to_bits().rotate_left(23) as u32
                                ^ p.class as u32
                                ^ id as u32)
                                .wrapping_add(0x75a14c11);
                            let def = &self.rules.enemies[p.class];
                            let ratio = (dealt
                                / def.health(self.wave).max(1.))
                            .clamp(0., 1.5);
                            let r = roll(&mut seed);
                            let style = if head && r < 0.5 {
                                2
                            } else if ratio >= 1.2 && !head {
                                3
                            } else if r < 0.36 {
                                0
                            } else if r < 0.68 {
                                1
                            } else {
                                2
                            };
                            let side = if roll(&mut seed) < 0.5 { -1. } else { 1. };
                            let incoming =
                                origin.map_or(p.yaw, |o| (p.xy[1] - o[1]).atan2(p.xy[0] - o[0]));
                            let (turn, spin, force, dir) =
                                match style {
                                    0 => (
                                        0.08 + roll(&mut seed) * 0.16,
                                        0.08 + roll(&mut seed) * 0.14,
                                        (0.12 + ratio * 0.22).min(0.38),
                                        p.yaw,
                                    ),
                                    1 => (
                                        std::f64::consts::PI + 0.05 + roll(&mut seed) * 0.15,
                                        0.08 + roll(&mut seed) * 0.12,
                                        -(0.08 + ratio * 0.18).min(0.28),
                                        p.yaw,
                                    ),
                                    2 => (
                                        1.15 + roll(&mut seed) * 0.95,
                                        1.4 + roll(&mut seed) * 1.05,
                                        (if head { 0.24 } else { 0.13 } + ratio * 0.3)
                                            .min(if head { 0.62 } else { 0.42 }),
                                        incoming,
                                    ),
                                    _ => (
                                        0.4 + roll(&mut seed) * 0.38,
                                        0.45 + roll(&mut seed) * 0.41,
                                        (0.16 + ratio * 0.22).min(0.42),
                                        incoming,
                                    ),
                                };
                            let (dx, dy) = if style == 3 {
                                (
                                    dir.cos() * 0.55 + p.yaw.cos() * 0.45,
                                    dir.sin() * 0.55 + p.yaw.sin() * 0.45,
                                )
                            } else {
                                (dir.cos(), dir.sin())
                            };
                            let mut end = [p.xy[0] + dx * force, p.xy[1] + dy * force];
                            if self.grid.blocks_radius(end, 0.08) || !clear(&self.grid, p.xy, end) {
                                end = p.xy;
                            }
                            self.corpses.push_back(Body {
                                class:p.class,size:p.size,side,
                                fall_time:if style==3 || matches!(def.key.as_str(),"brute"|"armored") || def.health(self.wave)>=185. {0.6}else if style==2{0.5}else{0.46},
                                fall_turn:wrap(side*match style {0=>0.12+roll(&mut seed)*0.18,1=>PI+0.08+roll(&mut seed)*0.16,2=>1.25+roll(&mut seed),_=>0.48+0.38*roll(&mut seed)}),
                                fall_to:{let dir=match style {0=>p.yaw,1=>p.yaw+PI,_=>incoming};
                                    let slide=(0.06+ratio*0.18).clamp(0.05,if head{0.32}else{0.22});
                                    let to=[p.xy[0]+dir.cos()*slide,p.xy[1]+dir.sin()*slide];
                                    if self.grid.blocks_radius(to,def.radius)||!clear(&self.grid,p.xy,to){p.xy}else{to}},
                                xy: p.xy,
                                yaw: p.yaw,
                                born: self.seconds,
                                frame,
                                end,
                                turn: wrap(turn * side),
                                spin: spin * side,
                                style,
                            });
                        }
                        if roll(&mut self.random)
                            < if castle {
                                0.25
                            } else {
                                0.14 + (self.wave as f64 * 0.004).min(0.08)
                            }
                        {
                            let r = roll(&mut self.random);
                            let k = if castle {
                                0
                            } else {
                                [
                                    0.25, 0.41, 0.55, 0.63, 0.70, 0.76, 0.85, 0.92, 0.965, 0.992,
                                    1.0,
                                ]
                                .iter()
                                .position(|&v| r <= v)
                                .unwrap_or(0)
                            };
                            self.loot.push((p.xy, k, 35.));
                        }
                    }
                    if self.mode == Mode::Deathmatch {
                        let pair = drop_pair(&self.grid, p.xy);
                        if p.weapon == p.primary && p.clip + p.reserve > 0 {
                            self.drops.push(Drop {
                                xy: pair[0], weapon: p.primary,
                                clip: p.clip, reserve: p.reserve, ttl: 45.,
                            });
                        }
                        if self.rules.weapons.get(p.sidearm).is_some_and(|w| w.sidearm) {
                            let j = p.sidearm;
                            let (clip, reserve) = if p.weapon == j { (p.clip, p.reserve) }
                                else { (p.side_clip, p.side_reserve) };
                            if clip + reserve > 0 {
                                self.drops.push(Drop { xy: pair[1], weapon: j, clip, reserve, ttl: 45. });
                            }
                        }
                    }
                }
                p.hp == 0.
            }
        }
    }

    fn live_target(&self, target: Target) -> Option<[f64; 2]> {
        match target {
            Target::Player(i) => self.players.get(i).filter(|p| p.hp > 0.).map(|p| p.xy),
            Target::Enemy(i) => self.enemies.get(i).filter(|e| e.hp > 0.).map(|e| e.xy),
        }
    }
    // Sight and travel share the live collision geometry but only projectiles
    // can pass through explicitly marked props. Never shorten a ray at its end.
    fn crew_segment(&self, from: [f64;2], to: [f64;2], walking: bool) -> bool {
        let pad = if walking {0.22} else {0.04};
        let v = [to[0]-from[0],to[1]-from[1]];
        if walking {
            if !walk_segment(&self.grid,from,to) {return false;}
        } else {
            let steps = (distance(from,to)/0.07).ceil().max(1.) as usize;
            for i in 0..=steps {
                let t=i as f64/steps as f64;
                if self.grid.blocks_radius([from[0]+v[0]*t,from[1]+v[1]*t],pad) {return false;}
            }
        }
        if self.ammo_case_entry(from,v,pad)<1. && (!walking ||
            self.ammo_case_entry(from,[0.;2],pad)==1.) {return false;}
        for (i,p) in self.rules.props.iter().enumerate() {
            if !walking && p.through {continue;}
            let mut radius=self.prop_radius(i);
            if !walking && self.prop_hp[i]>0. {radius=radius.max(p.hit_radius);}
            if radius<=0. {continue;}
            let r=radius+pad;
            let dx=from[0]-p.xy[0];
            let dy=from[1]-p.xy[1];
            if dx.abs()>v[0].abs()+r || dy.abs()>v[1].abs()+r {continue;}
            if walking && dx*v[0]+dy*v[1]>=0. && dx*dx+dy*dy<r*r && v!=[0.;2] {continue;}
            if swept_circle(from,v,p.xy,r)<1. {return false;}
        }
        true
    }

    fn crew_sees(&self, index:usize, at:[f64;2]) -> bool {
        let e=&self.enemies[index];
        let d=distance(e.xy,at);
        let (s,c)=e.yaw.sin_cos();
        (d<2.5 || (at[0]-e.xy[0])*c+(at[1]-e.xy[1])*s > -0.15*d)
            && self.crew_segment(e.xy,at,false)
    }

    // Cache reverse fields separately: hostile paths ignore some furniture.
    // This cache is invalidated on both door opening and prop destruction.
    fn crew_route(&mut self, from:[f64;2], to:[f64;2]) -> Option<(f64,[f64;2])> {
        let key=(to[0] as i32,to[1] as i32);
        if self.grid.tile_at(key.0,key.1)!=0 {return None;}
        if self.crew_segment(from,to,true) {return Some((distance(from,to),to));}
        if !self.crew_routes.contains_key(&key) {
            if self.crew_routes.len()>=24 {self.crew_routes.clear();}
            let field=self.crew_field(to);
            self.crew_routes.insert(key,field);
        }
        let field=&self.crew_routes[&key];
        let next=path_step(field,self.scene,from)?;
        let cost=field[next[1] as usize*self.scene.width+next[0] as usize];
        Some((cost as f64+distance(from,next),next))
    }

    fn crew_rescue(&mut self,index:usize) -> Option<(usize,[f64;2])> {
        let mut assigned=None;
        for seat in 0..self.players.len() {
            if self.players[seat].hp>0. {continue;}
            let pos=self.players[seat].xy;
            let mut best=f64::INFINITY;
            let mut selected=None;
            for i in 0..self.enemies.len() {
                let e=&self.enemies[i];
                if !e.crew || e.hp<=0. || assigned==Some(i) {continue;}
                let xy=e.xy;
                // A single retreat step can cross the rescue threshold. Finish
                // facing an acquired threat before turning back to the casualty.
                if self.enemies.iter().enumerate().any(|(j,z)|!z.crew && z.hp>0. &&
                    (distance(xy,z.xy)<3.4 || distance(pos,z.xy)<2. && distance(xy,z.xy)<8.5
                        || e.clip>0 && e.memory>0. && e.revive<=0. && e.focus==Some(Target::Enemy(j))
                            && distance(xy,z.xy)<4.1)
                    && self.crew_sees(i,z.xy)) {continue;}
                let near=distance(xy,pos)<0.85 && self.crew_segment(xy,pos,false);
                let committed=e.mind.reviving_seat==Some(seat) && e.revive>0.;
                let cost=if near {if committed {0.} else {distance(xy,pos)}}
                    else if let Some((d,_))=self.crew_route(xy,pos) {d} else {continue};
                if cost<best {best=cost;selected=Some(i);}
            }
            if selected==Some(index) {return Some((seat,pos));}
            assigned=selected;
        }
        None
    }

    fn bot_aim_height(&self, id: Target) -> f64 {
        if let Target::Player(i) = id {
            let p = &self.players[i];
            p.z + [0.90, 0.60, 0.24][p.stance as usize] * 0.50 / 0.90
        } else { 0.50 }
    }

    // Use the player bullet test, not the walking radius. A low crate can block
    // a shot at a prone target without concealing a standing opponent.
    fn bot_cover(&self, from: [f64;2], dir: [f64;2], slope: f64, limit: f64) -> bool {
        self.rules.props.iter().enumerate().any(|(i,p)| !p.through && self.prop_hp[i] > 0.
            && hit_actor(from, dir, slope, 0.52, p.xy, p.hit_radius, p.h, limit).is_some())
    }

    fn bot_sees(&self, from: [f64;2], id: Target, at: [f64;2]) -> bool {
        if !clear(&self.grid, from, at) { return false; }
        if self.rules.props.is_empty() { return true; }
        let d = distance(from, at);
        d <= 0.08 || !self.bot_cover(from, [(at[0]-from[0])/d, (at[1]-from[1])/d],
            (self.bot_aim_height(id)-0.52)/d, d)
    }

    fn bot_target(&mut self, index: usize, tier: usize) -> Option<(Target, [f64; 2])> {
        let e = &self.enemies[index];
        let xy = e.xy;
        let crew = e.crew;
        let old = e.focus;
        let dm = self.mode == Mode::Deathmatch;
        let persona = e.effective_persona(self.skill);
        let radius = BOT_TIERS[tier].2
            + if crew {2.5} else if dm && persona == Persona::Anchor {
                0.75
            } else {
                0.
            };
        if let Some(id) = old
            && (!crew || e.scan_wait>0.)
            && !self.allies(Target::Enemy(index), id)
            && let Some(pos) = self.live_target(id)
            && distance(xy, pos) <= radius
            && (if crew { self.crew_sees(index,pos) } else {self.bot_sees(xy,id,pos)})
        {
            return Some((id, pos));
        }
        if e.scan_wait > 0. && old.is_none() {
            return None;
        }
        let mut selected = None;
        let mut best_score = f64::INFINITY;
        for (id, pos, recent_hit) in self
            .players
            .iter()
            .enumerate()
            .filter(|(_, p)| !crew && p.hp > 0.)
            .map(|(i, p)| (Target::Player(i), p.xy, p.damage_flash > 0.))
            .chain(
                self.enemies
                    .iter()
                    .enumerate()
                    .filter(|(i, p)| {
                        *i != index
                            && p.hp > 0.
                            && (self.mode == Mode::Deathmatch || p.crew != crew)
                    })
                    .map(|(i, p)| (Target::Enemy(i), p.xy, p.hurt > 0.)),
            )
        {
            let dist = distance(xy, pos);
            let score = if dm {
                persona.visible_score(dist, recent_hit)
            } else if crew && let Target::Enemy(i)=id {
                if dist>radius || !self.crew_sees(index,pos){continue;}
                let mut cost=dist - if old==Some(id) {0.65} else {0.};
                if self.enemies[i].attack>0. && self.rules.enemies[self.enemies[i].class].guard.is_some() {
                    cost-=1.4;
                }
                if dist<1.8 {cost-=4.;}
                else {
                    let mut rescue=self.players.iter().any(|p|p.hp>0. && distance(pos,p.xy)<1.5);
                    let mut covered=false;
                    for(j,peer)in self.enemies.iter().enumerate().filter(|(_,p)|p.crew && p.hp>0.){
                        if j==index{continue;}
                        if peer.focus==Some(id) && peer.mind.reload_until<=self.seconds {covered=true;}
                        if distance(pos,peer.xy)<1.5 {rescue=true;}
                    }
                    let hp=self.enemies[i].hp;
                    if rescue{cost-=3.;}else if covered && hp<60.{cost+=2.25;}else if hp<20. && dist>2.5{cost-=0.8;}
                }
                cost
            } else {
                dist
            };
            if !self.allies(Target::Enemy(index),id) && dist <= radius && score < best_score && (crew || self.bot_sees(xy,id,pos)) {
                selected = Some((id, pos));
                best_score = score;
            }
        }
        let e = &mut self.enemies[index];
        e.scan_wait = 0.16 + (index % 5) as f64 * 0.017;
        let new = selected.map(|(id, _)| id);
        if new.is_some() && new != old {
            e.memory = 0.;
            e.mind.burst = 0;
            e.mind.aim.error_for = 0.;
        }
        e.focus = new;
        selected
    }
    // Evaluate short, traversable escape arcs using only opponents in sight.
    // Keep the chosen exit between scans so a wall doesn't pin a retreating bot.
    fn escape_lane(&mut self, index:usize, threat:[f64;2]) -> Option<[f64;2]> {
        let e=&self.enemies[index];
        let xy=e.xy;
        if let Some((q,end))=e.mind.evade && end>self.seconds && distance(xy,q)>0.28 &&
            distance(q,threat)>distance(xy,threat)-0.15 && self.crew_segment(xy,q,true) {
            return Some(q);
        }
        let seek_cover=(e.hp<40. || e.mind.reload_until>self.seconds)
            && self.enemies.iter().any(|z|!z.crew && z.xy==threat && self.rules.enemies[z.class].guard.is_some());
        let danger=|a:&Opponent| a.hp>0. && !a.crew && distance(xy,a.xy)<5.6 && self.crew_sees(index,a.xy);
        let mut nearby=[threat;8];
        let mut count=1;
        for a in self.enemies.iter().filter(|a|a.xy!=threat && danger(a)).take(7){
            nearby[count]=a.xy;count+=1;
        }
        let heading=(xy[1]-threat[1]).atan2(xy[0]-threat[0]);
        let mut best=f64::NEG_INFINITY;
        let mut goal=None;
        for k in 0..16 {
            let a=heading+PI*k as f64/8.;
            let (sin,cos)=a.sin_cos();
            for r in [3.4,2.2,1.1,0.6] {
                let q=[xy[0]+cos*r,xy[1]+sin*r];
                if !self.crew_segment(xy,q,true) {continue;}
                let half=[xy[0]+cos*r*0.45,xy[1]+sin*r*0.45];
                let gap=nearby[..count].iter().map(|&p|distance(q,p)).fold(6.,f64::min);
                let route=nearby[..count].iter().map(|&p|distance(half,p)).fold(6.,f64::min);
                let room=neighbors(q[0] as i32,q[1] as i32).iter()
                    .filter(|&&[x,y]|self.grid.tile_at(x,y)==0).count();
                let v=[q[0]-xy[0],q[1]-xy[1]];
                let crosses=nearby[..count].iter().any(|&p|
                    (p[0]-xy[0])*v[0]+(p[1]-xy[1])*v[1]>0. && swept_circle(xy,v,p,0.82)<1.);
                let crowded=self.enemies.iter().any(|p|p.crew && p.hp>0. && p.xy!=xy && distance(p.xy,q)<1.5);
                let cover=seek_cover && !self.crew_segment(q,threat,false);
                let score=gap+route*1.5+room as f64*0.42+0.24*r
                    - if route<0.88 || crosses {8.}else{0.}
                    - if crowded {3.}else{0.} + if cover {6.}else{0.};
                if score>best {best=score;goal=Some(q);}
                break;
            }
        }
        self.enemies[index].mind.evade=goal.map(|p|(p,self.seconds+0.36));
        goal
    }

    fn crew_plan(&mut self, index: usize) -> [f64; 2] {
        let covered = !self.enemies.iter().enumerate().any(|(i,b)|i!=index && b.crew &&
            b.hp>0. && b.mind.reload_until>self.seconds && distance(b.xy,self.enemies[index].xy)<3.);
        let e = &mut self.enemies[index];
        let xy = e.xy;
        let w = &self.rules.weapons[e.weapon];
        if e.wait <= 0. && e.reserve > 0 && e.clip * 2 <= w.magazine && (covered || e.clip==0) {
            let loaded = (w.magazine - e.clip).min(e.reserve);
            e.clip += loaded;
            e.reserve -= loaded;
            e.wait = w.reload * (self.crew_packs[index].quick * (1. - e.career_perk(0))).clamp(0.42, 1.);
            append_match_action(&mut self.actions,self.seconds,self.players.len()+index,"reload",w.id.clone());
            e.mind.reload_until = self.seconds + e.wait;
        }
        if e.clip>0 && e.hp>=40. && self.seconds>=e.mind.reload_until
            && let Some(at)=self.crew_contact(index) {
            self.crew_packs[index].hold_buy=None;
            return at;
        }
        let e=&mut self.enemies[index];
        if self.crew_packs[index].hold_buy.is_some() || self.seconds >= e.mind.supply_check {
            e.mind.supply_check = self.seconds + 0.85 + index as f64 * 0.09;
            e.mind.supply_goal = None;
            let dry = e.clip + e.reserve == 0;
            if self.crew_shop(index) {return xy;}
            let e=&self.enemies[index];
            if self.bot_loot && (e.hp < 64. || e.mind.armor < 100. || e.reserve < w.magazine) {
                if let Some((p,_,_)) = self.loot.iter().filter(|(p,k,_)|
                    ((*k==2 && !dry && e.mind.armor<100. && distance(xy,*p)<5.) || (*k==1 && e.hp<64. && !dry) || ((*k==0 || *k==9) && e.reserve<w.magazine))
                    && self.crew_segment(xy,*p,true))
                    .min_by(|a,b| distance(a.0,xy).total_cmp(&distance(b.0,xy))) {
                    self.enemies[index].mind.supply_goal = Some(*p);
                }
            }
        }
        let e=&self.enemies[index];
        if let Some(pos) = e.mind.supply_goal {return pos;}
        if let Some(goal)=self.crew_sweep(index) {return goal;}
        let e=&self.enemies[index];
        if let Some((p,until)) = e.mind.patrol && self.seconds < until && distance(xy,p)>0.25 {return p;}
        let mut goal = xy;
        let mut best = f64::NEG_INFINITY;
        let lane = index as f64 * 2.39996 + self.seconds * 0.29;
        for step in 0..12 {
            let a = lane + step as f64 * std::f64::consts::PI/6.;
            for r in [5.6,3.4,1.6,0.85,0.45] {
                let p = [xy[0]+a.cos()*r,xy[1]+a.sin()*r];
                if !self.crew_segment(xy,p,true) {continue;}
                let spacing = self.enemies.iter().enumerate().filter(|(i,b)|*i!=index && b.crew && b.hp>0.)
                    .map(|(_,b)|distance(p,b.xy)).fold(4.,f64::min);
                let exits=neighbors(p[0] as i32,p[1] as i32).iter().filter(|&&[x,y]|self.grid.tile_at(x,y)==0).count();
                let score = spacing + r*0.6 + (a-lane).cos()*1.2 + exits as f64*0.65;
                if score>best {best=score;goal=p;}
                break;
            }
        }
        let identity = self.enemies[index].identity;
        self.enemies[index].mind.patrol=Some((goal,self.seconds+3.2+bot_habit(identity,57)*2.4));
        goal
    }

    fn investigate_or_patrol(&mut self, index: usize, tier: usize) -> [f64; 2] {
        let e = &mut self.enemies[index];
        let xy = e.xy;
        if e.crew {
            if e.memory>0. && e.clip>0 && self.seconds>=e.mind.reload_until && e.hp>=40. && distance(xy,e.last_seen)>1. {
                return e.last_seen;
            }
            return self.crew_plan(index);
        }
        if e.memory > 0. {
            return e.last_seen;
        }
        let persona = e.effective_persona(self.skill);
        let mind = &mut e.mind;
        if let Some((p, until)) = mind.estimate
            && until > self.seconds
            && distance(p, xy) > 0.38
        {
            return p;
        }
        mind.estimate = None;
        let last = mind.heard;
        mind.heard = self.shot_serial;
        let patrol = mind.patrol;
        if let Some(cue) = self
            .cues
            .iter()
            .rev()
            .take_while(|s| s.serial > last)
            .filter_map(|s| {
                if s.until <= self.seconds || s.source == Target::Enemy(index)
                    || self.allies(Target::Enemy(index), s.source) {
                    return None;
                }
                let distance = distance(s.xy, xy);
                let age = (self.seconds + 2.4 - s.until).max(0.);
                persona
                    .sound_score(distance, age, tier)
                    .map(|score| (s, score))
            })
            .min_by(|a, b| a.1.total_cmp(&b.1))
            .map(|(s, _)| s)
        {
            let radius =
                (0.5 + distance(cue.xy, xy) * 0.055 + (5 - tier) as f64 * 0.07).clamp(0.55, 1.65);
            for _ in 0..8 {
                let a = roll(&mut self.random) * std::f64::consts::TAU;
                let r = radius * (0.7 + roll(&mut self.random) * 0.3);
                let p = [cue.xy[0] + a.cos() * r, cue.xy[1] + a.sin() * r];
                if !self.grid.blocks_radius(p, 0.23) {
                    self.enemies[index].mind.estimate = Some((p, cue.until));
                    return p;
                }
            }
        }
        if let Some((p, until)) = patrol
            && until > self.seconds
            && distance(p, xy) > 0.35
        {
            return p;
        }
        if let Some(posts) = self.tdm_posts {
            // Short straight walks rarely leave a castle room. Sweep between
            // common lanes, with separate approach positions for squad members.
            let lane = index / 2;
            let preferred = lane % 2;
            let next = if distance(xy, posts[preferred]) < 5. { 1 - preferred } else { preferred };
            let goal = self.post(posts[next], lane + self.bot_team(index) * 6, false);
            let until = self.seconds + 6. + distance(xy, goal) * 0.9;
            self.enemies[index].mind.patrol = Some((goal, until));
            return goal;
        }
        for _ in 0..12 {
            let a = roll(&mut self.random) * std::f64::consts::TAU;
            let r = 2. + roll(&mut self.random) * 3.;
            let p = [xy[0] + a.cos() * r, xy[1] + a.sin() * r];
            if walk_segment(&self.grid, xy, p) {
                self.enemies[index].mind.patrol = Some((p, self.seconds + 3.2));
                return p;
            }
        }
        xy
    }

    fn cover_goal(&mut self, index: usize, contact: Option<[f64; 2]>) -> Option<[f64; 2]> {
        let e = &mut self.enemies[index];
        let xy = e.xy;
        let now = self.seconds;
        let defensive = (e.hp < 32. && e.courage < 0.85) || now < e.mind.reload_until;
        match e.mind.cover {
            Some(Cover::Withdraw { at, threat, until })
                if now < until && !self.grid.blocks_radius(at, 0.23) =>
            {
                if distance(xy, at) < 0.32 {
                    e.mind.cover = Some(Cover::Recover {
                        at,
                        threat,
                        until: now + 0.7,
                    });
                }
                return Some(at);
            }
            Some(Cover::Recover { at, threat, until }) if !self.grid.blocks_radius(at, 0.23) => {
                if now < until || now < e.mind.reload_until || defensive && self.search.is_none() {
                    return Some(at);
                }
                if let Some(p) = cover_point(&self.grid, xy, threat, true) {
                    e.mind.cover = Some(Cover::Peek {
                        at: p,
                        until: now + 1.2,
                    });
                    return Some(p);
                }
            }
            Some(Cover::Peek { at, until })
                if now < until && distance(xy, at) > 0.24 && !defensive =>
            {
                return Some(at);
            }
            _ => {}
        }
        e.mind.cover = None;
        if defensive
            && (self.search.is_none() || e.hurt>0. || now<e.mind.reload_until)
            && now >= e.mind.cover_check
            && let Some(threat) = contact
        {
            e.mind.cover_check = now + 0.65;
            if let Some(at) = cover_point(&self.grid, xy, threat, false) {
                e.mind.cover = Some(Cover::Withdraw {
                    at,
                    threat,
                    until: now + 2.8,
                });
                return Some(at);
            }
        }
        None
    }
    fn scavenge_primary(&mut self, index: usize) -> Option<[f64; 2]> {
        let e = &mut self.enemies[index];
        if self.drops.is_empty()
            || self.seconds < e.mind.next_swap
            || self.seconds < e.mind.reload_until
            || e.hp <= 0.
        {
            e.mind.loot_goal = None;
            return None;
        }
        if self.seconds < e.mind.loot_check {
            return e.mind.loot_goal;
        }
        e.mind.loot_check = self.seconds + 0.35 + 0.15 * e.patience;
        e.mind.loot_goal = None;
        let held = e.weapon == e.primary;
        let carried = &self.rules.weapons[e.primary];
        let supply = if held { e.clip + e.reserve } else { 0 };
        let value = |w: &Weapon, ammo: i32| {
            (if matches!(w.role, BotWeapon::Rifle) == (e.patience > 0.6) {
                1.3
            } else {
                0.
            }) + 0.7 * (ammo as f64 / w.magazine.max(1) as f64).clamp(0., 4.)
        };
        let baseline = value(carried, supply);
        let mut best = 0.;
        let mut choice = None;
        for (i, d) in self.drops.iter().enumerate() {
            let w = &self.rules.weapons[d.weapon];
            let dist = distance(e.xy, d.xy);
            if d.weapon == e.primary
                || w.sidearm
                || d.ttl <= 0.
                || d.clip + d.reserve == 0
                || dist > 3.
            {
                continue;
            }
            let gain = value(w, d.clip + d.reserve) - baseline + if supply < 8 { 2. } else { 0. };
            let score = gain - 0.4 * dist;
            if gain >= 0.5 && score > best && clear(&self.grid, e.xy, d.xy) {
                best = score;
                choice = Some(i);
            }
        }
        let i = choice?;
        let dest = self.drops[i].xy;
        if distance(e.xy, dest) > 0.76 {
            e.mind.loot_goal = Some(dest);
            return Some(dest);
        }
        let d = self.drops.swap_remove(i);
        if held && e.clip + e.reserve > 0 {
            self.drops.push(Drop {
                xy: e.xy, weapon: e.primary, clip: e.clip, reserve: e.reserve, ttl: 45.,
            });
        }
        if !held {
            e.side_clip = e.clip;
            e.side_reserve = e.reserve;
        }
        e.primary = d.weapon;
        e.weapon = d.weapon;
        e.clip = d.clip;
        e.reserve = d.reserve;
        e.wait = e.wait.max(0.45);
        e.mind.next_swap = self.seconds + 4.;
        None
    }
    fn respawn_bot(&mut self, index: usize, deployment: Option<[f64;2]>) {
        let spawn = deployment.unwrap_or_else(|| self.safe_spawn());
        let facing = if deployment.is_some(){self.spawn_facing(spawn)}else{self.arena_spawn_facing(spawn)};
        let e = &mut self.enemies[index];
        e.xy = spawn;
        e.focus = None;
        e.mind = BotMind {heard: self.shot_serial, ..Default::default()};
        e.scan_wait = 0.;
        e.reaction = 0.;
        e.memory = 0.;
        e.hurt = 0.;
        e.body_hit = CombatantHit::default();
        e.regen_wait = 0.;
        e.hp = 100.;
        e.wait = 1.;
        e.primary = e.spawn_primary;
        e.weapon = e.primary;
        if let Some(yaw) = facing { e.yaw = yaw; }
        if let Some(side) = self.rules.weapons.get(e.sidearm) {
            e.side_clip = side.magazine;
            e.side_reserve = side.reserve;
        }
        let w = &self.rules.weapons[e.weapon];
        e.clip = w.magazine;
        e.reserve = w.reserve.max(w.magazine * 3);
    }

    fn update_opponent(&mut self, index: usize, dt: f64) {
        let deathmatch = self.mode == Mode::Deathmatch;
        let down = if self.revives && self.enemies[index].crew && self.enemies[index].hp>0.
            && self.players.iter().any(|p|p.hp<=0.) {self.crew_rescue(index)}else{None};
        let e = &mut self.enemies[index];
        tick(&mut e.hurt, dt);
        tick(&mut e.attack, dt);
        tick(&mut e.mind.slow_left,dt);
        tick(&mut e.mind.knife, dt);
        tick(&mut e.mind.hit_pose[0],dt);
        if deathmatch || e.crew || self.rules.enemies[e.class].guard.is_some() {tick(&mut e.wait, dt);}
        tick(&mut e.scan_wait, dt);
        tick(&mut e.reaction, dt);
        tick(&mut e.memory, dt);
        if e.hp <= 0. {
            if deathmatch && e.wait <= 0. && self.search.is_none() {self.respawn_bot(index,None);}
            return;
        }
        let (xy, crew, class, wait) = (e.xy, e.crew, e.class, e.wait);
        tick(&mut e.regen_wait, dt);
        if deathmatch && self.search.is_none() && e.regen_wait <= 0. {
            e.hp = (e.hp + 4.5 * dt).min(100.);
        }
        if crew && self.crew_healing(index, dt, down.is_some()) {return;}
        if let Some((seat, pos)) = down {
            self.crew_packs[index].hold_buy = None;
            if distance(pos, xy) < 0.85 && self.crew_segment(xy,pos,false) {
                let e=&mut self.enemies[index];
                if e.mind.reviving_seat!=Some(seat) {e.revive=0.;}
                e.mind.reviving_seat=Some(seat);
                e.revive += dt;
                if e.revive >= 2.0 {
                    self.players[seat].hp = 45.;
                    self.totals[self.players.len()+index].revives += 1;
                    e.record[2]+=120;
                    e.record[3]+=120;
                    e.revive = 0.;
                }
                return;
            }
        }
        let e=&self.enemies[index];
        if crew && self.bot_loot {
            if let Some(i) = self
                .loot
                .iter()
                .position(|(pos, k, _)| distance(xy, *pos) < 0.55 && self.crew_segment(xy,*pos,false)
                    && ((*k==2 && e.mind.armor<200.) || (*k==1 && e.hp<80.) || ((*k==0 || *k==9) && e.reserve < self.rules.weapons[e.weapon].magazine)))
            {
                let (pos,kind,_)=self.loot.swap_remove(i);
                self.log_action(self.players.len()+index,"pickup",format!("{kind}\t{:.3}\t{:.3}",pos[0],pos[1]));
                let e=&mut self.enemies[index];
                match kind {
                    0 | 9 => {
                        let inventory=&mut self.crew_packs[index].inventory;
                        inventory[e.weapon]=Ammo { owned:true, clip:e.clip, reserve:e.reserve };
                        ammo_pickup(inventory, &self.rules.weapons, kind == 9);
                        e.clip=inventory[e.weapon].clip;
                        e.reserve=inventory[e.weapon].reserve;
                    }
                    2 => e.mind.armor=(e.mind.armor+42.).min(200.),
                    _ => self.totals[self.players.len()+index].pickup(&mut e.hp),
                }
                e.mind.supply_check=0.;
            }
        }
        let e=&mut self.enemies[index];
        e.revive=0.;
        e.mind.reviving_seat=None;
        let tier = match self.skill {
            1 => 1,
            2 => 3,
            3 => 4,
            _ => e.mixed_tier,
        };
        let novice = deathmatch && self.skill == 0 && e.holiday_rookie;
        let bot = crew || deathmatch;
        if bot && e.clip == 0 && e.reserve > 0 && wait <= 0. {
            let weapon = &self.rules.weapons[e.weapon];
            e.clip = e.reserve.min(weapon.magazine);
            e.reserve -= e.clip;
            let quick = if crew { self.crew_packs[index].quick } else { 1. };
            e.wait = weapon.reload * (quick * (1. - e.career_perk(0))).clamp(0.42, 1.);
            e.mind.reload_until = self.seconds + e.wait;
            append_match_action(&mut self.actions,self.seconds,self.players.len()+index,"reload",weapon.id.clone());
        }
        if crew && e.clip==0 && e.reserve==0 && e.wait<=0. {
            self.crew_backup(index);
        }
        let e = &self.enemies[index];
        let empty = crew && e.clip == 0 && e.reserve == 0;
        let best = down.map(|(i, pos)| (Target::Player(i), pos)).or_else(|| {
            if empty {
                // Defend in reach; don't chase a distant target instead of looking for ammo.
                return self.enemies.iter().enumerate()
                    .filter(|(_,z)| !z.crew && z.hp>0. && distance(xy,z.xy)<KNIFE_REACH && self.crew_sees(index,z.xy))
                    .min_by(|(_,a),(_,b)| distance(xy,a.xy).total_cmp(&distance(xy,b.xy)))
                    .map(|(i,z)| (Target::Enemy(i),z.xy));
            }
            if bot {
                return self.bot_target(index, tier);
            }
            self.players
                .iter()
                .enumerate()
                .filter(|(_, p)| !crew && p.hp > 0.)
                .map(|(i, p)| (Target::Player(i), p.xy))
                .chain(
                    self.enemies
                        .iter()
                        .enumerate()
                        .filter(|(i, e)| *i != index && e.hp > 0. && (deathmatch || e.crew != crew))
                        .map(|(i, e)| (Target::Enemy(i), e.xy)),
                )
                .min_by(|(_, a), (_, b)| distance(*a, xy).total_cmp(&distance(*b, xy)))
        });
        let best=if let Some(round)=&self.search {
            let busy=round.actor==Some(index+2);
            let lead=round.carrier==Some(index+2) || round.courier==Some(index+2);
            let radius=if busy || round.time<9. {4.} else if lead {5.5} else {8.};
            let local=best.filter(|(_,at)|distance(xy,*at)<=radius);
            if busy && local.is_none() && self.enemies[index].hurt<=0. {return;}
            local
        } else if self.hardpoint.is_some() && self.enemies[index].hurt<=0. {
            best.filter(|(_,at)|distance(xy,*at)<=if self.hill_runner(index){5.}else{8.} || self.inside_hardpoint(*at))
        } else {best};
        let id = best.map(|(id, _)| id);
        if crew && best.is_some() {
            self.crew_packs[index].hold_buy=None;
            if down.is_none() {self.crew_combat_trap(index);}
        }
        let mut target = match best {
            Some((_, pos)) => pos,
            None if deathmatch && self.search.is_some() => self.search_goal(index),
            None if deathmatch && self.hardpoint.is_some() => self.hardpoint_bot_goal(index),
            None if bot => self.investigate_or_patrol(index, tier),
            None => return,
        };
        if crew && self.crew_packs[index].hold_buy.is_some() {return;}
        let cover = if deathmatch && (best.is_some() || self.search.is_none() && self.hardpoint.is_none()) {
            self.cover_goal(index, best.map(|(_, pos)| pos))
        } else {
            None
        };
        if deathmatch && self.search.is_none() && self.hardpoint.is_none() && cover.is_none() && best.is_none() && self.enemies[index].memory <= 0. {
            if let Some(pos) = self.scavenge_primary(index) {
                target = pos;
            }
        } else {
            self.enemies[index].mind.loot_goal = None;
        }
        if let Some(pos) = cover {
            target = pos;
        }
        let d = distance(xy, target);
        let c = if deathmatch { &*DEATHMATCH_ACTOR } else { &self.rules.enemies[class] };
        let guard = if deathmatch || crew || d < 1.15 { None } else { c.guard };
        let ranged = deathmatch || crew || guard.is_some();
        let range = if deathmatch {
            11.
        } else if crew {
            BOT_TIERS[tier].2 + 2.5
        } else if let Some(role) = guard {
            role.stats().0
        } else {
            c.radius.max(0.18)+0.32
        };
        let visible = best.is_some() && down.is_none()
            && cover.is_none()
            && (deathmatch || if crew || guard.is_some() {self.crew_segment(xy,target,false)}
                else {clear(&self.grid,xy,target)});
        let lure=if !bot {self.missiles.iter().find(|m|m.kind==2 && m.active && distance(xy,m.xy)<8. && clear(&self.grid,xy,m.xy)).map(|m|m.xy)} else {None};
        let night=if !bot && self.scene.cells.get(target[1] as usize*self.scene.width+target[0] as usize).is_some_and(|s|s.exterior) {
            let sun=crate::geometry::floor_lighting(self.seconds).0 as f64;
            ((1.-sun*1.45-0.28)/0.72).clamp(0.,1.)
        }else{0.};
        if !bot && c.guard.is_none() && d<=range && visible && lure.is_none() {tick(&mut self.enemies[index].wait,dt);}
        let aim_height = match id {
            Some(id) if deathmatch => self.bot_aim_height(id),
            _ => 0.50,
        };
        let aim_skill = if novice {
            0.17
        } else {
            [0.29, 0.41, 0.56, 0.68, 0.80, 0.90][tier]
        };
        let e = &mut self.enemies[index];
        if bot && down.is_none() {
            if deathmatch || crew && e.career.is_some() {
                let mind = &mut e.mind;
                if mind.next_mistake == 0. {
                    mind.next_mistake = self.seconds + 3. + bot_habit(e.identity, 113) * 5.;
                }
                if self.seconds >= mind.next_mistake {
                    mind.next_mistake = self.seconds + 4. + 5. * roll(&mut self.random);
                    let rate = if novice {
                        0.22
                    } else {
                        [0.16, 0.11, 0.07, 0.045, 0.026, 0.016][tier]
                    };
                    if visible && roll(&mut self.random) < 2. * rate {
                        mind.hesitate_until = self.seconds + 0.22 + 0.43 * roll(&mut self.random);
                    }
                }
                if !visible
                    || mind
                        .flank
                        .is_some_and(|(_, who, until)| Some(who) != id || until <= self.seconds)
                {
                    mind.flank = None;
                }
                if visible
                    && e.courage > 0.65
                    && self.seconds >= mind.next_decision
                    && d > 1.8
                    && self.seconds >= mind.reload_until
                {
                    mind.next_decision = self.seconds + 1.2 + 0.65 * e.patience;
                    let a = (target[1] - xy[1]).atan2(target[0] - xy[0]) + e.lane * 0.8;
                    let goal = [xy[0] + 1.65 * a.cos(), xy[1] + 1.65 * a.sin()];
                    if walk_segment(&self.grid, xy, goal) {
                        mind.flank = id.map(|who| (goal, who, self.seconds + 1.2));
                    }
                }
            }
            if visible {
                if e.memory <= 0. {
                    let (lo, hi, _, _) = BOT_TIERS[tier];
                    e.reaction = if novice {
                        0.72 + roll(&mut self.random) * 0.40
                    } else {
                        let offset = if deathmatch && e.persona == Persona::Duelist {
                            0.025
                        } else {
                            0.
                        };
                        (lo - offset).max(0.035) + roll(&mut self.random) * (hi - lo)
                    };
                }
                if crew {e.reaction=e.reaction.min(0.32-0.19*aim_skill);}
                e.memory = 1.35;
                e.last_seen = target;
            }
        }
        let goal_yaw = if !visible && d<0.45 && let Some(round)=&self.search {
            let site=if distance(xy,round.sites[0])<distance(xy,round.sites[1]) {round.sites[0]} else {round.sites[1]};
            (site[1]-xy[1]).atan2(site[0]-xy[0])+0.6*(self.seconds*1.4+index as f64).sin()
        }else{(target[1] - xy[1]).atan2(target[0] - xy[0])};
        let ready = if deathmatch {
            e.mind.aim.track(
                &mut e.yaw,
                goal_yaw,
                (aim_height - 0.52).atan2(d.max(0.2)),
                aim_skill,
                visible,
                dt,
                &mut self.random,
            )
        } else if crew {
            let look = if visible || down.is_some() {goal_yaw}
                else if let Some((bearing,until))=e.mind.check_bearing && until>self.seconds {bearing}
                else if e.memory>0. {goal_yaw}
                else {goal_yaw+0.76*(self.seconds*1.55+index as f64*1.8).sin()};
            let limit=(5.5+aim_skill*2.)*dt;
            e.yaw=wrap(e.yaw+wrap(look-e.yaw).clamp(-limit,limit));
            wrap(goal_yaw-e.yaw).abs() < (0.20/d.max(0.1)).clamp(0.025,0.16)
        } else {
            e.yaw = goal_yaw;
            true
        };
        if let Some(id) = id
            && down.is_none()
            && d <= range && lure.is_none()
            && visible
            && ready
            && (!deathmatch || self.seconds >= e.mind.hesitate_until)
            && e.wait == 0.
            && (!bot || e.reaction <= 0.)
        {
            let id = if crew {
                let v=[target[0]-xy[0],target[1]-xy[1]];
                self.enemies.iter().enumerate().filter(|(_,p)|!p.crew && p.hp>0. && distance(xy,p.xy)<d
                    && (p.xy[0]-xy[0])*v[0]+(p.xy[1]-xy[1])*v[1]>0.
                    && swept_circle(xy,v,p.xy,self.rules.enemies[p.class].radius)<1.
                    && self.crew_segment(xy,p.xy,false))
                    .min_by(|(_,a),(_,b)|distance(xy,a.xy).total_cmp(&distance(xy,b.xy)))
                    .map_or(id,|(i,_)|Target::Enemy(i))
            } else {id};
            let d = if crew {self.live_target(id).map_or(d,|p|distance(xy,p))} else {d};
            let e = &mut self.enemies[index];
            let attack_origin=Some(e.xy);
            if empty && let Target::Enemy(victim) = id {
                e.wait = KNIFE_RECOVERY;
                e.mind.knife = KNIFE_TIME;
                let slot = self.players.len()+index;
                append_match_action(&mut self.actions,self.seconds,slot,"melee",self.rules.weapons[e.weapon].id.clone());
                if self.watching.contains(&Some(slot)) {self.players[0].sound_flags |= 16;}
                if self.participant_hit(slot, id, KNIFE_DAMAGE, attack_origin, false) {
                    self.crew_kill(index,victim,false);
                }
                return;
            }
            if crew {
                if e.clip <= 0 {return;}
                e.clip -= 1;
                record_shot(&mut self.cues,&mut self.shot_serial,self.seconds,Target::Enemy(index),xy);
            }
            if deathmatch {
                if e.clip == 0 {
                    if e.reserve == 0 {
                        if e.weapon == e.primary {
                            if self.rules.weapons.get(e.sidearm).is_some_and(|w| w.sidearm) {
                                e.weapon = e.sidearm;
                                e.clip = e.side_clip;
                                e.reserve = e.side_reserve;
                                e.wait = 0.25;
                            }
                        } else if deathmatch && d < 1.45 {
                            e.wait = 0.8;
                            let eliminated = self.participant_hit(self.players.len()+index,id,50.,attack_origin,false);
                            if eliminated {self.elimination(self.players.len()+index,id);}
                            if eliminated {
                                if let Target::Player(v) = id {
                                    self.save_replay(v, self.players.len() + index);
                                }
                                self.enemies[index].career_elimination(None);
                                let r = &mut self.enemies[index].record;
                                r[0] += 1;
                                r[2] += 100;
                                r[3] += 100;
                                self.log_action(self.players.len()+index,"kill","melee".into());
                                self.bot_air_credit(index);
                            }
                        }
                        return;
                    }
                    return;
                }
                e.clip -= 1;
                record_shot(
                    &mut self.cues,
                    &mut self.shot_serial,
                    self.seconds,
                    Target::Enemy(index),
                    xy,
                );
            }
            if crew||deathmatch {
                append_match_action(&mut self.actions,self.seconds,self.players.len()+index,"shot",
                    format!("{}\t{}\t{}\t{:.3}\t{:.3}\t{:.4}\t{:.4}",self.rules.weapons[e.weapon].id,e.clip,e.mind.upgrade,xy[0],xy[1],e.yaw,e.mind.aim.pitch));
            }
            e.attack = if deathmatch { 0.18 } else if guard.is_some() {0.55} else if crew {0.23} else {0.75};
            if ranged {
                // Both split seats share speakers. Emit each report once, at the nearer listener's gain.
                let gain = self.listeners.iter().flatten().map(|&at| 1. / (1. + distance(at, xy) * 0.22)).fold(0., f64::max);
                if gain > 0.04 && gain >= self.players[0].nearby_shot.1 {
                    self.players[0].nearby_shot = (guard.map_or(1 + e.weapon as i32,|r|r.stats().5), gain);
                }
            }
            if !deathmatch && !crew && (self.scene.facades.is_empty() || self.rules.enemies[e.class].infected) {
                if let Target::Player(seat) = id { self.players[seat].sound_flags |= 1 << 18; }
            }
            if !deathmatch
                && !crew
                && !c.infected
                && ranged
                && !self.scene.facades.is_empty()
                && self.seconds >= self.guard_voice_after
            {
                if let Target::Player(seat) = id {
                    self.players[seat].sound_flags |= 512u32 << (index % 3);
                    self.guard_voice_after = self.seconds + 8.;
                }
            }
            e.wait = if crew {
                let rate=self.rules.weapons[e.weapon].fire_rate;
                (rate*(1.42-0.32*aim_skill)+0.04)*(1.+roll(&mut self.random)*0.12)
            } else if deathmatch {
                let weapon = &self.rules.weapons[e.weapon];
                let scale = if novice {
                    1.46
                } else {
                    [1.28, 1.14, 1.0, 0.91, 0.80, 0.69][tier]
                };
                weapon.role.delay(
                    weapon.fire_rate,
                    scale,
                    aim_skill,
                    &mut e.mind.burst,
                    &mut self.random,
                )
            } else if let Some(role) = guard {
                role.stats().2*(0.86+0.36*roll(&mut self.random))
            } else if ranged {
                1.2
            } else {
                0.78
            };
            let factor = if deathmatch || crew {
                match self.skill {
                    1 => 0.64,
                    2 => 0.90,
                    3 => 1.18,
                    _ if novice => 0.52,
                    _ => 0.62 + tier as f64 * 0.11,
                }
            } else {
                1.
            };
            if deathmatch {
                let weapon = &self.rules.weapons[e.weapon];
                let pellets = weapon.pellets.clamp(1, 8);
                let total = weapon.role.damage(&mut self.random) * e.career_damage();
                let spread = weapon.spread * (1. - e.career_perk(1)) * if d > 3.2 { weapon.ads_spread } else { 1. };
                let (yaw, pitch) = (e.yaw, e.mind.aim.pitch);
                for _ in 0..pellets {
                    let angle = yaw + (roll(&mut self.random) * 2. - 1.) * spread;
                    let slope = (pitch + (roll(&mut self.random) * 2. - 1.) * spread * 0.35).tan();
                    if let Some((victim, head)) = self.bot_ray(index, angle, slope) {
                        if self.participant_hit(
                            self.players.len()+index,
                            victim,
                            total / pellets as f64 * if head { 1.42 } else { 1. }, attack_origin,head,
                        ) {
                            if let Target::Player(v) = victim {
                                self.save_replay(v, self.players.len() + index);
                            }
                            self.elimination(self.players.len()+index,victim);
                            self.enemies[index].career_elimination(Some(head));
                            self.log_action(self.players.len()+index,if head{"headshot_kill"}else{"kill"},format!("{victim:?}"));
                            let r = &mut self.enemies[index].record;
                            r[0] += 1;
                            r[2] += 100;
                            r[3] += 100;
                            self.bot_air_credit(index);
                        }
                    }
                }
            } else if let Some(role) = guard {
                let (speed,stance) = match id {
                    Target::Player(i) => {let p=&self.players[i]; (p.velocity[0].hypot(p.velocity[1]),p.stance)}
                    Target::Enemy(_) => (0.,0),
                };
                if roll(&mut self.random) < role.hit(d,speed,stance,self.wave) {
                    let category=c.damage+(self.wave.saturating_sub(2) as f64/c.damage_every.max(1.)).floor();
                    let damage=(0.72*role.stats().3+0.28*category.clamp(4.,18.))*(0.78+0.38*roll(&mut self.random));
                    self.impact_armor(id,damage,attack_origin,false,0.62);
                }
            } else if !ranged || roll(&mut self.random) < factor * (0.82 - d * 0.045).max(0.28) {
                let damage = c.damage + (self.wave.saturating_sub(2) as f64 / c.damage_every.max(1.)).floor();
                let crew_damage = if crew {
                    let weapon = &self.rules.weapons[e.weapon];
                    let pellets=1.+(weapon.pellets.max(1)-1) as f64*(1.-d*0.085).clamp(0.15,1.);
                    weapon.damage*pellets*e.career_damage()*(1.+0.085*e.mind.upgrade as f64)
                } else {0.};
                let eliminated = if crew {self.participant_hit(self.players.len()+index,id,crew_damage,attack_origin,false)} else {self.impact_armor(id,damage*(1.+night*0.58),attack_origin,false,0.68)};
                if eliminated && crew && let Target::Enemy(victim) = id {
                    self.crew_kill(index,victim,true);
                }
            }
        }
        if !bot && down.is_none() && visible && d <= c.radius.max(0.18)+0.32 && lure.is_none() {
            return;
        }
        let decoy=lure;
        let flank = self.enemies[index]
            .mind
            .flank
            .filter(|(goal, _, _)| visible && walk_segment(&self.grid, xy, *goal))
            .map(|x| x.0);
        let aim = if let Some(flank) = flank {
            flank
        } else if let Some(lure) = decoy {
            lure
        } else if visible {
            target
        } else if let Some(Target::Player(seat)) = id
            && down.is_none()
            && !bot
        {
            self.path
                .get(seat)
                .and_then(|field| path_step(field, self.scene, xy))
                .unwrap_or(target)
        } else if crew || (deathmatch && !self.rules.props.is_empty() && walk_segment(&self.grid, xy, target)) {
            self.crew_route(xy,target).map_or(xy,|(_,step)|step)
        } else if bot && walk_segment(&self.grid, xy, target) {
            target
        } else {
            let key = (target[0] as i32, target[1] as i32);
            if self.routes.len() >= 32 && !self.routes.contains_key(&key) {
                self.routes.clear();
            }
            let field = self
                .routes
                .entry(key)
                .or_insert_with(|| build_field(&self.grid, self.scene, target));
            if bot && self.team_deathmatch {
                // Different teammates prefer different equal-cost routes. Avoid a queue
                // at one exit without ever increasing path cost or consulting hidden opponents.
                let next=neighbors(xy[0] as i32,xy[1] as i32);
                let cost=|[x,y]:[i32;2]| if x<0 || y<0 || x>=self.scene.width as i32 || y>=self.scene.height as i32 {u16::MAX}
                    else {field[y as usize*self.scene.width+x as usize]};
                let here=cost([xy[0] as i32,xy[1] as i32]);
                (0..4).map(|j|next[(index/2+j)%4]).filter(|&cell|cost(cell)<here)
                    .map(|[x,y]|[x as f64+0.5,y as f64+0.5])
                    .min_by_key(|&p|self.enemies.iter().enumerate().filter(|(i,e)|*i!=index &&
                        (*i&1)==(index&1) && e.hp>0. && distance(e.xy,p)<0.85).count())
                    .unwrap_or(target)
            }else{path_step(field, self.scene, xy).unwrap_or(target)}
        };
        let a = (aim[1] - xy[1]).atan2(aim[0] - xy[0]);
        let crowd=self.enemies.len();
        let enemy=&mut self.enemies[index];
        if !bot && self.seconds>=enemy.mind.tactic_until {
            let flank=(0.16+self.wave as f64*0.035+c.flank*1.8+if c.infected {0.08} else {0.}).clamp(0.14,if c.infected {0.76}else{0.68});
            let chance=roll(&mut self.random);
            enemy.mind.tactic=if d>2.6 && self.wave>=2 && chance<flank {HordeTactic::Flank}
                else if chance<flank+(if c.infected {0.03} else if c.armored || c.key=="brute" {0.2} else {0.08}) && crowd>=5 {HordeTactic::Guard}
                else {HordeTactic::Pressure};
            enemy.mind.tactic_until=self.seconds+1.2+1.5*roll(&mut self.random);
        }
        let tactic=enemy.mind.tactic;
        let rush=!bot && decoy.is_none() && (self.seconds<self.rush_until || tactic==HordeTactic::Rush);
        let pressure=enemy.mind.pressure;
        let speed = if deathmatch {
            let pace=2.15 + (class % 6) as f64 * 0.22;
            if self.search.is_some() && !visible {
                // Stay with the squad on approach, then move carefully around
                // the site. A live objective overrides caution for defenders.
                if self.search.as_ref().is_some_and(|r|r.armed.is_some()) {pace.min(2.85)}
                else if d<5. {pace*0.60} else {pace*0.81}
            } else {pace}
        } else if crew {
            2.35
        } else {
            let base=(c.speed+c.speed_growth*self.wave.saturating_sub(1) as f64+0.008*self.wave.saturating_sub(10) as f64).max(0.42);
            enemy.mind.phase+=dt*(4.+base);
            let boost=if rush {(1.16+self.wave as f64*0.012+pressure*0.1).clamp(1.16,1.38)}
                else if tactic==HordeTactic::Flank {1.04} else {1.+pressure*0.04};
            let red=if c.key=="red_eye_stalker" && visible && d>1.6 && decoy.is_none(){0.08+pressure*0.1}else{0.};
            base*(boost+red)*(1.+night*0.46)*if enemy.mind.slow_left>0. {(1.-enemy.mind.slow).clamp(0.18,1.)} else if enemy.hurt>0. {0.55} else {1.}
        };
        let delta = if let Some(role) = guard && visible && d <= range && decoy.is_none() {
            let preferred=role.stats().1;
            let forward=if d>preferred*1.18 {1.} else if d<preferred*0.72 {-0.85} else {0.};
            let side=(self.seconds*0.72+index as f64*1.9).sin()*0.24;
            let rate=match role {GuardRole::Rifle=>0.46,GuardRole::Smg=>0.62,_=>0.52};
            [(a.cos()*forward-a.sin()*side)*rate,(a.sin()*forward+a.cos()*side)*rate]
        // Reach the actual supply approach tile; a 0.21 stop margin could
        // strand an empty bot just outside the player's 1.35 use radius.
        } else if bot && !visible && distance(xy, target) <
            (if crew && self.enemies[index].mind.supply_goal==Some(target) {0.035}else{0.21}) {
            [0., 0.]
        } else if flank.is_some() {
            if distance(xy, aim) > 0.18 {
                [a.cos(), a.sin()]
            } else {
                [0., 0.]
            }
        } else if bot && visible && down.is_none() && decoy.is_none() {
            let pressured = crew && (self.enemies[index].hp < 40. || self.enemies[index].mind.reload_until > self.seconds);
            let gap = BOT_TIERS[tier].3
                + if pressured { 2. } else {
                    match self.enemies[index].effective_persona(self.skill) {
                        Persona::Anchor => 0.55,
                        Persona::Rusher => -0.55,
                        _ => 0.,
                    }
                };
            let forward = if pressured { if d<gap {-1.} else {0.} } else if d > gap + 0.5 {
                1.
            } else if d < gap - 0.75 {
                -0.55
            } else {
                0.04
            };
            let e = &self.enemies[index];
            let side = if deathmatch && self.seconds < e.mind.hesitate_until {
                0.
            } else {
                e.lane
                    * (self.seconds * (1.5 + e.courage) + index as f64 * 2.4).sin()
                    * (0.16 + tier as f64 * 0.045)
            };
            [
                a.cos() * forward - a.sin() * side,
                a.sin() * forward + a.cos() * side,
            ]
        } else {
            [a.cos(), a.sin()]
        };
        let mut delta=delta;
        if visible && self.hill_runner(index) && self.enemies[index].hp>=40. &&
            self.enemies[index].mind.reload_until<=self.seconds && self.inside_hardpoint(xy) &&
            !self.inside_hardpoint([xy[0]+0.32*delta[0],xy[1]+0.32*delta[1]]) {
            let goal=self.hardpoint_bot_goal(index);
            let divisor=distance(xy,goal).max(1.);
            delta=[(goal[0]-xy[0])/divisor,(goal[1]-xy[1])/divisor];
        }
        if crew && visible && (d<3.8 || self.enemies[index].hp<40. || self.enemies[index].mind.reload_until>self.seconds)
            && let Some(goal)=self.escape_lane(index,target) {
            let len=distance(xy,goal).max(0.01);
            delta=[(goal[0]-xy[0])/len,(goal[1]-xy[1])/len];
        }
        if !bot && guard.is_none() {
            let e=&self.enemies[index];let phase=e.mind.phase;
            let mut side=if decoy.is_none() && d>1.35 {c.flank*(phase*0.32+c.frame as f64).sin()+(phase*0.45+c.frame as f64).sin()*(0.06+(crowd as f64*0.004).min(0.13))}else{0.};
            if visible && decoy.is_none() && tactic==HordeTactic::Flank && d>2.05 {side+=e.lane*(0.28+c.flank*1.65+self.wave as f64*0.018).clamp(0.28,0.72);}
            else if visible && decoy.is_none() && tactic==HordeTactic::Guard && d>1.65 {side+=e.lane*(0.2+pressure*0.18);}
            if e.mind.blocked_time>0.42 {side+=(if e.mind.unstick_side<0.{-1.}else{1.})*e.mind.blocked_time.clamp(0.25,1.4)*0.58;}
            delta[0]-=a.sin()*side;delta[1]+=a.cos()*side;
            let mut pack=[0.,0.];let mut n=0;
            for (i,other) in self.enemies.iter().enumerate().filter(|(_,o)|!o.crew && o.hp>0.) {
                if i==index {continue;}
                let ox=other.xy[0]-xy[0];let oy=other.xy[1]-xy[1];let sq=ox*ox+oy*oy;
                if sq>11.56 {continue;}
                if sq>0.25 && sq<11.56 {pack[0]+=ox;pack[1]+=oy;n+=1;}
                let gap=sq.sqrt();let want=c.radius+self.rules.enemies[other.class].radius+0.18;
                if gap>0.001 && gap<want {let scale=(want-gap)*c.avoid.max(0.75)/gap;
                    delta[0]+=(xy[0]-other.xy[0])*scale;delta[1]+=(xy[1]-other.xy[1])*scale;}
            }
            let plen=pack[0].hypot(pack[1]);
            if visible && n>=2 && d>2.8 && tactic!=HordeTactic::Flank && plen>0.001 {
                let gain=match tactic {HordeTactic::Rush=>0.16,HordeTactic::Guard=>0.08,_=>0.1}/plen;
                delta[0]+=pack[0]*gain;delta[1]+=pack[1]*gain;
            }
            let len=delta[0].hypot(delta[1]).max(0.001);delta=delta.map(|v|v/len);
        }
        // Finish a distant peek before choosing another exit. Otherwise a hurt
        // teammate at cover can lose sight on the same frame they turn to aim.
        if crew && visible && self.enemies[index].hp<40. && !self.scene.facades.is_empty() && d>=3.8 && (!ready || self.enemies[index].reaction>0.) && wait<=0. && self.enemies[index].clip>0 {
            delta=[0.,0.];
        }
        // A knockback or revive can leave bodies overlapping. Only allow steps
        // out of an overlap, never steps into or through another actor.
        let blocks_step = |at: [f64; 2], dst: [f64; 2], min: f64| {
            distance(at, dst) < min && (!crew ||
                (xy[0]-at[0])*(dst[0]-xy[0]) + (xy[1]-at[1])*(dst[1]-xy[1]) < 0.)
        };
        let obstructed=|dst| {
                ((crew || deathmatch && !self.rules.props.is_empty()) && !self.crew_segment(xy,dst,true)) || self.players
                    .iter()
                    .any(|p| p.hp > 0. && blocks_step(p.xy, dst, 0.31))
                    || self
                        .enemies
                        .iter()
                        .enumerate()
                        .any(|(i, e)| i != index && e.hp > 0. && blocks_step(e.xy, dst, 0.32))
            };
        let radius=if bot {0.22}else{c.radius.max(0.18)};
        let mut new=move_xy(&self.grid,xy,delta.map(|v|v*dt*speed),radius,obstructed);
        if bot {
            // Stick to a short sidestep until clear of the other body's radius.
            // A one-tick sidestep just oscillates behind a stationary player.
            let mut bypass=self.enemies[index].mind.bypass;
            let mut probe=self.enemies[index].mind.recovery_probe;
            let mut anchor=self.enemies[index].mind.crew_anchor;
            let mut detour_until=self.enemies[index].mind.detour_until;
            let mut relocate=false;
            if crew {
                // The short path probe resets on sight or arrival. Repeatedly
                // peeking a corner or switching goals is not actual progress.
                let e=&self.enemies[index];
                if e.attack>0. || e.mind.knife>0. || !anchor.is_some_and(|(at,_)| distance(xy,at)<0.75) {
                    anchor=Some((xy,self.seconds));
                } else if anchor.is_some_and(|(_,since)|self.seconds-since>=2.5) {
                    relocate=true;
                    anchor=Some((xy,self.seconds));
                    detour_until=self.seconds+0.7;
                    bypass=None;
                    probe=None;
                }
            }
            let mut stalled=false;
            if visible || distance(xy,target)<0.45 {probe=None;}
            else if !probe.is_some_and(|(_,until)|until>self.seconds) {
                stalled=probe.is_some_and(|(anchor,_)|distance(xy,anchor)<0.3);
                probe=Some((xy,self.seconds+0.85));
            }
            let travel=dt*speed;
            if (visible || distance(xy,target)<0.45) && self.seconds>=detour_until {
                bypass=None;
            } else {
                if bypass.is_some_and(|(goal,until)|until<=self.seconds || distance(goal,xy)<0.06) {
                    bypass=None;
                }
                let progress=(new[0]-xy[0])*delta[0]+(new[1]-xy[1])*delta[1];
                if stalled || relocate {
                    let mut best=0.;
                    let directions=if relocate {16}else{8};
                    for j in (if relocate {0}else{1})..directions {
                        let angle=a+j as f64*2.*PI/directions as f64;
                        for step in 1..=if relocate {8}else{6} {
                            let d=0.2*step as f64;
                            let goal=[xy[0]+d*angle.cos(),xy[1]+d*angle.sin()];
                            if !walk_segment(&self.grid,xy,goal) || obstructed(goal) {break;}
                            let bias=if relocate && visible {-0.35}else{0.35};
                            let value=d+bias*(angle-a).cos();
                            let until=if relocate {detour_until}else{self.seconds+0.56};
                            if value>best {best=value;bypass=Some((goal,until));}
                        }
                    }
                }
                if bypass.is_none() && progress<travel*0.28 {
                    let sign=if index%2==0 {1.} else {-1.};
                    for side in [sign,-sign] {
                        let goal=[xy[0]-a.sin()*0.55*side,xy[1]+a.cos()*0.55*side];
                        if walk_segment(&self.grid,xy,goal) && !obstructed(goal) {
                            bypass=Some((goal,self.seconds+0.5));
                            break;
                        }
                    }
                }
                if let Some((goal,_))=bypass {
                    let step=(travel/distance(xy,goal).max(0.001)).min(1.);
                    let side=move_xy(&self.grid,xy,[(goal[0]-xy[0])*step,(goal[1]-xy[1])*step],radius,obstructed);
                    if distance(side,xy)>travel*0.3 {new=side;} else {bypass=None;}
                }
            }
            let mind=&mut self.enemies[index].mind;
            mind.recovery_probe=probe;
            mind.crew_anchor=anchor;
            mind.detour_until=detour_until;
            if relocate {mind.estimate=None;}
            if stalled || relocate {mind.patrol=None;mind.cover=None;mind.supply_goal=None;mind.sweep=None;mind.supply_check=self.seconds+0.65;}
            mind.bypass=bypass;
        } else if guard.is_none() && speed>0. && distance(new,xy)<speed*dt*0.15 && decoy.is_none() {
            new=move_xy(&self.grid,xy,[a.cos()*dt*speed,a.sin()*dt*speed],radius,obstructed);
        }
        self.enemies[index].xy = new;
        let mind = &mut self.enemies[index].mind;
        if bot && distance(new,xy)<dt*speed*0.13 {mind.evade=None;}
        if !bot && guard.is_none() && speed>0. {
            if distance(new,xy)<speed*dt*0.15 {
                mind.blocked_time+=dt;
                if mind.blocked_time>if self.scene.facades.is_empty(){1.1}else{0.78} {
                    mind.unstick_side=if mind.unstick_side<0.{1.}else{-1.};mind.blocked_time=0.18;
                }
            }else{mind.blocked_time=(mind.blocked_time-dt*2.5).max(0.);}
        }
        mind.stride = advance_stride(&mut mind.travel, distance(new, xy), dt);
    }

    fn bot_ray(&self, shooter: usize, yaw: f64, slope: f64) -> Option<(Target, bool)> {
        let at = self.enemies[shooter].xy;
        let (s, c) = yaw.sin_cos();
        let mut depth = self
            .grid
            .cast_wall(at, [c, s])
            .map_or(24., |w| w.distance.min(24.));
        let mut best = None;
        let mut test = |target, xy: [f64; 2], z: f64, h: f64| {
            let (dx, dy) = (xy[0] - at[0], xy[1] - at[1]);
            let along = dx * c + dy * s;
            let lateral = dx * s - dy * c;
            if along <= 0. || lateral.abs() > 0.34 {
                return;
            }
            let half = (0.34_f64.powi(2) - lateral * lateral).sqrt();
            let mut entry = (along - half).max(0.02);
            let mut exit = (along + half).min(depth);
            if slope.abs() < 1e-9 {
                if 0.52 < z || 0.52 > z + h {
                    return;
                }
            } else {
                let a = (z - 0.52) / slope;
                let b = (z + h - 0.52) / slope;
                entry = entry.max(a.min(b));
                exit = exit.min(a.max(b));
            }
            if entry <= exit && entry < depth {
                depth = entry;
                best = Some((
                    target,
                    0.52 + slope * entry >= z + h * 0.83 && lateral.abs() < 0.34 * 0.65,
                ));
            }
        };
        for (i, p) in self.players.iter().enumerate().filter(|(_, p)| p.hp > 0.) {
            test(
                Target::Player(i),
                p.xy,
                p.z,
                [0.9, 0.6, 0.24][p.stance as usize],
            );
        }
        for (i, e) in self
            .enemies
            .iter()
            .enumerate()
            .filter(|(i, e)| *i != shooter && e.hp > 0.)
        {
            test(Target::Enemy(i), e.xy, 0., 0.9);
        }
        best.filter(|(target,_)| !self.allies(Target::Enemy(shooter),*target)
            && !self.bot_cover(at, [c,s], slope, depth))
    }
}

fn advance_stride(travel: &mut f64, delta: f64, dt: f64) -> f64 {
    *travel = (*travel + delta * 4. * std::f64::consts::TAU / 3.).rem_euclid(std::f64::consts::TAU);
    if delta > 0.12 * dt { travel.sin() } else { 0. }
}
impl Opponent {
    pub fn melee_phase(&self) -> f64 {
        if self.mind.knife > 0. {1. - self.mind.knife / KNIFE_TIME} else {0.}
    }

    pub fn reload_pose(&self, seconds: f64, weapon: &Weapon) -> (Option<usize>, f64) {
        if self.mind.knife > 0. {return (Some(3), 0.);}
        let left = self.mind.reload_until - seconds;
        if left <= 0. || weapon.reload <= 0. {
            return (None, 0.);
        }
        (player_pose(weapon.art_group, 0, 0, left, 0., 0.), 1. - (left / weapon.reload).min(1.))
    }

    pub fn stride(&self) -> f64 {
        self.mind.stride
    }
    pub fn zombie_lean(&self)->f64{
        let gait=if self.mind.stride!=0. {self.mind.phase.sin()} else {0.};
        let [_,_,side,kind]=self.mind.hit_pose;
        0.025*gait+side*self.hit_pulse()*(0.04+kind*0.018)+0.04*((self.attack/0.58).clamp(0.,1.)*PI).sin()
    }
    pub fn hit_pulse(&self)->f64{let [t,d,_,_]=self.mind.hit_pose;if d>0.{(t/d).clamp(0.,1.)}else{0.}}
}
impl Player{
    /// Desktop artwork is blended in two passes; a fitted optic deliberately does a clean switch.
    pub fn view_layers(&self,optic:bool)->[f64;2] {
        let a=if self.reload>0. {0.}else{self.ads.clamp(0.,1.)};
        let ready=self.sprint_pose*(1.-(1.5*a).min(1.))<0.22;
        if optic {return if a>=0.5&&ready {[0.,1.]}else{[1.,0.]};}
        [(1.-a*1.45).clamp(0.,1.), if ready{((a-0.04)/0.72).clamp(0.,1.)}else{0.}]
    }
    /// Pixel displacement on the 540-high reference, rotation in radians and scale about the image centre.
    pub fn reticle(&self,w:&Weapon)->[i32;2]{
        let kind=if w.id=="bunker_beacon70"{2}else if matches!(w.role,BotWeapon::Sidearm){1}else{0};
        let gap=(4.+if matches!(w.role,BotWeapon::Shotgun){4.}else{0.}+self.velocity[0].hypot(self.velocity[1])*0.8+self.z.abs()*6.+self.view_guns[self.weapon][0]*3.+self.fire_flash*35.-self.stance as f64).clamp(2.,24.);
        [kind,(gap*100.).round() as i32]
    }
    pub fn reload_insert(t:f64)->f64{
        const KEYS:[f64;16]=[0.,-2.,-6.,-10.,-5.,3.,8.,11.,7.,1.,-6.,-9.,3.,5.,2.,0.];
        let u=t.clamp(0.,1.)*15.;let i=(u as usize).min(14);let f=u-i as f64;
        KEYS[i]+(KEYS[i+1]-KEYS[i])*f*f*(3.-2.*f)
    }
    pub fn view_pose(&self,w:&Weapon,aim:bool)->[f64;4] {
        let [recoil,_,kx,ky,pump_timer]=self.view_guns[self.weapon];
        let f=recoil*recoil;
        let p=if self.reload>0. {1.-self.reload/self.reload_length}else{0.};
        let pulse=|lo:f64,hi:f64| if p<=lo||p>=hi {0.} else {((p-lo)/(hi-lo)*PI).sin()};
        let (out,ins,seat,rack,end)=(pulse(0.04,0.36),pulse(0.34,w.reload_commit+0.08),pulse(w.reload_commit-0.08,w.reload_commit+0.18),pulse(w.reload_commit+0.03,0.96),pulse(0.78,0.99));
        let shotgun=matches!(w.role,BotWeapon::Shotgun);
        let a=if self.reload>0. {0.}else{self.ads};
        let sprint=self.sprint_pose*(1.-(1.5*a).clamp(0.,1.));
        let [x,y,angle,speed,slot]=w.sway;
        let pump=if shotgun{(pump_timer*PI).sin()+rack*0.88}else{0.};
        if aim {
            let free=1.-((a-0.08)/0.62).clamp(0.,1.);
            let thompson=w.id=="ww2_thompson_m1a1";
            return [free*(f*if shotgun{7.}else{-4.}+kx*0.28+(self.bob*speed*1.2).sin()*x*0.08),
                free*if thompson{self.bob.sin()*1.2+f*14.+ky*0.28}else{self.bob.sin()*2.2+f*if shotgun{26.}else{18.}+pump*10.+ky*0.34},
                free*(f*if shotgun{-0.012}else{0.012}+kx*0.0009),1.+free*f*0.012];
        }
        let bob=if self.velocity[0].hypot(self.velocity[1])>0.12 {7.+6.*sprint}else{1.5};
        let moving=(self.bob*0.09).sin().abs();
        let sway=moving*(1.-a*0.78);
        let kick_x=kx*(1.-0.58*a);
        let twist=-out*0.68+ins*0.44-seat*0.24+rack*if shotgun{-0.36}else{0.48}+end*0.12;
        let insert=Self::reload_insert(p);
        [insert+f*if shotgun {22.}else{-10.}-74.*out+46.*ins-26.*seat+rack*if shotgun{34.}else{-24.}+12.*end+36.*sprint+kick_x+(self.bob*speed*0.42+slot).sin()*x*sway,
         insert*0.62+self.bob.sin()*(bob+(2.2-bob)*a)+f*w.presentation[0]*(1.-0.44*a)+82.*out+150.*ins+66.*seat+46.*rack-18.*end+76.*sprint-42.*a.min(0.7)+ky*(1.-0.52*a)+(self.bob*speed*0.34+slot).cos()*y*sway+pump*28.,
         f*if shotgun{-0.035}else{0.045}+(twist+insert*0.014)*0.18+sprint*0.14+(self.bob*speed*0.28).sin()*angle*moving*(1.-a*0.82)+kick_x*0.002,
         1.+f*0.035-(out*0.68+ins*1.15+seat*0.42+rack*0.34)*0.045+rack*0.014]
    }
}
pub fn shoulder_canvas(aspect: f64) -> [f64; 4] {
    let width = 540. * aspect.max(0.1);
    let height = (540. * 0.54_f64).min((width / 2. - 32.).max(1.) / 0.8);
    let w = height * 0.8;
    let cx = (width * 0.38).min(width / 2. - w / 2. - 32.);
    [
        (cx - w / 2.) / width,
        1. - 51. / 540. - height * 0.9375 / 540.,
        w / width,
        height / 540.,
    ]
}
/// Convert the Windows screen-pixel actor canvas to a depth-tested GLES billboard.
/// Height is based on forward depth; width on the same pixel scale, not horizontal FOV.
pub fn peer_canvas(
    view: [f64; 2],
    yaw: f64,
    fov: f64,
    aspect: f64,
    xy: [f64; 2],
) -> Option<[f64; 2]> {
    let (s, c) = yaw.sin_cos();
    let (dx, dy) = (xy[0] - view[0], xy[1] - view[1]);
    let depth = dx * c + dy * s;
    if depth <= 0.05 || (-dx * s + dy * c).abs() >= depth * (fov * 0.64).tan() {
        return None;
    }
    let h = 0.9 * depth / depth.max(0.1);
    Some([h, 2. * (fov * 0.5).tan() / aspect.max(0.1)])
}
pub fn actor_shear(dir: usize, walk: f64, kick: f64) -> f64 {
    let side = (dir as f64 * std::f64::consts::FRAC_PI_4).sin();
    -(0.8 * walk - 3. * kick.clamp(0., 1.) * side).to_radians() * 0.55
        + (walk * 0.7 - kick.clamp(0., 1.) * side * 1.4) / 320.
}
impl Player {
    pub fn action_phase(&self) -> [f64; 3] {
        let phase = |left: f64, total: f64| {
            if left > 0. {
                (1. - left / total.max(0.01)).clamp(0., 1.)
            } else {
                0.
            }
        };
        [
            phase(self.reload, self.reload_length),
            phase(self.knife, 0.38),
            phase(self.throw_anim, 0.46),
        ]
    }
}
pub fn pose_motion(
    dir: usize,
    stance: u8,
    pose: Option<usize>,
    stride: f64,
    recoil: f64,
    action: [f64; 3],
    shotgun: bool,
    commit: f64,
) -> [f64; 2] {
    let [reload, melee, throwing] = action;
    let side = (dir as f64 * std::f64::consts::FRAC_PI_4).sin();
    let pulse = |p: f64, a: f64, b: f64| {
        if p > a && p < b {
            ((p - a) / (b - a) * PI).sin()
        } else {
            0.
        }
    };
    let mut shear = actor_shear(dir, stride, recoil);
    let mut scale = match (stance, pose) {
        (1, None) => 0.8,
        (1, Some(k)) if k != 0 => 0.72,
        (2, Some(2..=4)) => 0.38,
        _ => 1.,
    };
    if reload > 0. && melee == 0. && throwing == 0. {
        let (a, b, c, d, e) = (
            pulse(reload, 0.04, 0.36),
            pulse(reload, 0.34, commit + 0.08),
            pulse(reload, commit - 0.08, commit + 0.18),
            pulse(reload, commit + 0.03, 0.96),
            pulse(reload, 0.78, 0.99),
        );
        shear -= side
            * 7f64.to_radians()
            * 0.55
            * (-0.68 * a + 0.44 * b - 0.24 * c + d * if shotgun { -0.36 } else { 0.48 } + 0.12 * e);
        scale *= 1. - 4. * (0.68 * a + 1.15 * b + 0.42 * c + 0.34 * d) / 180.;
    }
    let (p, start, end, release, finish, gains, vertical) = if pose == Some(3) {
        (
            melee,
            0.,
            0.38,
            0.22,
            0.72,
            [0.035, -0.085, 0.018],
            [0.025, -0.065],
        )
    } else if pose == Some(4) {
        (
            throwing,
            0.02,
            0.46,
            0.38,
            0.70,
            [0.04, -0.09, 0.025],
            [0.035, -0.045],
        )
    } else {
        return [shear, scale];
    };
    let (wind, strike, recover) = (
        pulse(p, start, end),
        pulse(p, release, finish),
        pulse(p, 0.62, if pose == Some(3) { 1. } else { 0.99 }),
    );
    [
        shear + side * (gains[0] * wind + gains[1] * strike + gains[2] * recover),
        scale * (1. + vertical[0] * wind + vertical[1] * strike),
    ]
}
#[derive(Debug, Clone, Copy)]
enum BotWeapon {
    Sidearm,
    Shotgun,
    Rifle,
    Assault,
    Smg,
}
impl BotWeapon {
    fn from_role(role: &str) -> Self {
        match role {
            "shotgun" => Self::Shotgun,
            "rifle" => Self::Rifle,
            "assault" => Self::Assault,
            "smg" => Self::Smg,
            _ => Self::Sidearm,
        }
    }
    fn damage(self, rng: &mut u32) -> f64 {
        let (a, b) = match self {
            Self::Shotgun => (24., 36.),
            Self::Rifle => (30., 42.),
            Self::Assault => (17., 25.),
            Self::Smg => (10., 17.),
            Self::Sidearm => (16., 24.),
        };
        a + (b - a) * roll(rng)
    }
    fn delay(self, rate: f64, scale: f64, skill: f64, burst: &mut u8, rng: &mut u32) -> f64 {
        let (a, b) = match self {
            Self::Shotgun => (1.05, 1.45),
            Self::Rifle => (0.82, 1.18),
            Self::Assault => (0.30, 0.48),
            Self::Smg => (0.20, 0.36),
            Self::Sidearm => (0.48, 0.78),
        };
        let base = rate.max((a + (b - a) * roll(rng)) * scale * (0.86 + 0.28 * roll(rng)));
        if matches!(self, Self::Smg | Self::Assault) {
            if *burst == 0 {
                *burst = 2 + (roll(rng) * 4.) as u8;
            }
            *burst -= 1;
            if *burst == 0 {
                return base.max((0.16 + 0.39 * roll(rng)) * (1.3 - skill * 0.45));
            }
        }
        base
    }
}
#[derive(Default)]
struct BotAim {
    yaw_speed: f64,
    pitch_speed: f64,
    pitch: f64,
    error_for: f64,
    error: [f64; 2],
}
impl BotAim {
    fn track(
        &mut self,
        yaw: &mut f64,
        goal: f64,
        height: f64,
        skill: f64,
        visible: bool,
        dt: f64,
        rng: &mut u32,
    ) -> bool {
        self.error_for -= dt;
        if self.error_for <= 0. {
            self.error_for = 0.25 + (1. - skill) * 0.35;
            let r = 0.009 + (1. - skill).powi(2) * 0.11;
            self.error = [(2. * roll(rng) - 1.) * r, (2. * roll(rng) - 1.) * r * 0.6];
        }
        let target = goal + if visible { self.error[0] } else { 0. };
        let pitch = if visible { height + self.error[1] } else { 0. };
        let speed = 1.4 + skill * 4.;
        let accel = (7. + skill * 16.) * dt;
        self.yaw_speed += ((wrap(target - *yaw) * (5. + skill * 4.)).clamp(-speed, speed)
            - self.yaw_speed)
            .clamp(-accel, accel);
        *yaw = wrap(*yaw + self.yaw_speed * dt);
        self.pitch_speed += (((pitch - self.pitch) * 9.).clamp(-speed, speed) - self.pitch_speed)
            .clamp(-accel, accel);
        self.pitch = (self.pitch + self.pitch_speed * dt).clamp(-0.8, 0.8);
        wrap(target - *yaw).abs() < 0.10 + (1. - skill) * 0.10 && (pitch - self.pitch).abs() < 0.06
    }
}

fn env_frame(n: i32) -> Option<usize> {
    (0..48).contains(&n).then_some(n as usize)
}
// Desktop's six non-holiday skill tiers: reaction interval, awareness, preferred range.
const BOT_TIERS: [(f64, f64, f64, f64); 6] = [
    (0.52, 0.82, 6.3, 3.1),
    (0.38, 0.62, 7.2, 3.55),
    (0.26, 0.44, 8.4, 4.05),
    (0.18, 0.32, 9.6, 4.45),
    (0.12, 0.23, 10.8, 4.75),
    (0.08, 0.17, 11.8, 5.05),
];
pub const BOT_NAMES: [&str; 11] = [
    "Morgan Blake",
    "Casey Ward",
    "Quinn Ellis",
    "Robin Hale",
    "Ash Mercer",
    "Sam Brooks",
    "Drew Hale",
    "Alex Cross",
    "Riley Wells",
    "Max Hall",
    "Jamie Vale",
];
pub fn bot_identity(mode: Mode, seed: u32, slot: usize) -> usize {
    let first = if mode == Mode::Deathmatch { 0 } else { seed as usize % BOT_NAMES.len() };
    (first + slot % BOT_NAMES.len()) % BOT_NAMES.len()
}

fn bot_habit(index: usize, salt: u32) -> f64 {
    let name = BOT_NAMES[index % BOT_NAMES.len()];
    let mut hash = 2166136261_u32;
    for b in name.bytes().chain([b'|']).chain(name.bytes()) {
        hash = (hash ^ b as u32).wrapping_mul(16777619);
    }
    ((hash ^ salt).wrapping_mul(16777619) & 65535) as f64 / 65535.
}
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
enum Persona {
    Hunter,
    Duelist,
    Opportunist,
    Anchor,
    Rusher,
    Wanderer,
}
impl Opponent {
    fn effective_persona(&self, skill: i32) -> Persona {
        if skill == 0 && self.holiday_rookie {
            Persona::Wanderer
        } else {
            self.persona
        }
    }
}
impl Persona {
    fn for_slot(index: usize) -> Self {
        // Windows offline bots have an empty persistent server ID; hash "|handle|character".
        let character = (index % 3) as u8;
        let bytes = [b'|']
            .into_iter()
            .chain(BOT_NAMES[index % BOT_NAMES.len()].bytes())
            .chain([b'|', b'0' + character]);
        let seed = bytes.fold(23u32, |h, b| {
            h.wrapping_mul(31)
                .wrapping_add(b.to_ascii_uppercase() as u32)
        });
        [
            Self::Hunter,
            Self::Duelist,
            Self::Opportunist,
            Self::Anchor,
            Self::Rusher,
        ][((seed & 0x7fffffff) + u32::from(character) * 31) as usize % 5]
    }
    fn visible_score(self, d: f64, recent_hit: bool) -> f64 {
        let reaction = if !recent_hit {
            0.
        } else if self == Self::Opportunist {
            1.1
        } else {
            0.35
        };
        d - reaction
            + match self {
                Self::Anchor if d < 2.2 => 0.65,
                Self::Rusher if d > 5.5 => -0.55,
                _ => 0.,
            }
    }
    fn sound_score(self, d: f64, age: f64, tier: usize) -> Option<f64> {
        let (shift, base) = match self {
            Self::Hunter => (3.2, 0.92),
            Self::Rusher => (2.6, 0.95),
            Self::Opportunist => (1.2, 0.78),
            Self::Anchor => (-2., 0.34),
            Self::Wanderer => (-3.2, 0.28),
            Self::Duelist => (0., 0.55),
        };
        let skill = tier as f64 / 5.;
        let aggression = (0.25
            + 0.50 * skill
            + match self {
                Self::Rusher => 0.12,
                Self::Anchor => -0.10,
                _ => 0.,
            })
        .clamp(0.08, 0.95);
        let range = (BOT_TIERS[tier].2
            + 3.5
            + 3.2 * aggression
            + shift
            + if self == Self::Anchor { 0.75 } else { 0. })
        .clamp(5., 19.);
        if d < 0.6 || d > range {
            return None;
        }
        let mut interest = base + aggression * 0.26 + skill * 0.14 - (1. - skill) * 0.06;
        if self == Self::Anchor && d > 7.5 {
            interest *= 0.55;
        }
        if self == Self::Wanderer {
            interest *= 0.72;
        }
        Some(d * (1.12 - 0.56 * interest.clamp(0., 1.)) + age / 2.4 * 2.25)
    }
}
fn bot_tier(draw: f64) -> usize {
    [0.14, 0.33, 0.64, 0.86, 0.97]
        .into_iter()
        .take_while(|&t| draw >= t)
        .count()
}
fn dm_tier(draw: f64, holiday: bool) -> (usize, bool) {
    if !holiday {
        return (bot_tier(draw), false);
    }
    let bucket = [0.44, 0.69, 0.89, 0.97, 0.99]
        .into_iter()
        .take_while(|&t| draw >= t)
        .count();
    ([0, 0, 2, 3, 4, 5][bucket], bucket == 0)
}
#[test]
fn christmas_mixed_distribution_matches_windows() {
    assert_eq!(
        [0., 0.44, 0.69, 0.89, 0.97, 0.99].map(|v| dm_tier(v, true)),
        [
            (0, true),
            (0, false),
            (2, false),
            (3, false),
            (4, false),
            (5, false)
        ]
    );
    assert_eq!(dm_tier(0.2, false), (1, false));
}
#[test]
fn peer_projection_and_action_phases() {
    let fov = std::f64::consts::FRAC_PI_3;
    for (w, h) in [(1280., 720.), (640., 720.), (960., 540.)] {
        for d in [0.2, 0.55, 2., 4., 16.] {
            let [height, width_scale] =
                peer_canvas([2., 3.], 0., fov, w / h, [2. + d, 3.]).unwrap();
            let projected_h = h * height / d;
            let projected_w = w * height * 0.8 * width_scale / (2. * (fov * 0.5).tan() * d);
            assert!(
                (projected_h - h * 0.9 / d).abs() < 1e-8
                    && (projected_w / projected_h - 0.8).abs() < 1e-9
            );
        }
    }
    for skin in 0..3 {
        assert_eq!(player_pose(0, 0, skin, 0.5, 0., 0.), None);
        assert_eq!(player_pose(0, 2, skin, 0.5, 0., 0.), Some(5 + skin));
    }
    for (pose, action) in [
        (Some(2), [0.56, 0., 0.]),
        (Some(3), [0., 0.45, 0.]),
        (Some(4), [0., 0., 0.55]),
    ] {
        let left = pose_motion(2, 0, pose, 0., 0., action, false, 0.64);
        let right = pose_motion(6, 0, pose, 0., 0., action, false, 0.64);
        assert!((left[0] + right[0]).abs() < 1e-9 && (left[0]).abs() > 0.001 && left[1] < 1.);
        assert_eq!(
            pose_motion(2, 0, pose, 0., 0., [0.; 3], false, 0.64),
            [0., 1.]
        );
    }
    assert_ne!(
        pose_motion(2, 0, Some(2), 0., 0., [0.64, 0., 0.], false, 0.62),
        pose_motion(2, 0, Some(2), 0., 0., [0.64, 0., 0.], false, 0.68)
    );
}
#[test]
fn tracking_bursts_and_foot_anchor() {
    let mut aim = BotAim::default();
    let mut angle = 0.;
    let mut rng = 42;
    assert!(!aim.track(&mut angle, PI / 2., 0., 0.68, true, 1. / 60., &mut rng));
    assert!(
        angle > 0. && angle < 0.01,
        "a new target should not snap the bot's yaw"
    );
    for _ in 0..120 {
        aim.track(&mut angle, PI / 2., 0., 0.68, true, 1. / 60., &mut rng);
    }
    assert!((angle - PI / 2.).abs() < 0.05);
    let mut burst = 0;
    let mut count = 0;
    for _ in 0..60 {
        let wait = BotWeapon::Smg.delay(0.12, 1., 0.56, &mut burst, &mut rng);
        assert!(wait >= 0.12 && wait < 1.);
        count += 1;
        if burst == 0 {
            assert!((2..=5).contains(&count));
            count = 0;
        }
    }
    let mut phase = 0.;
    assert_eq!(advance_stride(&mut phase, 0., 1. / 60.), 0.);
    assert_ne!(advance_stride(&mut phase, 0.03, 1. / 60.), 0.);
    assert_eq!(actor_shear(0, 0., 0.), 0.);
    assert!(actor_shear(2, 0., 1.) * actor_shear(6, 0., 1.) < 0.);
    for aspect in [16. / 9., 8. / 9., 20. / 9., 1.] {
        let [x, y, w, h] = shoulder_canvas(aspect);
        assert!(x >= -1e-8 && x + w < 0.5 && y > 0. && y + h < 1.);
        assert!((y + h * 0.9375 - (1. - 51. / 540.)).abs() < 1e-9);
    }
}
fn upgrade_cost(w: &Weapon, next: u8) -> i32 {
    let n = next as f64;
    let base = 600f64
        .max(w.ammo_price as f64 * 2.)
        .max(w.price as f64 * 0.52);
    (base * (1. + n * 0.48 + n * n * 0.13) / 50.).ceil() as i32 * 50
}
fn swept_box(p: [f64; 2], v: [f64; 2], min: [f64; 2], max: [f64; 2]) -> f64 {
    let (mut near, mut far) = (0.0_f64, 1.0_f64);
    for i in 0..2 {
        if v[i].abs() < 1e-12 {
            if p[i] < min[i] || p[i] > max[i] {
                return 1.;
            }
            continue;
        }
        let a = (min[i] - p[i]) / v[i];
        let b = (max[i] - p[i]) / v[i];
        near = near.max(a.min(b));
        far = far.min(a.max(b));
        if near > far {
            return 1.;
        }
    }
    near
}
fn swept_circle(p: [f64; 2], v: [f64; 2], center: [f64; 2], r: f64) -> f64 {
    let x = p[0] - center[0];
    let y = p[1] - center[1];
    let c = x * x + y * y - r * r;
    if c <= 0. {
        return 0.;
    }
    let a = v[0] * v[0] + v[1] * v[1];
    let b = x * v[0] + y * v[1];
    let disc = b * b - a * c;
    if a < 1e-20 || b >= 0. || disc < 0. {
        1.
    } else {
        (c / (-b + disc.sqrt())).min(1.)
    }
}
// Offline Windows OnlinePlayerCount is one even in split-screen. Both seats still earn wave rewards.
fn wave_pacing(castle:bool,wave:u32,r:f64)->(u32,f64,f64) {
    let w=wave as f64;
    let (count,opening,interval)=if castle {
        (3.6+w*1.72+(w-3.).max(0.)*1.18+(w-6.).max(0.)*0.72+(w-9.).max(0.)*0.55,
         if wave<=2 {2.55-w*0.12} else {(1.92-w*0.06).max(0.72)},
         if wave<=2 {2.35-w*0.08+0.28+r*0.30} else {(1.86-w*0.062).max(0.58)+
             (if wave<=5 {0.18} else if wave>=8 {-0.04} else {0.04})+(if wave>=8 {0.1+r*0.18} else {0.22+r*0.26})})
    } else {
        (4.+w*2.15+(w-4.).max(0.)*1.55+(w-9.).max(0.)*1.05,
         if wave<=2 {2.28-w*0.14} else {(1.72-w*0.065).max(0.62)},
         if wave<=2 {2.05-w*0.11+0.22+r*0.28} else {(1.68-w*0.065).max(0.46)+
            (if wave<=4 {0.15} else {0.})+(if wave>=10 {0.08+r*0.14}else{0.18+r*0.24})})
    };
    (count.round_ties_even() as u32,opening,interval)
}

#[derive(Clone,Copy,Debug,Default,PartialEq)]
enum HordeTactic { #[default] Pressure, Flank, Guard, Rush }
fn initial_tactic(key:&str,wave:u32,r:f64)->HordeTactic {
    use HordeTactic::*;
    let choose=|a,b,x,y,z| if r<a{x}else if r<b{y}else{z};
    if key=="red_eye_stalker" {Flank}
    else if key.starts_with("colditz_zombie_") {
        if key.contains("brute")||key.contains("wight"){choose(0.66,0.86,Pressure,Rush,Guard)}
        else if ["crawler","stalker","wretch"].iter().any(|s|key.contains(s)){choose(0.66,0.9,Flank,Rush,Pressure)}
        else {choose(0.48,0.7,Rush,Flank,Pressure)}
    }else if wave<=1 {Pressure}
    else {match key {
        "brute"|"armored"=>choose(0.82,1.,Pressure,Guard,Guard),
        "runner"|"stalker"|"fast_patrol_guard"|"alarm_runner"|"patrol_mp40"=>choose(0.72,0.9,Flank,Rush,Pressure),
        "winter_rifle_sentry"|"sentry_rifleman"|"veteran_marksman"=>choose(0.68,0.82,Guard,Flank,Pressure),
        "staff_command_guard"|"officer_command"|"gatehouse_sergeant"=>choose(0.52,0.7,Guard,Flank,Pressure),
        "ammo_belt_heavy_guard"|"heavy_mg"=>choose(0.78,1.,Guard,Pressure,Pressure),
        "crawler"|"screamer"=>choose(0.58,0.86,Flank,Rush,Pressure),
        "hazmat"|"frostbite"|"parasite"=>choose(0.2,0.32,Guard,Flank,Pressure),
        "ember"=>choose(0.24,0.38,Rush,Flank,Pressure),
        "mutant"=>choose(0.5,0.78,Flank,Pressure,Guard),
        _=>choose((0.12+wave as f64*0.035).min(0.38),1.,Flank,Pressure,Pressure)
    }}
}
fn player_spread(base:f64,ads_mult:f64,ads2:f64,stance:u8,speed:f64,z:f64,perk:f64)->f64 {
    let stance=stance as usize;
    let movement=((if speed>0.12 {0.018} else {0.})+(if speed>3.3 {0.035} else {0.}))*[1.,0.66,0.45][stance];
    let jump=if z>0.05 {0.04+z*0.025} else {0.};
    (base*[1.,0.72,0.46][stance]*(1.-(1.-ads_mult)*ads2)+(movement+jump)*(1.-0.66*ads2))*(1.-perk)
}

// Windows offline deathmatch uses an angular allowance and a bounded projected sprite.
// Pitch is expressed as a fraction of the 540-high reference viewport.
fn dm_reticle(origin:[f64;2],dir:[f64;2],pitch:f64,xy:[f64;2],radius:f64,limit:f64,ads:f64)->Option<(f64,bool)> {
    let dx=xy[0]-origin[0];let dy=xy[1]-origin[1];let dist=dx.hypot(dy);
    if dist<=0.1 || dist>=limit{return None;}
    let diff=(dx*dir[1]-dy*dir[0]).abs().atan2(dx*dir[0]+dy*dir[1]);
    let allowed=(radius/dist).atan()+0.021;
    let size=(540./dist*0.92).clamp(34.,240.).floor()/540.;
    if diff>=allowed || (pitch-size*0.05).abs()>=size*0.55{return None;}
    Some((dist,diff<allowed*(0.34+0.14*ads) && (pitch-size*0.34).abs()<size*(0.16+0.08*ads)))
}
fn hit_actor(
    origin: [f64; 2],
    dir: [f64; 2],
    pitch: f64,
    eye: f64,
    xy: [f64; 2],
    radius: f64,
    height: f64,
    max: f64,
) -> Option<(f64, bool)> {
    let [dx, dy] = [xy[0] - origin[0], xy[1] - origin[1]];
    let forward = dx * dir[0] + dy * dir[1];
    let lateral = (dx * dir[1] - dy * dir[0]).abs();
    if forward <= 0.08 || forward >= max || lateral > radius {
        return None;
    }
    let z = eye + pitch * forward;
    (z >= 0. && z <= height).then_some((forward, z > height * 0.76))
}

fn roll(seed: &mut u32) -> f64 {
    *seed ^= *seed << 13;
    *seed ^= *seed >> 17;
    *seed ^= *seed << 5;
    *seed as f64 / 4294967296.
}

fn tick(t: &mut f64, dt: f64) {
    *t = (*t - dt).max(0.);
}
pub fn distance(a: [f64; 2], b: [f64; 2]) -> f64 {
    (a[0] - b[0]).hypot(a[1] - b[1])
}
fn wrap(angle: f64) -> f64 {
    (angle + PI).rem_euclid(PI * 2.) - PI
}

fn clear(grid: &WallGrid, a: [f64; 2], b: [f64; 2]) -> bool {
    let d = distance(a, b);
    d < 0.001
        || grid
            .cast_wall(a, [(b[0] - a[0]) / d, (b[1] - a[1]) / d])
            .is_none_or(|hit| hit.distance >= d)
}

fn record_shot(
    cues: &mut VecDeque<ShotCue>,
    serial: &mut u64,
    now: f64,
    source: Target,
    xy: [f64; 2],
) {
    // A burst is one report, not repeated updates to a listener's hidden target.
    if cues
        .iter()
        .rev()
        .take_while(|c| c.until > now + 1.9)
        .any(|c| c.source == source)
    {
        return;
    }
    if cues.len() >= 32 {
        cues.pop_front();
    }
    *serial += 1;
    cues.push_back(ShotCue {
        serial: *serial,
        source,
        xy,
        until: now + 2.4,
    });
}
fn walk_segment(grid: &WallGrid, a: [f64; 2], b: [f64; 2]) -> bool {
    let d = distance(a, b);
    if d > 6. || !clear(grid, a, b) {
        return false;
    }
    let steps = (d / 0.32).ceil().max(1.) as usize;
    (1..=steps).all(|i| {
        let t = i as f64 / steps as f64;
        !grid.blocks_radius([a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t], 0.23)
    })
}
fn cover_point(grid: &WallGrid, xy: [f64; 2], threat: [f64; 2], peek: bool) -> Option<[f64; 2]> {
    for radius in [0.8, 1.55, 2.5, 3.5] {
        for i in 0..16 {
            let a = i as f64 * std::f64::consts::TAU / 16.;
            let p = [xy[0] + radius * a.cos(), xy[1] + radius * a.sin()];
            if clear(grid, p, threat) == peek && walk_segment(grid, xy, p) {
                return Some(p);
            }
        }
    }
    None
}

fn move_xy(
    grid: &WallGrid,
    mut xy: [f64; 2],
    delta: [f64; 2],
    radius: f64,
    occupied: impl Fn([f64; 2]) -> bool,
) -> [f64; 2] {
    for axis in 0..2 {
        let mut next = xy;
        next[axis] += delta[axis];
        if !grid.blocks_radius(next, radius) && !occupied(next) {
            xy = next;
        }
    }
    xy
}

fn neighbors(x: i32, y: i32) -> [[i32; 2]; 4] {
    [[x + 1, y], [x - 1, y], [x, y + 1], [x, y - 1]]
}

fn build_field(grid: &WallGrid, scene: &Scene, at: [f64; 2]) -> Vec<u16> {
    build_field_avoiding(grid,scene,at,&[])
}
fn build_field_avoiding(grid: &WallGrid, scene: &Scene, at: [f64; 2], blocked:&[bool]) -> Vec<u16> {
    let mut depth = vec![u16::MAX; scene.cells.len()];
    let origin = [at[0] as i32, at[1] as i32];
    let index = |x: i32, y: i32| y as usize * scene.width + x as usize;
    depth[index(origin[0], origin[1])] = 0;
    let mut queue = VecDeque::from([origin]);
    while let Some([x, y]) = queue.pop_front() {
        let next = depth[index(x, y)].saturating_add(1);
        for [xx, yy] in neighbors(x, y) {
            if grid.tile_at(xx, yy) == 0 && depth[index(xx, yy)] == u16::MAX
                && !blocked.get(index(xx,yy)).copied().unwrap_or(false) {
                depth[index(xx, yy)] = next;
                queue.push_back([xx, yy]);
            }
        }
    }
    depth
}

fn path_step(field: &[u16], scene: &Scene, at: [f64; 2]) -> Option<[f64; 2]> {
    let read = |x: i32, y: i32| {
        if x < 0 || x >= scene.width as i32 || y < 0 || y >= scene.height as i32 {
            return u16::MAX;
        }
        field
            .get(y as usize * scene.width + x as usize)
            .copied()
            .unwrap_or(u16::MAX)
    };
    let [x, y] = [at[0] as i32, at[1] as i32];
    let [xx, yy] = neighbors(x, y)
        .into_iter()
        .filter(|&[a, b]| read(a, b) < read(x, y))
        .min_by_key(|&[a, b]| read(a, b))?;
    Some([xx as f64 + 0.5, yy as f64 + 0.5])
}

#[cfg(test)]
mod environmental_parity {
    use super::*;
    use std::{fs, path::Path};

    #[test]
    #[ignore = "requires the nine exported multiplayer maps"]
    fn mp_audit_modes_seats_scores_and_endings() {
        use crate::match_report::{contest, rows, standings, Contest, Outcome};
        let root = std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz","dry_dock","lantern_row","alpine_switch",
                    "ochre_court","midway","painted_steps","brass_arcade"] {
            let c = crate::content::Content::load(Path::new(&root), map, Mode::Deathmatch).unwrap();
            for split in [false, true] {
                let seats = if split { 2 } else { 1 };
                for rule in 0..=3 {
                    let mut g = Match::new(&c.scene, &c.rules, Mode::Deathmatch, split, 12-seats, 1);
                    g.competitive_rules(rule);
                    assert_eq!((g.players.len(),g.enemies.len()),(seats,12-seats));
                    assert_eq!((g.search.is_some(),g.hardpoint.is_some()),(rule==2,rule==3));
                    assert!(g.players.iter().all(|p|g.spawn_clear(p.xy)), "{map} {rule} player spawn");
                    assert!(g.enemies.iter().all(|e|g.spawn_clear(e.xy)), "{map} {rule} bot spawn");
                    for _ in 0..4 { g.step(&[Input::default();2], 1./60.); }
                    assert!(!g.finished);
                    let seat = seats-1;
                    let target = (0..g.enemies.len()).find(|&j|g.bot_team(j)!=seat).unwrap();
                    if rule != 0 {
                        let ally = (0..g.enemies.len()).find(|&j|g.bot_team(j)==seat).unwrap();
                        g.strike(seat, Target::Enemy(ally), 1000., false, true);
                        assert_eq!(g.enemies[ally].hp,100.);
                        assert_eq!(g.players[seat].kills,0);
                    }
                    g.strike(seat, Target::Enemy(target), 1000., false, true);
                    g.strike(seat, Target::Enemy(target), 1000., false, true);
                    assert_eq!(g.players[seat].kills,1);
                    assert_eq!(&g.match_feed()[..2], &[(seat+1) as i32,(seats+target+1) as i32]);
                    assert_eq!(rows(&g)[seats+target][1],1);
                    if split { assert_eq!(g.players[0].kills,0); }
                    let limit = match rule {
                        0 => 30,
                        1 => 100,
                        2 => {
                            g.blasts.push_back((g.players[seat].xy,g.seconds,0.5));
                            assert!(!g.fallen.is_empty());
                            g.search.as_mut().unwrap().intermission = 0.01;
                            g.step(&[], 1./60.);
                            assert!(g.fallen.is_empty() && g.blasts.is_empty() && g.feed.is_empty());
                            assert_eq!(g.players[seat].kills,1);
                            assert_eq!(g.players[seat].xp_notice,(0,0.));
                            g.search.as_mut().unwrap().wins[seat]=crate::search::WINS-1;
                            for j in 0..g.enemies.len() {
                                if g.bot_team(j)!=seat { g.enemies[j].hp=0.; }
                            }
                            if split { g.players[0].hp=0.; }
                            crate::search::WINS
                        }
                        _ => {
                            for bot in &mut g.enemies { bot.hp=0.;bot.wait=2.; }
                            if split { g.players[0].hp=0.;g.players[0].respawn=2.; }
                            let h = g.hardpoint.as_mut().unwrap();
                            h.score[seat] = crate::hardpoint::LIMIT-0.001;
                            g.players[seat].xy = h.point();
                            crate::hardpoint::LIMIT as i32
                        }
                    };
                    if rule < 2 {
                        g.players[seat].kills=limit-1;
                        g.step(&[], 1./60.);
                        assert!(!g.finished);
                        let j=(0..g.enemies.len()).find(|&j|j!=target && g.bot_team(j)!=seat).unwrap();
                        g.strike(seat, Target::Enemy(j), 1000., false, true);
                    }
                    g.step(&[], 1./60.);
                    assert!(g.finished, "{map} {rule} {seats} seats");
                    let mut scores=[0;2];
                    scores[seat]=limit;
                    assert_eq!(contest(&g),if rule==0 {Contest::Solo} else {Contest::Teams(scores)});
                    let board = rows(&g);
                    let results=standings(contest(&g),seats,false,&board);
                    assert_eq!(results.len(),12);
                    for (i,r) in results.iter().enumerate() {
                        let won=if rule==0 {i==seat} else {i%2==seat};
                        assert_eq!(r.outcome,if won {Outcome::Won} else {Outcome::Lost}, "{map} {rule} {i}");
                    }
                    g.step(&[Input { buttons:FIRE,..Default::default() };2],0.1);
                    assert_eq!(rows(&g),board);
                }
            }
        }
    }

    #[test]
    #[ignore = "requires Bunker and Colditz"]
    fn mp_audit_bot_cover_reloads_and_spent_drops() {
        let root = std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz"] {
            let mut c = crate::content::Content::load(Path::new(&root), map, Mode::Deathmatch).unwrap();
            for y in 3..=7 { for x in 3..=10 {
                c.scene.cells[y*c.scene.width+x].tile=0;
            }}
            c.rules.props.truncate(1);
            for (through,height,blocked) in [(false,0.8,true),(false,0.22,false),(true,0.8,false)] {
                let cover=&mut c.rules.props[0];
                cover.xy=[6.5,5.5];cover.through=through;cover.room=None;cover.max_hp=100.;
                cover.radius=0.3;cover.hit_radius=0.3;cover.h=height;cover.replacement=None;cover.blast=[0.;2];
                let mut g=Match::new(&c.scene,&c.rules,Mode::Deathmatch,false,1,1);
                let from=[4.5,5.5];let to=[8.5,5.5];
                g.enemies[0].xy=from;g.enemies[0].yaw=0.;g.players[0].xy=to;
                assert!(!g.spawn_clear([6.5,5.5]));
                assert!(!g.crew_segment(from,to,true));
                assert_ne!(g.crew_route(from,to).unwrap().1,to);
                assert_eq!(g.bot_target(0,2).is_none(),blocked,"{map} initial");
                g.enemies[0].focus=Some(Target::Player(0));
                assert_eq!(g.bot_target(0,2).is_none(),blocked,"{map} retained");
                assert_eq!(g.bot_ray(0,0.,0.).is_none(),blocked,"{map} pellet");
                g.damage_prop(0,0,1000.);
                assert!(g.spawn_clear([6.5,5.5]));
                assert_eq!(g.bot_ray(0,0.,0.).unwrap().0,Target::Player(0));
                let e=&mut g.enemies[0];e.wait=0.;e.clip=0;e.reserve=2;
                g.update_opponent(0,1./60.);
                g.update_opponent(0,1./60.);
                assert_eq!(g.enemies[0].clip,2);
                assert_eq!(g.actions.iter().filter(|a|a.kind=="reload" && a.seat==1).count(),1);
                g.drops.push(Drop{xy:to,weapon:2,clip:0,reserve:0,ttl:45.});
                assert_eq!(g.near_drop(0),None);
                g.enemies[0].clip=0;
                g.damage(Target::Enemy(0),1000.);
                assert!(g.drops.iter().skip(1).all(|d|d.clip+d.reserve>0));
            }
        }
    }

    #[test]
    #[ignore = "requires exported Bunker and Colditz"]
    fn rotated_crew_and_melee_always_have_a_single_directional_sheet() {
        let root = std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker", "colditz"] {
            for mode in [Mode::Survival, Mode::Competitive, Mode::Deathmatch] {
                let c = crate::content::Content::load(Path::new(&root), map, mode).unwrap();
                for seed in 0..BOT_NAMES.len() as u32 {
                    for seats in [1, 2] {
                        let mut game = Match::seeded(&c.scene,&c.rules,mode,seats == 2,1,1,seed,false);
                        let avatar = game.enemies[0].avatar();
                        for p in &mut game.players { p.character = (avatar + 1) % 3; }
                        let plan = crate::content::match_textures(&c.textures, &game);
                        let has = |s| plan.iter().any(|(slot,_)| *slot == s);
                        for group in 0..8 { assert!(has(300 + avatar * 8 + group)); }
                        game.enemies[0].mind.knife = KNIFE_TIME;
                        let replay = game.bot_pose(&game.enemies[0]);
                        assert_eq!((replay.avatar, replay.pose), (avatar, Some(3)));
                        assert!(has(384 + avatar * 8 + 3), "{map} {seed} {seats}");
                        assert!(has(384 + avatar * 8 + 2));
                    }
                }
            }
        }
    }

    #[test]
    #[ignore = "requires exported Bunker and Colditz"]
    fn reload_sheet_matches_live_and_replayed_bot() {
        let root = std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz"] {
            for mode in [Mode::Survival,Mode::Deathmatch] {
                let c = crate::content::Content::load(Path::new(&root), map, mode).unwrap();
                let mut g = Match::seeded(&c.scene,&c.rules,mode,true,3,1,727,false);
                let gun = c.rules.weapons.iter().position(|w| w.art_group!=0).unwrap();
                let w = &c.rules.weapons[gun];
                for i in 0..3 {
                    g.enemies[i].weapon=gun;
                    g.enemies[i].mind.reload_until=w.reload;
                }
                for t in [0.,0.25,0.75,1.,1.1] {
                    g.seconds = t*w.reload;
                    for (i,e) in g.enemies.iter().take(3).enumerate() {
                        let (pose,phase)=e.reload_pose(g.seconds,w);
                        let replay=g.bot_pose(e);
                        assert_eq!(pose,(t<1.).then_some(2));
                        assert!((phase-if t<1. {t}else{0.}).abs()<1e-6);
                        // 727 starts survival at Casey (slot 1), not Morgan (slot 0).
                        let identity = if mode == Mode::Deathmatch { i } else { i + 1 };
                        assert_eq!(e.identity, identity);
                        assert_eq!(e.persona, Persona::for_slot(identity));
                        assert_eq!(e.courage, bot_habit(identity, 29));
                        assert_eq!((replay.avatar,replay.pose,replay.action[0]),(identity % 3,pose,phase));
                    }
                }
            }
        }
    }

    #[test]
    #[ignore = "requires exported Bunker and Colditz"]
    fn combat_report_keeps_seats_and_crew_separate() {
        let root = std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker", "colditz"] {
            let dir = Path::new(&root).join(map);
            let scene = Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            let rules = Rules::decode(&scene, &fs::read_to_string(dir.join("rules.tsv")).unwrap()).unwrap();
            let mut g = Match::seeded(&scene, &rules, Mode::Deathmatch, true, 10, 0, 727, false);
            g.players[1].armor = 10.;
            g.strike(0, Target::Player(1), 40., false, true);
            assert_eq!(g.combat_totals(0)[0], 3000);
            g.participant_hit(11, Target::Player(1), 250., None, false);
            g.participant_hit(11, Target::Player(1), 250., None, false);
            let mut buf = [-1; 12 * 10];
            let mut activity = [crate::career::Activity::EMPTY; 12];
            g.log_action(1, "shot", "pistol".into());
            g.log_action(11, "shot", "rifle".into());
            g.log_action(11, "headshot_kill", "rifle".into());
            assert_eq!(crate::match_report::combat_details(&g, &activity, &mut buf), 0);
            crate::career::write_counted_actions(&mut g.actions, &mut std::io::sink(), usize::MAX, &mut activity).unwrap();
            assert_eq!(crate::match_report::combat_details(&g, &activity, &mut buf[..110]), 0);
            assert!(buf.iter().all(|v| *v == -1));
            assert_eq!(crate::match_report::combat_details(&g, &activity, &mut buf), 12);
            assert_eq!(&buf[10..20], &[0, 10000, 0, 0, 0, 0, 0, 1, 0, 0]);
            assert_eq!(&buf[110..], &[7000, 0, 0, 0, 0, 0, 0, 1, 1, 0]);

            let mut g = Match::seeded(&scene, &rules, Mode::Survival, true, 1, 0, 727, false);
            g.damage(Target::Player(1), 1000.);
            g.enemies[0].xy = g.players[1].xy;
            for _ in 0..41 { g.update_opponent(0, 0.05); }
            assert_eq!(g.players[1].hp, 45.);
            g.spawn_left = 0;
            // Both in reach. Full-health P1 cannot consume P2's med kit.
            g.players[0].xy = g.players[1].xy;
            g.loot.push((g.players[1].xy, 1, 35.));
            g.step(&[Input::default(); 2], 0.01);
            assert_eq!(g.combat_totals(1), [0, 10000, 1, 0, 1, 3200, 1]);
            assert_eq!(g.players[1].healed, 0.);
            assert_eq!(g.combat_totals(2), [0, 0, 0, 1, 0, 0, 1]);
            if map == "colditz" {
                g.control(1, Input { buttons: HEAL, ..Default::default() }, 0.05);
                assert_eq!(g.combat_totals(1)[4..6], [2, 3274]);
            }
            g.spawn_left = 1;
            g.wave_spawn();
            activity.fill(crate::career::Activity::EMPTY);
            g.log_action(2, "wall_buy", "pistol".into());
            crate::career::write_counted_actions(&mut g.actions, &mut std::io::sink(), usize::MAX, &mut activity).unwrap();
            assert_eq!(crate::match_report::combat_details(&g, &activity, &mut buf[..30]), 3);
            assert_eq!(&buf[20..27], &g.combat_totals(2));
            assert_eq!(&buf[27..30], &[0, 0, 1]);
        }
    }

    #[test]
    #[ignore = "requires exported Hardpoint map"]
    fn hardpoint_drop_pairs_stay_separate_and_collectible() {
        let root = std::path::PathBuf::from(std::env::var("DHLITE_MOBILE_DATA").unwrap());
        let scene = Scene::decode(&fs::read(root.join("dry_dock/scene.dhs")).unwrap()).unwrap();
        let base = fs::read_to_string(root.join("dry_dock/rules.tsv")).unwrap();
        let arsenal = fs::read_to_string(root.join("bunker/rules.tsv")).unwrap();
        let weapons: Vec<_> = arsenal.lines().filter(|l| l.starts_with("weapon\t")).collect();
        let rules = Rules::decode(&scene, &format!("{}\n{}\n",base.trim_end(),weapons.join("\n"))).unwrap();
        let mut g = Match::seeded(&scene,&rules,Mode::Deathmatch,true,2,3,123,false);
        g.competitive_rules(3);
        for _ in 0..3 {
            for side in 0..2 {
                assert_eq!((0..6).filter(|i|g.hill_runner(2*i+side)).count(),4);
            }
            g.hardpoint.as_mut().unwrap().tick(46.,[false,false]);
        }
        let mut walls = 0;
        for x in 1..scene.width-1 {
            for y in 1..scene.height-1 {
                let at=[x as f64+0.24, y as f64+0.24];
                if g.grid.blocks_radius(at,0.22) || !g.grid.blocks_radius(at,0.41) {continue;}
                let pair=drop_pair(&g.grid,at);
                assert!(pair.iter().all(|&p|!g.grid.blocks_radius(p,0.20) && clear(&g.grid,at,p)));
                assert!(distance(pair[0],pair[1])>0.30);
                walls+=1;
            }
        }
        assert!(walls>0);
        g.deploy_bot(0,1,0,[0;4],[0;WEAPON_CAP]);
        assert!(g.damage(Target::Enemy(0),1000.));
        assert_eq!(g.drops.len(),2);
        assert!(distance(g.drops[0].xy,g.drops[1].xy)>0.30);
        g.players[0].xy=g.drops[0].xy;
        assert_eq!(g.interaction(0).as_deref(),Some("Pick up Shotgun"));
        g.interact(0);
        assert_eq!(g.players[0].weapon,1);
        g.drops.clear();
        assert!(g.damage(Target::Player(1),1000.));
        assert_eq!(g.drops.len(),2);
        assert!(distance(g.drops[0].xy,g.drops[1].xy)>0.30);
    }
    #[test]
    #[ignore = "requires fresh Windows exporter fixtures via DHLITE_MOBILE_DATA"]
    fn team_patrol_ignores_friendly_gunfire_on_all_maps() {
        let root = std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz","dry_dock","lantern_row","alpine_switch",
                    "ochre_court","midway","painted_steps","brass_arcade"] {
            let c=crate::content::Content::load(Path::new(&root),map,Mode::Deathmatch).unwrap();
            let mut g=Match::new(&c.scene,&c.rules,Mode::Deathmatch,true,10,1);
            g.competitive_rules(1);
            assert!(g.tdm_posts.is_some() && g.search.is_none() && g.hardpoint.is_none());
            let xy=g.enemies[0].xy;
            let friend=Target::Player(g.bot_team(0));
            record_shot(&mut g.cues,&mut g.shot_serial,0.,friend,xy);
            let dest=g.investigate_or_patrol(0,3);
            let m=&g.enemies[0].mind;
            assert!(m.estimate.is_none(),"{map}: chased an ally");
            assert_eq!(m.patrol.unwrap().0,dest);
            assert!(g.spawn_clear(dest),"{map} {dest:?}");
            g.players[0].hp=0.;
            assert!(g.observer(0).is_none(),"TDM must keep its killcam");
            g.competitive_rules(2);
            for seat in 0..2 {g.players[seat].hp=0.;}
            let start=g.observer(0).unwrap();
            let other=g.observer(1);
            let mut slots=std::collections::HashSet::new();
            for _ in 0..5 {
                g.control(0,Input{buttons:FIRE,..Input::default()},0.016);
                let current=g.observer(0).unwrap();
                assert_eq!(g.bot_team(current-2),0);
                slots.insert(current);
                g.control(0,Input::default(),0.016);
            }
            assert_eq!(slots.len(),5);
            assert_eq!(g.observer(0),Some(start));
            assert_eq!(g.observer(1),other);
        }
    }
    #[test]
    #[ignore = "requires fresh Windows exporter fixtures via DHLITE_MOBILE_DATA"]
    fn mystery_box_covers_both_seats_without_adding_wall_offers() {
        let root = std::path::PathBuf::from(std::env::var("DHLITE_MOBILE_DATA").unwrap());
        let extras = fs::read_to_string(root.join("armory.tsv")).unwrap();
        for map in ["bunker","colditz"] {
            let folder=root.join(map);
            let scene=Scene::decode(&fs::read(folder.join("scene.dhs")).unwrap()).unwrap();
            let base=fs::read_to_string(folder.join("rules.tsv")).unwrap();
            let join = if base.ends_with('\n') { "" } else { "\n" };
            let r=Rules::decode(&scene,&format!("{base}{join}{extras}")).unwrap();
            assert_eq!(r.weapons.len(),23);
            assert!(r.wall_buys.iter().all(|&(_,i)|i<6));
            assert!(r.weapons[6..].iter().all(|w|!w.owned && w.atlas.is_some()));
            assert_eq!(r.weapons[6..].iter().map(|w|w.atlas.unwrap()[..2].to_vec()).collect::<std::collections::HashSet<_>>().len(),17);
            let mut g=Match::seeded(&scene,&r,Mode::Survival,true,0,0,73,false);
            for seat in 0..2 {
                g.deploy(seat,-1,-1,[-1;4],&[300;WEAPON_CAP],1<<seat);
                assert!(g.players[seat].dots[seat]);
                assert!(!g.players[seat].dots[1-seat]);
            }
            let mut squad=Match::seeded(&scene,&r,Mode::Survival,true,2,0,13,false);
            let &(at,id)=r.wall_buys.iter().find(|(p,i)| *i>0 && !squad.grid.blocks_radius(*p,0.1)).unwrap();
            let w=&r.weapons[id];
            let start=(0..16).find_map(|i|{
                let angle=i as f64*PI/8.;
                let pos=[at[0]+angle.cos()*2.6,at[1]+angle.sin()*2.6];
                walk_segment(&squad.grid,at,pos).then_some(pos)
            }).expect("approach lane");
            let bill=upgrade_cost(w,1);
            {
                let runner=&mut squad.enemies[0];
                runner.xy=start;runner.weapon=id;runner.wait=0.;
                runner.clip=w.magazine;runner.reserve=w.magazine*2;
                runner.record[3]=bill+w.ammo_price;
            }
            for _ in 0..240 {
                squad.seconds+=1./60.;
                squad.update_opponent(0,1./60.);
                if squad.enemies[0].mind.upgrade==1 {break;}
            }
            assert_eq!(squad.enemies[0].mind.upgrade,1,"{map}: travel to wall");
            assert_eq!(squad.enemies[0].record[3],w.ammo_price);
            let e=&mut squad.enemies[0];
            e.mind=BotMind::default();
            e.xy=at; e.weapon=id; e.clip=w.magazine; e.reserve=w.magazine*2;
            e.record=[0,0,33,1000000]; e.wait=0.;
            let before=squad.players[0].points;
            let mut balance=1000000;
            for next in 1..=10 {
                assert!(squad.crew_use(0,Offer::Upgrade(id)));
                assert_eq!(squad.enemies[0].record[3],balance,"no charge until held");
                squad.seconds=squad.crew_packs[0].hold_buy.unwrap().1+2.01;
                squad.crew_plan(0);
                balance-=upgrade_cost(w,next);
                assert_eq!(squad.enemies[0].mind.upgrade,next);
                assert_eq!(squad.enemies[0].record,[0,0,33,balance]);
            }
            squad.seconds+=2.;
            assert!(!squad.crew_use(0,Offer::Upgrade(id)));
            assert_eq!(squad.enemies[0].record[3],balance);
            squad.enemies[0].reserve=0;
            squad.seconds+=2.;
            squad.crew_plan(0);
            assert_eq!(squad.enemies[0].record[3],balance-w.ammo_price);
            assert!(squad.enemies[0].reserve>=w.magazine*3);
            assert_eq!(squad.players[0].points,before);
            assert_eq!(squad.players[1].upgrades[id],0);
            assert_eq!(squad.enemies[1].mind.upgrade,0);
            squad.enemies[0].mind.patrol=None;
            let goal=squad.crew_plan(0);
            squad.players[0].xy=[at[0]+7.,at[1]+8.];
            squad.enemies[0].mind.patrol=None;
            assert_eq!(squad.crew_plan(0),goal);
            squad.enemies[0].clip=0;
            squad.enemies[0].reserve=0;
            squad.enemies[0].wait=0.;
            squad.enemies[0].record[3]=0;
            squad.bot_loot=true;
            squad.loot.push((at,0,10.));
            squad.update_opponent(0,1./60.);
            assert_eq!(squad.enemies[0].clip,w.magazine);
            assert!(squad.enemies[0].wait>0.);
            assert_eq!(squad.enemies[0].record[3],0);
            let k=r.stations.iter().position(|s|s.kind=="box").unwrap();
            let station=&r.stations[k];
            g.rooms.fill(true);
            let mut seen=[[false;23];2];
            for seat in 0..2 {
                g.players[seat].xy=station.xy;
                for _ in 0..1024 {
                    g.players[seat].points=2*station.cost;
                    g.station_wait[k]=0.;
                    g.interact(seat);
                    let p=&g.players[seat];
                    assert_eq!(p.points,station.cost,"{map}: box not charged once");
                    assert_eq!(p.magazine_remaining(),r.weapons[p.weapon].magazine);
                    assert!(p.inventory[p.weapon].owned);
                    seen[seat][p.weapon]=true;
                    g.interact(seat);
                    assert_eq!(g.players[seat].points,station.cost);
                    if seen[seat].iter().all(|&v|v) { break; }
                }
                assert!(seen[seat].iter().all(|&v|v),"{map} seat {seat}: {seen:?}");
                if seat==0 { assert!(g.players[1].inventory[6..].iter().all(|a|!a.owned)); }
            }
        }
    }
    #[test]
    #[ignore = "requires fresh Windows exporter fixtures via DHLITE_MOBILE_DATA"]
    fn aircraft_clear_roofs_and_share_open_airspace(){
        let root=std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz","alpine_switch","brass_arcade","dry_dock","lantern_row","midway","ochre_court","painted_steps"]{
            let dir=Path::new(&root).join(map);
            let scene=Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            let mut rules_text=fs::read_to_string(dir.join("rules.tsv")).unwrap();
            if !rules_text.lines().any(|s|s.starts_with("weapon\t")){
                for item in fs::read_to_string(Path::new(&root).join("bunker/rules.tsv")).unwrap().lines().filter(|s|s.starts_with("weapon\t")){
                    if !rules_text.ends_with('\n'){rules_text.push('\n');}rules_text.push_str(item);rules_text.push('\n');
                }
            }
            let rules=Rules::decode(&scene,&rules_text).expect(map);
            let mut g=Match::seeded(&scene,&rules,Mode::Deathmatch,true,2,0,18,false);
            let p=g.players[0].xy;
            for i in 0..8 {
                if !g.deploy_aircraft(i%2,p,i as f64*PI/4.) {assert!(i>0,"no sky: {map}");break;}
                let a=g.support.last().unwrap();
                assert!(a.z>2.7 && a.hp>=500.);
                for j in -1..=1{for k in -1..=1{assert!(g.open_sky(a.xy[0] as i32+j,a.xy[1] as i32+k));}}
                assert!(g.support[..i].iter().all(|b|distance(a.xy,b.xy)>=2.5));
            }
            assert!(g.hostile_air_bars(1).next().is_some());
            let mut patrol=g.support.remove(0);
            g.competitive_rules(1);
            patrol.owner=0;
            let start=patrol.xy;
            g.support.push(patrol);
            g.seconds=0.1;g.tick_support();
            assert!(distance(g.support[0].xy,start)>0.05,"{map} no patrol");
            g.prop_hp.fill(0.);
            for p in &mut g.players {p.xy=start;p.hp=100.;}
            for b in &mut g.enemies {b.xy=start;b.hp=100.;}
            g.seconds=0.8;g.tick_support();
            assert_eq!(g.support_hud(1)[3],4,"{map} no warning");
            let roof=scene.cells.iter().enumerate().find(|(_,c)|!c.exterior).unwrap().0;
            g.players[1].xy=[(roof%scene.width) as f64+0.5,(roof/scene.width) as f64+0.5];
            g.seconds=1.41;g.tick_support();
            assert!(g.blasts.is_empty() && g.players[1].hp==100. && g.enemies[1].hp==100.,"{map} transferred lock");
            g.players[1].xy=start;
            g.seconds=2.1;g.tick_support();
            g.seconds=2.8;g.tick_support();
            assert!(g.players[1].hp<100. && g.players[0].hp==100. && g.enemies[1].hp==100.,"{map} single target");
            g.players[1].xy=[0.5,0.5];
            g.seconds=3.5;g.tick_support();
            g.seconds=4.2;g.tick_support();
            assert!(g.enemies[1].hp<100. && g.enemies[0].hp==100.,"{map} bot targeting");
            let mut canopy=Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            canopy.cells[start[1] as usize*scene.width+start[0] as usize].exterior=false;
            let between=Match::seeded(&canopy,&rules,Mode::Deathmatch,true,2,0,18,false);
            let left=[start[0]-1.,start[1]];
            let right=[start[0]+1.,start[1]];
            assert!(between.sky_box(left[0],left[1],0.) && between.sky_box(right[0],right[1],0.));
            assert!(!between.sky_lane(left,right),"{map} fired across a roof");
            let mut indoor=Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            for cell in &mut indoor.cells {cell.exterior=false;}
            let mut g=Match::seeded(&indoor,&rules,Mode::Deathmatch,true,2,0,18,false);
            for _ in 0..9 {g.streaks[0].credit();}
            g.streaks[0].spent=2;g.use_support(0);
            assert!(g.support.is_empty() && g.streaks[0].ready()==Some(2));
        }
    }
    #[test]
    #[ignore="requires exported maps"]
    fn crew_recovers_from_cover_and_ammo_approaches() {
        let root=std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz"] {
            let dir=Path::new(&root).join(map);
            let scene=Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            let rules=Rules::decode(&scene,&fs::read_to_string(dir.join("rules.tsv")).unwrap()).unwrap();
            for split in [false,true] { for count in [1,3] { for seed in [17,83,162,417] {
                let mut g=Match::seeded(&scene,&rules,Mode::Survival,split,count,0,seed,false);
                let mut anchor=[[0.;2];3];
                let mut quiet=[0;3];
                for frame in 0..10800 {
                    g.step(&[Input::default();2],1./60.);
                    if g.finished {break;}
                    for (i,b) in g.enemies.iter().filter(|b|b.crew).enumerate() {
                        if b.hp<=0. || b.attack>0. || distance(b.xy,anchor[i])>=0.6 {
                            anchor[i]=b.xy;quiet[i]=0;
                        } else {
                            quiet[i]+=1;
                            assert!(quiet[i]<600,
                                "{map} {seed} split={split} crew={count} bot={i} frame={frame} stalled at {:?}, hp={} ammo={}/{} wait={} last={:?} memory={} sweep={:?} supply={:?} probe={:?} anchor={:?} bypass={:?} hold={:?} knife={}",
                                b.xy,b.hp,b.clip,b.reserve,b.wait,b.last_seen,b.memory,b.mind.sweep,b.mind.supply_goal,
                                b.mind.recovery_probe,b.mind.crew_anchor,b.mind.bypass,g.crew_packs[i].hold_buy,b.mind.knife);
                        }
                    }
                }
            }}}
        }
    }
    #[test]
    #[ignore="requires exported maps"]
    fn crew_respects_dynamic_cover_and_rescue_routes() {
        let root=std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz"] {
            let dir=Path::new(&root).join(map);
            let mut scene=Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            let mut rules=Rules::decode(&scene,&fs::read_to_string(dir.join("rules.tsv")).unwrap()).unwrap();
            // Disposable authored lane; no change to released geometry.
            for y in 2..=8 { for x in 2..=11 {
                let wall=x==2 || x==11 || y==2 || y==8 || x==6 && y!=5 || x==7 && y==4;
                scene.cells[y*scene.width+x].tile=i32::from(wall);
            }}
            for door in &mut scene.doors {door.x=2;door.y=2;door.width=1;door.height=1;}
            scene.doors[0].x=6;scene.doors[0].y=5;
            rules.ammo_case=[0.;4];
            rules.props.truncate(1);
            let cover=&mut rules.props[0];
            cover.xy=[8.18,5.5];cover.through=false;cover.room=None;cover.max_hp=100.;
            cover.radius=0.3;cover.hit_radius=0.3;cover.replacement=None;
            let mut g=Match::seeded(&scene,&rules,Mode::Survival,false,2,0,727,false);
            g.spawn_left=1;
            g.wave_spawn();
            let a=[4.5,5.5];
            let b=[8.5,5.5];
            g.enemies[0].xy=a;g.enemies[0].yaw=0.;g.enemies[0].scan_wait=0.;
            g.enemies[1].xy=[10.5,3.5];
            g.enemies[2].xy=b;g.enemies[2].hp=1000.;
            g.grid.set_door_open(0,true);
            assert!(!g.crew_segment([6.5,4.5],[7.5,5.5],false),"{map} corner");
            assert!(g.bot_target(0,2).is_none(),"{map} near-target cover");
            assert!(!g.crew_segment([7.5,5.5],[8.,5.5],true));
            g.prop_hp[0]=0.;
            g.enemies[0].yaw=PI;g.enemies[0].scan_wait=0.;
            assert!(g.bot_target(0,2).is_none(),"{map} rear lock");
            g.enemies[0].yaw=0.;g.enemies[0].scan_wait=0.;
            g.update_opponent(0,0.);
            assert!(g.enemies[0].reaction>0. && g.enemies[0].last_seen==b);
            g.players[0].hp=0.;g.players[0].xy=[3.5,4.5];
            g.enemies[2].xy=[7.91,5.5];
            assert!(g.crew_rescue(0).is_none(),"{map}: do not oscillate at 3.4");
            g.grid.set_door_open(0,false);
            assert_eq!(g.crew_rescue(0),Some((0,g.players[0].xy)),"{map}: do not track through a closed door");
            g.players[0].hp=100.;
            g.enemies[0].reaction=0.;g.enemies[0].wait=0.;
            g.enemies[2].xy=[9.5,5.5];
            let ammo=g.enemies[0].clip;
            g.update_opponent(0,0.01);
            assert_eq!(g.enemies[0].clip,ammo);
            assert_eq!(g.enemies[2].hp,1000.);
            assert_eq!(g.enemies[0].last_seen,b);
            assert!(g.enemies[0].focus.is_none());
            g.enemies[2].hp=0.;
            g.players[0].hp=0.;g.players[0].xy=[7.5,5.5];g.enemies[0].xy=[5.5,5.5];
            assert!(g.crew_rescue(0).is_none());
            assert_eq!(g.crew_rescue(1),Some((0,[7.5,5.5])));
            g.grid.set_door_open(0,true);
            g.crew_routes.clear();
            g.players[0].hp=100.;g.enemies[0].xy=a;g.enemies[0].yaw=0.;
            g.players[0].hp=0.;g.revives=false;
            g.update_listeners(0.02);
            g.enemies[2].xy=b;g.enemies[2].hp=1000.;g.enemies[0].scan_wait=0.;
            g.update_opponent(0,0.);
            g.enemies[0].reaction=0.;
            g.update_opponent(0,0.);
            assert_eq!(g.enemies[0].clip,ammo-1,"{map} reopened lane");
            assert_eq!(g.players[0].nearby_shot,(1+g.enemies[0].weapon as i32,1.),"{map} silent observer");
            assert!(g.enemies[0].wait>=rules.weapons[g.enemies[0].weapon].fire_rate);
            // Close a one-tile door with both actors inside knife range, one per side.
            g.grid.set_door_open(0,false);
            g.enemies[0].xy=[5.75,5.5];g.enemies[2].xy=[7.25,5.5];
            g.enemies[0].wait=0.;g.enemies[0].clip=0;g.enemies[0].reserve=0;
            g.enemies[0].yaw=0.;g.enemies[0].reaction=0.;
            for a in &mut g.crew_packs[0].inventory {a.clip=0;a.reserve=0;}
            let hp=g.enemies[2].hp;
            g.update_opponent(0,0.);
            assert_eq!(g.enemies[2].hp,hp,"{map}: knife through a door");
            assert_eq!(g.enemies[0].mind.knife,0.);
        }
    }
    #[test]
    #[ignore="requires exported maps"]
    fn horde_crew_split_fire_rescue_and_self_defence(){
        let root=std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz"]{
            let dir=Path::new(&root).join(map);
            let scene=Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            let rules=Rules::decode(&scene,&fs::read_to_string(dir.join("rules.tsv")).unwrap()).unwrap();
            let mut g=Match::seeded(&scene,&rules,Mode::Survival,false,2,0,727,false);
            g.spawn_left=2;
            g.wave_spawn();
            g.enemies[2].xy=g.players[0].xy;
            g.wave_spawn();
            assert_eq!(g.enemies.len(),4);
            let start=g.players[0].xy;
            let dir=(0..16).map(|i|i as f64*PI/8.).map(|a|[a.cos(),a.sin()]).find(|&d|
                g.grid.cast_wall(start,d).unwrap().distance>5.2).unwrap();
            let pos=|d:f64|[start[0]+dir[0]*d,start[1]+dir[1]*d];
            g.enemies[0].xy=start;g.enemies[1].xy=pos(0.6);
            g.enemies[1].focus=Some(Target::Enemy(2));
            g.enemies[2].xy=pos(3.);g.enemies[2].hp=35.;
            g.enemies[3].xy=pos(4.);g.enemies[3].hp=75.;
            let pick=|g:&mut Match|{
                g.enemies[0].scan_wait=0.;
                g.bot_target(0,2).unwrap().0
            };
            assert!(pick(&mut g)==Target::Enemy(3));
            g.players[0].xy=pos(1.9);
            assert!(pick(&mut g)==Target::Enemy(2));
            g.enemies[3].xy=pos(1.);
            assert!(pick(&mut g)==Target::Enemy(3));
        }
    }
    #[test]
    #[ignore="requires exported maps"]
    fn bot_helicopter_journal_matches_score_and_feed() {
        let root=std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz"] {
            let folder=Path::new(&root).join(map);
            let scene=Scene::decode(&fs::read(folder.join("scene.dhs")).unwrap()).unwrap();
            let mut rules=Rules::decode(&scene,&fs::read_to_string(folder.join("rules.tsv")).unwrap()).unwrap();
            // Keep the real sky mask but guarantee an unobstructed pass over the victim.
            rules.props.clear();
            for split in [false,true] {
                let mut g=Match::seeded(&scene,&rules,Mode::Deathmatch,split,3,0,7,false);
                g.competitive_rules(1);
                let pilot=(0..g.enemies.len()).find(|&i|g.bot_team(i)==1).unwrap();
                let owner=g.players.len()+pilot;
                g.enemies[pilot].record[0]=8;
                g.bot_air_credit(pilot);
                assert!(!g.actions.iter().any(|a|a.kind=="streak_used"));
                g.enemies[pilot].record[0]+=1;
                g.bot_air_credit(pilot);
                let score=g.team_score();
                let points=g.enemies[pilot].record[3];
                g.players[0].xy=g.support[0].xy;
                g.players[0].hp=1.;
                g.players[0].armor=0.;
                g.support[0].due=g.seconds;
                g.tick_support();
                g.tick_support();
                assert_eq!(g.team_score(),[score[0],score[1]+1],"{map} split={split}");
                assert_eq!(g.enemies[pilot].record[3],points+100);
                assert_eq!(g.feed.front().map(|f|(f.0,f.1)),Some((owner,0)));
                for (seat,kind,detail) in [(owner,"streak_used","Helicopter"),
                    (owner,"kill","Player(0)\tHelicopter"),(0,"death","")] {
                    let mut rows=g.actions.iter().filter(|a|a.kind==kind);
                    let row=rows.next().unwrap();
                    assert_eq!((row.seat,row.detail.as_str()),(seat,detail));
                    assert!(row.utc_ms>0 && rows.next().is_none(),"{map} split={split} {kind}");
                }
            }
        }
    }
    #[test]
    #[ignore="requires exported maps"]
    fn hostile_bot_helicopter_is_shot_down_in_solo_team_match(){
        let root=std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz"]{
            let folder=Path::new(&root).join(map);let scene=Scene::decode(&fs::read(folder.join("scene.dhs")).unwrap()).unwrap();
            let mut rules=Rules::decode(&scene,&fs::read_to_string(folder.join("rules.tsv")).unwrap()).unwrap();
            for w in &mut rules.weapons{w.spread=0.;}
            let mut g=Match::seeded(&scene,&rules,Mode::Deathmatch,false,3,0,7,false);g.competitive_rules(1);
            let pilot=(0..g.enemies.len()).find(|&i|g.bot_team(i)==1).unwrap();
            g.enemies[pilot].record[0]=8;g.bot_air_credit(pilot);assert!(g.aircraft().next().is_none());
            g.enemies[pilot].record[0]=9;g.bot_air_credit(pilot);assert_eq!(g.aircraft().count(),1);
            let origin=g.players[0].xy;
            let d=(0..32).map(|i|i as f64*PI/16.).max_by(|a,b|{
                let wall=|a:f64|g.grid.cast_wall(origin,[a.cos(),a.sin()]).unwrap().distance;
                wall(*a).total_cmp(&wall(*b))}).unwrap();
            for e in &mut g.enemies{e.hp=0.;}g.prop_hp.fill(0.);
            g.players[0].yaw=d;g.players[0].pitch=0.;
            let h=g.players[0].eye();let a=&mut g.support[0];a.xy=[origin[0]+d.cos()*0.85,origin[1]+d.sin()*0.85];a.z=h;a.hp=1.;
            assert_eq!(g.support_hud(0)[3],3);
            g.shoot(0,true);assert_eq!(g.aircraft().count(),0,"{map}: actual shot missed");
            assert_eq!(g.support_hud(0)[3],0);
            assert_eq!(g.actions.iter().filter(|a|a.kind=="support_destroyed").count(),1);
        }
    }
    #[test]
    #[ignore = "requires fresh Windows exporter fixtures via DHLITE_MOBILE_DATA"]
    fn muzzle_art_and_traces_follow_the_firing_seat() {
        let root=std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz"]{
            let folder=Path::new(&root).join(map);
            let scene=Scene::decode(&fs::read(folder.join("scene.dhs")).unwrap()).unwrap();
            let rules=Rules::decode(&scene,&fs::read_to_string(folder.join("rules.tsv")).unwrap()).unwrap();
            let mut g=Match::seeded(&scene,&rules,Mode::Survival,true,0,0,82,false);
            for (i,w) in rules.weapons.iter().enumerate(){
                assert_ne!(w.barrel[0],w.barrel[1],"missing separate fire pose: {}",w.id);
                let expected=match w.id.as_str(){
                    "bunker_smg"=>Some([145.5/297.,65.5/677.]),
                    "ww2_sten_mk_ii"=>Some([143.5/297.,47./704.]),
                    "ww2_captured_mp40"=>Some([147.5/297.,38.5/704.]),
                    "ww2_thompson_m1a1"=>Some([475.5/940.,19./1088.]),
                    _=>None
                };
                if let Some([x,y])=expected{assert!((w.ads[1]-x).abs()<0.002 && (w.ads[2]-y).abs()<0.002,"{} {:?}",w.id,w.ads);}
                let seat=i%2;let p=&mut g.players[seat];p.weapon=i;p.inventory[i].clip=5;p.fire_delay=0.;
                g.tracers.clear();g.shoot(seat,true);assert!(!g.tracers.is_empty(),"{}",w.id);
                assert!(g.tracers.iter().all(|t|t.0==seat&&t.3==i&&t.4.iter().all(|v|v.is_finite())));
            }
        }
    }
    #[test]
    #[ignore = "uses packaged maps"]
    fn impact_fire_vitals_and_reload_frames(){
        let root=std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz"] {
            let folder=Path::new(&root).join(map);
            let scene=Scene::decode(&fs::read(folder.join("scene.dhs")).unwrap()).unwrap();
            let rules=Rules::decode(&scene,&fs::read_to_string(folder.join("rules.tsv")).unwrap()).unwrap();
            let mut g=Match::seeded(&scene,&rules,Mode::Deathmatch,true,4,0,7,false);g.competitive_rules(1);
            let center=g.players[0].xy;
            let d=(0..32).map(|i|{let a=i as f64*PI/16.;let dir=[a.cos(),a.sin()];(a,dir,g.grid.cast_wall(center,dir).unwrap().distance)})
                .min_by(|a,b|a.2.total_cmp(&b.2)).unwrap();
            let xy=[center[0]+d.1[0]*(d.2-0.22),center[1]+d.1[1]*(d.2-0.22)];
            g.players[0].xy=xy;g.players[0].yaw=d.0;g.players[0].selected_item=1;g.players[0].items[1]=1;
            g.control(0,Input{buttons:THROW,..Default::default()},0.);
            for _ in 0..4{g.step(&[],0.03);}
            assert_eq!(g.blasts.len(),1,"{map}: no immediate shatter on collision");
            let m=&g.missiles[0];assert!(m.active && g.grid.tile_at(m.xy[0] as i32,m.xy[1] as i32)==0);
            let born=g.blasts[0].1;for _ in 0..8{g.step(&[],0.04);}
            assert_eq!(g.blasts.len(),1);assert_eq!(g.blasts[0].1,born);
            assert_eq!(g.players[0].items[1],0);
            let target=(0..g.enemies.len()).find(|&i|g.bot_team(i)!=0).unwrap();
            let maximum=g.enemies[target].max_hp;let hp=g.enemies[target].hp;
            g.strike(0,Target::Enemy(target),9.,false,true);
            assert_eq!(g.enemies[target].max_hp,maximum);assert!(g.enemies[target].hp<hp);
            assert!(g.players[0].contact_xp>0);assert_eq!(g.players[1].contact_xp,0);
            assert!(g.actor_marker_visible(xy,xy));
            let wall=[center[0]+d.1[0]*(d.2+0.1),center[1]+d.1[1]*(d.2+0.1)];
            assert!(!g.actor_marker_visible(center,wall));
            for i in 1..16 {assert_ne!(Player::reload_insert(i as f64/15.),Player::reload_insert((i-1) as f64/15.));}
        }
    }
    #[test]
    #[ignore = "requires current Windows-to-Android exported arena data"]
    fn competitive_support_is_seat_owned_and_obeys_cover() {
        let root = std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz"] {
            let folder = Path::new(&root).join(map);
            let scene = Scene::decode(&fs::read(folder.join("scene.dhs")).unwrap()).unwrap();
            let rules = Rules::decode(&scene,&fs::read_to_string(folder.join("rules.tsv")).unwrap()).unwrap();
            let mut game = Match::seeded(&scene,&rules,Mode::Deathmatch,true,4,0,123,false);
            game.competitive_rules(1);
            let friendly = (0..game.enemies.len()).find(|&i|game.bot_team(i)==0).unwrap();
            let enemy = (0..game.enemies.len()).find(|&i|game.bot_team(i)==1).unwrap();
            let center = game.players[0].xy;
            game.players[1].xy=center;
            game.enemies[friendly].xy=center;
            game.enemies[enemy].xy=center;
            let press = Input { buttons:SUPPORT, ..Default::default() };
            for _ in 0..4 { game.streaks[0].credit(); }
            game.control(0,press,0.);
            assert_eq!(game.support_hud(0),[0,1,0,0],"{map}: unlocked early");
            game.control(0,Input::default(),0.);
            for _ in 4..9 { game.streaks[0].credit(); }
            game.control(0,press,0.);
            assert_eq!(game.support_hud(0),[2,0,12,0],"{map}: UAV");
            assert_eq!(game.scan_markers(0).count(),0,"scan must travel first");
            game.seconds+=3.;game.tick_support();
            assert_eq!(game.scan_markers(0).count(),3,"{map}: allies leaked");
            assert_eq!(game.scan_markers(1).count(),0,"{map}: scan leaked across seats");
            game.control(0,press,0.);
            assert!(game.support.is_empty(),"{map}: held input spent the next streak");
            game.control(0,Input::default(),0.);
            game.control(0,press,0.);
            assert_eq!(game.support_cursor(0),Some(center));assert!(game.support.is_empty());
            game.control(0,Input{buttons:CROUCH,..Default::default()},0.);
            assert_eq!(game.support_cursor(0),None);assert_eq!(game.streaks[0].ready(),Some(1));
            game.control(0,press,0.);
            game.mark_airstrike(0,[-20.,-20.],true);
            assert!(game.support.is_empty(),"wall chosen");
            game.mark_airstrike(0,center,true);
            assert_eq!(game.support_hud(1)[3],2,"{map}: missing warning");
            game.tick_support();
            assert_eq!(game.enemies[enemy].hp,100.,"{map}: no reaction time");
            game.seconds += 2.;
            game.tick_support();
            assert_eq!(game.enemies[friendly].hp,100.,"{map}: friendly fire");
            assert_eq!(game.enemies[enemy].hp,0.,"{map}: airstrike did not apply damage");
            assert_eq!(game.players[0].hp,100.,"{map}: owner hit");
            assert!(game.players[0].xp.iter().all(|&value|value==0),"{map}: awarded gun XP");
            assert_eq!(game.support_hud(1)[1],5,"{map}: wrong seat streak");
            game.control(0,Input::default(),0.);
            game.control(0,press,0.);
            assert_eq!(game.support[0].pulses,16);
            assert_eq!(game.support[0].hp,1500.);
            assert_eq!(game.aircraft().count(),1);
            let at=game.support[0].xy;
            let origin=[at[0]-0.01,at[1]];
            let height=game.support[0].z;
            assert!(game.air_contact(0,origin,[1.,0.],height,0.,1.).is_none());
            assert!(game.air_contact(1,origin,[-1.,0.],height,0.,1.).is_none());
            assert!(game.air_contact(1,origin,[1.,0.],height,0.,0.005).is_none());
            let hit=game.air_contact(1,origin,[1.,0.],height,0.,1.).unwrap().0;
            game.damage_aircraft(1,hit,37.);assert_eq!(game.support[hit].hp,AIR_HP-37.);
            // Exercise ordinary expiry below; independently destroy the next deployed aircraft.
            game.support[0].xy=center;
            let wall = (0..24).find_map(|i| {
                let yaw=i as f64*PI/12.;
                let dir=[yaw.cos(),yaw.sin()];
                let hit=game.grid.cast_wall(center,dir)?;
                let at=[center[0]+dir[0]*(hit.distance+0.15),center[1]+dir[1]*(hit.distance+0.15)];
                (distance(center,at)<5.1&&!clear(&game.grid,center,at)).then_some(at)
            }).expect("nearby cover");
            game.enemies[friendly].xy=center;
            game.enemies[enemy].xy=wall;
            game.enemies[enemy].hp=100.;
            let start=game.seconds;
            for _ in 0..12 {game.damage_aircraft(1,0,37.);}
            for _ in 0..210 { game.seconds+=0.1;game.tick_support(); }
            assert!(!game.support.is_empty(),"{map}: premature departure");
            while game.seconds<start+23. {game.seconds+=0.1;game.tick_support();}
            assert_eq!(game.enemies[enemy].hp,100.,"{map}: support went through solid cover");
            assert!(game.support.is_empty(),"{map}: helicopter never expired");
            game.support.push(SupportEffect{owner:0,kind:2,pulses:4,xy:center,due:game.seconds,hp:1.,z:height,yaw:0.,rotor_at:0.,flight:AirPatrol::default()});
            game.damage_aircraft(1,0,5.);assert!(game.aircraft().next().is_none());
            assert!(game.actions.iter().any(|a|a.seat==1 && a.kind=="support_destroyed"));
            assert!(game.actions.iter().all(|a|a.utc_ms>0));
            assert_eq!(game.actions.iter().filter(|a|a.seat==0&&a.kind=="streak_used").count(),3);
            let mut horde=Match::new(&scene,&rules,Mode::Survival,false,0,0);
            for _ in 0..7 { horde.streaks[0].credit(); }
            horde.control(0,press,0.);
            assert_eq!(horde.support_hud(0),[0;4]);
            assert!(horde.actions.is_empty());
        }
    }
    #[test]
    #[ignore = "requires current Windows-to-Android exported arena data"]
    fn search_rounds_use_floor_sites_and_restore_both_seats() {
        let root = std::env::var("DHLITE_MOBILE_DATA").unwrap();
        let root = Path::new(&root);
        let bunker = fs::read_to_string(root.join("bunker/rules.tsv")).unwrap();
        let colditz = fs::read_to_string(root.join("colditz/rules.tsv")).unwrap();
        let is_shared = |row: &str| row.starts_with("weapon\t") || row.starts_with("skinoptic\t");
        let beacon = |row: &str| row.starts_with("weapon\tbunker_beacon70\t");
        let mut weapons: Vec<_> = bunker.lines().chain(colditz.lines())
            .filter(|row| is_shared(row) && !beacon(row)).collect();
        weapons.push(bunker.lines().find(|row| beacon(row)).expect("Beacon rules"));
        let additions = fs::read_to_string(root.join("armory.tsv")).unwrap();
        weapons.extend(additions.lines());
        for map in ["bunker", "colditz", "dry_dock", "lantern_row", "alpine_switch", "ochre_court", "midway", "painted_steps", "brass_arcade"] {
            let scene = Scene::decode(&fs::read(root.join(map).join("scene.dhs")).unwrap()).unwrap();
            let authored = fs::read_to_string(root.join(map).join("rules.tsv")).unwrap();
            let merged = authored.lines().filter(|row| !is_shared(row))
                .chain(weapons.iter().copied()).collect::<Vec<_>>().join("\n");
            let rules = Rules::decode(&scene, &merged).unwrap_or_else(|err| panic!("{map}: {err}"));
            assert_eq!(rules.weapons.len(), WEAPON_CAP);
            assert_eq!(rules.weapons[11].id, "bunker_beacon70");
            assert_eq!(rules.weapons.iter().filter(|w| w.sidearm).count(), 6);
            if map=="dry_dock" {
                let mut g=Match::seeded(&scene,&rules,Mode::Deathmatch,false,11,3,17,false);
                g.competitive_rules(2);
                for i in 0..11 {g.deploy_bot(i,1,0,[0,-1,-1,-1],[0;WEAPON_CAP]);}
                let anchor=g.players[0].xy;
                // Six seconds to clear spawn after the human's first pick, as before.
                let frames=((g.search.as_ref().unwrap().priority()+6.)*60.) as usize;
                for _ in 0..frames {
                    g.step(&[Input::default();2],1./60.);
                    assert!(distance(g.enemies[3].xy,anchor)>=0.31);
                }
                assert!(distance(g.enemies[3].xy,anchor)>4.,"wingman stalled behind idle player {:?}, carrier={:?},courier={:?},start={:?}",g.enemies[3].xy,g.search.as_ref().unwrap().carrier,g.search.as_ref().unwrap().courier,anchor);
            }
            let mut sim=Match::seeded(&scene,&rules,Mode::Deathmatch,false,11,3,17,false);
            sim.competitive_rules(2);
            for i in 0..11 {sim.deploy_bot(i,1,0,[0,-1,-1,-1],[0;WEAPON_CAP]);}
            let mut got_case=false;
            for t in 0..3160 {
                sim.step(&[Input::default()],1./30.);
                let round=sim.search.as_ref().unwrap();
                if t==1 {
                    let posts:Vec<_>=(0..11).step_by(2).map(|i|sim.search_goal(i)).collect();
                    let distinct=posts.iter().enumerate().filter(|(i,p)|posts[..*i].iter().all(|&q|distance(**p,q)>0.45)).count();
                    assert!(distinct>=4,"{map} overlapping defense posts {posts:?}");
                }
                if t<239 && sim.players[0].hp>0. {
                    assert!(round.loose(),"{map} no grace period");
                    if let Some(actor)=round.courier {assert!(distance(sim.search_goal(actor-2),round.bomb)>crate::search::REACH);}
                }
                got_case|=round.carrier.is_some();
                if round.intermission>0. {break;}
            }
            let report=sim.search.as_ref().unwrap();
            eprintln!("{map} carrier={got_case} armed={:?} outcome={:?} elapsed={:.1}",report.armed,report.wins,sim.seconds);
            assert!(got_case && report.intermission>0.,"{map} no pickup/round resolution");
            sim.elimination(0,Target::Enemy(2));
            sim.elimination(1,Target::Player(0));
            assert_eq!(&sim.match_feed()[..6], &[2,1,0,1,4,0]);
            sim.seconds+=5.1;
            assert_eq!(sim.match_feed(),[0;18]);
            let mut kits = Match::new(&scene, &rules, Mode::Deathmatch, true, 1, 0);
            for gun in &rules.weapons {
                let expected=if gun.id=="bunker_pistol" {3} else if gun.id=="bunker_shotgun" {4} else {usize::from(can_mount_red_dot(&gun.id))};
                assert_eq!(gun.illustrated_hip.len(),expected,"{} integrated artwork",gun.id);
                if gun.id=="dm_ump45" {assert!(gun.illustrated_hip[0][4]>0.5,"optic moved forward");}
            }
            for (i,w) in rules.weapons.iter().enumerate().skip(12) {
                let (primary,side) = if w.sidearm {(1,i)} else {(i,26)};
                let seat = i % 2;
                kits.deploy(seat, primary as i32, side as i32, [-1;4], &[300;WEAPON_CAP], -1);
                let player = &kits.players[seat];
                assert_eq!(player.weapon,primary);
                assert!(player.inventory[i].owned);
                assert_eq!(player.dots[i], w.hip_mounts.is_some(), "{}", w.id);
                assert_eq!(can_mount_red_dot(&w.id), player.dots[i]);
                kits.deploy_bot(0,primary,side,[0;4],[300;WEAPON_CAP]);
                let bot = &mut kits.enemies[0];
                assert_eq!((bot.primary,bot.sidearm),(primary,side));
                bot.weapon = i;
                bot.career_elimination(Some(false));
                let gain = bot.career_gains();
                assert_eq!((gain[i],gain[WEAPON_CAP]),(25,15));
                assert_eq!(gain.iter().sum::<i32>(),40);
            }
            for split in [false, true] {
                let seats = if split {2} else {1};
                let mut team = Match::new(&scene, &rules, Mode::Deathmatch, split, 12-seats, 0);
                let assert_deployment = |g:&Match| {
                    let zones=g.team_zones.unwrap_or_else(||panic!("{map}: no team deployment zones"));
                    for side in 0..2 {
                        let mut members:Vec<_> = g.players.iter().enumerate().filter(|(i,_)|*i==side).map(|(_,p)|p.xy)
                            .chain(g.enemies.iter().enumerate().filter(|(i,_)|g.bot_team(*i)==side).map(|(_,p)|p.xy)).collect();
                        let mut expected=zones[side^g.search.as_ref().map_or(0,|s|s.attack())].to_vec();
                        assert_eq!(members.len(),6);
                        let order=|a:&[f64;2],b:&[f64;2]|a[0].total_cmp(&b[0]).then_with(||a[1].total_cmp(&b[1]));
                        members.sort_by(order);
                        expected.sort_by(order);
                        assert_eq!(members,expected,"{map}: actor did not deploy with team");
                        for (i,&at) in members.iter().enumerate() {
                            assert!(!g.grid.blocks_radius(at,0.23),"{map}: blocked team slot");
                            assert!(members[..i].iter().all(|&other|distance(at,other)>0.8),"{map}: overlapping team slots");
                        }
                    }
                    assert!(distance(zones[0][0],zones[1][0])>=12.,"{map}: teams too close");
                };
                team.competitive_rules(0);
                assert!(team.team_zones.is_none());
                team.competitive_rules(1);
                assert_deployment(&team);
                let mut score_test=Match::new(&scene,&rules,Mode::Deathmatch,split,12-seats,0);
                score_test.competitive_rules(1);
                for kills in [99,100] {
                    score_test.players[0].kills=kills;
                    score_test.step(&[Input::default();2],1./60.);
                    assert_eq!(score_test.finished,kills==100);
                }
                team.competitive_rules(3);
                assert_deployment(&team);
                let hill = team.hardpoint.as_ref().unwrap().point();
                assert!(!team.grid.blocks_radius(hill,0.23),"{map}: blocked Hardpoint");
                assert!((0..team.enemies.len()).all(|i|team.inside_hardpoint(team.hardpoint_bot_goal(i))),"{map}: unreachable hold position");
                for p in &mut team.players { p.hp=0.; }
                for e in &mut team.enemies { e.hp=0.; }
                team.players[0].xy=hill;team.players[0].hp=100.;
                team.tick_hardpoint(2.);
                assert_eq!(team.team_score(),[2,0],"{map}: holding did not count");
                let defender=(0..team.enemies.len()).find(|&i|team.bot_team(i)==1).unwrap();
                team.enemies[defender].xy=hill;team.enemies[defender].hp=100.;
                team.tick_hardpoint(2.);
                assert_eq!(team.team_score(),[2,0],"{map}: contested hill was scored");
                assert_eq!(team.hardpoint_hud()[5],1);
                let mut game = Match::new(&scene, &rules, Mode::Deathmatch, split, 12-seats, 30);
                game.competitive_rules(2);
                assert_deployment(&game);
                let sites = game.search.as_ref().expect(map).sites;
                if scene.arena_sky.is_some(){
                    assert_eq!(sites.as_slice(),&rules.sites[..]);
                    let zones=game.team_zones.unwrap();
                    for a in zones[0] { for b in zones[1] {
                        assert!(!clear(&game.grid,a,b),"{map}: spawn lines {a:?} to {b:?}");
                    }}
                    for slot in zones.into_iter().flatten(){
                        for p in sites {
                            assert!(distance(p,slot)>6.,"{map}: objective in deployment area");
                            let field=build_field(&game.grid,&scene,p);
                            assert_ne!(field[slot[1] as usize*scene.width+slot[0] as usize],u16::MAX);
                        }
                    }
                }
                for seat in 0..seats {
                    assert_eq!(game.observer(seat),None);
                    game.players[seat].hp=0.;
                    let selected=game.observer(seat).unwrap()-seats;
                    assert_eq!(game.bot_team(selected),seat);
                    game.update_listeners(0.03);
                    assert_eq!(game.listeners[seat],Some(game.enemies[selected].xy));
                    assert!(game.replay(seat).is_none());
                    let pov=game.observer_camera(seat).unwrap();
                    assert_eq!(pov.xy,game.enemies[selected].xy);
                    assert!(!pov.third_person);
                    game.enemies[selected].hp=0.;
                    assert_ne!(game.observer(seat),Some(selected+seats));
                    game.enemies[selected].hp=100.;
                    game.players[seat].hp=100.;
                    assert!(game.observer(seat).is_none());
                }
                assert!(distance(sites[0], sites[1]) > 2.4, "{map}: sites overlap");
                for site in sites { assert!(!game.grid.blocks_radius(site, 0.23), "{map}: site inside a wall"); }
                let actors: Vec<_> = game.players.iter().map(|p| p.xy)
                    .chain(game.enemies.iter().map(|p| p.xy)).collect();
                for (i, &at) in actors.iter().enumerate() {
                    assert!(!game.grid.blocks_radius(at, 0.23), "{map}: blocked start");
                    assert!(actors[..i].iter().all(|&other| distance(at, other) > 0.45), "{map}: overlapping start");
                }
                let site = usize::from(split);
                assert!(game.can_take(0),"{map} missing pickup at start");
                assert!(game.interaction(0).unwrap().contains("First pick 8s"));
                let case=game.search.as_ref().unwrap().bomb;
                game.players[0].xy=sites[site];
                if !game.can_take(0) {game.interact(0);assert!(game.search_action.is_none());}
                game.players[0].xy=case;
                if split {
                    let old=game.players[1].xy;
                    game.players[1].xy=case;game.interact(1);
                    assert!(game.search.as_ref().unwrap().loose());
                    game.players[1].xy=old;
                }
                game.interact(0);
                assert_eq!(game.search_hud()[14],0);
                game.players[0].hp=0.;game.tick_search(0.01);
                assert!(game.search.as_ref().unwrap().loose());
                assert_eq!(game.search.as_ref().unwrap().priority(),0.);
                game.players[0].hp=100.;game.interact(0);
                assert_eq!(game.search_hud()[14],0);
                game.players[0].xy = sites[site];
                game.interact(0);
                game.tick_search(2.1);
                assert_eq!(game.search.as_ref().unwrap().armed, Some(site), "{map}: failed to plant");
                game.players[0].hp = 0.;
                game.players[0].kills = 2;
                game.players[0].respawn = 0.01;
                game.control(0, Input::default(), 0.05);
                assert_eq!(game.players[0].hp, 0., "{map}: premature respawn");
                if split {
                    game.players[1].xy = sites[1-site];
                    game.interact(1);
                    game.tick_search(0.10);
                    assert_eq!(game.search.as_ref().unwrap().armed, Some(site), "{map}: wrong site disarm");
                    assert!(game.search_action.is_none());
                    game.players[1].xy = sites[site];
                    game.interact(1);
                    game.tick_search(3.1);
                    assert_eq!(game.search.as_ref().unwrap().wins, [0,1], "{map}: disarm score");
                } else {
                    game.tick_search(crate::search::DEVICE);
                    assert_eq!(game.search.as_ref().unwrap().wins, [1,0], "{map}: device timer score");
                }
                game.tick_search(crate::search::BREAK);
                assert_eq!(game.search.as_ref().unwrap().attack(), 1);
                assert!(game.search.as_ref().unwrap().loose());
                if split {assert!(game.can_take(1));game.interact(1);assert_eq!(game.search_hud()[14],1);}
                assert!(game.players.iter().all(|p| p.hp == 100. && p.respawn == 0.));
                assert_eq!(game.players[0].kills, 2);
                assert_deployment(&game);
            }
        }
    }
    #[test]
    #[ignore = "requires exported Windows-to-Android rules"]
    fn survival_and_competitive_resets_and_use() {
        let root=Path::new(&std::env::var("DHLITE_MOBILE_DATA").unwrap()).to_owned();
        for map in ["bunker","colditz"] {
            let dir=root.join(map);
            let scene=Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            let rules=Rules::decode(&scene,&fs::read_to_string(dir.join("rules.tsv")).unwrap()).unwrap();
            let mut g=Match::seeded(&scene,&rules,Mode::Deathmatch,true,3,1,417,false);
            let p=&mut g.players[0];
            let w=p.weapon;let xy=p.xy;
            p.inventory[w].clip=1;
            p.inventory[w].reserve=rules.weapons[w].reserve.max(8*rules.weapons[w].magazine);
            let other=(0..rules.weapons.len()).find(|&j|!rules.weapons[j].sidearm&&!p.inventory[j].owned).unwrap();
            g.drops.push(Drop{xy,weapon:w,clip:5,reserve:2,ttl:45.});
            g.drops.push(Drop{xy:[xy[0]+0.15,xy[1]],weapon:other,clip:2,reserve:5,ttl:45.});
            g.control(0,Input{buttons:SMART_USE,..Default::default()},0.016);
            assert!(g.players[0].inventory[other].owned);
            g.competitive_rules(2);
            g.enemies[0].record[0]=6;
            g.players[0].throw_anim=0.4;g.players[0].damage_flash=0.2;g.players[0].pitch=0.21;
            g.reset_team_lives();
            assert_eq!(g.enemies[0].air_credit_base,6);
            let p=&g.players[0];
            assert_eq!((p.throw_anim,p.damage_flash,p.pitch),(0.,0.,0.));
            let mut g=Match::seeded(&scene,&rules,Mode::Survival,true,0,0,417,false);
            g.players[0].items[0]=1;
            g.control(0,Input{buttons:THROW,..Default::default()},0.016);
            g.damage(Target::Player(0),1000.);
            g.spawn_left=0;g.enemies.clear();
            for _ in 0..310 {g.step(&[Input::default();2],1./60.);}
            assert!(g.players[0].hp>0. && g.missiles.is_empty());
            assert!(!g.actions.iter().any(|a|a.kind=="throw" && a.tick_ms>0));
            for _ in 0..6 {g.loot.push((g.players[0].xy,2,35.));}
            g.step(&[Input::default();2],1./60.);
            assert_eq!(g.players[0].armor,200.);
            assert!(g.loot.iter().any(|v|v.1==2));
        }
    }
    #[test]
    #[ignore = "requires current Windows-to-Android exported arena data"]
    fn arena_pack_and_beacon_live_match_rules() {
        let root = std::env::var("DHLITE_MOBILE_DATA").unwrap();
        let root = Path::new(&root);
        let read_rules = |id:&str| fs::read_to_string(root.join(id).join("rules.tsv")).unwrap();
        let read_scene = |id:&str| Scene::decode(&fs::read(root.join(id).join("scene.dhs")).unwrap()).unwrap();
        let bunker = read_rules("bunker");
        let colditz = read_rules("colditz");
        let id = "bunker_beacon70";
        let mut weapons = String::new();
        let mut beacon = "";
        for row in bunker.lines().chain(colditz.lines()) {
            if row.starts_with("weapon\tbunker_beacon70\t"){beacon=row;}
            else if row.starts_with("weapon\t") || row.starts_with("skinoptic\t") {
                weapons.push_str(row);weapons.push('\n');
            }
        }
        assert!(!beacon.is_empty());weapons.push_str(beacon);weapons.push('\n');
        let scene=read_scene("bunker");
        let rules=Rules::decode(&scene,&bunker).unwrap();
        let buy=rules.weapons.iter().position(|w|w.id==id).unwrap();
        assert_eq!(rules.weapons[buy].magazine,70);
        let mut horde=Match::new(&scene,&rules,Mode::Survival,true,0,0);
        horde.players[0].xy=[76.5,43.45];horde.players[0].yaw=std::f64::consts::FRAC_PI_2;
        horde.players[0].points=5000;
        assert_eq!(horde.wall_offer(0),Some(buy));
        horde.interact(0);
        assert_eq!(horde.players[0].points,1600);
        assert_eq!(horde.players[0].weapon,buy);
        assert_eq!(horde.players[0].magazine_remaining(),70);
        assert_ne!(horde.players[1].weapon,buy);
        for map in ["dry_dock","lantern_row","alpine_switch","ochre_court","midway","painted_steps","brass_arcade"] {
            let scene=read_scene(map);
            let rules=Rules::decode(&scene,&format!("{}{weapons}",read_rules(map))).unwrap();
            assert_eq!(rules.weapons[11].id,id);
            assert!(scene.arena_sky.is_some() && scene.wall_heights.len()==scene.cells.len());
            assert!(rules.wall_buys.is_empty() && rules.stations.is_empty() && rules.enemies.is_empty());
            assert_eq!(rules.arena.len(),12);
            assert!(rules.solo_starts.len()>=24,"{map} insufficient FFA options");
            for split in [false,true] {
                let seats=if split{2}else{1};
                let mut game=Match::new(&scene,&rules,Mode::Deathmatch,split,12-seats,1);
                game.deploy(0,11,0,[0;4],&[],0);
                let actors:Vec<_>=game.players.iter().map(|p|p.xy)
                    .chain(game.enemies.iter().map(|e|e.xy)).collect();
                assert_eq!(actors.len(),12);
                for (i,&xy) in actors.iter().enumerate(){
                    assert!(!game.grid.blocks_radius(xy,0.23),"{map} solid spawn");
                    assert!(actors[..i].iter().all(|&prior|distance(prior,xy)>=2.15),"{map} overlapping starts");
                }
                assert_eq!(game.wall_offer(0),None);
                assert_eq!(game.players[0].magazine_remaining(),70);
                game.shoot(0,true);
                assert_eq!(game.players[0].magazine_remaining(),69);
                if split {assert_ne!(game.players[1].weapon,11);}
                game.reload(0);
                for _ in 0..75 {game.step(&[Input::default(),Input::default()][..seats],0.05);}
                assert_eq!(game.players[0].magazine_remaining(),70,"{map} reload and viewmodel count");
                assert!(game.enemies.iter().any(|e|!actors[seats..].contains(&e.xy)),"{map} bots never routed");
            }
        }
    }
    #[test]
    #[cfg(windows)]
    #[ignore = "requires authored maps"]
    fn windows_audit_interrupted_buy_is_not_an_ammo_order() {
        let root = std::env::var("DHLITE_MOBILE_DATA").unwrap();
        let dir = Path::new(&root).join("bunker");
        let scene = Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
        let r = Rules::decode(&scene, &fs::read_to_string(dir.join("rules.tsv")).unwrap()).unwrap();
        let mut g = Match::new(&scene, &r, Mode::Survival, true, 0, 0);
        let mut sim = crate::simulation::Simulation::new();
        let mut guns = [0; 2];
        for (seat, id) in ["bunker_ak47", "bunker_shotgun"].into_iter().enumerate() {
            let w = r.weapons.iter().position(|v| v.id == id).unwrap();
            guns[seat] = w;
            let (v, _) = r.panels.iter().find(|(_, i)| *i == w).unwrap();
            let p = &mut g.players[seat];
            p.xy = [4.36, [20.28, 20.75][seat]];
            p.yaw = ((v[0][1] + v[1][1]) * 0.5 - p.xy[1]).atan2(v[0][0] - p.xy[0]);
            p.points = 9000;
            p.inventory[w].owned = true;
            p.inventory[w].reserve = 0;
        }
        for interruption in ["pause", "android_suspend", "release"] {
            let interrupted = interruption != "release";
            for (seat, buttons) in [USE, SMART_USE].into_iter().enumerate() {
                sim.input(seat, Input { buttons, ..Input::default() });
            }
            sim.advance(&mut g, 1. / 60., false);
            assert!(g.players.iter().all(|p| p.hold_buy.is_some()));
            if interruption == "android_suspend" {
                sim.reset_input(&mut g);
            } else if interrupted {
                sim.advance(&mut g, 0., true);
            }
            for seat in 0..2 {
                sim.input(seat, Input::default());
            }
            sim.advance(&mut g, 1. / 60., false);
            for (seat, w) in guns.into_iter().enumerate() {
                let cost = if interrupted { 0 } else { r.weapons[w].ammo_price };
                assert_eq!(g.players[seat].points, 9000 - cost);
                assert_eq!(g.players[seat].inventory[w].reserve == 0, interrupted);
            }
        }
        g.players.truncate(1);
        let w = guns[0];
        g.players[0].inventory[w].reserve = 0;
        let before = g.players[0].points;
        for (button, seconds) in [(SMART_USE, 0.001), (SMART_USE, 1. / 60.), (USE, 1. / 60.)] {
            sim.input(0, Input { buttons: button, ..Input::default() });
            sim.advance(&mut g, seconds, false);
            sim.disconnect_solo_pad(&mut g);
            sim.input(0, Input::default());
            sim.advance(&mut g, 2. / 60., false);
            let due = if button == USE { r.weapons[w].ammo_price } else { 0 };
            assert_eq!(g.players[0].points, before - due);
        }
    }

    #[test]
    #[ignore = "requires authored maps"]
    fn wall_buy_prompt_and_charge_follow_each_seats_view() {
        let root = std::env::var("DHLITE_MOBILE_DATA").unwrap();
        let dir = Path::new(&root).join("bunker");
        let scene = Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
        let r = Rules::decode(&scene, &fs::read_to_string(dir.join("rules.tsv")).unwrap()).unwrap();
        let index = |id| r.weapons.iter().position(|w| w.id == id).unwrap();
        let (shotgun, ak) = (index("bunker_shotgun"), index("bunker_ak47"));
        let mut g = Match::new(&scene, &r, Mode::Survival, true, 0, 0);
        let pos = [[4.36, 20.28], [4.36, 20.75]];
        let yaw_for = |at: [f64; 2], weapon| {
            let (v, _) = r.panels.iter().find(|(_, i)| *i == weapon).unwrap();
            ((v[0][1] + v[1][1]) * 0.5 - at[1]).atan2(v[0][0] - at[0])
        };
        for (seat, weapon) in [ak, shotgun].into_iter().enumerate() {
            assert!(r.wall_buys.iter().filter(|(p, _)| distance(pos[seat], *p) < 1.45).count() >= 2);
            let p = &mut g.players[seat];
            p.xy = pos[seat];
            p.yaw = yaw_for(p.xy, weapon);
            p.points = 9_000;
            p.inventory[weapon].owned = false;
            assert_eq!(g.wall_offer(seat), Some(weapon));
            let w = &r.weapons[weapon];
            assert_eq!(g.interaction(seat).unwrap(), format!("{}  |  {} pts", w.name, w.price));
        }
        g.step(&[Input { buttons: USE, ..Input::default() }; 2], 1. / 60.);
        for (seat, weapon) in [ak, shotgun].into_iter().enumerate() {
            let p = &g.players[seat];
            assert_eq!(p.weapon, weapon);
            assert_eq!(p.points, 9_000 - r.weapons[weapon].price);
            assert_eq!(p.buys, 1);
        }
        g.step(&[Input::default(); 2], 1. / 60.);
        g.step(&[Input { buttons: USE, ..Input::default() }, Input::default()], 1. / 60.);
        assert_eq!(g.players[0].hold_buy.map(|v| v.0), Some(ak));
        g.players[0].yaw = yaw_for(pos[0], shotgun);
        g.step(&[Input { buttons: USE, ..Input::default() }, Input::default()], 1. / 60.);
        assert!(g.players[0].hold_buy.is_none());
        assert_eq!(g.players[0].points, 9_000 - r.weapons[ak].price);
        g.players[0].yaw = PI;
        assert_eq!(g.wall_offer(0), None);
        g.players[0].xy = [5.55, 21.5];
        g.players[0].yaw = PI;
        assert_eq!(g.wall_offer(0), None);
        g.mode = Mode::Deathmatch;
        g.players[1].yaw = yaw_for(pos[1], ak);
        assert_eq!(g.wall_offer(1), None);
    }

    #[test]
    #[ignore = "requires authored maps"]
    fn interrupted_wall_hold_never_spends_points_after_turning_back() {
        let root = std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for (map, weapon, action) in [
            ("bunker", "bunker_ak47", MELEE),
            ("bunker", "bunker_ak47", THROW),
            ("colditz", "ww2_webley_mk_vi", HEAL),
        ] {
            let c = crate::content::Content::load(Path::new(&root), map, Mode::Survival).unwrap();
            let gun = c.rules.weapons.iter().position(|w| w.id == weapon).unwrap();
            let (v, _) = c.rules.panels.iter().find(|(_, w)| *w == gun).unwrap();
            let &(xy, _) = c.rules.wall_buys.iter().find(|(_, w)| *w == gun).unwrap();
            let dx = (v[0][0] + v[2][0]) * 0.5 - xy[0];
            let dy = (v[0][1] + v[2][1]) * 0.5 - xy[1];
            let yaw = dy.atan2(dx);
            for (seat, button) in [(0, USE), (1, SMART_USE)] {
                let mut g = Match::new(&c.scene, &c.rules, Mode::Survival, true, 0, 0);
                let p = &mut g.players[seat];
                p.xy = xy;
                p.yaw = yaw;
                p.hp = 45.;
                p.points = 9000;
                p.inventory[gun].owned = true;
                p.inventory[gun].reserve = 0;
                p.items[0] = 1;
                g.control(seat, Input { buttons: button, ..Input::default() }, 1. / 60.);
                assert_eq!(g.players[seat].hold_buy.map(|(id, _)| id), Some(gun));
                g.control(seat, Input { buttons: button | action, ..Input::default() }, 1. / 60.);
                if action == HEAL { assert!(g.players[seat].heal > 0.); }
                g.players[seat].yaw = yaw + PI;
                assert_eq!(g.wall_offer(seat), None);
                g.control(seat, Input::default(), 1. / 60.);
                g.players[seat].yaw = yaw;
                for _ in 0..210 {
                    g.control(seat, Input::default(), 1. / 60.);
                }
                assert_eq!(g.players[seat].points, 9000, "action={action} seat={seat}");
                assert_eq!(g.players[seat].inventory[gun].reserve, 0);
                // A fresh, deliberate tap must still work.
                g.control(seat, Input { buttons: button, ..Input::default() }, 1. / 60.);
                g.control(seat, Input::default(), 1. / 60.);
                assert_eq!(g.players[seat].points, 9000 - c.rules.weapons[gun].ammo_price);
            }
        }
    }

    #[test]
    fn offline_dm_reticle_boundaries() {
        for dist in [1.5_f64,6.,24.] {for radius in [0.34_f64,0.36] {
            let size=(540./dist*0.92).clamp(34.,240.).floor()/540.;
            let a=(radius/dist).atan()+0.021;
            let at=|theta:f64,p:f64,ads:f64|dm_reticle([0.,0.],[theta.cos(),theta.sin()],p,[dist,0.],radius,72.,ads);
            assert!(at(a*0.99,0.,0.).is_some() && at(a*1.01,0.,1.).is_none());
            assert!(at(0.,0.61*size,1.).is_none() && at(0.,-0.51*size,0.).is_none());
            assert!(!at(a*0.4,size*0.34,0.).unwrap().1 && at(a*0.4,size*0.34,1.).unwrap().1);
            assert!(dm_reticle([0.,0.],[1.,0.],0.,[dist,0.],radius,dist-0.01,0.).is_none());
        }}
    }
    #[test]
    #[ignore="requires authored maps"]
    fn wheel_equips_owned_only_and_preserves_other_seat() {
        let root=std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz"] {
            let dir=Path::new(&root).join(map);
            let scene=Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            let rules=Rules::decode(&scene,&fs::read_to_string(dir.join("rules.tsv")).unwrap()).unwrap();
            let mut game=Match::new(&scene,&rules,Mode::Survival,true,0,0);
            let before=game.players[0].weapon;
            let mut data=[0;194];
            game.players[1].wheel_inventory(&mut data);
            assert!(data[0]>0 && data[1]==game.players[1].weapon as i32);
            let slot=game.players[1].inventory.len()-1;
            let select=Input{buttons:WHEEL_SELECT | (slot as u32)<<20,..Default::default()};
            game.players[1].inventory[slot].owned=false;
            game.control(1,select,0.016);
            assert_ne!(game.players[1].weapon,slot);
            game.control(1,Input::default(),0.016);
            game.players[1].inventory[slot].owned=true;
            game.control(1,select,0.016);
            assert_eq!(game.players[1].weapon,slot);
            assert_eq!(game.players[0].weapon,before);
        }
    }

    #[test]
    #[ignore="requires authored maps"]
    fn finger_hold_respects_cadence_release_reload_and_swap() {
        let root=std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz"] {
            let dir=Path::new(&root).join(map);
            let scene=Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            let rules=Rules::decode(&scene,&fs::read_to_string(dir.join("rules.tsv")).unwrap()).unwrap();
            let mut game=Match::new(&scene,&rules,Mode::Survival,false,0,0);
            let w=game.players[0].weapon;
            assert!(!rules.weapons[w].automatic);
            let mag=game.players[0].inventory[w].clip;
            let hold=Input{buttons:FIRE|TOUCH_REPEAT,..Default::default()};
            let dt=1./60.;
            let mut last=None;
            for frame in 0..60 {
                let before=game.players[0].inventory[w].clip;
                game.control(0,hold,dt);
                if before>game.players[0].inventory[w].clip {
                    if let Some(old)=last {assert!((frame-old) as f64*dt+1e-8>=rules.weapons[w].fire_rate);}
                    last=Some(frame);
                }
            }
            let rest=game.players[0].inventory[w].clip;
            assert!(mag-rest>=2);
            for _ in 0..60 {game.control(0,Input::default(),dt);}
            assert_eq!(game.players[0].inventory[w].clip,rest);
            game.players[0].inventory[w].clip=0;
            game.players[0].inventory[w].reserve=mag;
            game.control(0,hold,dt);
            assert!(game.players[0].reload>0.);
            for _ in 0..360 {game.control(0,hold,dt);if game.players[0].inventory[w].clip==mag-1{break;}}
            assert_eq!(game.players[0].inventory[w].clip,mag-1);
            let second=(w+1)%rules.weapons.len();
            game.players[0].inventory[second]=Ammo{owned:true,clip:4,reserve:4};
            game.control(0,Input{buttons:hold.buttons|SWITCH,..Default::default()},dt);
            for _ in 0..60 {game.control(0,hold,dt);}
            assert_eq!(game.players[0].inventory[second].clip,4);
            assert_eq!(game.players[0].finger_weapon,None);
            game.control(0,Input::default(),dt);
            game.players[0].weapon=w;
            let before=game.players[0].inventory[w].clip;
            for _ in 0..60 {game.control(0,Input{buttons:FIRE,..Default::default()},dt);}
            assert_eq!(game.players[0].inventory[w].clip,before-1);
        }
    }
    #[test]
    #[ignore="requires authored maps"]
    fn sprint_and_fire_cancel_reload_without_moving_uncommitted_rounds() {
        let root=std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz"] { for mode in [Mode::Deathmatch,Mode::Survival] {
            let dir=Path::new(&root).join(map);
            let scene=Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            let rules=Rules::decode(&scene,&fs::read_to_string(dir.join("rules.tsv")).unwrap()).unwrap();
            for seat in 0..2 {
                let mut g=Match::new(&scene,&rules,mode,true,0,0);
                let w=g.players[seat].weapon;let other=1-seat;
                g.players[seat].inventory[w].clip=1;g.players[seat].inventory[w].reserve=18;
                g.players[other].ads=1.;g.players[seat].ads=1.;
                g.reload(seat);
                let sprint=Input{buttons:RUN|ADS,forward:1.,..Input::default()};
                g.control(seat,sprint,1./60.);
                let p=&g.players[seat];assert!(p.sprinting && p.ads<1. && p.reload==0.);
                assert_eq!((p.inventory[w].clip,p.inventory[w].reserve),(1,18));
                assert_eq!(g.players[other].ads,1.);
                g.control(seat,Input::default(),1./60.);
                g.reload(seat);
                g.control(seat,Input{buttons:FIRE,..Input::default()},1./60.);
                assert_eq!((g.players[seat].inventory[w].clip,g.players[seat].inventory[w].reserve),(0,18));
                g.control(seat,Input::default(),1./60.);g.reload(seat);
                g.control(seat,Input{buttons:FIRE,..Input::default()},1./60.);
                assert!(g.players[seat].reload>0. && !g.players[seat].reload_committed);
                while !g.players[seat].reload_committed {g.control(seat,Input::default(),1./60.);}
                let mag=g.players[seat].inventory[w].clip;
                g.control(seat,sprint,1./60.);
                assert!(mag>0 && g.players[seat].reload==0.);
                assert_eq!((g.players[seat].inventory[w].clip,g.players[seat].inventory[w].reserve),(mag,18-mag));
                g.players[seat].stamina=1.9;
                for _ in 0..40 {
                    g.control(seat,sprint,1./60.);
                    assert!(!g.players[seat].sprinting);
                }
                for _ in 0..22 {g.control(seat,sprint,1./60.);}
                assert!(g.players[seat].sprinting && !g.players[other].sprinting);
            }
        }}
    }
    #[test]
    #[ignore="requires authored maps"]
    fn bots_horde_starts_at_story_spawn_and_produces_hostiles() {
        let root=std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz"] {for split in [false,true] {for allies in [1,3] {
            let dir=Path::new(&root).join(map);
            let scene=Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            let rules=Rules::decode(&scene,&fs::read_to_string(dir.join("rules.tsv")).unwrap()).unwrap();
            let mut g=Match::seeded(&scene,&rules,Mode::Survival,split,allies,0,83,false);
            g.competitive_rules(1);
            assert!(!g.team_deathmatch && g.search.is_none() && g.hardpoint.is_none());
            assert_eq!(g.players[0].xy,[scene.spawn[0],scene.spawn[1]]);
            assert_eq!(g.enemies.iter().filter(|e| e.crew && e.hp>0.).count(),allies);
            for bot in g.enemies.iter().filter(|e| e.crew) {
                assert!(g.crew_segment(g.players[0].xy, bot.xy, true));
                for p in &g.players {
                    let (s, c) = p.yaw.sin_cos();
                    let forward = (bot.xy[0]-p.xy[0])*c + (bot.xy[1]-p.xy[1])*s;
                    assert!(forward < 0. && distance(bot.xy, p.xy) >= 0.48,
                        "{map} crew {:?} blocks initial view {:?}", bot.xy, p.xy);
                }
            }
            for _ in 0..600 {
                g.step(&[Input::default();2],1./60.);
                if g.enemies.iter().any(|e| !e.crew && e.hp>0.) {break;}
            }
            assert!(g.enemies.iter().any(|e| !e.crew && e.hp>0.),"{map} split={split} allies={allies}: wave stalled");
            g.players[0].hp=0.;
            if split {
                g.players[1].third_person=true;
                assert_eq!(g.observer(0),Some(1));
                assert!(!g.observer_camera(0).unwrap().third_person);
                assert!(g.players[1].third_person);
                g.players[1].hp=0.;
            }
            g.revives=false;
            g.step(&[Input::default();2],1./60.);
            assert!(!g.finished);
            assert_eq!(g.observer(0),Some(g.players.len()));
            assert_eq!(g.observer_camera(0).unwrap().xy,g.enemies[0].xy);
            g.update_listeners(0.01);
            assert_eq!(g.listeners[0],Some(g.enemies[0].xy));
            g.enemies[0].attack=0.;
            let prev=g.observer_camera(0).unwrap().yaw;
            g.enemies[0].yaw=wrap(prev+1.);
            g.update_listeners(0.02);
            let turn=wrap(g.observer_camera(0).unwrap().yaw-prev);
            assert!(turn>0. && turn<0.5);
            g.enemies[0].attack=0.23;
            assert_eq!(g.observer_camera(0).unwrap().yaw,g.enemies[0].yaw);
            g.enemies.retain(|e|e.crew);
            g.enemies[0].hp=36.;
            if allies>1 {g.enemies[1].hp=0.;}
            g.spawn_left=0;g.intermission=0.001;
            g.step(&[Input::default();2],1./60.);
            assert_eq!(g.enemies[0].hp,36.);
            if allies>1 {assert_eq!(g.enemies[1].hp,g.players[0].hp);}
            for p in &mut g.players {p.hp=0.;}
            for e in &mut g.enemies {if e.crew {e.hp=0.;}}
            assert!(g.observer(0).is_none());
            g.step(&[Input::default();2],1./60.);
            assert!(g.finished);
        }}}
    }
    #[test]
    #[ignore = "requires authored maps"]
    fn surviving_crew_can_finish_a_wave_without_human_revives() {
        let root = std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker", "colditz"] {
            for (mode, split) in [(Mode::Survival, false), (Mode::Survival, true), (Mode::Competitive, true)] {
                let c = crate::content::Content::load(Path::new(&root), map, mode).unwrap();
                for allies in [1, 3] {
                    let mut g = Match::seeded(&c.scene, &c.rules, mode, split, allies, 0, 83, false);
                    g.revives = false;
                    g.refresh_paths();
                    for p in &mut g.players { p.hp = 0.; }
                    g.spawn_left = 1;
                    g.spawn_cooldown = 0.;
                    for _ in 0..180 {
                        g.step(&[Input::default(); 2], 1. / 60.);
                        if g.spawn_left == 0 { break; }
                    }
                    assert!(!g.finished && g.players.iter().all(|p| p.hp <= 0.));
                    assert_eq!(g.spawn_left, 0, "{map} split={split} allies={allies}: wave stalled");
                    assert!(g.enemies.iter().any(|e| !e.crew && e.hp > 0.));
                    assert!(g.path.iter().all(Vec::is_empty));
                    // Let the crew kill the last enemy and survive intermission.
                    for _ in 0..3600 {
                        g.step(&[Input::default(); 2], 1. / 60.);
                        if g.finished || g.wave == 2 { break; }
                    }
                    assert_eq!(g.wave, 2, "{map} split={split} allies={allies}");
                    assert!(g.players.iter().all(|p| p.hp > 0.));
                    g.refresh_paths();
                    assert_eq!(g.path.len(), g.players.len());
                    assert!(g.path.iter().all(|field| !field.is_empty()));
                }
            }
        }
    }

    #[test]
    #[ignore="requires authored maps"]
    fn survival_entrances_follow_open_doors_and_both_seats() {
        let root=std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz"] {for split in [false,true] {
            let dir=Path::new(&root).join(map);
            let scene=Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            let rules=Rules::decode(&scene,&fs::read_to_string(dir.join("rules.tsv")).unwrap()).unwrap();
            let mut m=Match::seeded(&scene,&rules,Mode::Survival,split,0,0,123,false);
            for phase in 0..3 {
                if phase==1 {
                    for (i,(_,_,room)) in rules.doors.iter().enumerate() {
                        m.rooms[*room]=true;m.grid.set_door_open(i,true);m.doors_open[i]=true;
                    }
                    m.path_sources.clear(); // same invalidation as a door purchase
                } else if phase==2 {
                    m.players[0].xy=rules.spawns.iter().rev().find(|(p,r)|*r!=rules.start_room && !m.grid.blocks_radius(*p,0.28)).unwrap().0;
                    if split {m.players[0].hp=0.;m.players[1].xy=m.players[0].xy;}
                }
                let mut counts=std::collections::BTreeMap::new();
                for _ in 0..40 {
                    m.spawn_left=1;m.wave_spawn();
                    assert_eq!(m.spawn_left,0,"{map} {phase} failed to spawn");
                    let e=m.enemies.pop().unwrap();
                    let &(pos,room)=rules.spawns.iter().find(|(p,_)|*p==e.xy).unwrap();
                    assert!(m.rooms[room] && m.players.iter().filter(|p|p.hp>0.).all(|p|distance(p.xy,pos)>=3.));
                    let cell=pos[1] as usize*scene.width+pos[0] as usize;
                    assert!(m.path.iter().any(|f|f.get(cell).is_some_and(|d|*d!=u16::MAX)));
                    *counts.entry(room).or_insert(0)+=1;
                }
                if phase==0 {assert_eq!(counts.len(),1);assert!(counts.contains_key(&rules.start_room));}
                else {assert!(counts.len()>=3 && *counts.get(&rules.start_room).unwrap_or(&0)<18,"{map} {counts:?}");}
                eprintln!("{map} split={split} phase={phase} rooms={} starter={}/40",counts.len(),counts.get(&rules.start_room).unwrap_or(&0));
            }
        }}
    }
    #[test]
    #[ignore="requires authored maps"]
    fn horde_clears_an_occluded_corner_without_crossing_walls() {
        let root=std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz"] {
            let dir=Path::new(&root).join(map);
            let s=Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            let r=Rules::decode(&s,&fs::read_to_string(dir.join("rules.tsv")).unwrap()).unwrap();
            let mut m=Match::new(&s,&r,Mode::Survival,false,0,0);
            let field=build_field(&m.grid,&s,m.players[0].xy);
            let mut lane=None;
            'find:for row in 1..s.height-1 {for col in 1..s.width-1 {
                let at=[col as f64+0.5,row as f64+0.5];
                if distance(at,m.players[0].xy)>12. || clear(&m.grid,at,m.players[0].xy)
                    || [-0.34,0.,0.34].iter().any(|off|m.grid.blocks_radius([at[0],at[1]+off],0.28)){continue;}
                if path_step(&field,&s,at).is_some() && field[row*s.width+col]>=3 && field[row*s.width+col]<18 {lane=Some(at);break 'find;}
            }}
            let at=lane.expect("occluded navigable cell");
            m.refresh_paths();m.spawn_left=3;
            for i in 0..3 {m.wave_spawn();let e=&mut m.enemies[i];e.class=r.enemies.iter().position(|c|c.guard.is_none() && c.radius<=0.28).unwrap();e.xy=[at[0],at[1]+0.34*(i as f64-1.)];}
            let mut progress=false;
            for _ in 0..480 {
                m.seconds+=1./60.;
                for i in 0..3 {
                    let before=m.enemies[i].xy;m.update_opponent(i,1./60.);let after=m.enemies[i].xy;
                    assert!(distance(before,after)<0.14 && !m.grid.blocks_radius(after,0.18),"{map}: clipped or warped {before:?} to {after:?}");
                    progress|=distance(at,after)>1.25;
                }
            }
            assert!(progress,"{map}: pack remained stuck at the corner");
        }
    }
    #[test]
    #[ignore="requires authored maps"]
    fn replay_records_the_killer_not_the_dead_seat() {
        let root=std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz"] {
            let dir=Path::new(&root).join(map);
            let s=Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            let r=Rules::decode(&s,&fs::read_to_string(dir.join("rules.tsv")).unwrap()).unwrap();
            let mut m=Match::new(&s,&r,Mode::Deathmatch,true,1,0);
            let p=&mut m.players[0];let w=p.weapon;p.dots[w]=true;p.reload=0.72;p.reload_length=1.4;p.bob=1.6;p.yaw=PI-0.1;
            m.sample_replay();m.seconds=0.2;m.players[0].xy[0]+=0.8;m.players[0].yaw=-PI+0.1;
            m.save_replay(1,0);m.players[1].hp=0.;m.players[1].respawn=2.9;
            let (_,f)=m.replay(1).unwrap();let a=f.actor(0);
            assert!((a.xy[0]-m.players[0].xy[0]+0.4).abs()<0.00001 && (a.yaw-PI).abs()<0.00001);
            let mut camera=m.players[1].clone();camera.sprint_pose=1.;camera.slide_left=0.3;a.apply_camera(&mut camera);
            assert!(camera.dots[w]);assert_eq!((camera.reload,camera.reload_length,camera.bob,camera.sprint_pose,camera.slide_left),(0.72,1.4,1.6,0.,0.));
            m.players[0].deaths+=1;m.seconds=0.24;m.save_replay(1,0);assert!(m.replay(1).is_none());
        }
    }
    #[test]
    fn windows_wave_and_weapon_curves() {
        assert_eq!((wave_pacing(false,1,0.).0,wave_pacing(true,1,0.).0),(6,5));
        assert_eq!((wave_pacing(false,20,0.).0,wave_pacing(true,20,0.).0),(83,74));
        assert!((wave_pacing(false,1,0.).1-2.14).abs()<1e-9);
        assert!((wave_pacing(true,2,1.).2-2.77).abs()<1e-9);
        assert_eq!(initial_tactic("red_eye_stalker",5,0.99),HordeTactic::Flank);
        assert_eq!(initial_tactic("colditz_zombie_brute",9,0.75),HordeTactic::Rush);
        assert_eq!(initial_tactic("armored",8,0.85),HordeTactic::Guard);
        assert!((player_spread(0.1,0.24,1.,2,0.,0.,0.)-0.01104).abs()<1e-8);
        assert!((player_spread(0.1,0.24,0.,0,4.45,0.2,0.)-0.198).abs()<1e-8);
    }
    #[test]
    #[ignore="requires exported Windows maps"]
    fn windows_weapons_waves_and_zombie_contact() {
        let root=std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz"] {
            let dir=Path::new(&root).join(map);
            let scene=Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            let rules=Rules::decode(&scene,&fs::read_to_string(dir.join("rules.tsv")).unwrap()).unwrap();
            for (i,w) in rules.weapons.iter().enumerate() {
                let mut m=Match::new(&scene,&rules,Mode::Deathmatch,true,0,0);
                let p=&mut m.players[0];p.weapon=i;p.inventory[i]=Ammo{owned:true,clip:w.magazine,reserve:w.magazine};
                p.ads=0.4;
                let [hip,sight]=p.view_layers(false);
                assert!((hip-0.42).abs()<1e-8 && (sight-0.5).abs()<1e-8);
                assert_eq!(p.view_layers(true),[1.,0.]);p.ads=0.5;assert_eq!(p.view_layers(true),[0.,1.]);
                p.ads=1.;assert_eq!(p.view_layers(false),[0.,1.]);assert_eq!(p.view_pose(w,true),[0.,0.,0.,1.]);
                p.ads=0.;p.bob=3.;let motion=p.view_pose(w,false);
                assert_ne!(motion[2],0.,"{} has no angular sway",w.id);
                let pitch=p.pitch;let yaw=p.yaw;
                m.shoot(0,true);
                assert!((m.players[0].pitch-pitch).abs()+(m.players[0].yaw-yaw).abs()>0.,"{}",w.id);
                assert_eq!(m.players[1].recovery,[0.;4]);
                m.players[0].fire_delay=0.;m.shoot(0,false);
                assert_eq!(m.players[0].inventory[i].clip,w.magazine-1-w.automatic as i32,"{}",w.id);
                m.players[0].boosts[2]=12.;m.reload(0);
                assert!((m.players[0].reload_length-w.reload*0.58).abs()<1e-9);
                let t=m.players[0].reload_length;
                m.control(0,Input::default(),t*(w.reload_commit-0.01));assert!(!m.players[0].reload_committed);
                m.control(0,Input::default(),t*0.02);assert_eq!(m.players[0].inventory[i].clip,w.magazine);
                let reserve=m.players[0].inventory[i].reserve;m.control(0,Input::default(),t);
                assert_eq!(m.players[0].inventory[i].reserve,reserve);
            }
            let mut m=Match::new(&scene,&rules,Mode::Survival,true,0,0);
            m.refresh_paths();m.wave_spawn();assert!(!m.enemies.is_empty());
            let class=rules.enemies.iter().position(|c|c.guard.is_none()).unwrap();
            let c=&rules.enemies[class];
            m.enemies[0].class=class;m.enemies[0].wait=0.;
            let xy=m.players[0].xy;m.players[1].xy=[xy[0]+2.,xy[1]];
            m.enemies[0].xy=[xy[0]+c.radius.max(0.18)+0.34,xy[1]];
            m.update_opponent(0,0.001);assert_eq!(m.players[0].hp,100.);
            m.enemies[0].xy=[xy[0]+0.32,xy[1]];m.update_opponent(0,0.001);
            assert!(m.players[0].hp<100.);assert_eq!(m.enemies[0].wait,0.78);
            let hp=m.players[0].hp;m.update_opponent(0,0.7);assert_eq!(m.players[0].hp,hp);
            m.update_opponent(0,0.081);assert!(m.players[0].hp<hp);
            m.enemies.clear();m.spawn_left=0;
            for _ in 0..2 {m.step(&[Input::default();2],0.05);}
            assert_eq!((m.players[0].score,m.players[1].score),(255,255));
            assert!((m.intermission-4.9).abs()<1e-8);
        }
    }
    #[test]
    fn guard_roles_and_target_defenses_match_windows() {
        use GuardRole::*;
        assert_eq!(GuardRole::identify(true,"smg_mp40","Guard"),Some(Smg));
        assert_eq!(GuardRole::identify(true,"guard","Heavy MG"),Some(Mg));
        assert_eq!(GuardRole::identify(true,"watchman",""),Some(Rifle));
        assert_eq!(GuardRole::identify(true,"commander",""),Some(Officer));
        assert_eq!(GuardRole::identify(true,"guard",""),Some(Pistol));
        assert_eq!(GuardRole::identify(false,"sentry",""),None);
        assert_eq!(GuardRole::identify(true,"colditz_zombie_sentry",""),None);
        assert_eq!(GuardRole::identify(true,"baton_guard",""),None);
        assert_eq!(Smg.stats(),(8.8,4.8,0.40,4.9,0.31,-2));
        assert_eq!(Mg.stats(),(15.5,9.2,0.28,5.7,0.37,-3));
        for role in [Smg,Mg,Rifle,Officer,Pistol] {
            let standing=role.hit(2.,0.,0,3);
            assert!(standing>role.hit(2.,0.,1,3) && role.hit(2.,0.,1,3)>role.hit(2.,0.,2,3));
            assert!(standing>role.hit(2.,5.2,0,3) && standing>role.hit(5.,0.,0,3));
            assert!((role.hit(2.,0.,0,30)-standing-0.11).abs()<1e-9);
        }
    }
    #[test]
    #[ignore = "requires authored DHLITE_MOBILE_DATA fixtures"]
    fn vault_and_lean_respect_each_seat_and_world_collision() {
        let root=std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker","colditz"] {
            let dir=Path::new(&root).join(map);
            let scene=Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            let rules=Rules::decode(&scene,&fs::read_to_string(dir.join("rules.tsv")).unwrap()).unwrap();
            let mut m=Match::new(&scene,&rules,Mode::Deathmatch,true,0,0);
            let mut fixture=None;
            'find: for (i,prop) in rules.props.iter().enumerate().filter(|(_,p)|p.jumpable&&p.radius>0.) {
                for j in 0..16 {
                    let yaw=j as f64*PI/8.; let (s,c)=yaw.sin_cos();
                    let from=[prop.xy[0]-(prop.radius+0.28)*c,prop.xy[1]-(prop.radius+0.28)*s];
                    m.players[1].xy=from;m.players[1].yaw=yaw;
                    if let Some(v)=m.vault_target(1,yaw) {
                        if v.via==i {fixture=Some(v);break 'find;}
                    }
                }
            }
            if let Some(v)=fixture {
                let saved=m.players[0].xy;m.players[0].xy=v.to;
                assert!(!m.vault_path_clear(1,v.via,v.from,v.to),"{map}: occupied landing");
                m.players[0].xy=saved;
                let mut last=0.;
                for frame in 0..24 {
                    let key=if frame==0{JUMP}else{0};
                    m.step(&[Input::default(),Input{buttons:key,..Input::default()}],1./60.);
                    let d=distance(v.from,m.players[1].xy);
                    assert!(d>=last-1e-8 && d-last<0.32,"{map}: discontinuous vault");
                    if frame==5 {assert!(m.players[1].vault.is_some() && m.players[1].eye()>0.55);}
                    last=d;
                }
                assert!(distance(m.players[1].xy,v.to)<1e-6 && m.players[1].vault.is_none());
                assert_eq!(m.players[0].xy,saved);
                println!("{map}: vaulted {} on the authored map",rules.props[v.via].key);
            }else{
                assert!(!rules.props.iter().any(|p|p.jumpable&&p.radius>0.),"{map}: could not find a valid vault");
                println!("{map}: no authored vaultable props");
            }
            let clear=(1..scene.height-1).flat_map(|y|(1..scene.width-1).map(move|x|[x as f64+0.5,y as f64+0.5]))
                .find(|&at|!m.grid.blocks_radius(at,0.4)&&m.rules.props.iter().enumerate().all(|(i,p)|distance(at,p.xy)>m.prop_radius(i)+0.45)
                    && m.ammo_case_entry(at,[0.;2],0.4)>=1.).unwrap();
            m.players[1].xy=clear;m.players[1].yaw=0.;
            for _ in 0..35 {m.step(&[Input::default(),Input{buttons:LEAN_RIGHT,..Input::default()}],1./60.);}
            assert!((m.camera_xy(&m.players[1])[1]-clear[1]-0.16).abs()<0.002 && m.players[1].xy==clear);
            assert_eq!(m.camera_xy(&m.players[0]),m.players[0].xy);
            let wall=(1..scene.height-1).flat_map(|y|(1..scene.width-1).map(move|x|(x,y)))
                .find(|&(x,y)|m.grid.tile_at(x as i32,y as i32)==0 && m.grid.tile_at(x as i32,y as i32+1)>0).unwrap();
            let edge=[wall.0 as f64+0.5,wall.1 as f64+0.77];
            m.players[1].xy=edge;
            assert_eq!(m.camera_xy(&m.players[1]),edge,"{map}: cannot lean through a wall");
            assert!(!m.vault_path_clear(1,usize::MAX,edge,[edge[0],edge[1]+1.]));
        }
    }
    #[test]
    #[ignore = "requires authored DHLITE_MOBILE_DATA fixtures"]
    fn windows_enemy_pool_and_shooter_only_feedback() {
        let root = std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for (map, total) in [("bunker",13), ("colditz",24)] {
            let dir=Path::new(&root).join(map);
            let scene=Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            let rules=Rules::decode(&scene,&fs::read_to_string(dir.join("rules.tsv")).unwrap()).unwrap();
            let castle=map=="colditz";
            assert_eq!(rules.enemies.len(),total);
            assert_eq!(rules.enemies.iter().filter(|e|e.infected).count(),if castle {8} else {0});
            let mut seen=vec![false;total];let mut rng=42;
            for wave in [1,4,5,8,12,19,20,40] {
                for infected in [false,true] {
                    if infected && (!castle || wave<5) || !infected && castle && wave>=20 {continue;}
                    let mut rares=0;
                    for _ in 0..12000 {
                        let i=choose_enemy(&rules.enemies,wave,infected,castle,&mut rng).unwrap();
                        let e=&rules.enemies[i];assert!(e.wave<=wave && e.infected==infected);
                        rares+=e.rare as usize;seen[i]=true;
                    }
                    let cap=if castle && wave>=8{0.28}else if castle && wave>=5{0.23}else{0.18};
                    assert!((rares as f64 / 12000.)<cap+0.022);
                }
            }
            assert!(seen.iter().all(|v|*v),"{map}: unreachable roster entries {seen:?}");
            for seat in 0..2 { for kind in 0..4 {
                let mut m=Match::new(&scene,&rules,Mode::Survival,true,0,0);
                m.refresh_paths();m.wave_spawn();m.enemies[0].hp=100.;
                let target=Target::Enemy(0);let killed=kind%2==1;
                m.strike(seat,target,if killed {101.} else {10.},kind>=2,true);
                assert!(m.players[seat].hit_feedback[kind]>0.);
                assert_eq!(m.players[seat].sound_flags & 0xf000,1<<(12+kind));
                assert_eq!(m.players[1-seat].hit_feedback,[0.;4]);
                assert_eq!(m.players[1-seat].sound_flags&0xf000,0);
                m.players[seat].sound_flags=0;
                m.strike(seat,target,if killed {101.} else {0.},false,true);
                assert_eq!(m.players[seat].sound_flags&0xf000,0);
                assert_eq!(m.players[seat].kills,killed as i32);
            }}
        }
    }
    #[test]
    #[ignore = "requires authored DHLITE_MOBILE_DATA fixtures"]
    fn fallen_enemies_use_map_art_and_do_not_repeat() {
        let root = std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for (map, n) in [("bunker", 4), ("colditz", 12)] {
            let dir = Path::new(&root).join(map);
            let scene = Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            let rules =
                Rules::decode(&scene, &fs::read_to_string(dir.join("rules.tsv")).unwrap()).unwrap();
            assert_eq!(rules.corpse_sizes.len(), n);
            let mut m = Match::new(&scene, &rules, Mode::Survival, true, 0, 0);
            assert_eq!(m.refresh_paths(), 2);
            let start = std::time::Instant::now();
            for _ in 0..50 {
                for p in &m.players {
                    std::hint::black_box(build_field(&m.grid, &scene, p.xy));
                }
            }
            let baseline = start.elapsed();
            let start = std::time::Instant::now();
            for _ in 0..50 {
                assert_eq!(m.refresh_paths(), 0);
            }
            eprintln!(
                "{map} stationary two-seat fields, 50 refreshes: uncached {baseline:?}, cached {:?}",
                start.elapsed()
            );
            for (seat, p) in m.players.iter().enumerate() {
                assert_eq!(m.path[seat], build_field(&m.grid, &scene, p.xy));
            }
            m.players[1].hp = 0.;
            m.refresh_paths();
            assert!(m.path[1].is_empty());
            m.players[1].hp = 100.;
            assert_eq!(m.refresh_paths(), 1);
            m.path_sources.clear();
            assert_eq!(m.refresh_paths(), 2);
            m.spawn_left = 1;
            m.wave_spawn();
            let at = m.enemies[0].xy;
            assert!(m.damage(Target::Enemy(0), 1e6));
            assert!(!m.damage(Target::Enemy(0), 1e6));
            assert_eq!(m.corpses.len(), 1);
            assert_eq!(m.corpses[0].xy, at);
            let body = &m.corpses[0];
            let start=body.falling(body.born).unwrap();assert_eq!((start.0,start.2,start.3),(at,0.,0.));
            let mid=body.falling(body.born+body.fall_time*0.5).unwrap();assert!(mid.2>0.75 && mid.2<0.8 && mid.3.abs()>0.6);
            assert!(body.falling(body.born+0.601).is_none());
            assert_eq!(body.pose(body.born+body.fall_time, false).0,body.fall_to);
            let settled = body.pose(body.born + 1.4, false);
            assert_eq!(settled, body.pose(body.born, true));
            assert_eq!((settled.2, settled.3), (1., 1.));
            assert!(distance(at, settled.0) <= 0.621 && !m.grid.blocks_radius(settled.0, 0.08));
            assert!(m.corpses[0].frame < 4);
            if map == "colditz" {
                m.enemies[0].hp = 100.;
                m.enemies[0].class = rules.enemies.iter().position(|e| e.infected).unwrap();
                m.damage(Target::Enemy(0), 1e6);
                assert!((4..12).contains(&m.corpses[1].frame));
            }
            let mut dm = Match::new(&scene, &rules, Mode::Deathmatch, true, 1, 0);
            let origin=dm.players[1].xy;
            let hp=dm.players[0].hp;
            let feet=dm.players[0].xy;
            dm.impact(Target::Player(0),5.,Some(origin),false);
            assert!(dm.players[0].hp<hp && dm.players[0].xy==feet);
            assert!(dm.players[0].body_hit.pose(dm.seconds+0.05,0.)[1]<0.94);
            assert_eq!(dm.players[1].body_hit.pose(dm.seconds+0.05,0.),[0.,1.]);
            dm.damage(Target::Enemy(0), 1e6);
            assert!(dm.corpses.is_empty());
            assert_eq!(dm.fallen.len(),1);
            for seat in 0..2 {
                let at=dm.players[seat].xy;
                let w=dm.players[seat].weapon;
                assert!(dm.impact(Target::Player(seat),1e6,Some(origin),false));
                assert!(!dm.impact(Target::Player(seat),1e6,Some(origin),false));
                let b=dm.fallen.back().unwrap();
                assert_eq!((b.xy,b.avatar,b.group),(at,dm.players[seat].character,rules.weapons[w].art_group));
                assert!(dm.live_target(Target::Player(seat)).is_none());
            }
            assert_eq!(dm.fallen.len(),3);
            let mut dm=Match::new(&scene,&rules,Mode::Deathmatch,true,1,0);
            dm.damage(Target::Enemy(0),1e6);
            let at = dm.players[0].xy;
            dm.missiles.push(Missile {
                xy: at,
                kind: 0,
                owner: 0,
                velocity: [0.; 2],
                time: 0.,
                pulse: 0.,
                active: false,
            });
            dm.step(&[Input::default(); 2], 0.02);
            assert_eq!(dm.blasts.len(), 1);
            for _ in 0..32 {
                dm.step(&[Input::default(); 2], 0.02);
            }
            assert!(dm.blasts.is_empty());
        }
    }
    #[test]
    #[ignore = "requires authored DHLITE_MOBILE_DATA fixtures"]
    fn bot_acquisition_and_personal_space() {
        assert_eq!(
            [0., 0.14, 0.33, 0.64, 0.86, 0.97].map(bot_tier),
            [0, 1, 2, 3, 4, 5]
        );
        let root = std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker", "colditz"] {
            let dir = Path::new(&root).join(map);
            let scene = Scene::decode(&fs::read(dir.join("scene.dhs")).unwrap()).unwrap();
            let r =
                Rules::decode(&scene, &fs::read_to_string(dir.join("rules.tsv")).unwrap()).unwrap();
            let mut m = Match::new(&scene, &r, Mode::Deathmatch, true, 1, 0);
            // Find a real corner with a nearer hidden opponent and a farther visible one.
            let mut fixture = None;
            'find: for y in 2..scene.height - 2 {
                for x in 2..scene.width - 2 {
                    let at = [x as f64 + 0.5, y as f64 + 0.5];
                    if m.grid.blocks_radius(at, 0.23) {
                        continue;
                    }
                    let mut hidden = None;
                    let mut visible = None;
                    for dy in -5..=5 {
                        for dx in -5..=5 {
                            let p = [at[0] + dx as f64, at[1] + dy as f64];
                            let d = distance(at, p);
                            if m.grid.blocks_radius(p, 0.23) {
                                continue;
                            }
                            if d > 1. && d < 3.5 && !clear(&m.grid, at, p) {
                                hidden = Some(p);
                            }
                            if d > 3.7 && d < 5.9 && clear(&m.grid, at, p) {
                                visible = Some(p);
                            }
                        }
                    }
                    if let (Some(h), Some(v)) = (hidden, visible) {
                        fixture = Some((at, h, v));
                        break 'find;
                    }
                }
            }
            let (at, h, v) = fixture.unwrap();
            {
                let mut cue = Match::new(&scene, &r, Mode::Deathmatch, true, 2, 0);
                let halfway = [(v[0] + at[0]) * 0.5, (v[1] + at[1]) * 0.5];
                let facing = (v[1] - at[1]).atan2(v[0] - at[0]);
                let farther = [
                    halfway[0] + 0.6 * facing.cos(),
                    halfway[1] + 0.6 * facing.sin(),
                ];
                cue.enemies[0].xy = at;
                cue.enemies[0].persona = Persona::Opportunist;
                cue.enemies[0].holiday_rookie = false;
                cue.players[0].xy = halfway;
                cue.players[1].xy = farther;
                cue.players[1].hp = 1.;
                cue.enemies[1].hp = 0.;
                let choose = |m: &mut Match| {
                    m.enemies[0].scan_wait = 0.;
                    m.enemies[0].focus = None;
                    m.bot_target(0, 2).unwrap().0
                };
                assert_eq!(
                    choose(&mut cue),
                    Target::Player(0),
                    "{map}: hidden HP leaked"
                );
                cue.players[1].damage_flash = 0.2;
                assert_eq!(
                    choose(&mut cue),
                    Target::Player(1),
                    "{map}: missed visible reaction"
                );
                cue.players[1].xy = h;
                assert_eq!(
                    choose(&mut cue),
                    Target::Player(0),
                    "{map}: reacted through stone"
                );
                cue.enemies[1].hp = 100.;
                cue.enemies[1].xy = farther;
                cue.enemies[1].hurt = 0.2;
                assert_eq!(
                    choose(&mut cue),
                    Target::Enemy(1),
                    "{map}: ignored equivalent bot cue"
                );
                cue.enemies[0].persona = Persona::Hunter;
                assert_eq!(
                    choose(&mut cue),
                    Target::Player(0),
                    "{map}: expected weaker hunter bonus"
                );
                assert!(Persona::Hunter.sound_score(13., 0., 2).is_some());
                assert!(Persona::Anchor.sound_score(13., 0., 2).is_none());
                assert!(Persona::Wanderer.sound_score(13., 0., 2).is_none());
                assert!(
                    Persona::Rusher.sound_score(8., 1., 3) < Persona::Anchor.sound_score(8., 1., 3)
                );
            }
            {
                let mut test = Match::new(&scene, &r, Mode::Deathmatch, true, 1, 0);
                test.players[0].xy = v;
                test.players[1].hp = 0.;
                test.enemies[0].xy = at;
                test.enemies[0].courage = 1.;
                test.enemies[0].lane = 1.;
                let (mut lateral, mut victim) = (None, None);
                'find_flank: for y in 2..scene.height - 2 {
                    for x in 2..scene.width - 2 {
                        let base = [x as f64 + 0.5, y as f64 + 0.5];
                        let enemy = [base[0] + 3., base[1]];
                        let side = [base[0] + 1.65 * 0.8f64.cos(), base[1] + 1.65 * 0.8f64.sin()];
                        if walk_segment(&test.grid, base, enemy)
                            && walk_segment(&test.grid, base, side)
                        {
                            test.enemies[0].xy = base;
                            test.players[0].xy = enemy;
                            test.enemies[0].yaw = 0.;
                            lateral = Some(side);
                            victim = Some(enemy);
                            break 'find_flank;
                        }
                    }
                }
                assert!(victim.is_some(), "{map}: missing reachable flank fixture");
                test.enemies[0].mind.hesitate_until = 4.;
                let ammo = test.enemies[0].clip;
                for _ in 0..15 {
                    test.seconds += 0.016;
                    test.update_opponent(0, 0.016);
                }
                assert_eq!(
                    ammo, test.enemies[0].clip,
                    "{map}: shot during a hesitation"
                );
                assert_eq!(
                    test.enemies[0].mind.flank.map(|x| x.0),
                    lateral,
                    "{map}: visible opponent did not produce expected flank"
                );
                test.players[0].hp = 0.;
                test.update_opponent(0, 0.016);
                assert!(
                    test.enemies[0].mind.flank.is_none(),
                    "{map}: pursued a dead opponent's flank"
                );
            }
            {
                let mut scav = Match::new(&scene, &r, Mode::Deathmatch, true, 1, 0);
                let original = scav.enemies[0].primary;
                let other = r
                    .weapons
                    .iter()
                    .enumerate()
                    .find(|(i, w)| *i != original && !w.sidearm)
                    .unwrap()
                    .0;
                let e = &mut scav.enemies[0];
                e.xy = at;
                e.clip = 1;
                e.reserve = 0;
                let round = |xy| Drop {
                    xy,
                    weapon: other,
                    clip: 4,
                    reserve: 20,
                    ttl: 45.,
                };
                scav.drops.push(round(h));
                assert!(scav.scavenge_primary(0).is_none());
                assert_eq!(scav.enemies[0].weapon, original);
                scav.drops.clear();
                scav.drops.push(round(at));
                scav.seconds += 1.;
                scav.scavenge_primary(0);
                assert_eq!(
                    (
                        scav.enemies[0].weapon,
                        scav.enemies[0].clip,
                        scav.enemies[0].reserve
                    ),
                    (other, 4, 20)
                );
                assert_eq!(
                    (
                        scav.drops[0].weapon,
                        scav.drops[0].clip,
                        scav.drops[0].reserve
                    ),
                    (original, 1, 0)
                );
                scav.damage(Target::Enemy(0), 10000.);
                assert!(
                    scav.drops
                        .iter()
                        .any(|d| d.weapon == other && d.clip + d.reserve == 24)
                );
                scav.enemies[0].wait = 0.;
                scav.update_opponent(0, 0.016);
                assert_eq!(scav.enemies[0].weapon, original);
            }
            m.enemies[0].xy = at;
            m.players[0].xy = h;
            m.players[1].xy = v;
            let bearing = |p: [f64; 2]| (p[1] - at[1]).atan2(p[0] - at[0]);
            assert_eq!(
                m.bot_ray(0, bearing(v), 0.),
                Some((Target::Player(1), false))
            );
            m.players[0].xy = [(at[0] + v[0]) * 0.5, (at[1] + v[1]) * 0.5];
            assert_eq!(
                m.bot_ray(0, bearing(v), 0.),
                Some((Target::Player(0), false))
            );
            m.players[0].stance = 2;
            assert_eq!(
                m.bot_ray(0, bearing(v), 0.),
                Some((Target::Player(1), false))
            );
            m.players[0].stance = 0;
            m.players[0].xy = h;
            m.players[1].xy = v;
            m.enemies[0].xy = at;
            m.enemies[0].wait = 0.;
            m.skill = 1;
            let ammo = m.enemies[0].clip;
            m.update_opponent(0, 1. / 60.);
            assert!(m.enemies[0].focus == Some(Target::Player(1)));
            assert!(m.enemies[0].reaction >= 0.38);
            assert_eq!(m.enemies[0].clip, ammo);
            m.players[1].hp = 0.;
            m.update_opponent(0, 1. / 60.);
            assert_eq!(m.enemies[0].focus, None, "{map}: acquired unseen survivor");
            assert_eq!(
                m.investigate_or_patrol(0, 1),
                v,
                "{map}: lost last-seen snapshot"
            );
            assert_eq!(m.enemies[0].clip, ammo);
            m.players[1].hp = 100.;
            m.players[1].xy = v;
            m.enemies[0].scan_wait = 0.;
            m.enemies[0].xy = at;
            for _ in 0..65 {
                m.update_opponent(0, 1. / 60.);
            }
            assert!(
                m.enemies[0].clip < ammo,
                "{map}: never fired after reaction"
            );
            assert!(
                distance(at, m.enemies[0].xy) > 0.04,
                "bot should not stand still during the fight"
            );
            m.enemies[0].xy = at;
            m.players[0].xy = [(at[0] + v[0]) / 2., (at[1] + v[1]) / 2.];
            assert_eq!(
                m.bot_target(0, 1).unwrap().0,
                Target::Player(1),
                "{map}: interrupted visible duel"
            );
            m.players[0].xy = h;
            m.players[1].xy = h;
            m.enemies[0].scan_wait = 0.1;
            assert!(
                m.bot_target(0, 1).is_none(),
                "{map}: lost LOS during cached scan"
            );
            m.enemies[0].memory = 0.;
            let _ = m.investigate_or_patrol(0, 1);
            assert!(
                m.enemies[0].mind.patrol.is_some(),
                "{map}: no patrol after memory expiry"
            );
            m.cues.clear();
            m.seconds = 10.;
            m.shoot(0, true);
            assert_eq!(m.cues.len(), 1, "{map}: shot did not create cue");
            let guess = m.investigate_or_patrol(0, 1);
            assert!(
                m.enemies[0].mind.estimate.is_some() && (0.37..=1.65).contains(&distance(guess, h))
            );
            m.players[0].xy = v;
            m.shoot(0, true);
            assert_eq!(m.cues.len(), 1, "{map}: rejected fire generated noise");
            assert_eq!(
                m.investigate_or_patrol(0, 1),
                guess,
                "{map}: hidden moving source leaked"
            );
            m.seconds += 2.5;
            m.investigate_or_patrol(0, 1);
            assert!(m.enemies[0].mind.estimate.is_none());
            // Exercise authored walls and real door rectangles, not synthetic LOS flags.
            let mut checked_door = false;
            'doors: for (i, door) in scene.doors.iter().enumerate() {
                let mid = [
                    door.x as f64 + door.width as f64 / 2.,
                    door.y as f64 + door.height as f64 / 2.,
                ];
                for axis in 0..2 {
                    let mut a = mid;
                    let mut b = mid;
                    let gap = if axis == 0 { door.width } else { door.height } as f64 / 2. + 0.65;
                    a[axis] -= gap;
                    b[axis] += gap;
                    m.grid.set_door_open(i, true);
                    if m.grid.blocks_radius(a, 0.23)
                        || m.grid.blocks_radius(b, 0.23)
                        || !clear(&m.grid, a, b)
                    {
                        continue;
                    }
                    m.enemies[0].xy = a;
                    m.players[0].xy = b;
                    m.players[1].hp = 0.;
                    m.enemies[0].focus = None;
                    m.enemies[0].scan_wait = 0.;
                    assert!(m.bot_target(0, 2).is_some());
                    m.grid.set_door_open(i, false);
                    let ray = (b[1] - a[1]).atan2(b[0] - a[0]);
                    assert_eq!(
                        m.bot_ray(0, ray, 0.),
                        None,
                        "{map}: shot through a closed door"
                    );
                    assert!(
                        m.bot_target(0, 2).is_none(),
                        "{map}: sight passed through closing door"
                    );
                    m.grid.set_door_open(i, true);
                    checked_door = true;
                    break 'doors;
                }
            }
            assert!(checked_door, "{map}: no testable door");
            let mut exercise = None;
            'corner: for y in 2..scene.height - 2 {
                for x in 2..scene.width - 2 {
                    let start = [x as f64 + 0.5, y as f64 + 0.5];
                    if m.grid.blocks_radius(start, 0.23) {
                        continue;
                    }
                    for offset in [[3., 0.], [-3., 0.], [0., 3.], [0., -3.]] {
                        let threat = [start[0] + offset[0], start[1] + offset[1]];
                        if m.grid.blocks_radius(threat, 0.23) || !clear(&m.grid, start, threat) {
                            continue;
                        }
                        if let Some(shelter) = cover_point(&m.grid, start, threat, false)
                            && cover_point(&m.grid, shelter, threat, true).is_some()
                        {
                            exercise = Some((start, threat));
                            break 'corner;
                        }
                    }
                }
            }
            let (start, threat) = exercise.unwrap();
            m.enemies[0].xy = start;
            m.enemies[0].hp = 20.;
            let shelter = m.cover_goal(0, Some(threat)).unwrap();
            assert!(!clear(&m.grid, shelter, threat));
            m.enemies[0].xy = shelter;
            assert_eq!(m.cover_goal(0, None), Some(shelter));
            m.seconds += 0.9;
            assert_eq!(m.cover_goal(0, None), Some(shelter));
            m.enemies[0].hp = 80.;
            let peek = m.cover_goal(0, None).unwrap();
            assert!(clear(&m.grid, peek, threat) && walk_segment(&m.grid, shelter, peek));
            let mut crew = Match::new(&scene, &r, Mode::Survival, false, 1, 0);
            crew.enemies[0].xy = at;
            assert!(
                crew.bot_target(0, 2).is_none(),
                "crew must not select the survivor"
            );
        }
    }
    #[test]
    #[ignore = "requires fresh Windows exporter fixtures via DHLITE_MOBILE_DATA"]
    fn authored_objects_are_shared_but_purchases_and_repairs_belong_to_the_user() {
        let root = std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker", "colditz"] {
            let path = Path::new(&root).join(map);
            let scene = Scene::decode(&fs::read(path.join("scene.dhs")).unwrap()).unwrap();
            let data = fs::read_to_string(path.join("rules.tsv")).unwrap();
            let r = Rules::decode(&scene, &data).unwrap();
            let mut m = Match::new(&scene, &r, Mode::Competitive, true, 0, 0);
            let b = r
                .breaches
                .iter()
                .position(|b| {
                    m.rooms[b.room]
                        && b.initial < b.max
                        && m.closest_door(b.xy).is_none()
                        && r.wall_buys.iter().all(|(p, _)| distance(*p, b.xy) >= 1.45)
                })
                .unwrap();
            m.players[1].xy = r.breaches[b].xy;
            assert!(m.interaction(1).unwrap().starts_with("Repair"));
            let expected = ((r.breaches[b].max - r.breaches[b].initial) / 18.).ceil() as i32;
            for _ in 0..expected + 3 {
                m.interact(1);
            }
            assert_eq!(m.breach_hp[b], r.breaches[b].max);
            assert_eq!(
                (m.players[0].points, m.players[1].points, m.players[1].score),
                (500, 500 + 10 * expected, 0)
            );
            let ammo = r.stations.iter().find(|s| s.kind == "ammo").unwrap();
            m.players[1].xy = ammo.xy;
            let w = m.players[1].weapon;
            m.players[1].inventory[w].clip -= 1;
            let before = m.players[1].ammunition();
            m.players[1].points = ammo.cost - 1;
            m.interact(1);
            assert_eq!(before, m.players[1].ammunition());
            m.players[1].points = ammo.cost;
            m.interact(1);
            assert_eq!(m.players[1].ammunition().0, r.weapons[w].magazine);
            assert!(m.players[1].ammunition().1 > before.1);
            assert_eq!(m.players[1].points, 0);
            let mut dm = Match::new(&scene, &r, Mode::Deathmatch, true, 0, 0);
            dm.players[0].xy = ammo.xy;
            assert!(dm.interaction(0).is_none());
            dm.players[0].xy = r.breaches[b].xy;
            dm.interact(0);
            assert_eq!(dm.breach_hp[b], r.breaches[b].initial);
            let mut shot_window = false;
            for (i, pane) in r.windows.iter().enumerate() {
                let ax = if pane.x_side { 0 } else { 1 };
                let mut pos = pane.xy;
                pos[ax] = pane.cell[ax] as f64 + if pane.high { 1.5 } else { -0.5 };
                if dm.grid.blocks_radius(pos, 0.20) {
                    continue;
                }
                dm.players[0].xy = pos;
                dm.players[0].yaw = match (ax, pane.high) {
                    (0, true) => PI,
                    (0, false) => 0.,
                    (1, true) => -PI / 2.,
                    _ => PI / 2.,
                };
                for _ in 0..6 {
                    dm.players[0].fire_delay = 0.;
                    dm.shoot(0, true);
                }
                assert_eq!(dm.window_hp[i], 0., "{map}: face-specific window hit");
                assert!(dm.grid.tile_at(pane.cell[0], pane.cell[1]) != 0);
                shot_window = true;
                break;
            }
            assert!(shot_window);
            if map == "bunker" {
                let i = r.props.iter().position(|p| p.blast[0] > 0.).unwrap();
                let p = &r.props[i];
                let mut origin = p.xy;
                origin[0] -= 0.7;
                dm.players[0].xy = origin;
                dm.players[0].yaw = 0.;
                let gun = dm.players[0].weapon;
                dm.players[0].inventory[gun].clip = 20;
                for _ in 0..10 {
                    dm.players[0].fire_delay = 0.;
                    dm.shoot(0, true);
                    if dm.prop_broken(i) {
                        break;
                    }
                }
                assert!(dm.prop_broken(i));
                assert!(dm.prop_frame(i).is_none());
                assert_eq!(dm.prop_radius(i), 0.);
                let rev = dm.scenery_revision;
                dm.damage_prop(0, i, 100.);
                assert_eq!(rev, dm.scenery_revision);
            }
            for (i, p) in r
                .props
                .iter()
                .enumerate()
                .filter(|(_, p)| p.replacement.is_some())
            {
                m.damage_prop(1, i, 0.55 * p.max_hp);
                assert_eq!(m.prop_frame(i), p.cracked.or(Some(p.frame)));
                m.damage_prop(1, i, p.max_hp);
                assert_eq!(m.prop_frame(i), p.replacement);
                assert_eq!(m.prop_radius(i), p.debris_radius);
            }
        }
    }
}
