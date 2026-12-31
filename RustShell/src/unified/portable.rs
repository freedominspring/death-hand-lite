//! Portable Lite career snapshot. This is Android's existing ordered table schema,
//! not executable SQL. A Windows archive retains the original journals too.
use super::{
    farm, import,
    lobby::{Options, RULES},
    records,
};
use death_hand_lite_shell::content::MAPS;
use serde::{Deserialize, Serialize};
use serde_json::{Map, Value as V, json};
use std::{
    collections::{BTreeMap, HashMap, HashSet},
    fs, io,
    path::Path,
    time::{SystemTime, UNIX_EPOCH},
};
mod classes;
mod runs;
#[cfg(test)]
mod tests;

pub(super) const LIMIT: usize = 48 * 1024 * 1024;
pub(super) const FORMAT: &str = "DeathHandLite.Android.Save.1";
type Row = Vec<V>;
type Settings = Map<String, V>;
#[derive(Serialize, Deserialize)]
struct Document {
    format: String,
    #[serde(rename = "exportedUtcMs")]
    exported: i64,
    tables: Tables,
    // Older readers skip root extensions but expect a fixed table list.
    #[serde(default, rename = "runDetails", skip_serializing_if = "Vec::is_empty")]
    run_details: Vec<Row>,
    settings: Settings,
}
// Field order is the streaming Android restore order. Do not serialize via Value.
#[derive(Default, Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
struct Tables {
    person: Vec<Row>,
    run: Vec<Row>,
    award: Vec<Row>,
    mastery: Vec<Row>,
    run_action: Vec<Row>,
    miner: Vec<Row>,
    card: Vec<Row>,
    chain: Vec<Row>,
    ledger: Vec<Row>,
    listing: Vec<Row>,
}
fn bad() -> io::Error {
    io::Error::other("Unsupported or incomplete portable save. No profiles changed.")
}
fn require(ok: bool) -> io::Result<()> {
    if ok { Ok(()) } else { Err(bad()) }
}
fn num(v: &V) -> io::Result<i64> {
    v.as_i64().filter(|n| *n >= 0).ok_or_else(bad)
}
fn text(v: &V) -> io::Result<&str> {
    v.as_str().filter(|s| !s.is_empty()).ok_or_else(bad)
}
fn flag(v: &V) -> io::Result<bool> {
    match v.as_i64() {
        Some(0) => Ok(false),
        Some(1) => Ok(true),
        _ => Err(bad()),
    }
}
pub(super) fn instant(ms: i64) -> io::Result<String> {
    use windows_sys::Win32::Foundation::{FILETIME, SYSTEMTIME};
    #[link(name = "kernel32")]
    unsafe extern "system" {
        fn FileTimeToSystemTime(f: *const FILETIME, s: *mut SYSTEMTIME) -> i32;
    }
    require((0..=253402300799999).contains(&ms))?;
    let ticks = ms as u64 * 10000 + 116444736000000000;
    let ft = FILETIME {
        dwLowDateTime: ticks as u32,
        dwHighDateTime: (ticks >> 32) as u32,
    };
    let mut stamp = std::mem::MaybeUninit::<SYSTEMTIME>::uninit();
    require(unsafe { FileTimeToSystemTime(&ft, stamp.as_mut_ptr()) } != 0)?;
    let t = unsafe { stamp.assume_init() };
    Ok(format!(
        "{:04}-{:02}-{:02}T{:02}:{:02}:{:02}.{:03}Z",
        t.wYear, t.wMonth, t.wDay, t.wHour, t.wMinute, t.wSecond, t.wMilliseconds
    ))
}
fn check_name(name: &str) -> io::Result<()> {
    require(
        !name.trim().is_empty()
            && name.encode_utf16().count() <= 24
            && !name.chars().any(char::is_control),
    )
}
fn payload(dir: &Path) -> io::Result<V> {
    let path = dir.join("base.dhlsave");
    if !path.try_exists()? {
        return Ok(V::Null);
    }
    let data = import::bytes(&path)?;
    Ok(serde_json::from_slice(
        data.strip_prefix(&[239, 187, 191]).unwrap_or(&data),
    )?)
}
pub(super) fn encode(dir: &Path, files: &[String]) -> io::Result<Vec<u8>> {
    let mut profiles = records::read(dir)?;
    let options = Options::load(dir)?;
    let market = farm::Farm::load(dir, &profiles)?;
    let m = &market.state;
    m.apply_mining_awards(&mut profiles);
    let doc = payload(dir)?;
    let humans = profiles.humans();
    let mut t = Tables::default();
    let mut prefs = doc["World"]["portableSettings"]
        .as_object()
        .cloned()
        .unwrap_or_default();
    options.write_shared_lobby(&mut prefs);
    let mut names = HashSet::new();
    // Rust reserves at least four seats. An unclaimed slot isn't a new person
    // on the phone. Keep stable IDs (including gaps) for every dependent row.
    let used = |i: usize| {
        !profiles[i].unused()
            || m.wallets[i] != farm::Wallet::default()
            || m.items.iter().any(|item| item.owner == i)
            || options.has_personal_settings(i)
            || files.iter().any(|s| records::identity_file(s) == Some(i))
    };
    let any = (0..humans).any(used);
    for (i, p) in profiles.iter().enumerate() {
        let id = i + 1;
        let bot = i >= humans;
        if !bot && !used(i) && (any || i != 0) {
            continue;
        }
        let name = if bot {
            records::BOT[i - humans].to_string()
        } else {
            p.label(i)
        };
        check_name(&name)?;
        require(names.insert((bot, name.to_ascii_lowercase())))?;
        let (salt, pin) = match &p.pin {
            Some(pin) => {
                let (s, k) = pin.verifier()?;
                (json!(s), json!(k))
            }
            None => (V::Null, V::Null),
        };
        let (crew, points, gold) = if bot {
            let user = &doc["World"]["users"][format!("bot{}", i - humans)];
            (
                false,
                user["portablePoints"]
                    .as_i64()
                    .unwrap_or(p.windows_score)
                    .checked_add(p.score)
                    .ok_or_else(bad)?,
                0,
            )
        } else {
            let original = &doc["Profiles"][i];
            classes::export(&mut prefs, &options, i, original)?;
            let w = &m.wallets[i];
            (w.crew, w.points, w.gold)
        };
        t.person.push(vec![
            json!(id),
            json!(name),
            json!(bot as u8),
            salt,
            pin,
            json!(0),
            json!(crew as u8),
            json!(p.xp),
            json!(points),
            json!(gold),
        ]);
        for a in 0..records::AWARDS.len() {
            if p.awards & (1 << a) != 0 {
                t.award.push(vec![json!(id), json!(a)])
            }
        }
        for (k, xp) in &p.mastery {
            t.mastery.push(vec![json!(id), json!(k), json!(xp)])
        }
    }
    let run_details = runs::export(dir, files, &profiles, &doc, &mut t, &mut prefs)?;
    t.chain.push(vec![
        json!(1),
        json!(m.height),
        json!(m.last),
        json!(m.minted),
        json!(m.pool),
    ]);
    // Android's ledger also refers to miners by ID. Keep imported IDs even
    // after an ownership change, and skip reserved IDs for new desktop rigs.
    let reserved: HashSet<_> = m
        .items
        .iter()
        .filter_map(|i| i.miner_id.as_deref())
        .collect();
    let mut next_rig = 0;
    for (n, item) in m.items.iter().enumerate() {
        let owner = item.owner + 1;
        let asset = if item.kind < farm::RIGS {
            let key = item.miner_id.clone().unwrap_or_else(|| {
                loop {
                    next_rig += 1;
                    let candidate = format!("rig-{next_rig}");
                    if !reserved.contains(candidate.as_str()) {
                        break candidate;
                    }
                }
            });
            require(!key.starts_with("card:"))?;
            t.miner.push(vec![
                json!(key),
                json!(owner),
                json!(item.kind),
                json!(farm::POWER[item.kind]),
            ]);
            key
        } else {
            let kind = item.kind - farm::RIGS;
            t.card.push(vec![
                json!(kind),
                json!(item.serial),
                json!(owner),
                json!(item.equipped as u8),
            ]);
            format!("card:{kind}:{}", item.serial)
        };
        if item.price > 0 {
            t.listing.push(vec![
                json!(n + 1),
                json!(owner),
                json!(asset),
                json!(item.price),
            ])
        }
    }
    // A phone ledger can be sparse or arrive out of order. The original
    // transaction IDs must survive a round trip; local file IDs are separate.
    let mut last_transaction = 0;
    if let Some(rows) = doc["World"]["portableLedger"].as_array() {
        let mut existing = HashSet::new();
        for row in rows {
            let mut r = row.as_array().ok_or_else(bad)?.clone();
            require(r.len() == 6)?;
            let key = num(&r[0])?;
            require(existing.insert(key))?;
            last_transaction = last_transaction.max(key);
            if let Some(bot) = r[1].as_str().and_then(|s| s.strip_prefix("bot:")) {
                let b = bot.parse::<usize>().map_err(|_| bad())?;
                require(b < records::BOT.len())?;
                r[1] = json!(humans + 1 + b);
            }
            t.ledger.push(r);
        }
    }
    require(files.iter().filter(|s| s.starts_with("trade-")).count() as u64 == market.trades)?;
    let people: HashSet<_> = t.person.iter().filter_map(|r| r[0].as_u64()).collect();
    for entry in &market.history {
        let actor = (entry.owner + 1) as u64;
        let who = if people.contains(&actor) {
            json!(actor)
        } else {
            V::Null
        };
        last_transaction = last_transaction.checked_add(1).ok_or_else(bad)?;
        t.ledger.push(vec![
            json!(last_transaction),
            who,
            json!(format!("{} {}", instant(entry.at_ms)?, entry.what)),
            json!(entry.units),
            json!(entry.blocks.map(|(first, _)| first)),
            json!(entry.blocks.map(|(_, count)| count)),
        ]);
    }
    let exported = SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map_err(io::Error::other)?
        .as_millis() as i64;
    let output = serde_json::to_vec(&Document {
        format: FORMAT.into(),
        exported,
        tables: t,
        run_details,
        settings: prefs,
    })?;
    if output.len() > LIMIT {
        return Err(io::Error::other(
            "Save exceeds the 48 MiB portable limit. No history was truncated.",
        ));
    }
    Ok(output)
}

struct Owner {
    settings: Settings,
    key: String,
    name: String,
    bot: bool,
    combat: V,
    awards: Vec<V>,
    games: i64,
    kills: i64,
    deaths: i64,
    actions: Vec<V>,
}
fn owner<'a>(owners: &'a mut BTreeMap<i64, Owner>, id: &V) -> io::Result<&'a mut Owner> {
    owners.get_mut(&num(id)?).ok_or_else(bad)
}
pub(super) fn decode(data: &[u8]) -> io::Result<Vec<u8>> {
    require(data.len() <= LIMIT)?;
    let Document {
        format,
        tables: t,
        run_details,
        settings: prefs,
        ..
    } = serde_json::from_slice(data)?;
    require(
        format == FORMAT
            && (1..=records::MAX_PROFILES + records::BOT.len()).contains(&t.person.len()),
    )?;
    let mut owners = BTreeMap::new();
    let mut humans = 0;
    for row in &t.person {
        require(row.len() == 10)?;
        let id = num(&row[0])?;
        let name = text(&row[1])?;
        check_name(name)?;
        let bot = flag(&row[2])?;
        let key = if bot {
            let index = records::BOT
                .iter()
                .position(|n| *n == name)
                .ok_or_else(bad)?;
            format!("bot{index}")
        } else {
            humans += 1;
            format!("local{humans}")
        };
        require(
            id > 0
                && owners
                    .insert(
                        id,
                        Owner {
                            settings: Settings::new(),
                            key,
                            bot,
                            name: if bot {
                                format!("{name} [Bot]")
                            } else {
                                name.into()
                            },
                            combat: json!({"weaponXp":{},"perkXp":{}}),
                            awards: vec![],
                            games: 0,
                            kills: 0,
                            deaths: 0,
                            actions: vec![],
                        },
                    )
                    .is_none(),
        )?;
    }
    require((1..=records::MAX_PROFILES).contains(&humans))?;
    for r in &t.mastery {
        require(r.len() == 3)?;
        let p = owner(&mut owners, &r[0])?;
        let skill = text(&r[1])?;
        let (field, key) = if let Some(index) = skill.strip_prefix("perk:") {
            (
                "perkXp",
                *import::PERKS
                    .get(index.parse::<usize>().map_err(|_| bad())?)
                    .ok_or_else(bad)?,
            )
        } else {
            ("weaponXp", skill)
        };
        require(p.combat[field][key].is_null() && num(&r[2])? <= 1_000_000_000)?;
        p.combat[field][key] = r[2].clone();
    }
    for r in &t.award {
        require(r.len() == 2)?;
        let p = owner(&mut owners, &r[0])?;
        let key = import_award(num(&r[1])?)?;
        require(!p.awards.contains(&key))?;
        p.awards.push(key);
    }
    let runs = runs::import(&t, &run_details, &mut owners)?;
    let mut profiles = vec![];
    let mut users = Settings::new();
    let mut remap = HashMap::new();
    let settings = classes::partition(prefs, &mut owners);
    for row in &t.person {
        let id = num(&row[0])?;
        let p = owners.get_mut(&id).ok_or_else(bad)?;
        let xp = num(&row[7])?;
        let points = num(&row[8])?;
        let gold = num(&row[9])?;
        let crew = flag(&row[6])?;
        let pin = if row[3].is_null() && row[4].is_null() {
            V::Null
        } else {
            json!(format!("{}:{}", text(&row[3])?, text(&row[4])?))
        };
        let mut local = std::mem::take(&mut p.settings);
        let extra = |field: &str| {
            local
                .get(&format!("portable:0:{field}"))
                .and_then(V::as_i64)
                .unwrap_or(0)
                .max(0)
        };
        p.kills = p.kills.checked_add(extra("kills")).ok_or_else(bad)?;
        p.games = p.games.checked_add(extra("games")).ok_or_else(bad)?;
        if p.bot {
            require(gold == 0 && !crew && pin.is_null())?;
            remap.insert(
                id,
                json!(format!(
                    "bot:{}",
                    p.key.strip_prefix("bot").ok_or_else(bad)?
                )),
            );
            let user = json!({"username":p.name,"isBot":true,"xp":xp,"botCareerKills":p.kills,"botCareerDeaths":p.deaths,
                "portablePriorGames":extra("games"),
                "combatProgression":p.combat,"portablePoints":points,"portableAwards":p.awards,"portableActions":p.actions});
            require(users.insert(p.key.clone(), user).is_none())?;
        } else {
            remap.insert(id, json!(profiles.len() + 1));
            let best_score = extra("bestScore");
            let best_wave = extra("bestWave");
            require(best_score <= i32::MAX as i64 && best_wave <= i32::MAX as i64)?;
            // Older Android builds had device-wide defaults. Materialize
            // these before a selective restore can change the profile ID.
            for (field, name) in [("volume", "master"), ("mute", "mute")] {
                if let Some(value) = settings.get(field) {
                    local
                        .entry(format!("portable:0:{name}"))
                        .or_insert_with(|| value.clone());
                }
            }
            for field in ["toggleAds", "sensitivity"] {
                if let Some(value) = settings.get(field) {
                    local
                        .entry(format!("pad:0:{field}"))
                        .or_insert_with(|| value.clone());
                }
            }
            let config = classes::import(&mut local, &mut p.combat)?;
            let combat = json!({"version":1,"offline":p.combat});
            let body = format!(
                "ProfileId={}\nUsername={}\nTotalXp={xp}\nCareerKills={}\nGamesPlayed={}\nBestScore={best_score}\nBestWave={best_wave}\n{config}CombatProgression={combat}\n",
                p.key, p.name, p.kills, p.games
            );
            profiles.push(json!({"Name":p.name,"Id":p.key,"Pin":pin,"Achievements":p.awards,"Data":body,"portableSettings":local,"portableActions":p.actions}));
            users.insert(p.key.clone(),json!({"username":p.name,"scorePoints":points,"gold":farm::gold(gold),"liteFarmCrew":crew,"cards":[],"miners":[]}));
        }
    }
    let mut world = economy(t, users, &owners, &remap)?;
    world["runs"] = V::Array(runs);
    world["portableSettings"] = V::Object(settings);
    let result = serde_json::to_vec(
        &json!({"Format":"DeathHandLite.Windows.Save.1","Profiles":profiles,"World":world}),
    )?;
    require(result.len() <= 64 * 1024 * 1024)?;
    let roster = import::parse(&result)?;
    farm::check_import(&result, &roster)?;
    Options::legacy(&result)?;
    Ok(result)
}
fn import_award(a: i64) -> io::Result<V> {
    Ok(json!(records::AWARDS.get(a as usize).ok_or_else(bad)?.0))
}
fn economy(
    t: Tables,
    mut users: Settings,
    owners: &BTreeMap<i64, Owner>,
    remap: &HashMap<i64, V>,
) -> io::Result<V> {
    require(t.chain.len() == 1 && t.chain[0].len() == 5)?;
    let c = &t.chain[0];
    require(c[0] == 1)?;
    let mut listings = HashMap::new();
    for r in &t.listing {
        require(r.len() == 4 && num(&r[3])? > 0)?;
        require(
            listings
                .insert(text(&r[2])?, (num(&r[1])?, num(&r[3])?))
                .is_none(),
        )?;
    }
    let (mut cards, mut rigs) = (vec![], vec![]);
    for (card, rows) in [(false, t.miner), (true, t.card)] {
        for r in rows {
            require(r.len() == 4)?;
            let id = num(&r[if card { 2 } else { 1 }])?;
            let key = &owners.get(&id).filter(|p| !p.bot).ok_or_else(bad)?.key;
            let (instance, mut item, field) = if card {
                let kind = num(&r[0])? as usize;
                require(kind < farm::SUPPLY.len())?;
                let serial = num(&r[1])?;
                (
                    format!("card:{kind}:{serial}"),
                    json!({"cardId":farm::IDS[kind+farm::RIGS],"serialNumber":serial,
                    "equipped":flag(&r[3])?,"acquiredFrom":"portable"}),
                    "cards",
                )
            } else {
                let kind = num(&r[2])? as usize;
                require(kind < farm::RIGS && num(&r[3])? == farm::POWER[kind] as i64)?;
                (
                    text(&r[0])?.to_string(),
                    json!({"minerId":farm::IDS[kind]}),
                    "miners",
                )
            };
            item["instanceId"] = json!(instance);
            if let Some((seller, price)) = listings.remove(instance.as_str()) {
                require(seller == id)?;
                item["listed"] = json!(true);
                let mut offer =
                    json!({"status":"active","sellerKey":key,"priceGold":farm::gold(price)});
                offer[if card {
                    "cardInstanceId"
                } else {
                    "minerInstanceId"
                }] = json!(instance);
                if card {
                    cards.push(offer)
                } else {
                    rigs.push(offer)
                }
            }
            users[key][field].as_array_mut().ok_or_else(bad)?.push(item);
        }
    }
    require(listings.is_empty())?;
    let mut ledger = t.ledger;
    let mut ledger_ids = HashSet::new();
    for row in &mut ledger {
        require(row.len() == 6 && ledger_ids.insert(num(&row[0])?))?;
        if !row[1].is_null() {
            row[1] = json!(remap.get(&num(&row[1])?).ok_or_else(bad)?)
        }
    }
    Ok(
        json!({"users":users,"blockHeight":num(&c[1])?,"lastMiningAt":instant(num(&c[2])?)?,
        "totalMinedGold":farm::gold(num(&c[3])?),"pendingTransferFeeGold":farm::gold(num(&c[4])?),
        "officialMarketRewardedGold":"0","cardListings":cards,"minerListings":rigs,"portableLedger":ledger}),
    )
}
