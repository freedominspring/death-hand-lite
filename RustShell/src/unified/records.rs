//! Rust desktop saves are a sequence of atomic match directories. The existing
//! Windows game and the Android SQLite store never consume this private format.
use death_hand_lite_shell::{
    arena::{Match, Mode, WEAPON_CAP},
    career::{award_mask, earned_xp},
    match_report::{self, Outcome},
    windows_profile::LevelTable,
};
use std::{
    collections::BTreeMap,
    fs,
    io::{self, Write},
    path::{Path, PathBuf},
    time::{SystemTime, UNIX_EPOCH},
};

#[derive(Default, Clone, Debug, PartialEq)]
pub(super) struct Profile {
    bot: Option<usize>,
    pub pin: Option<super::pin::Pin>,
    pub name: String,
    // Never use the editable callsign as the identity of a legacy wallet.
    alias: String,
    // Display only. A phone user may already be named after a vacant seat.
    placeholder_suffix: u16,
    pub xp: i32,
    pub kills: i32,
    pub deaths: i32,
    // Only new match earnings seed Rust wallets. The existing Windows wallet
    // is already net of purchases, so historical score is for display only.
    pub windows_score: i64,
    pub score: i64,
    // Personal bests can predate the run log. Never credit them to the wallet.
    pub best_score: i64,
    pub prior_wave: i64,
    pub games: u32,
    pub awards: i32,
    pub mastery: BTreeMap<String, i32>,
}
// Shared with Careers.MAX_PROFILES. operator-NNN uses zero-based slots.
pub(super) const MAX_PROFILES: usize = 1000;
pub(super) const AWARDS: [(&str, &str); 8] = [
    ("first-bite", "NOT TODAY, TEETH"),
    ("lights-out", "LIGHTS OUT"),
    ("friendly-competition", "NOTHING PERSONAL"),
    ("retail-therapy", "RETAIL THERAPY"),
    ("not-on-list", "NOT ON THE GUEST LIST"),
    ("overtime", "NO ONE CALLED LAST ORDERS"),
    ("penny-pincher", "THE CASTLE ACCOUNTANT"),
    ("first-gold", "MINERS KEEPERS"),
];
pub(super) use death_hand_lite_shell::arena::BOT_NAMES as BOT;
#[derive(Debug, PartialEq)]
pub(super) struct Roster(Vec<Profile>, usize);
// SYSTEMTIME starts on Sunday. Use the current local Monday, not UTC or a
// fixed December range: Christmas week can start on the 19th or the 25th.
fn holiday_week(month: u16, day: u16, weekday: u16) -> bool {
    let monday = i32::from(day) - (i32::from(weekday) + 6) % 7;
    month == 12 && (monday..monday + 7).contains(&25)
}
pub(super) fn holiday_now() -> bool {
    use windows_sys::Win32::Foundation::SYSTEMTIME;
    #[link(name = "kernel32")]
    unsafe extern "system" {
        fn GetLocalTime(time: *mut SYSTEMTIME);
    }
    let mut t = std::mem::MaybeUninit::uninit();
    let t = unsafe {
        GetLocalTime(t.as_mut_ptr());
        t.assume_init()
    };
    holiday_week(t.wMonth, t.wDay, t.wDayOfWeek)
}

// Slot order belongs to this one match; saved bot identities do not move.
pub(super) fn bot_lineup(mode: Mode, seed: u32, count: usize) -> Vec<usize> {
    (0..count.min(BOT.len()))
        .map(|i| death_hand_lite_shell::arena::bot_identity(mode, seed, i))
        .collect()
}
impl Roster {
    pub fn new(humans: usize) -> Self {
        // The immutable Windows base (or four initial slots) fixes the IDs
        // of all eleven bots. New humans go AFTER those IDs on disk only.
        let mut v = vec![Profile::default(); humans.max(4)];
        v.extend((0..BOT.len()).map(|i| Profile {
            bot: Some(i),
            ..Default::default()
        }));
        Self(v, humans.max(4))
    }
    pub fn humans(&self) -> usize {
        self.len() - BOT.len()
    }
    pub(super) fn resolve_placeholders(&mut self) {
        // Only the four initial seats can be unnamed. Never rewrite an
        // imported name, operator file, PIN, or the key used for farm order.
        let reserved = |p: &Profile| p.name.is_empty() && p.alias.is_empty();
        let first = self.humans().min(4);
        for p in &mut self[..first] {
            p.placeholder_suffix = 0;
        }
        if !self[..first].iter().any(reserved) {
            return;
        }
        let taken: std::collections::HashSet<_> = self[..self.humans()].iter()
            .enumerate()
            .filter(|(_, p)| !reserved(p))
            .map(|(i, p)| p.label(i).to_ascii_uppercase())
            .collect();
        for (slot, p) in self[..first].iter_mut().enumerate() {
            if !reserved(p) {
                continue;
            }
            let base = p.owner_label(slot);
            if taken.contains(&base) {
                let mut suffix = 2;
                while taken.contains(&format!("{base}-{suffix}")) {
                    suffix += 1;
                }
                p.placeholder_suffix = suffix;
            }
        }
    }
    pub fn record_id(&self, index: usize) -> usize {
        if index < self.1 {
            index
        } else if index < self.humans() {
            index + BOT.len()
        } else {
            self.1 + (index - self.humans())
        }
    }
    pub(super) fn index_for_record(&self, id: usize) -> io::Result<usize> {
        if id >= self.len() {
            return Err(bad());
        }
        Ok(if id < self.1 {
            id
        } else if id < self.1 + BOT.len() {
            self.humans() + (id - self.1)
        } else {
            id - BOT.len()
        })
    }
    fn append(&mut self, profile: Profile) {
        let slot = self.humans();
        self.0.insert(slot, profile);
    }
    // Apply identities in numeric order before interpreting any match.
    pub fn load_identity(&mut self, id: usize, bytes: &[u8]) -> io::Result<()> {
        if id > self.humans() || id >= MAX_PROFILES || bytes.len() > 1024 {
            return Err(bad());
        }
        if id == self.humans() {
            let mut new = Profile::default();
            new.read_identity(id, bytes)?;
            if new.alias.is_empty() {
                return Err(bad());
            }
            self.append(new);
        } else {
            self[id].read_identity(id, bytes)?;
        }
        Ok(())
    }
}
impl Default for Roster {
    fn default() -> Self {
        Self::new(4)
    }
}
impl std::ops::Deref for Roster {
    type Target = [Profile];
    fn deref(&self) -> &Self::Target {
        &self.0
    }
}
impl std::ops::DerefMut for Roster {
    fn deref_mut(&mut self) -> &mut Self::Target {
        &mut self.0
    }
}
impl Profile {
    pub fn career_score(&self) -> i64 {
        self.windows_score.saturating_add(self.score)
    }
    pub fn label(&self, id: usize) -> String {
        if !self.alias.is_empty() {
            self.alias.clone()
        } else if self.placeholder_suffix != 0 {
            format!("PROFILE {}-{}", id + 1, self.placeholder_suffix)
        } else {
            self.owner_label(id)
        }
    }
    pub(super) fn unused(&self) -> bool {
        *self == Self { placeholder_suffix: self.placeholder_suffix, ..Self::default() }
    }
    pub(super) fn same_saved_data(&self, other: &Self) -> bool {
        // Moving seats or omitting a namesake can change the generated label.
        // Keep the derived comparison for every persisted field, including aliases.
        if self.placeholder_suffix == other.placeholder_suffix {
            return self == other;
        }
        *self == Self { placeholder_suffix: self.placeholder_suffix, ..other.clone() }
    }
    pub fn owner_label(&self, id: usize) -> String {
        if let Some(bot) = self.bot {
            format!("BOT {}", BOT[bot])
        } else if self.name.is_empty() {
            format!("PROFILE {}", id + 1)
        } else {
            self.name.clone()
        }
    }
    pub fn kit(&self, g: &Match<'_>) -> [i32; WEAPON_CAP] {
        std::array::from_fn(|i| {
            g.rules
                .weapons
                .get(i)
                .and_then(|w| self.mastery.get(&w.id))
                .copied()
                .unwrap_or_default()
        })
    }
    pub fn perks(&self, enabled: [bool; 4]) -> [i32; 4] {
        std::array::from_fn(|i| {
            if enabled[i] {
                self.mastery.get(&format!("perk:{i}")).copied().unwrap_or(0)
            } else {
                -1
            }
        })
    }
}
pub(super) fn levels(root: &Path) -> io::Result<LevelTable> {
    LevelTable::read(&fs::read_to_string(root.join("levels.txt"))?)
}
fn bad() -> io::Error {
    io::Error::new(
        io::ErrorKind::InvalidData,
        "Invalid career transaction; retained original files",
    )
}
pub(super) fn sum(roster: &mut Roster, record: &str) -> io::Result<()> {
    let mut lines = record.lines();
    let mut header = lines.next().ok_or_else(bad)?.split('\t');
    if header.next() != Some("DeathHandLite.Rust.1") {
        return Err(bad());
    }
    let count = header
        .next()
        .and_then(|s| s.parse::<usize>().ok())
        .filter(|n| (1..=12).contains(n))
        .ok_or_else(bad)?;
    let mut seen = vec![false; roster.len()];
    for _ in 0..count {
        let mut fields = lines.next().ok_or_else(bad)?.split('\t');
        let mut value = || {
            fields
                .next()
                .and_then(|s| s.parse::<i32>().ok())
                .filter(|&n| n >= 0)
                .ok_or_else(bad)
        };
        let id = roster.index_for_record(value()? as usize)?;
        let p = roster.get_mut(id).ok_or_else(bad)?;
        if seen[id] {
            return Err(bad());
        }
        seen[id] = true;
        p.games = p.games.saturating_add(1);
        p.xp = p.xp.saturating_add(value()?);
        p.kills = p.kills.saturating_add(value()?);
        p.deaths = p.deaths.saturating_add(value()?);
        let score = value()? as i64;
        p.score = p.score.saturating_add(score);
        p.best_score = p.best_score.max(score);
        p.awards |= value()?;
        for f in fields {
            let (k, v) = f.split_once('=').ok_or_else(bad)?;
            let gain = v.parse::<i32>().ok().filter(|&n| n > 0).ok_or_else(bad)?;
            let x = p.mastery.entry(k.to_owned()).or_default();
            *x = x.saturating_add(gain).min(1_000_000_000);
        }
    }
    if lines.next() != Some("end") || lines.next().is_some() {
        return Err(bad());
    }
    Ok(())
}
pub(super) fn identity_file(name: &str) -> Option<usize> {
    let key = name.strip_prefix("operator-")?.strip_suffix(".json")?;
    if key.len() != 3 || !key.bytes().all(|c| c.is_ascii_digit()) {
        return None;
    }
    key.parse::<usize>().ok().filter(|&i| i < MAX_PROFILES)
}
// An explicit "open" state distinguishes removing a PIN from an incomplete file.
#[derive(serde::Serialize, serde::Deserialize)]
enum Access {
    Open,
    Locked(super::pin::Pin),
}
#[derive(serde::Serialize, serde::Deserialize)]
#[serde(deny_unknown_fields)]
struct Identity {
    slot: usize,
    alias: String,
    access: Access,
}
fn valid_alias(alias: &str) -> bool {
    alias.len() <= 18
        && alias.trim() == alias
        && alias
            .bytes()
            .all(|b| b.is_ascii_alphanumeric() || b" _-".contains(&b))
}
impl Roster {
    pub fn create(&mut self, root: &Path, alias: &str) -> io::Result<usize> {
        let id = self.humans();
        if id >= MAX_PROFILES {
            return Err(io::Error::other("Profile limit reached"));
        }
        if alias.is_empty() || !valid_alias(alias) {
            return Err(io::Error::other("Invalid name"));
        }
        if self
            .iter()
            .enumerate()
            .any(|(i, p)| p.label(i).eq_ignore_ascii_case(alias))
        {
            return Err(io::Error::other("Name in use"));
        }
        let profile = Profile {
            alias: alias.to_owned(),
            ..Default::default()
        };
        write_identity(root, id, &profile.identity(id)?, false)?;
        self.append(profile);
        Ok(id)
    }
    pub fn edit(
        &mut self,
        root: &Path,
        id: usize,
        alias: Option<&str>,
        pin: Option<super::pin::Pin>,
    ) -> io::Result<()> {
        if id >= self.humans() {
            return Err(bad());
        }
        let alias = alias.unwrap_or(&self[id].alias).to_owned();
        if !valid_alias(&alias) || (id >= self.1 && alias.is_empty()) {
            return Err(io::Error::other("Invalid name"));
        }
        if !alias.is_empty()
            && self
                .iter()
                .enumerate()
                .any(|(i, p)| i != id && p.label(i).eq_ignore_ascii_case(&alias))
        {
            return Err(io::Error::other("Name in use"));
        }
        let update = Identity {
            slot: id,
            alias,
            access: pin.map_or(Access::Open, Access::Locked),
        };
        write_identity(root, id, &serde_json::to_vec(&update)?, true)?;
        self[id].apply_identity(update);
        self.resolve_placeholders();
        Ok(())
    }
}
fn write_identity(root: &Path, id: usize, bytes: &[u8], replace: bool) -> io::Result<()> {
    let tmp = root.join(format!(
        ".options-operator-{}-{}",
        std::process::id(),
        SystemTime::now()
            .duration_since(UNIX_EPOCH)
            .unwrap_or_default()
            .as_nanos()
    ));
    let mut f = fs::File::create_new(&tmp)?;
    f.write_all(bytes)?;
    f.sync_all()?;
    drop(f);
    let target = root.join(format!("operator-{id:03}.json"));
    if replace {
        fs::rename(tmp, target)
    } else {
        super::transfer::publish(&tmp, &target)
    }
}
impl Profile {
    pub(super) fn read_identity(&mut self, id: usize, bytes: &[u8]) -> io::Result<()> {
        let data: Identity = serde_json::from_slice(bytes)?;
        if data.slot != id || !valid_alias(&data.alias) {
            return Err(bad());
        }
        self.apply_identity(data);
        Ok(())
    }
    pub(super) fn identity(&self, slot: usize) -> io::Result<Vec<u8>> {
        let access = self.pin.clone().map_or(Access::Open, Access::Locked);
        Ok(serde_json::to_vec(&Identity {
            slot,
            alias: self.alias.clone(),
            access,
        })?)
    }
    fn apply_identity(&mut self, data: Identity) {
        self.alias = data.alias;
        self.pin = match data.access {
            Access::Open => None,
            Access::Locked(p) => Some(p),
        };
    }
}
pub(super) fn read(root: &Path) -> io::Result<Roster> {
    let mut roster = super::import::base(root)?;
    if !root.try_exists()? {
        return Ok(roster);
    }
    let mut identities = BTreeMap::new();
    let mut runs = vec![];
    for item in fs::read_dir(root)? {
        let item = item?;
        let name = item.file_name();
        let name = name.to_string_lossy();
        if name.starts_with("operator-") {
            let id = identity_file(&name).ok_or_else(bad)?;
            if !item.file_type()?.is_file() || item.metadata()?.len() > 1024 {
                return Err(bad());
            }
            identities.insert(id, item.path());
            continue;
        }
        if !name.starts_with("run-") {
            continue;
        }
        if !item.file_type()?.is_dir() {
            return Err(bad());
        }
        runs.push(item.path());
    }
    for (id, path) in identities {
        roster.load_identity(id, &fs::read(path)?)?;
    }
    roster.resolve_placeholders();
    for run in runs {
        sum(&mut roster, &fs::read_to_string(run.join("results.tsv"))?)?;
    }
    Ok(roster)
}
// Built from the same rows that are committed, with no separate rewards pass.
pub(super) struct Debrief {
    pub owner: usize,
    pub team: Option<usize>,
    pub outcome: Outcome,
    pub kills: i32,
    pub deaths: i32,
    pub score: i32,
    pub points: i32,
    pub bonus: i32,
    pub xp: i32,
    pub before: i32,
    pub fresh: i32,
    pub headshots: i32,
    pub shots: u64,
    pub revives: i32,
}
pub(super) fn human_awards(game: &Match<'_>, seat: usize, winner: bool) -> i32 {
    let p = &game.players[seat];
    award_mask(
        game.mode == Mode::Deathmatch,
        p.kills,
        p.headshots,
        p.buys,
        game.wave as i32,
        game.mode == Mode::Competitive && winner,
    )
}

pub(super) struct Pending {
    staging: PathBuf,
    complete: PathBuf,
}
impl Pending {
    pub fn begin(root: &Path) -> io::Result<Self> {
        fs::create_dir_all(root)?;
        let tick = SystemTime::now()
            .duration_since(UNIX_EPOCH)
            .map_err(io::Error::other)?
            .as_nanos();
        let id = format!("{tick}-{}", std::process::id());
        let staging = root.join(format!(".pending-{id}"));
        let complete = root.join(format!("run-{id}"));
        if complete.try_exists()? {
            return Err(bad());
        }
        fs::create_dir(&staging)?;
        Ok(Self { staging, complete })
    }
    pub fn receipt(&self) -> PathBuf {
        self.staging.join("actions.tsv")
    }
    pub fn commit(
        self,
        g: &Match<'_>,
        owners: [usize; 2],
        roster: &Roster,
        bots: &[usize],
        activity: &[super::journal::Activity],
    ) -> io::Result<Vec<Debrief>> {
        let humans = roster.humans();
        if owners.iter().any(|&n| n >= humans)
            || owners[0] == owners[1]
            || !self.receipt().is_file()
        {
            return Err(bad());
        }
        let rows = match_report::rows(g);
        let n = g.players.len();
        if n + bots.len() != rows.len()
            || activity.len() != rows.len()
            || bots.iter().any(|&id| id >= BOT.len())
        {
            return Err(bad());
        }
        let places = match_report::standings(match_report::contest(g), n, !g.finished, &rows);
        let mut summaries = Vec::with_capacity(rows.len());
        let mut data = format!("DeathHandLite.Rust.1\t{}\n", rows.len());
        for (slot, (r, place)) in rows.iter().zip(places).enumerate() {
            let score = r[2].saturating_add(place.bonus);
            let (id, xp, mask, gains, perks) = if let Some(p) = g.players.get(slot) {
                let mut gain = [0; WEAPON_CAP + 1];
                gain[..p.xp.len()].copy_from_slice(&p.xp);
                gain[WEAPON_CAP] = p.perk_gain;
                (
                    owners[slot],
                    earned_xp(score, p.healed.round() as i32, p.contact_xp),
                    human_awards(g, slot, place.outcome == Outcome::Won),
                    gain,
                    p.perks,
                )
            } else {
                let bot = g
                    .enemies
                    .iter()
                    .filter(|e| e.crew || g.mode == Mode::Deathmatch)
                    .nth(slot - n)
                    .ok_or_else(bad)?;
                (
                    humans + bots[slot - n],
                    earned_xp(score, 0, 0),
                    award_mask(
                        g.mode == Mode::Deathmatch,
                        r[0],
                        activity[slot].headshots,
                        activity[slot].buys,
                        g.wave as i32,
                        false,
                    ),
                    bot.career_gains(),
                    bot.equipped_perks(),
                )
            };
            let xp = xp.min(i32::MAX as i64) as i32;
            if g.finished {
                summaries.push(Debrief {
                    owner: id,
                    team: g.team_deathmatch.then_some(slot % 2),
                    outcome: place.outcome,
                    kills: r[0],
                    deaths: r[1],
                    score,
                    points: r[3].saturating_add(place.bonus),
                    bonus: place.bonus,
                    xp,
                    before: roster[id].xp,
                    fresh: mask & !roster[id].awards,
                    headshots: g
                        .players
                        .get(slot)
                        .map_or(activity[slot].headshots, |p| p.headshots),
                    shots: activity[slot].shots,
                    revives: g.combat_totals(slot)[3],
                });
            }
            data.push_str(&format!(
                "{}\t{}\t{}\t{}\t{}\t{}",
                roster.record_id(id),
                xp,
                r[0],
                r[1],
                score,
                mask
            ));
            for (w, gain) in g.rules.weapons.iter().zip(gains.iter()) {
                if *gain > 0 {
                    data.push_str(&format!("\t{}={gain}", w.id));
                }
            }
            for (i, enabled) in perks.iter().enumerate() {
                if *enabled >= 0 && gains[WEAPON_CAP] > 0 {
                    data.push_str(&format!("\tperk:{i}={}", gains[WEAPON_CAP]));
                }
            }
            data.push('\n');
        }
        data.push_str("end\n");
        let mut check = Roster::new(humans);
        check.1 = roster.1;
        sum(&mut check, &data)?;
        let mut f = fs::File::create_new(self.staging.join("results.tsv"))?;
        f.write_all(data.as_bytes())?;
        f.sync_all()?;
        drop(f);
        super::transfer::publish(&self.staging, &self.complete)?;
        Ok(summaries)
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn seasonal_rookies_only_during_the_local_week_containing_christmas() {
        for christmas in 0..7 {
            let start = 25 - (christmas + 6) % 7;
            for date in 1..=31 {
                let weekday = (christmas + date + 3) % 7;
                assert_eq!(
                    holiday_week(12, date, weekday),
                    (start..start + 7).contains(&date)
                );
                assert!(!holiday_week(11, date, weekday));
            }
        }
    }
    #[test]
    #[ignore = "requires Windows game fixtures"]
    fn rotated_crew_commit_awards_only_the_deployed_bots() {
        use death_hand_lite_shell::content::Content;
        let assets = PathBuf::from(std::env::var_os("DHLITE_MOBILE_DATA").unwrap());
        let base = PathBuf::from(std::env::var_os("DHLITE_PROFILE_FIXTURE").unwrap());
        assert_eq!(
            fs::read_to_string(base.join("DISPOSABLE")).unwrap(),
            "Lite.Profile.Test.1"
        );
        assert_eq!(bot_lineup(Mode::Deathmatch, 9, 3), [0, 1, 2]);
        let lineup = bot_lineup(Mode::Survival, 10, 3);
        assert_eq!(lineup, [10, 0, 1]);
        for map in ["bunker", "colditz"] {
            let root = base.join(format!("crew-{map}"));
            let content = Content::load(&assets, map, Mode::Survival).unwrap();
            let mut game = Match::seeded(
                &content.scene,
                &content.rules,
                Mode::Survival,
                true,
                3,
                0,
                10,
                false,
            );
            for (i, crew) in game.enemies.iter_mut().filter(|e| e.crew).enumerate() {
                crew.record = [i as i32 + 1, 0, 100, 100];
            }
            let pending = Pending::begin(&root).unwrap();
            let mut log = super::super::journal::Journal::open(
                Some(&pending.receipt()),
                map,
                "survival",
                2,
                3,
            )
            .unwrap();
            let action = |kind| death_hand_lite_shell::arena::MatchAction {
                seat: 2,
                tick_ms: 100,
                utc_ms: 1800000000100,
                kind,
                detail: String::new(),
            };
            game.actions.extend([action("shot"), action("wall_buy")]);
            log.collect(&mut game, true).unwrap();
            game.actions.push(action("headshot_kill"));
            let activity = log.finish(&mut game).unwrap();
            let footer = fs::read_to_string(pending.receipt()).unwrap();
            assert!(footer.contains("#bot\t2\t1\t0\t100\t100\t1\t1\t1\tLeft match\t-"));
            let summaries = pending
                .commit(&game, [1, 2], &Roster::default(), &lineup, &activity)
                .unwrap();
            assert!(summaries.is_empty(), "No podium on an early exit");
            let roster = read(&root).unwrap();
            for id in 0..BOT.len() {
                let p = &roster[roster.humans() + id];
                assert_eq!(p.awards & 10, if lineup[0] == id { 10 } else { 0 });
                let expected = lineup
                    .iter()
                    .position(|n| *n == id)
                    .map_or(0, |i| i as i32 + 1);
                assert_eq!(
                    (p.kills, p.games),
                    (expected, u32::from(expected > 0)),
                    "{map} bot {id}"
                );
            }
        }
    }
    #[test]
    #[ignore = "requires Windows game fixtures"]
    fn winner_xp_balance_and_result_match_the_podium() {
        use death_hand_lite_shell::content::Content;
        let assets = PathBuf::from(std::env::var_os("DHLITE_MOBILE_DATA").unwrap());
        let base = PathBuf::from(std::env::var_os("DHLITE_PROFILE_FIXTURE").unwrap());
        assert_eq!(
            fs::read_to_string(base.join("DISPOSABLE")).unwrap(),
            "Lite.Profile.Test.1"
        );
        let root = base.join("podium");
        let content = Content::load(&assets, "bunker", Mode::Deathmatch).unwrap();
        let mut g = Match::seeded(
            &content.scene,
            &content.rules,
            Mode::Deathmatch,
            true,
            0,
            1,
            10,
            false,
        );
        g.competitive_rules(0);
        g.players[0].kills = 5;
        g.players[0].score = 500;
        g.players[0].points = 150;
        g.finished = true;
        let pending = Pending::begin(&root).unwrap();
        let log =
            super::super::journal::Journal::open(Some(&pending.receipt()), "bunker", "dm", 2, 0)
                .unwrap();
        let activity = log.finish(&mut g).unwrap();
        let footer = fs::read_to_string(pending.receipt()).unwrap();
        let xp = earned_xp(2000, 0, 0);
        assert!(footer.contains(&format!(
            "#player\t0\t0\t5\t0\t2000\t1650\t{xp}\t0\t0\tWon\t-"
        )));
        let summaries = pending
            .commit(&g, [0, 1], &Roster::default(), &[], &activity)
            .unwrap();
        let roster = read(&root).unwrap();
        assert_eq!(summaries.len(), 2);
        let first = &summaries[0];
        assert_eq!(
            (
                first.kills,
                first.xp,
                first.bonus,
                first.score,
                first.points,
                first.fresh
            ),
            (5, roster[0].xp, 1500, 2000, 1650, 4)
        );
        assert_eq!(first.outcome, Outcome::Won);
        assert_eq!(summaries[1].fresh, 0);
        assert_eq!(roster[0].xp as i64, xp);
        assert_eq!(roster[0].score, 2000);
        assert_eq!(g.players[0].score, 500);
    }
    #[test]
    #[ignore = "requires both game banks"]
    fn results_follow_owners_and_exclude_previous_awards() {
        use death_hand_lite_shell::content::Content;
        let assets = PathBuf::from(std::env::var_os("DHLITE_MOBILE_DATA").unwrap());
        let content = Content::load(&assets, "colditz", Mode::Competitive).unwrap();
        let mut game = Match::seeded(
            &content.scene,
            &content.rules,
            Mode::Competitive,
            true,
            2,
            0,
            11,
            false,
        );
        game.players[0].points = 88;
        game.players[1].points = 900;
        game.players[1].kills = 1;
        game.players[1].headshots = 1;
        game.players[1].buys = 1;
        game.finished = true;
        let mut roster = Roster::default();
        roster[0].awards = 3;
        roster[0].xp = 700;
        let dir = std::env::temp_dir().join(format!(
            "debrief-{}-{}",
            std::process::id(),
            SystemTime::now()
                .duration_since(UNIX_EPOCH)
                .unwrap()
                .as_nanos()
        ));
        let pending = Pending::begin(&dir).unwrap();
        let journal = super::super::journal::Journal::open(
            Some(&pending.receipt()),
            "colditz",
            "competitive",
            2,
            2,
        )
        .unwrap();
        let activity = journal.finish(&mut game).unwrap();
        let rows = pending
            .commit(&game, [2, 0], &roster, &[9, 10], &activity)
            .unwrap();
        assert_eq!(rows.len(), 4);
        assert_eq!((rows[0].owner, rows[0].outcome), (2, Outcome::Lost));
        assert_eq!(
            (
                rows[1].owner,
                rows[1].outcome,
                rows[1].fresh,
                rows[1].before
            ),
            (0, Outcome::Won, 8 | 64, 700)
        );
        assert_eq!(
            (rows[2].owner, rows[3].owner),
            (roster.humans() + 9, roster.humans() + 10)
        );
        assert_eq!(rows[1].points, 900);
        assert_eq!(rows[1].headshots, 1);
    }
    #[test]
    fn duplicate_incomplete_and_negative_records_are_not_accepted() {
        let mut r = Roster::default();
        let a = "DeathHandLite.Rust.1\t2\n2\t20\t1\t2\t40\t2\tshotgun=50\n";
        for b in [
            "",
            "2\t0\t0\t0\t0\t0\nend\n",
            "1\t0\t0\t0\t-1\t0\nend\n",
            "1\t0\t0\t0\t1\t0\n",
        ] {
            assert!(sum(&mut Roster::default(), &format!("{a}{b}")).is_err());
        }
        sum(&mut r, &format!("{a}1\t9\t1\t0\t18\t0\nend\n")).unwrap();
        assert_eq!((r[2].xp, r[1].score, r[2].mastery["shotgun"]), (20, 18, 50));
        assert_eq!((r[1].best_score, r[2].best_score), (18, 40));
    }
}
