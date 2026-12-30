use super::*;
use std::io::{BufRead, BufReader};

// Do not recreate historical XP with today's formula. Store decimal
// seconds and damage in integer units for the Android streaming reader.
pub(super) const FIELDS: [(&str, i64); 9] = [
    ("xp", 1),
    ("durationSeconds", 1000),
    ("damageDealt", 100),
    ("damageTaken", 100),
    ("downs", 1),
    ("revives", 1),
    ("heals", 1),
    ("healAmount", 100),
    ("wavesSurvived", 1),
];
fn encode_details(run: &V, key: &[V], details: &mut Vec<Row>) -> io::Result<()> {
    if FIELDS.iter().all(|&(field, _)| run[field].is_null()) {
        return Ok(());
    }
    let mut row = key[..2].to_vec();
    for (field, scale) in FIELDS {
        let v = &run[field];
        row.push(if v.is_null() {
            V::Null
        } else if scale == 1 {
            json!(num(v)?)
        } else {
            let scaled = v.as_f64().ok_or_else(bad)? * scale as f64;
            require((0.0..=9_007_199_254_740_991.0).contains(&scaled))?;
            json!(scaled.round() as i64)
        });
    }
    details.push(row);
    Ok(())
}

#[test]
fn legacy_balances_and_wall_purchases_keep_missing_distinct_from_zero() {
    let mut entries = Tables::default();
    let mut run = json!({
        "runId":"split", "mapId":"bunker", "score":350,
        "wallBuysPurchased":{"Rifle":1,"Rifle ammo":2}
    });
    legacy(&run, 1, &mut entries).unwrap();
    run["points"] = json!(0);
    run["buys"] = json!(0);
    legacy(&run, 2, &mut entries).unwrap();
    assert!(entries.run[0][7].is_null());
    assert_eq!(entries.run[0][14], 3);
    assert_eq!(entries.run[1][7], 0);
    assert_eq!(entries.run[1][14], 0);
}

pub(super) fn import(
    t: &Tables,
    details: &[Row],
    owners: &mut BTreeMap<i64, Owner>,
) -> io::Result<Vec<V>> {
    let mut runs = Vec::new();
    let mut by_match = HashMap::new();
    for row in details {
        require(row.len() == FIELDS.len() + 2)?;
        let key = (text(&row[0])?, num(&row[1])?);
        require(by_match.insert(key, row).is_none())?;
    }
    let mut keys = HashSet::new();
    let mut shots = HashMap::new();
    // Unfinished Android matches can have an action log without an awarded result.
    // Keep it with its owner; never invent a result or a second XP award.
    for r in &t.run_action {
        require(r.len() == 7)?;
        let p = owner(owners, &r[1])?;
        let key = (text(&r[0])?, num(&r[1])?);
        require(keys.insert((key, num(&r[2])?)))?;
        num(&r[3])?;
        num(&r[4])?;
        // Match SQLite SUM: no log is unknown, a log without shots is zero.
        let count = shots.entry(key).or_insert(0i64);
        if text(&r[5])? == "shot" {
            *count += 1
        }
        require(r[6].is_string())?;
        p.actions.push(json!([r[0], r[2], r[3], r[4], r[5], r[6]]));
    }
    let mut seen = HashSet::new();
    for r in &t.run {
        require(r.len() == 10 || r.len() == 15)?;
        let key = (text(&r[0])?, num(&r[1])?);
        require(seen.insert(key))?;
        let p = owner(owners, &r[1])?;
        let map = MAPS.get(num(&r[2])? as usize).ok_or_else(bad)?;
        let mode = num(&r[3])? as usize;
        let col = |i: usize| r.get(i).unwrap_or(&V::Null);
        let rule = (!col(10).is_null()).then(|| num(col(10))).transpose()?;
        require(mode <= 2 && rule.is_none_or(|n| (0..4).contains(&n)))?;
        require(col(11).is_null() || flag(col(11)).is_ok())?;
        require(col(12).is_null() || col(12).is_string())?;
        for field in [13, 14] {
            check_count(col(field))?;
        }
        for field in [4, 5, 6, 8] {
            require(num(&r[field])? <= i32::MAX as i64)?
        }
        // Older saves recorded multiplayer without specifying the ruleset.
        let game = match (mode, rule) {
            (2, None) => "deathmatch",
            (2, Some(n)) => RULES[2 + n as usize],
            _ => RULES[mode],
        };
        p.kills += num(&r[4])?;
        p.deaths += num(&r[5])?;
        p.games += 1;
        let ended = num(&r[9])?;
        let date = if ended == 0 {
            None
        } else {
            Some(instant(ended)?)
        };
        let mut run = json!({"runId":r[0],"username":p.name,"profileId":if p.bot{None}else{Some(&p.key)},
            "mapId":map,"gameMode":game,"status":"finished","rewardCredited":true,
            "finishedAt":date,"score":r[6],"points":r[7],"kills":r[4],"deaths":r[5],"wave":r[8],
            "shotEventsLogged":shots.get(&key),"matchOutcome":col(12),
            "headshots":col(13),"buys":col(14),"team":col(11),"portable":r});
        if let Some(detail) = by_match.remove(&key) {
            for ((field, scale), v) in FIELDS.into_iter().zip(&detail[2..]) {
                if v.is_null() {
                    continue;
                }
                let n = num(v)?;
                run[field] = if scale == 1 {
                    json!(n)
                } else {
                    json!(n as f64 / scale as f64)
                };
            }
        }
        runs.push(run);
    }
    require(by_match.is_empty())?;
    Ok(runs)
}

fn map_id(name: &str) -> io::Result<usize> {
    MAPS.iter().position(|m| *m == name).ok_or_else(bad)
}
fn parse(s: &str) -> io::Result<i64> {
    s.parse::<i64>().map_err(|_| bad())
}
fn check_count(v: &V) -> io::Result<()> {
    require(v.is_null() || num(v)? <= i32::MAX as i64)
}
fn legacy_utc(v: &V) -> io::Result<i64> {
    v.as_str()
        .filter(|s| !s.is_empty())
        .map(farm::instant)
        .transpose()
        .map(|v| v.unwrap_or(0))
}
fn legacy(r: &V, id: usize, t: &mut Tables) -> io::Result<()> {
    if let Some(data) = r["portable"].as_array() {
        let mut row = data.clone();
        require(row.len() == 10 || row.len() == 15)?;
        row[1] = json!(id);
        t.run.push(row);
        return Ok(());
    }
    let map = map_id(text(&r["mapId"])?)?;
    let game = r["gameMode"].as_str();
    let mode = match game {
        Some("deathmatch" | "dm" | "team" | "search" | "hardpoint") => 2,
        Some("competitive" | "competitive_zombies" | "horde_competitive") => 1,
        _ => 0,
    };
    let n = |field: &str| json!(r[field].as_i64().unwrap_or(0));
    let run = r["runId"]
        .as_str()
        .filter(|s| !s.is_empty())
        .map(String::from)
        .unwrap_or_else(|| format!("historic-{}", t.run.len()));
    let ended = legacy_utc(&r["finishedAt"])?;
    check_count(&r["headshots"])?;
    check_count(&r["buys"])?;
    let buys = json!(import::wall_buys(r));
    check_count(&buys)?;
    require(r["matchOutcome"].is_null() || r["matchOutcome"].is_string())?;
    let rule = match game {
        Some("dm") => json!(0),
        Some("team") => json!(1),
        Some("search") => json!(2),
        Some("hardpoint") => json!(3),
        _ => V::Null,
    };
    t.run.push(vec![
        json!(run),
        json!(id),
        json!(map),
        json!(mode),
        n("kills"),
        n("deaths"),
        n("score"),
        json!(r["points"].as_i64()),
        n("wave"),
        json!(ended),
        rule,
        r["team"]
            .as_i64()
            .filter(|&n| mode == 2 && (0..=1).contains(&n))
            .map_or(V::Null, |i| json!(i)),
        r["matchOutcome"].clone(),
        r["headshots"].clone(),
        buys,
    ]);
    legacy_events(r, id, &run, t)
}
fn legacy_events(r: &V, id: usize, run: &str, t: &mut Tables) -> io::Result<()> {
    let mut events = vec![];
    for (field, default) in [("shotEvents", "shot"), ("actionEvents", "action")] {
        for event in r[field].as_array().into_iter().flatten() {
            let kind = event["type"].as_str().unwrap_or(default);
            events.push((
                legacy_utc(&event["timestamp"])?,
                event["runTimeMs"].as_i64().unwrap_or(0),
                kind,
                event.to_string(),
            ));
        }
    }
    events.sort_by_key(|e| (e.0, e.1));
    for (j, (at, tick, kind, detail)) in events.into_iter().enumerate() {
        t.run_action.push(vec![
            json!(run),
            json!(id),
            json!(j + 1),
            json!(at),
            json!(tick),
            json!(kind),
            json!(detail),
        ]);
    }
    Ok(())
}
fn actions(src: &V, id: usize, t: &mut Tables) -> io::Result<()> {
    for a in src["portableActions"].as_array().into_iter().flatten() {
        let mut row = a.as_array().ok_or_else(bad)?.clone();
        require(row.len() == 6)?;
        row.insert(1, json!(id));
        t.run_action.push(row);
    }
    Ok(())
}
pub(super) fn export(
    dir: &Path,
    files: &[String],
    roster: &records::Roster,
    doc: &V,
    t: &mut Tables,
    settings: &mut Settings,
) -> io::Result<Vec<Row>> {
    let mut details = vec![];
    let mut owners = import::Owners::default();
    if let Some(rows) = doc["Profiles"].as_array() {
        owners = import::Owners::new(rows);
        for (i, p) in rows.iter().enumerate() {
            actions(p, i + 1, t)?;
        }
    }
    for (i, name) in records::BOT.iter().enumerate() {
        let slot = roster.humans() + i;
        owners.add_bot(&format!("{name} [Bot]"), slot);
        actions(&doc["World"]["users"][format!("bot{i}")], slot + 1, t)?;
    }
    // A restored Windows file can contain a retried receipt. Match the
    // owner before deduplication: split seats share a match ID, not a row.
    let mut receipts = HashMap::new();
    for (index, r) in doc["World"]["runs"].as_array().into_iter().flatten().enumerate() {
        let Some(i) = owners.slot(r) else { continue };
        let credited = import::credited(r);
        if !credited && !["shotEvents", "actionEvents"]
            .iter()
            .any(|&field| r[field].as_array().is_some_and(|v| !v.is_empty()))
        {
            continue;
        }
        let key = r["runId"].as_str().filter(|s| !s.is_empty());
        if let Some(key) = key
            && let Some(previous) = receipts.insert((i, key), r)
        {
            if previous != r {
                return Err(io::Error::other(
                    "Conflicting match records for one profile. Original save unchanged.",
                ));
            }
            continue;
        }
        if credited {
            legacy(r, i + 1, t)?;
            encode_details(r, t.run.last().ok_or_else(bad)?, &mut details)?;
        } else {
            // Split P2 can have a complete action log on a quit. Android
            // accepts those without a run row; never award a finished match.
            let run = key.map(str::to_owned).unwrap_or_else(|| format!("unfinished-{index}"));
            legacy_events(r, i + 1, &run, t)?;
        }
    }
    for run in files.iter().filter_map(|f| f.strip_suffix("/results.tsv")) {
        journal(dir, run, roster, t, &mut details)?;
    }
    drop(receipts);
    let mut totals = vec![(0i64, 0i64); roster.len()];
    let mut seen = HashSet::new();
    for row in &t.run {
        let id = num(&row[1])? as usize;
        require(seen.insert((text(&row[0])?, id)))?;
        let v = &mut totals[id - 1];
        v.0 += num(&row[4])?;
        v.1 += 1;
    }
    // Old Windows profiles can predate per-match history. Only retain excess
    // lifetime counters; Android matches played after transfer stay additive.
    for (i, p) in roster.iter().enumerate() {
        if !t.person.iter().any(|r| r[0] == i + 1) {
            continue;
        }
        let (kills, games) = totals[i];
        for (k, delta) in [
            ("kills", p.kills as i64 - kills),
            ("games", p.games as i64 - games),
        ] {
            settings.insert(format!("portable:{}:{k}", i + 1), json!(delta.max(0)));
        }
        if i < roster.humans() {
            for (key, peak) in [("bestScore", p.best_score), ("bestWave", p.prior_wave)] {
                if peak > 0 {
                    settings.insert(format!("portable:{}:{key}", i + 1), json!(peak));
                }
            }
        }
    }
    Ok(details)
}

fn journal(
    dir: &Path,
    name: &str,
    roster: &records::Roster,
    t: &mut Tables,
    details: &mut Vec<Row>,
) -> io::Result<()> {
    let folder = dir.join(name);
    let mut lines = BufReader::new(fs::File::open(folder.join("actions.tsv"))?).lines();
    let header = lines.next().ok_or_else(bad)??;
    let fields: Vec<_> = header.split('\t').collect();
    require(fields.len() == 5 && fields[0] == "#DeathHandLite.Match.1")?;
    let map = map_id(fields[1])?;
    let mode = RULES.iter().position(|&s| s == fields[2]).ok_or_else(bad)?;
    let mut ended = parse(name.split('-').nth(1).ok_or_else(bad)?)? / 1_000_000;
    let results = fs::read_to_string(folder.join("results.tsv"))?;
    let mut rows = vec![];
    let mut stats = vec![];
    let mut seconds = None;
    for line in results.lines().skip(1).take_while(|l| *l != "end") {
        let f: Vec<_> = line.split('\t').collect();
        require(f.len() >= 6)?;
        let id = roster.index_for_record(parse(f[0])? as usize)? + 1;
        stats.push(json!({"xp":parse(f[1])?}));
        let rule = if mode >= 2 { json!(mode - 2) } else { V::Null };
        let team = if mode > 2 {
            json!(rows.len() % 2)
        } else {
            V::Null
        };
        rows.push(vec![
            json!(name),
            json!(id),
            json!(map),
            json!(mode.min(2)),
            json!(parse(f[2])?),
            json!(parse(f[3])?),
            json!(parse(f[4])?),
            V::Null, // Only a per-seat footer can supply the remaining points.
            json!(0),
            json!(ended),
            rule,
            team,
            V::Null,
            V::Null,
            V::Null,
        ]);
    }
    let mut finished = false;
    for (seq, line) in lines.enumerate() {
        let line = line?;
        require(!finished)?;
        if line.starts_with('#') {
            let f: Vec<_> = line.split('\t').collect();
            require(f.len() >= 3)?;
            if f[0] == "#end" {
                finished = true;
                seconds = f.get(3).map(|s| parse(s)).transpose()?;
                if let Some(utc) = f.get(4) {
                    ended = parse(utc)?;
                } else if let Some(seconds) = f.get(3) {
                    ended = ended.max(
                        rows[0][9]
                            .as_i64()
                            .unwrap()
                            .saturating_add(parse(seconds)?.saturating_mul(1000)),
                    );
                }
                for row in &mut rows {
                    row[8] = json!(parse(f[1])?);
                    row[9] = json!(ended);
                    if row[12].is_null() {
                        row[12] = json!(f[2]);
                    }
                }
            } else {
                let seat = parse(f[1])? as usize;
                let row = rows.get_mut(seat).ok_or_else(bad)?;
                let balance = match f[0] {
                    "#bot" => 5,
                    "#player" => 6,
                    _ => return Err(bad()),
                };
                row[7] = json!(parse(f.get(balance).ok_or_else(bad)?)?);
                let head = if balance == 6 { 8 } else { 7 };
                if balance == 6
                    && let Some(healed) = f.get(head + 4)
                {
                    stats[seat]["healAmount"] = json!(parse(healed)?);
                }
                if let Some(values) = super::super::journal::combat_detail(&line)? {
                    for ((field, scale), value) in FIELDS[2..].iter().copied().zip(values) {
                        stats[seat][field] = if scale == 1 {
                            json!(value)
                        } else {
                            json!(value as f64 / scale as f64)
                        };
                    }
                }
                if f.len() >= head + 2 {
                    for i in 0..2 {
                        if f[head + i] != "-" {
                            row[13 + i] = json!(parse(f[head + i])?);
                        }
                    }
                }
                if let Some(result) = f.get(head + 2).filter(|s| **s != "-") {
                    row[12] = json!(result);
                }
                if let Some(&side) = f.get(head + 3) {
                    row[11] = match side {
                        "0" | "1" if mode > 2 => json!(parse(side)?),
                        "-" => V::Null,
                        _ => return Err(bad()),
                    };
                }
            }
        } else {
            let mut fields = line.splitn(5, '\t');
            let mut next = || fields.next().ok_or_else(bad);
            let row = rows.get(parse(next()?)? as usize).ok_or_else(bad)?;
            let tick = parse(next()?)?;
            let utc = parse(next()?)?;
            let kind = next()?;
            ended = ended.max(utc);
            t.run_action.push(vec![
                json!(name),
                row[1].clone(),
                json!(seq + 1),
                json!(utc),
                json!(tick),
                json!(kind),
                json!(fields.next().unwrap_or("")),
            ]);
        }
    }
    require(finished)?;
    for (row, mut stats) in rows.iter().zip(stats) {
        stats["durationSeconds"] = json!(seconds);
        encode_details(&stats, row, details)?;
    }
    t.run.extend(rows);
    Ok(())
}
