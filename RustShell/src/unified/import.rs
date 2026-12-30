//! Non-destructive migration of explicit Windows transfer documents or a
//! read-only snapshot. A private base record plus run deltas keep the original
//! document intact, including fields the Rust preview cannot yet operate.
use super::records::{MAX_PROFILES, Roster};
use serde_json::Value;
use std::{
    collections::{HashMap, HashSet},
    fs::{self, File},
    io::{self, Read, Write},
    path::Path,
};
const LIMIT: u64 = 64 * 1024 * 1024;
mod earlier;
pub(super) use earlier::{available as earlier_available, preview as earlier_windows};
fn invalid() -> io::Error {
    io::Error::new(
        io::ErrorKind::InvalidData,
        "Invalid Windows transfer document",
    )
}
pub(super) const PERKS: [&str; 4] = ["quick_hands", "steady_aim", "endurance", "blast_shield"];
fn mastery(offline: &Value, p: &mut super::records::Profile) -> io::Result<()> {
    for key in ["weaponXp", "perkXp"] {
        let items = offline[key].as_object().ok_or_else(invalid)?;
        for (id, n) in items {
            let xp = n
                .as_i64()
                .filter(|v| (0..=1_000_000_000).contains(v))
                .ok_or_else(invalid)? as i32;
            let skill = if key == "perkXp" {
                let Some(k) = PERKS.iter().position(|s| *s == id) else {
                    continue;
                };
                format!("perk:{k}")
            } else {
                id.clone()
            };
            p.mastery.insert(skill, xp);
        }
    }
    Ok(())
}
pub(super) fn parse(bytes: &[u8]) -> io::Result<Roster> {
    Ok(inspect(bytes)?.0)
}

// Match on the original profile ID when present. Only older rows and bots
// need a name lookup. Never move a run to a different user reusing the name.
#[derive(Default)]
pub(super) struct Owners {
    ids: HashMap<String, usize>,
    names: HashMap<String, usize>,
    bots: HashMap<String, usize>,
    portable: bool,
}
impl Owners {
    pub fn new(profiles: &[Value]) -> Self {
        // Converted SQLite people always carry both fields, even after a
        // selective restore discards the shared World settings.
        let mut owners = Self {
            portable: !profiles.is_empty()
                && profiles
                    .iter()
                    .all(|p| p["portableSettings"].is_object() && p["portableActions"].is_array()),
            ..Self::default()
        };
        for (slot, p) in profiles.iter().enumerate() {
            if let (Some(id), Some(name)) = (p["Id"].as_str(), p["Name"].as_str()) {
                owners.ids.insert(id.to_lowercase(), slot);
                owners.names.insert(owners.name_key(name), slot);
            }
        }
        owners
    }
    fn name_key(&self, name: &str) -> String {
        if self.portable {
            // Android person.name uses SQLite NOCASE, which folds ASCII only.
            name.to_ascii_lowercase()
        } else {
            name.to_lowercase()
        }
    }
    pub fn wallet(&self, key: &str, user: &Value) -> Option<usize> {
        let name = self.name_key(user["username"].as_str()?);
        let slot = *self.names.get(&name)?;
        // Mobile wallet keys are the original profile IDs, not display names.
        // Older Windows user keys need not match their profile IDs.
        (!self.portable || self.ids.get(key) == Some(&slot)).then_some(slot)
    }
    pub fn add_bot(&mut self, name: &str, slot: usize) {
        self.bots.insert(self.name_key(name), slot);
    }
    pub fn slot(&self, row: &Value) -> Option<usize> {
        if let Some(id) = row["profileId"].as_str().filter(|s| !s.is_empty()) {
            self.ids.get(&id.to_lowercase()).copied()
        } else {
            let name = self.name_key(row["username"].as_str()?);
            // Mobile human runs always have profileId. A mobile run without
            // one belongs to a bot, even if a human chose the bot's label.
            if row["portable"].is_array() {
                self.bots.get(&name).copied()
            } else {
                self.names
                    .get(&name)
                    .or_else(|| self.bots.get(&name))
                    .copied()
            }
        }
    }
}

pub(super) fn credited(run: &Value) -> bool {
    run["status"]
        .as_str()
        .is_some_and(|s| s.eq_ignore_ascii_case("finished"))
        && run.get("rewardCredited").is_none_or(|value| value == true)
}

// Older Windows runs keep one counter per weapon/ammo, not a total.
// Never add those counters to an already recorded total.
pub(super) fn wall_buys(run: &Value) -> Option<i64> {
    if !run["buys"].is_null() {
        return run["buys"].as_i64();
    }
    let counts = run["wallBuysPurchased"].as_object()?;
    if counts.is_empty() {
        return None;
    }
    counts.values().try_fold(0i64, |sum, count| {
        sum.checked_add(count.as_i64().filter(|&n| n >= 0)?)
    })
}

fn inspect(bytes: &[u8]) -> io::Result<(Roster, Value)> {
    let document: Value =
        serde_json::from_slice(bytes.strip_prefix(&[239, 187, 191]).unwrap_or(bytes))
            .map_err(|_| invalid())?;
    if document["Format"] != "DeathHandLite.Windows.Save.1"
        || !document["World"]["users"].is_object()
        || !document["World"]["runs"].is_array()
    {
        return Err(invalid());
    }
    let profiles = document["Profiles"].as_array().ok_or_else(invalid)?;
    if !(1..=MAX_PROFILES).contains(&profiles.len()) {
        return Err(io::Error::other(format!(
            "Expected 1 to {MAX_PROFILES} profiles. No profiles imported."
        )));
    }
    let mut owners = Owners::new(profiles);
    if owners.ids.len() != profiles.len() || owners.names.len() != profiles.len() {
        return Err(invalid());
    }
    let mut out = Roster::new(profiles.len());
    let people = out.humans();
    for (slot, src) in profiles.iter().enumerate() {
        let pin = match src.get("Pin") {
            Some(Value::Null) => None,
            Some(Value::String(encoded)) => {
                Some(super::pin::Pin::parse(encoded).ok_or_else(invalid)?)
            }
            _ => return Err(invalid()),
        };
        let name = src["Name"].as_str().ok_or_else(invalid)?;
        let id = src["Id"].as_str().ok_or_else(invalid)?;
        let body = src["Data"].as_str().ok_or_else(invalid)?;
        if id.is_empty() || name.trim().is_empty() || name.chars().any(char::is_control) {
            return Err(invalid());
        }
        let field = |key: &str| -> io::Result<&str> {
            let mut matches = body
                .lines()
                .filter_map(|l| l.split_once('='))
                .filter(|(k, _)| k.trim() == key);
            let (k, v) = matches.next().ok_or_else(invalid)?;
            if k != key || matches.next().is_some() {
                return Err(invalid());
            }
            Ok(v)
        };
        if field("ProfileId")? != id || field("Username")? != name {
            return Err(invalid());
        }
        let counter = |key: &str| {
            // Portable profiles and early builds may not have personal bests.
            if matches!(key, "BestScore" | "BestWave")
                && !body.lines().any(|line| {
                    line.split_once('=').is_some_and(|(k, _)| k.trim() == key)
                })
            {
                return Ok(0);
            }
            field(key)?
                .parse::<i32>()
                .ok()
                .filter(|&n| n >= 0)
                .ok_or_else(invalid)
        };
        let p = &mut out[slot];
        p.pin = pin;
        for award in src["Achievements"].as_array().ok_or_else(invalid)? {
            let id = award.as_str().ok_or_else(invalid)?;
            if let Some(i) = super::records::AWARDS
                .iter()
                .position(|(item, _)| *item == id)
            {
                p.awards |= 1 << i;
            }
        }
        p.name = name.to_string();
        p.xp = counter("TotalXp")?;
        p.kills = counter("CareerKills")?;
        p.games = counter("GamesPlayed")? as u32;
        p.best_score = i64::from(counter("BestScore")?);
        p.prior_wave = i64::from(counter("BestWave")?);
        if body.lines().any(|s| s.starts_with("CombatProgression=")) {
            let combat: Value =
                serde_json::from_str(field("CombatProgression")?).map_err(|_| invalid())?;
            if combat["version"] != 1 {
                return Err(invalid());
            }
            mastery(&combat["offline"], p)?;
        }
    }
    let world = &document["World"];
    let mut seen = HashSet::new();
    for user in world["users"]
        .as_object()
        .ok_or_else(invalid)?
        .values()
        .filter(|u| u["isBot"] == true)
    {
        let name = user["username"].as_str().ok_or_else(invalid)?;
        let Some(index) = super::records::BOT
            .iter()
            .position(|id| name.strip_suffix(" [Bot]") == Some(*id))
        else {
            // Non-roster guests remain in the untouched legacy document.
            continue;
        };
        if !seen.insert(index) {
            return Err(invalid());
        }
        let n = |key: &str| {
            user.get(key)
                .map_or(Some(0), Value::as_i64)
                .and_then(|v| i32::try_from(v).ok())
                .filter(|&v| v >= 0)
                .ok_or_else(invalid)
        };
        let p = &mut out[people + index];
        owners.add_bot(name, people + index);
        p.xp = n("xp")?;
        p.kills = n("botCareerKills")?;
        p.deaths = n("botCareerDeaths")?;
        p.games = n("portablePriorGames")? as u32;
        if let Some(awards) = user["portableAwards"].as_array() {
            for award in awards {
                let bit = super::records::AWARDS
                    .iter()
                    .position(|(key, _)| *key == award)
                    .ok_or_else(invalid)?;
                p.awards |= 1 << bit;
            }
        }
        if let Some(payload) = user.get("combatProgression") {
            mastery(payload, p)?;
        }
    }
    let mut counted = HashSet::new();
    for run in world["runs"]
        .as_array()
        .ok_or_else(invalid)?
        .iter()
        .filter(|r| credited(r))
    {
        let Some(slot) = owners.slot(run) else {
            continue;
        };
        if let Some(key) = run["runId"].as_str().filter(|s| !s.is_empty())
            && !counted.insert((slot, key))
        {
            continue;
        }
        let p = &mut out[slot];
        let number = |key: &str| run[key].as_i64().unwrap_or_default().max(0);
        let score = number("score");
        p.windows_score = p.windows_score.saturating_add(score);
        p.best_score = p.best_score.max(score);
        // Human kills/games and bot kills/deaths already come from profile
        // counters. Adding the same values from runs would double-count them.
        if slot < people {
            p.deaths = p
                .deaths
                .saturating_add(number("deaths").min(i32::MAX as i64) as i32);
        } else {
            p.games = p.games.saturating_add(1);
        }
    }
    Ok((out, document))
}
pub(super) fn bytes(path: &Path) -> io::Result<Vec<u8>> {
    let mut buf = vec![];
    File::open(path)?.take(LIMIT + 1).read_to_end(&mut buf)?;
    if buf.len() as u64 > LIMIT {
        return Err(invalid());
    }
    Ok(buf)
}
pub(super) fn base(root: &Path) -> io::Result<Roster> {
    let p = root.join("base.dhlsave");
    if p.try_exists()? {
        parse(&bytes(&p)?)
    } else {
        Ok(Roster::default())
    }
}
// Original mobile exports are JSON, not archives. Field order, indentation
// and a UTF-8 signature aren't part of the format. Inspect only the header,
// then let the appropriate reader validate the entire original document.
fn transfer_document(source: &Path) -> io::Result<Vec<u8>> {
    #[derive(serde::Deserialize)]
    struct Header {
        #[serde(alias = "Format")]
        format: String,
    }
    let data = bytes(source)?;
    let json = data.strip_prefix(b"\xef\xbb\xbf").unwrap_or(&data);
    let header: Header = serde_json::from_slice(json).map_err(|_| invalid())?;
    match header.format.as_str() {
        super::portable::FORMAT => super::portable::decode(json),
        "DeathHandLite.Windows.Save.1" => Ok(data),
        _ => Err(io::Error::new(io::ErrorKind::InvalidData, "Unknown Lite save format")),
    }
}
pub(super) fn migrate(source: &Path, parent: &Path) -> io::Result<()> {
    install(&transfer_document(source)?, parent)
}
// Import the bytes that the player actually reviewed, even if the download
// is replaced while they are choosing profiles.
pub(super) struct Preview {
    data: Vec<u8>,
    pub people: Vec<(String, i32)>,
    ids: Vec<String>,
}
impl Preview {
    pub fn open(path: &Path) -> io::Result<Self> {
        Self::from_data(transfer_document(path)?)
    }
    pub fn from_data(data: Vec<u8>) -> io::Result<Self> {
        let (roster, doc) = inspect(&data)?;
        let ids: Vec<_> = doc["Profiles"]
            .as_array()
            .ok_or_else(invalid)?
            .iter()
            .map(|p| p["Id"].as_str().unwrap().to_owned())
            .collect();
        let people = roster
            .iter()
            .take(ids.len())
            .map(|p| (p.name.clone(), p.xp))
            .collect();
        Ok(Self { data, people, ids })
    }
    pub fn save(&self, parent: &Path, selected: Option<&[bool]>) -> io::Result<()> {
        let Some(flags) = selected else {
            return install(&self.data, parent);
        };
        if flags.len() != self.ids.len() {
            return Err(invalid());
        }
        let ids: Vec<_> = self
            .ids
            .iter()
            .zip(flags)
            .filter(|(_, b)| **b)
            .map(|(id, _)| id.as_str())
            .collect();
        select_bytes(&self.data, parent, &ids)
    }
}
// Match Lite's selective transfer: bring the chosen humans and their runs,
// not the shared world, GOLD, serial-numbered cards, miners or sale offers.
pub(super) fn select(source: &Path, parent: &Path, ids: &[&str]) -> io::Result<()> {
    select_bytes(&transfer_document(source)?, parent, ids)
}
fn select_bytes(data: &[u8], parent: &Path, ids: &[&str]) -> io::Result<()> {
    install(&subset(data, ids)?, parent)
}
pub(super) fn subset(data: &[u8], ids: &[&str]) -> io::Result<Vec<u8>> {
    let (_, mut doc) = inspect(data)?;
    let profiles = doc["Profiles"].as_array_mut().ok_or_else(invalid)?;
    profiles.retain(|p| ids.iter().any(|id| p["Id"] == *id));
    if profiles.is_empty() || profiles.len() != ids.len() {
        return Err(io::Error::other("Choose each existing profile ID once"));
    }
    let owners = Owners::new(profiles);
    let w = &mut doc["World"];
    let mut users = serde_json::Map::new();
    for (key, u) in w["users"].as_object().ok_or_else(invalid)? {
        if u["isBot"] != true && owners.wallet(key, u).is_some() {
            users.insert(key.clone(),serde_json::json!({
                "username":u["username"],"scorePoints":u.get("scorePoints").and_then(Value::as_i64).unwrap_or(0),
                "liteFarmCrew":u["liteFarmCrew"]==true,"gold":"0","cards":[],"miners":[]
            }));
        }
    }
    let runs: Vec<_> = w["runs"]
        .as_array()
        .ok_or_else(invalid)?
        .iter()
        .filter(|r| owners.slot(r).is_some())
        .collect();
    *w = serde_json::json!({"users":users,"runs":runs,"blockHeight":0,"totalMinedGold":"0",
        "pendingTransferFeeGold":"0","officialMarketRewardedGold":"0","lastMiningAt":"1970-01-01T00:00:00Z"});
    Ok(serde_json::to_vec(&doc)?)
}
pub(super) fn install(data: &[u8], parent: &Path) -> io::Result<()> {
    let root = parent.join("LiteRust-v1");
    if root.try_exists()? {
        return Err(io::Error::other(
            "Select a fresh directory. Existing Rust saves cannot be replaced.",
        ));
    }
    let parsed = parse(data)?;
    // Validate the whole wallet before creating even a staging directory.
    super::farm::check_import(data, &parsed)?;
    super::lobby::Options::legacy(data)?;
    fs::create_dir_all(parent)?;
    let dir = parent.join(format!(
        ".import-{}-{}",
        std::process::id(),
        std::time::SystemTime::now()
            .duration_since(std::time::UNIX_EPOCH)
            .unwrap_or_default()
            .as_nanos()
    ));
    fs::create_dir(&dir)?;
    let mut f = File::create_new(dir.join("base.dhlsave"))?;
    f.write_all(data)?;
    f.sync_all()?;
    drop(f);
    if parsed != base(&dir)? || bytes(&dir.join("base.dhlsave"))? != data {
        return Err(invalid());
    }
    super::transfer::publish(&dir, &root)
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn credited_history_follows_immutable_owner_without_repaying_spent_score() {
        use serde_json::json;
        let entries=["Ally","Bea"].into_iter().enumerate().map(|(i,name)|json!({
            "Id":format!("id{i}"),"Name":name,"Achievements":[],"Pin":null,
            "Data":format!("ProfileId=id{i}\nUsername={name}\nTotalXp=700\nCareerKills=8\nGamesPlayed=4\n")
        })).collect::<Vec<_>>();
        let data=serde_json::to_vec(&json!({"Format":"DeathHandLite.Windows.Save.1","Profiles":entries,
            "World":{"users":{},"runs":[
                {"runId":"m","profileId":"ID1","username":"Ally","status":"finished","score":1010,"deaths":2,"kills":3},
                {"runId":"m","profileId":"id1","username":"Ally","status":"finished","score":1010,"deaths":2},
                {"runId":"m","profileId":"id0","username":"Ally","status":"finished","score":33,"deaths":7},
                {"username":"bEA","status":"Finished","score":50,"deaths":1},
                {"profileId":"missing","username":"Bea","status":"finished","score":8000,"deaths":100},
                {"profileId":"id1","status":"abandoned","score":30,"deaths":1},
                {"profileId":"id1","status":"finished","rewardCredited":false,"score":60,"deaths":1}
            ]}})).unwrap();
        let original = parse(&data).unwrap();
        assert_eq!((original[0].career_score(), original[0].deaths), (33, 7));
        let p = &original[1];
        assert_eq!(p.best_score, 1010);
        assert_eq!(
            (p.career_score(), p.deaths, p.kills, p.xp, p.games, p.score),
            (1060, 3, 8, 700, 4, 0)
        );
        let selected = subset(&data, &["id1"]).unwrap();
        let mut roster = parse(&selected).unwrap();
        assert_eq!(roster[0], *p);
        super::super::records::sum(
            &mut roster,
            "DeathHandLite.Rust.1\t1\n0\t12\t2\t1\t100\t0\nend\n",
        )
        .unwrap();
        assert_eq!(
            (roster[0].career_score(), roster[0].deaths, roster[0].score),
            (1160, 4, 100)
        );
    }
    #[test]
    fn old_large_roster_does_not_collide_with_bot_slots() {
        use serde_json::json;
        let entries=(0..512).map(|i|json!({"Name":format!("name{i}"),"Id":format!("id{i}"),"Pin":null,
            "Achievements":[],"Data":format!("ProfileId=id{i}\nUsername=name{i}\nTotalXp={i}\nCareerKills=0\nGamesPlayed=3\n")})).collect::<Vec<_>>();
        let d = json!({"Format":"DeathHandLite.Windows.Save.1","Profiles":entries,
            "World":{"users":{"bot":{"username":"Morgan Blake [Bot]","isBot":true,"xp":890}},"runs":[]}});
        let roster = parse(&serde_json::to_vec(&d).unwrap()).unwrap();
        assert_eq!(roster.humans(), 512);
        assert_eq!(
            (roster[511].label(511), roster[511].xp),
            ("name511".into(), 511)
        );
        assert_eq!(
            (roster[512].label(512), roster[512].xp),
            ("BOT Morgan Blake".into(), 890)
        );
    }
    #[test]
    #[ignore = "requires disposable export from the old Windows farm"]
    fn real_windows_market_survives_import_and_restart() {
        use super::super::farm::{Action, Farm};
        use death_hand_lite_shell::economy::UNIT;
        let scratch = std::env::var_os("DHLITE_PROFILE_FIXTURE").unwrap();
        let dir = Path::new(&scratch);
        assert_eq!(
            fs::read_to_string(dir.join("DISPOSABLE")).unwrap(),
            "Lite.Profile.Test.1"
        );
        let file = dir.join("farm.dhlsave");
        let original = bytes(&file).unwrap();
        let chosen = dir.join("chosen");
        assert!(select(&file, &chosen, &["missing"]).is_err());
        select(&file, &chosen, &["rust_one"]).unwrap();
        let single = chosen.join("LiteRust-v1");
        let people = super::super::records::read(&single).unwrap();
        assert_eq!(people[0].name, "rust_one");
        assert_eq!((people[0].career_score(), people[0].score), (2521, 0));
        assert!(people[0].pin.as_ref().unwrap().verify(b"0428"));
        assert!(people[1].name.is_empty());
        let single_farm = Farm::load(&single, &people).unwrap();
        assert_eq!(single_farm.state.wallets[0].points, 21);
        assert!(single_farm.state.items.is_empty());
        assert_eq!(single_farm.state.minted, 0);
        let fresh = dir.join("farm-transfer");
        migrate(&file, &fresh).unwrap();
        let root = fresh.join("LiteRust-v1");
        let roster = super::super::records::read(&root).unwrap();
        let id = roster.iter().position(|p| p.name == "rust_one").unwrap();
        let bot = &roster[roster.humans()];
        assert_eq!(roster[id].career_score(), 2521);
        assert_eq!(bot.career_score(), 600);
        assert_eq!((bot.xp, bot.kills, bot.deaths, bot.games), (1500, 6, 3, 1));
        assert_eq!(
            (bot.mastery["bunker_shotgun"], bot.mastery["perk:0"]),
            (300, 30)
        );
        let settings = super::super::lobby::Options::load(&root).unwrap();
        assert_eq!(
            (settings.toggle, settings.volume, settings.sensitivity),
            (false, 100, 100)
        );
        let mut f = Farm::load(&root, &roster).unwrap();
        assert_eq!((f.state.wallets[id].points, f.state.power(id)), (21, 2));
        assert_eq!(
            (
                f.state.height,
                f.state.minted,
                f.state.pool,
                f.state.wallets[id].gold
            ),
            (6, 300 * UNIT, 250 * UNIT + UNIT / 20, 50 * UNIT - UNIT / 20)
        );
        assert_eq!(f.state.items[1].label(), "Red Pistol #1");
        f.trade(id, Action::Equip(1)).unwrap();
        let restored = Farm::load(&root, &roster).unwrap();
        assert_eq!(restored.state, f.state);
        assert_eq!(restored.state.skin(id), 2);
        let copy = dir.join("farm-copy.dhlrust");
        let dest = dir.join("farm-restored");
        super::super::transfer::export(&fresh, &copy).unwrap();
        super::super::transfer::restore(&copy, &dest).unwrap();
        let target = dest.join("LiteRust-v1");
        assert_eq!(super::super::records::read(&target).unwrap(), roster);
        assert_eq!(Farm::load(&target, &roster).unwrap().state, f.state);
        assert_eq!(bytes(&target.join("base.dhlsave")).unwrap(), original);
        assert_eq!(bytes(&file).unwrap(), original);
        assert_eq!(bytes(&root.join("base.dhlsave")).unwrap(), original);
        let mut corrupt: Value =
            serde_json::from_slice(original.strip_prefix(&[239, 187, 191]).unwrap_or(&original))
                .unwrap();
        corrupt["World"]["users"]["rust_one"]["gold"] = Value::from("0");
        let broken = dir.join("broken.dhlsave");
        fs::write(&broken, serde_json::to_vec(&corrupt).unwrap()).unwrap();
        assert!(migrate(&broken, &dir.join("failed")).is_err());
        assert!(!dir.join("failed/LiteRust-v1").exists());
    }
    #[test]
    #[ignore = "requires two real Windows fixture exports"]
    fn windows_export_in_new_storage_only() {
        let scratch = std::env::var_os("DHLITE_PROFILE_FIXTURE").unwrap();
        let dir = Path::new(&scratch);
        assert_eq!(
            fs::read_to_string(dir.join("DISPOSABLE")).unwrap(),
            "Lite.Profile.Test.1"
        );
        let file = dir.join("import.dhlsave");
        migrate(&file, dir).unwrap();
        assert!(migrate(&file, dir).is_err());
        let root = dir.join("LiteRust-v1");
        assert_eq!(
            bytes(&file).unwrap(),
            bytes(&root.join("base.dhlsave")).unwrap()
        );
        let roster = super::super::records::read(&root).unwrap();
        for i in 0..2 {
            let id = if i == 0 { "rust_one" } else { "rust_two" };
            let p = roster.iter().find(|p| p.name == id).unwrap();
            assert_eq!((p.games, p.kills, p.xp), (9, 12, 1132));
            assert_eq!(p.mastery["bunker_shotgun"], 300 + i);
            assert_eq!(p.mastery["perk:0"], 30 + i);
            assert_eq!(p.awards, if i == 0 { 3 } else { 0 });
            if i == 0 {
                let pin = p.pin.as_ref().unwrap();
                assert!(!pin.verify(b"1111"));
                assert!(pin.verify(b"0428"));
            } else {
                assert!(p.pin.is_none());
            }
        }
        let mut doc: Value = serde_json::from_slice(&bytes(&file).unwrap()).unwrap();
        doc["Profiles"][0]["Pin"] = Value::from("protected");
        assert!(parse(&serde_json::to_vec(&doc).unwrap()).is_err());
    }
}
