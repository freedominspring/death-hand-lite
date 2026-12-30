//! Read on demand only. The row order of each results file is the immutable
//! map from that match's action seats to career slots, even after a seat swap.
use super::*;
use std::{
    fs,
    io::{self, Read, Seek, SeekFrom},
};
const LIMIT: usize = 50;
fn started(dir: &Path) -> Option<u64> {
    dir.file_name()?
        .to_str()?
        .strip_prefix("run-")?
        .split_once('-')?
        .0
        .parse::<u64>()
        .ok()
}
fn timestamp(dir: &Path, finish: Option<i64>, seconds: Option<u64>) -> Option<String> {
    let ms = finish.or_else(|| {
        let start = started(dir)? / 1_000_000;
        i64::try_from(start.checked_add(seconds.unwrap_or(0).checked_mul(1000)?)?).ok()
    })?;
    let stamp = portable::instant(ms).ok()?;
    Some(format!("{} UTC", stamp[..16].replace('T', " ")))
}
fn invalid() -> io::Error {
    io::Error::other("Incomplete match record")
}
fn duration(seconds: Option<u64>) -> String {
    seconds.map_or_else(|| "-".into(), |s| format!("{}:{:02}", s / 60, s % 60))
}
fn heading(lines: &mut Vec<String>, date: &str, map: &str, mode: &str, result: &str, team: &str) {
    let label = match mode {
        "horde_survival" => NAMES[0],
        "competitive_zombies" | "horde_competitive" => NAMES[1],
        "deathmatch" => "DEATHMATCH",
        _ => RULES
            .iter()
            .position(|&r| r == mode)
            .map_or(mode, |i| NAMES[i]),
    };
    let title = format!("# {date}   {} / {label}", map.replace('_', " "));
    // Keep the result and team together if the full mode name fills the row.
    let line = format!("{title}   {result}{team}");
    if line.chars().count() <= 76 {
        lines.push(line);
    } else {
        lines.push(title);
        lines.push(format!("  {result}{team}"));
    }
}
fn footer(f: &mut fs::File, len: u64) -> io::Result<String> {
    f.seek(SeekFrom::Start(len.saturating_sub(4096)))?;
    let mut tail = vec![];
    f.take(4096).read_to_end(&mut tail)?;
    Ok(String::from_utf8_lossy(&tail).into_owned())
}

#[derive(Clone, Copy, Default, Debug)]
pub(super) struct Totals {
    pub kills: i64,
    pub deaths: i64,
    pub score: i64,
    pub games: i64,
    pub best: i64,
    pub wave: i64,
}
impl Totals {
    fn add(&mut self, kills: i64, deaths: i64, score: i64, wave: i64) {
        self.kills = self.kills.saturating_add(kills);
        self.deaths = self.deaths.saturating_add(deaths);
        self.score = self.score.saturating_add(score);
        self.games += 1;
        self.best = self.best.max(score);
        self.wave = self.wave.max(wave);
    }
}
// One pass over imported rows and native footers provides both views. Old
// undated runs still establish lifetime records, never this week's activity.
pub(super) struct Rankings {
    pub week: Vec<Totals>,
    pub waves: Vec<i64>,
}
pub(super) fn rankings(root: &Path, roster: &Roster, now: i64) -> io::Result<Rankings> {
    let mut result = Rankings {
        week: vec![Totals::default(); roster.len()],
        waves: roster.iter().map(|p| p.prior_wave).collect(),
    };
    let since = now.saturating_sub(7 * 86_400_000).max(1);
    let mut seen = std::collections::HashSet::new();
    let path = root.join("base.dhlsave");
    if path.try_exists()? {
        let raw = import::bytes(&path)?;
        let doc: serde_json::Value =
            serde_json::from_slice(raw.strip_prefix(&[239, 187, 191]).unwrap_or(&raw))?;
        let mut owners = import::Owners::new(doc["Profiles"].as_array().ok_or_else(invalid)?);
        for (i, name) in records::BOT.iter().enumerate() {
            owners.add_bot(&format!("{name} [Bot]"), roster.humans() + i);
        }
        for r in doc["World"]["runs"].as_array().ok_or_else(invalid)? {
            if !import::credited(r) {
                continue;
            }
            let Some(id) = owners.slot(r) else { continue };
            if let Some(key) = r["runId"].as_str().filter(|s| !s.is_empty())
                && !seen.insert((id, key))
            {
                continue;
            }
            let n = |k: &str| r[k].as_i64().unwrap_or_default().max(0);
            let wave = n("wave");
            let peak = result.waves.get_mut(id).ok_or_else(invalid)?;
            *peak = (*peak).max(wave);
            if let Some(end) = r["finishedAt"].as_str().and_then(|v| farm::instant(v).ok())
                && (since..=now).contains(&end)
            {
                result.week[id].add(n("kills"), n("deaths"), n("score"), wave);
            }
        }
    }
    if !root.try_exists()? {
        return Ok(result);
    }
    for entry in fs::read_dir(root)? {
        let entry = entry?;
        if !entry.file_type()?.is_dir() || !entry.file_name().to_string_lossy().starts_with("run-")
        {
            continue;
        }
        let dir = entry.path();
        let mut f = fs::File::open(dir.join("actions.tsv"))?;
        let len = f.metadata()?.len();
        let tail = footer(&mut f, len)?;
        let mut end = tail.lines().last().ok_or_else(invalid)?.split('\t');
        if end.next() != Some("#end") {
            return Err(invalid());
        }
        let wave = end
            .next()
            .and_then(|s| s.parse::<i64>().ok())
            .ok_or_else(invalid)?
            .max(0);
        let seconds = end.nth(1).and_then(|s| s.parse::<i64>().ok()).unwrap_or(0);
        let utc = match end.next() {
            Some(s) => s.parse().map_err(|_| invalid())?,
            None => ((started(&dir).ok_or_else(invalid)? / 1_000_000) as i64)
                .saturating_add(seconds.saturating_mul(1000)),
        };
        let recent = (since..=now).contains(&utc);
        for line in fs::read_to_string(dir.join("results.tsv"))?
            .lines()
            .skip(1)
            .take_while(|s| *s != "end")
        {
            let mut v = line.split('\t');
            let mut next = || {
                v.next()
                    .and_then(|s| s.parse::<i64>().ok())
                    .filter(|&n| n >= 0)
                    .ok_or_else(invalid)
            };
            let id = roster.index_for_record(next()? as usize)?;
            result.waves[id] = result.waves[id].max(wave);
            if recent {
                let _xp = next()?;
                result.week[id].add(next()?, next()?, next()?, wave);
            }
        }
    }
    Ok(result)
}
fn summary(dir: &Path, id: usize) -> io::Result<Option<Vec<String>>> {
    let results = fs::read_to_string(dir.join("results.tsv"))?;
    let Some((seat, row)) = results.lines().skip(1).enumerate().find(|(_, line)| {
        line.split_once('\t')
            .and_then(|(n, _)| n.parse::<usize>().ok())
            == Some(id)
    }) else {
        return Ok(None);
    };
    let mut fields = row.split('\t').skip(1);
    let mut field = || fields.next().ok_or_else(invalid);
    let (xp, kills, deaths, score) = (field()?, field()?, field()?, field()?);
    // Read the header and summary only, independent of the number of bullets.
    let mut f = fs::File::open(dir.join("actions.tsv"))?;
    let len = f.metadata()?.len();
    let mut header = [0; 256];
    f.read_exact(&mut header[..len.min(256) as usize])?;
    let mut head = std::str::from_utf8(header.split(|&c| c == b'\n').next().unwrap())
        .map_err(|_| invalid())?
        .split('\t');
    if head.next() != Some("#DeathHandLite.Match.1") {
        return Err(invalid());
    }
    let (map, mode) = (
        head.next().ok_or_else(invalid)?,
        head.next().ok_or_else(invalid)?,
    );
    let footer = footer(&mut f, len)?;
    let mut end = footer.lines().last().ok_or_else(invalid)?.split('\t');
    if end.next() != Some("#end") {
        return Err(invalid());
    }
    let (wave, state) = (
        end.next().ok_or_else(invalid)?,
        end.next().ok_or_else(invalid)?,
    );
    let tag = format!("#player\t{seat}\t");
    let bot_tag = format!("#bot\t{seat}\t");
    // Optional suffix fields preserve old journals and remapped selective transfers.
    let player = footer.lines().find_map(|l| l.strip_prefix(&tag));
    let bot = footer.lines().find_map(|l| l.strip_prefix(&bot_tag));
    let stat = |column| {
        player
            .or(bot)
            .and_then(|s| s.split('\t').nth(column))
            .unwrap_or("-")
    };
    let (shots, heads, buys, result, side, balance) = if player.is_some() {
        (0, 6, 7, 8, 9, 4)
    } else {
        (4, 5, 6, 7, 8, 3)
    };
    let state = match stat(result) {
        "-" => state,
        v => v,
    };
    let team = match stat(side) {
        "0" => " / RED",
        "1" => " / BLUE",
        _ => "",
    };
    let seconds = end.next().and_then(|s| s.parse().ok());
    let time = duration(seconds);
    let date = timestamp(dir, end.next().and_then(|s| s.parse().ok()), seconds)
        .unwrap_or_else(|| "Date not recorded".into());
    let mut lines = Vec::new();
    heading(&mut lines, &date, map, mode, state, team);
    lines.extend([
        format!("  {kills} KILLS    {deaths} DEATHS    {score} SCORE    +{xp} XP"),
        format!(
            "  SHOTS {}   HS {}   BUYS {}   ROUND {wave}   TIME {time}",
            stat(shots),
            stat(heads),
            stat(buys)
        ),
    ]);
    if let Some([dealt, taken, downs, revives, heals, restored, cleared]) =
        super::super::journal::combat_detail(player.or(bot).unwrap_or_default())?
    {
        lines.push(format!(
            "  DMG {:.0}/{:.0}   DOWNS {downs}   REVIVES {revives}",
            dealt as f64 / 100.,
            taken as f64 / 100.
        ));
        lines.push(format!(
            "  HEALS {heals}   HP RESTORED {:.0}   WAVES CLEARED {cleared}",
            restored as f64 / 100.
        ));
    }
    if stat(balance) != "-" {
        lines.push(format!("  POINTS LEFT {}", stat(balance)));
    }
    Ok(Some(lines))
}
// The newest 50 summaries are a first page, not a permanent history cutoff.
// Don't hold roster references between UI events or reread completed journals.
pub(super) struct History {
    id: usize,
    record: usize,
    bot: Option<String>,
    dirs: Vec<std::path::PathBuf>,
    base: Option<std::path::PathBuf>,
    imported: Vec<serde_json::Value>,
}

impl History {
    fn open(root: &Path, id: usize, roster: &Roster) -> io::Result<Self> {
        let mut dirs = vec![];
        for item in fs::read_dir(root)? {
            let item = item?;
            if item.file_type()?.is_dir() && item.file_name().to_string_lossy().starts_with("run-")
            {
                dirs.push(item.path());
            }
        }
        dirs.sort_by_cached_key(|dir| started(dir));
        let bot = (id >= roster.humans())
            .then(|| format!("{} [Bot]", records::BOT[id - roster.humans()]));
        let path = root.join("base.dhlsave");
        let has_base = (!roster[id].name.is_empty() || bot.is_some()) && path.try_exists()?;
        Ok(Self {
            id,
            record: roster.record_id(id),
            bot,
            dirs,
            base: has_base.then_some(path),
            imported: vec![],
        })
    }

    fn read_imported(&mut self, path: &Path) -> io::Result<()> {
        let mut doc: serde_json::Value = {
            let raw = import::bytes(path)?;
            serde_json::from_slice(raw.strip_prefix(&[239, 187, 191]).unwrap_or(&raw))?
        };
        let mut owners = import::Owners::new(doc["Profiles"].as_array().ok_or_else(invalid)?);
        if let Some(bot) = &self.bot {
            owners.add_bot(bot, self.id);
        }
        let runs = doc
            .get_mut("World")
            .and_then(|w| w.get_mut("runs"))
            .and_then(|v| v.as_array_mut())
            .ok_or_else(invalid)?;
        let mut seen = std::collections::HashSet::new();
        for mut run in runs.drain(..) {
            if owners.slot(&run) != Some(self.id)
                || (date(&run).is_none() && !import::credited(&run))
            {
                continue;
            }
            // The owner was resolved above. Use the same first credited
            // receipt as the leaderboard. Anonymous old matches are distinct.
            if import::credited(&run)
                && let Some(key) = run["runId"].as_str().filter(|s| !s.is_empty())
                && !seen.insert(key.to_owned())
            {
                continue;
            }
            if let Some(shots) = run["shotEvents"].as_array().map(Vec::len) {
                run["shotEventsLogged"] = shots.into();
            }
            // Retain only summary fields. Especially don't pin per-shot event
            // lists or the complete all-profile economy while scrolling.
            let mobile = run["portable"].is_array();
            // Pre-existing portable imports kept the balance only in the row.
            if mobile && run["points"].is_null() {
                run["points"] = run["portable"][7].clone();
            }
            // Older previews guessed Free for All for a missing mobile rule.
            if mobile && run["portable"][3] == 2 && run["portable"][10].is_null() {
                run["gameMode"] = "deathmatch".into();
            }
            if let Some(buys) = import::wall_buys(&run) {
                run["buys"] = buys.into();
            }
            run.as_object_mut()
                .ok_or_else(invalid)?
                .retain(|_, v| !v.is_array() && !v.is_object());
            run["mobileSummary"] = mobile.into();
            self.imported.push(run);
        }
        // Android's SQLite export has no ORDER BY. append() pops the newest
        // first, leaving undated rows at the end in reverse insertion order.
        self.imported
            .sort_by_cached_key(|run| date(run).and_then(|s| farm::instant(s).ok()));
        Ok(())
    }

    pub(super) fn append(&mut self, lines: &mut Vec<String>) -> io::Result<bool> {
        let first = lines.len();
        let mut count = 0;
        while count < LIMIT {
            if let Some(dir) = self.dirs.pop() {
                if let Some(entry) = summary(&dir, self.record)? {
                    lines.extend(entry);
                    count += 1;
                }
                continue;
            }
            if let Some(path) = self.base.take() {
                self.read_imported(&path)?;
            }
            let Some(run) = self.imported.pop() else {
                break;
            };
            imported_summary(&run, lines);
            count += 1;
        }
        for line in &mut lines[first..] {
            *line = line.chars().filter(|c| !c.is_control()).take(76).collect();
        }
        Ok(!self.dirs.is_empty() || self.base.is_some() || !self.imported.is_empty())
    }
}

fn date(run: &serde_json::Value) -> Option<&str> {
    run["finishedAt"]
        .as_str()
        .filter(|s| !s.is_empty() && *s != "1970-01-01T00:00:00.000Z")
}

fn imported_summary(run: &serde_json::Value, lines: &mut Vec<String>) {
    let date = date(run);
    let s = |k: &str| run[k].as_str().unwrap_or("-");
    let n = |k: &str| {
        run[k]
            .as_i64()
            .map(|x| x.to_string())
            .unwrap_or_else(|| "-".into())
    };
    let shots = n("shotEventsLogged");
    let team = match run["team"].as_i64() {
        Some(0) => " / RED",
        Some(1) => " / BLUE",
        _ => "",
    };
    heading(
        lines,
        &date
            .unwrap_or("Date not recorded")
            .chars()
            .take(19)
            .collect::<String>(),
        s("mapId"),
        s("gameMode"),
        if import::credited(run) {
            s("matchOutcome")
        } else {
            "NOT CREDITED"
        },
        team,
    );
    lines.push(format!(
        "  {} KILLS    {} DEATHS    {} SCORE    {} XP",
        n("kills"),
        n("deaths"),
        n("score"),
        n("xp")
    ));
    let time = duration(
        run["durationSeconds"]
            .as_f64()
            .filter(|&s| s >= 0.)
            .map(|s| s as u64),
    );
    let damage = |key: &str| {
        run[key].as_f64().map_or_else(
            || "-".to_string(),
            |v| format!("{:.0}", v.round_ties_even()),
        )
    };
    lines.push(format!(
        "  SHOTS {shots}   HS {}   DOWNS {}   ROUND {}   TIME {time}",
        n("headshots"),
        n("downs"),
        n("wave")
    ));
    lines.push(format!(
        "  DMG {}/{}   REVIVES {}   HEALS {}   /   {}",
        damage("damageDealt"),
        damage("damageTaken"),
        n("revives"),
        n("heals"),
        if run["mobileSummary"] == true {
            "PORTABLE"
        } else {
            "WINDOWS"
        }
    ));
    if !run["healAmount"].is_null() || !run["wavesSurvived"].is_null() {
        lines.push(format!(
            "  HP RESTORED {}   WAVES CLEARED {}",
            damage("healAmount"),
            n("wavesSurvived")
        ));
    }
    if run["points"].is_i64() || run["buys"].is_i64() {
        lines.push(format!(
            "  POINTS LEFT {}   BUYS {}",
            n("points"),
            n("buys")
        ));
    }
}
pub(super) fn history(
    root: &Path,
    id: usize,
    roster: &Roster,
) -> io::Result<(Vec<String>, Option<History>)> {
    let mut reader = History::open(root, id, roster)?;
    let mut lines = vec![roster[id].label(id)];
    let more = reader.append(&mut lines)?;
    if lines.len() == 1 {
        lines.push("No recorded matches".into());
    }
    Ok((lines, more.then_some(reader)))
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn history_headings_keep_full_rulesets_and_team_results() {
        let mut lines = vec![];
        let date = "2026-12-20 20:05 UTC";
        heading(&mut lines, date, "dry_dock", "deathmatch", "Won", "");
        assert!(lines[0].contains("dry dock / DEATHMATCH"));
        heading(
            &mut lines,
            date,
            "alpine_switch",
            "search",
            "Defused the bomb",
            " / BLUE",
        );
        assert!(lines[1].ends_with("alpine switch / SEARCH AND DESTROY"));
        assert_eq!(lines[2], "  Defused the bomb / BLUE");
        assert!(lines.iter().all(|s| s.chars().count() <= 76));
    }
    #[test]
    fn matches_use_saved_seats_not_current_ones() {
        let dir = std::env::temp_dir()
            .join(format!(
                "history-seat-test-{}-{}",
                std::process::id(),
                std::time::SystemTime::now()
                    .duration_since(std::time::UNIX_EPOCH)
                    .unwrap()
                    .as_nanos()
            ))
            .join("run-1797796800000000000-0");
        fs::create_dir_all(&dir).unwrap();
        fs::write(
            dir.join("results.tsv"),
            "DeathHandLite.Rust.1\t2\n2\t50\t1\t0\t100\t1\n0\t10\t0\t1\t20\t0\nend\n",
        )
        .unwrap();
        fs::write(dir.join("actions.tsv"),format!("#DeathHandLite.Match.1\tbunker\tdm\t2\t0\n{}#player\t0\t32\t1\t0\t100\t100\t50\n#player\t1\t5\t0\t1\t20\t20\t10\n#end\t1\tleft\n","0\t0\t1\tshot\tSMG\n".repeat(400))).unwrap();
        let p1 = summary(&dir, 2).unwrap().unwrap();
        assert!(p1[0].contains("bunker / FREE FOR ALL"));
        assert!(p1[0].contains("2026-12-20") && p1[2].contains("SHOTS 32 "));
        assert!(p1.iter().any(|s| s.contains("POINTS LEFT 100")));
        let p2 = summary(&dir, 0).unwrap().unwrap();
        assert!(p2[1].contains("20 SCORE") && p2[2].contains("SHOTS 5 "));
        assert!(p2[2].contains("HS -") && p2[2].contains("TIME -"));
        assert!(summary(&dir, 1).unwrap().is_none());
        fs::write(dir.join("actions.tsv"),"#DeathHandLite.Match.1\tbunker\tdm\t2\t0\n#player\t0\t32\t1\t0\t100\t100\t50\t1\t2\n#player\t1\t5\t0\t1\t20\t0\t10\t0\t3\n#end\t1\tleft\t125\t1797797100000\n").unwrap();
        let p2 = summary(&dir, 0).unwrap().unwrap();
        assert!(p2[0].contains("2026-12-20 20:05 UTC"));
        assert!(p2.iter().any(|s| s.trim() == "POINTS LEFT 0"));
        assert!(p2[2].contains("HS 0   BUYS 3") && p2[2].contains("TIME 2:05"));
    }

    #[test]
    fn weekly_cutoff_ignores_undated_future_duplicate_and_uncredited_results() {
        let root = std::env::temp_dir().join(format!(
            "week-{}-{}",
            std::process::id(),
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap()
                .as_nanos()
        ));
        fs::create_dir(&root).unwrap();
        let now = farm::instant("2026-12-21T00:00:00Z").unwrap();
        let row = |key: &str, utc: &str, ok: bool| serde_json::json!({"profileId":"p2","status":"finished","rewardCredited":ok,"runId":key,"finishedAt":utc,"kills":4,"score":311});
        let mut valid = row("a", "2026-12-14T00:00:00Z", true);
        valid["wave"] = 7.into();
        let mut undated = row("d", "", true);
        undated["wave"] = 23.into();
        let mut uncredited = row("c", "2026-12-21T00:00:00Z", false);
        uncredited["wave"] = 99.into();
        let doc = serde_json::json!({"Profiles":[{"Id":"p1","Name":"One"},{"Id":"p2","Name":"Two"}],"World":{"runs":[valid,valid,
            row("b","2026-12-13T23:59:59.999Z",true),uncredited,undated,row("e","2026-12-22T00:00:00Z",true)]}});
        fs::write(root.join("base.dhlsave"), doc.to_string()).unwrap();
        let dir = root.join("run-1-1");
        fs::create_dir(&dir).unwrap();
        fs::write(
            dir.join("results.tsv"),
            "DeathHandLite.Rust.1\t2\n1\t5\t2\t3\t20\t0\n4\t5\t1\t3\t10\t0\nend\n",
        )
        .unwrap();
        fs::write(
            dir.join("actions.tsv"),
            format!("#end\t3\tfinished\t10\t{now}\n"),
        )
        .unwrap();
        let mut roster = Roster::default();
        roster.create(&root, "FIVE").unwrap();
        let ranks = rankings(&root, &roster, now).unwrap();
        let totals = ranks.week;
        assert_eq!((ranks.waves[1], totals[1].wave), (23, 7));
        roster[1].prior_wave = 28;
        let legacy = rankings(&root, &roster, now).unwrap();
        assert_eq!((legacy.waves[1], legacy.week[1].wave), (28, 7));
        assert_eq!((ranks.waves[4], ranks.waves[5], totals[5].wave), (0, 3, 3));
        assert_eq!(
            (
                totals[1].games,
                totals[1].kills,
                totals[1].score,
                totals[1].best
            ),
            (2, 6, 331, 311)
        );
        assert_eq!(
            (totals[0].games, totals[4].games, totals[5].kills),
            (0, 0, 1)
        );
    }

    #[test]
    fn imported_history_orders_by_utc_without_hiding_other_seats_or_undated_runs() {
        let root = std::env::temp_dir().join(format!(
            "history-order-{}-{}",
            std::process::id(),
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap()
                .as_nanos()
        ));
        fs::create_dir(&root).unwrap();
        let doc = serde_json::json!({"Profiles":[{"Id":"a","Name":"Ada"},{"Id":"b","Name":"Ben"}],"World":{"runs":[
            {"profileId":"b","runId":"same","mapId":"P2","status":"finished","finishedAt":"2026-12-21T00:00:00Z"},
            {"profileId":"a","runId":"same","mapId":"NEW","status":"finished","finishedAt":"2026-12-21T00:00:00.101Z"},
            {"profileId":"a","runId":"same","mapId":"NEW","status":"finished","finishedAt":"2026-12-21T00:00:00.101Z"},
            {"profileId":"a","runId":"prior","mapId":"OLD","status":"finished","finishedAt":"2026-12-21T00:00:00.100Z"},
            {"profileId":"a","mapId":"UNDATED1","status":"finished"},
            {"profileId":"a","mapId":"UNDATED2","status":"finished"}
        ]}});
        fs::write(root.join("base.dhlsave"), doc.to_string()).unwrap();
        let mut roster = Roster::default();
        roster[0].name = "Ada".into();
        roster[1].name = "Ben".into();
        let headings = |id| {
            history(&root, id, &roster)
                .unwrap()
                .0
                .into_iter()
                .filter(|s| s.starts_with("# "))
                .collect::<Vec<_>>()
        };
        let first = headings(0);
        assert_eq!(first.len(), 4);
        assert!(first[0].contains("NEW") && first[1].contains("OLD"));
        assert!(first[2..].iter().all(|s| s.contains("UNDATED")));
        let other = headings(1);
        assert_eq!(other.len(), 1);
        assert!(other[0].contains("P2"));
    }
    #[test]
    fn windows_run_details_keep_missing_values_and_count_matches_not_rows() {
        let dir = std::env::temp_dir().join(format!(
            "legacy-history-{}-{}",
            std::process::id(),
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap()
                .as_nanos()
        ));
        fs::create_dir(&dir).unwrap();
        let mut roster = Roster::default();
        roster[0].name = "Example".into();
        let run = serde_json::json!({"profileId":"1","status":"finished","finishedAt":"2026-12-21T00:05:00Z",
            "headshots":5,"downs":2,"durationSeconds":122.93,"damageDealt":43.75,"damageTaken":12.5,"revives":1,
            "wallBuysPurchased":{"Rifle":1,"Rifle ammo":2}});
        let doc = serde_json::json!({"Profiles":[{"Id":"1","Name":"Example"}],"World":{"runs":vec![run;51]}});
        fs::write(dir.join("base.dhlsave"), doc.to_string()).unwrap();
        let (mut lines, more) = history(&dir, 0, &roster).unwrap();
        assert_eq!(lines.iter().filter(|s| s.starts_with("# ")).count(), 50);
        let mut more = more.unwrap();
        assert!(!more.append(&mut lines).unwrap());
        assert_eq!(lines.iter().filter(|s| s.starts_with("# ")).count(), 51);
        assert!(!more.append(&mut lines).unwrap());
        assert_eq!(lines.iter().filter(|s| s.starts_with("# ")).count(), 51);
        assert!(lines[3].contains("HS 5   DOWNS 2") && lines[3].contains("TIME 2:02"));
        assert!(lines[4].contains("DMG 44/12   REVIVES 1   HEALS -"));
        assert!(lines[5].contains("POINTS LEFT -   BUYS 3"));
        let mut history_doc = doc;
        for run in history_doc["World"]["runs"].as_array_mut().unwrap() {
            run["finishedAt"] = serde_json::Value::Null;
            run["gameMode"] = "dm".into();
            run["portable"] = serde_json::json!(["id", 1, 0, 2, 1, 2, 100, 45, 1, 0]);
            run["buys"] = 0.into();
        }
        fs::write(dir.join("base.dhlsave"), history_doc.to_string()).unwrap();
        let (lines, _) = history(&dir, 0, &roster).unwrap();
        assert!(lines[1].contains("Date not recorded"));
        assert!(lines[1].contains("DEATHMATCH") && !lines[1].contains("FREE FOR ALL"));
        assert!(lines[3].contains("SHOTS -"));
        assert!(lines[5].contains("POINTS LEFT 45   BUYS 0"));
    }
}
