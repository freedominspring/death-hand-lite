//! Keep the checked file open until the picker is dismissed. The index contains
//! offsets only: previews never unpack another player's journal to disk.
use super::super::import;
use super::*;
use std::{
    io::{BufRead, BufReader, BufWriter, SeekFrom},
    os::windows::fs::OpenOptionsExt,
};

pub struct Backup {
    portable: Option<import::Preview>,
    file: File,
    index: Index,
    roster: records::Roster,
    pub people: Vec<(String, i32)>,
}
fn entry(file: &mut File, index: &Index, name: &str) -> io::Result<Option<Vec<u8>>> {
    let Some(&(offset, len)) = index.get(name) else {
        return Ok(None);
    };
    let limit = if name.starts_with("operator-") || name.starts_with("trade-") {
        1024
    } else {
        64 * 1024 * 1024
    };
    if len > limit {
        return Err(bad());
    }
    file.seek(SeekFrom::Start(offset))?;
    let mut bytes = vec![0; len as usize];
    file.read_exact(&mut bytes)?;
    Ok(Some(bytes))
}
fn store(path: &Path, data: &[u8]) -> io::Result<()> {
    let mut out = File::create_new(path)?;
    out.write_all(data)?;
    out.sync_all()
}
impl Backup {
    pub fn open(path: &Path) -> io::Result<Self> {
        let mut file = File::options().read(true).share_mode(1).open(path)?;
        let index = scan(&mut file, None)?;
        if index.contains_key(PORTABLE) {
            let preview = import::Preview::from_data(converted(&mut file, &index)?)?;
            return Ok(Self {
                file,
                index,
                roster: Default::default(),
                people: preview.people.clone(),
                portable: Some(preview),
            });
        }
        let mut roster = entry(&mut file, &index, "base.dhlsave")?
            .as_deref()
            .map(import::parse)
            .transpose()?
            .unwrap_or_default();
        for key in index.keys() {
            if let Some(id) = records::identity_file(key) {
                roster.load_identity(id, &entry(&mut file, &index, key)?.ok_or_else(bad)?)?;
            } else if let Some((run, part)) = key.split_once('/') {
                if !index.contains_key(&format!("{run}/actions.tsv"))
                    || !index.contains_key(&format!("{run}/results.tsv"))
                {
                    return Err(bad());
                }
                if part == "results.tsv" {
                    let data = entry(&mut file, &index, key)?.ok_or_else(bad)?;
                    records::sum(&mut roster, std::str::from_utf8(&data).map_err(|_| bad())?)?;
                }
            }
        }
        roster.resolve_placeholders();
        let people = (0..roster.humans())
            .map(|id| (roster[id].label(id), roster[id].xp))
            .collect();
        Ok(Self {
            portable: None,
            file,
            index,
            roster,
            people,
        })
    }
    pub fn save(&mut self, parent: &Path, flags: Option<&[bool]>) -> io::Result<()> {
        if let Some(preview) = &self.portable {
            return preview.save(parent, flags);
        }
        let Some(flags) = flags else {
            return restore_file(self.file.try_clone()?, parent);
        };
        if flags.len() != self.roster.humans() || !flags.contains(&true) {
            return Err(bad());
        }
        let ids: Vec<_> = (0..flags.len()).filter(|&i| flags[i]).collect();
        let target = parent.join("LiteRust-v1");
        fresh(&target)?;
        let stage = parent.join(unique());
        let mut get = |name: &str| entry(&mut self.file, &self.index, name);
        let base = get("base.dhlsave")?;
        let mut farm = farm::Farm::from_base(
            &stage,
            &self.roster,
            base.as_deref(),
            get("points.json")?.as_deref(),
        )?;
        let options = match get("preferences.json")? {
            Some(bytes) => Options::settings_with_base(&bytes, || Ok(base.as_deref()))?,
            None => base
                .as_deref()
                .map(Options::legacy)
                .transpose()?
                .unwrap_or_default(),
        };
        for key in self.index.keys().filter(|k| k.starts_with("trade-")) {
            if key != &format!("trade-{:020}.json", farm.trades + 1) {
                return Err(bad());
            }
            farm.replay(&get(key)?.ok_or_else(bad)?)?;
        }
        fs::create_dir_all(parent)?;
        fs::create_dir(&stage)?;
        if let Some(bytes) = base {
            let doc: serde_json::Value =
                serde_json::from_slice(bytes.strip_prefix(&[239, 187, 191]).unwrap_or(&bytes))?;
            // Empty Rust-only slots follow any imported Windows profiles.
            let keys: Vec<_> = ids
                .iter()
                .filter_map(|&id| doc["Profiles"][id]["Id"].as_str())
                .collect();
            if !keys.is_empty() {
                store(&stage.join("base.dhlsave"), &import::subset(&bytes, &keys)?)?;
            }
        }
        for (slot, &old) in ids.iter().enumerate() {
            store(
                &stage.join(format!("operator-{slot:03}.json")),
                &self.roster[old].identity(slot)?,
            )?;
        }
        let target_roster = records::read(&stage)?;
        let record_ids: Vec<_> = ids
            .iter()
            .enumerate()
            .map(|(slot, &old)| (self.roster.record_id(old), target_roster.record_id(slot)))
            .collect();
        for key in self.index.keys() {
            if let Some(run) = key.strip_suffix("/results.tsv") {
                let data = entry(&mut self.file, &self.index, key)?.ok_or_else(bad)?;
                let (offset, len) = self.index[&format!("{run}/actions.tsv")];
                self.file.seek(SeekFrom::Start(offset))?;
                copy_run(
                    &stage.join(run),
                    &record_ids,
                    std::str::from_utf8(&data).map_err(|_| bad())?,
                    (&mut self.file).take(len),
                )?;
            }
        }
        options.save_subset(&stage, &ids)?;
        let copy = records::read(&stage)?;
        let clean = farm::Farm::load(&stage, &copy)?;
        let mut balances = vec![];
        for (slot, &old) in ids.iter().enumerate() {
            if !self.roster[old].same_saved_data(&copy[slot]) {
                return Err(bad());
            }
            let wallet = &farm.state.wallets[old];
            let spent = clean.state.wallets[slot]
                .points
                .checked_sub(wallet.points)
                .filter(|&v| v >= 0)
                .ok_or_else(bad)?;
            balances.push((spent, wallet.crew, wallet.earned));
        }
        store(&stage.join("points.json"), &serde_json::to_vec(&balances)?)?;
        validate(&stage)?;
        publish(&stage, &target)
    }
}

// Results store persistent profile IDs, whereas journal events refer to that
// match's seat order. They need separate mappings when P2 becomes P1.
fn copy_run(
    dir: &Path,
    ids: &[(usize, usize)],
    results: &str,
    actions: impl Read,
) -> io::Result<()> {
    let mut seats = vec![];
    let mut kept = vec![];
    for row in results.lines().skip(1).take_while(|&s| s != "end") {
        let (id, tail) = row.split_once('\t').ok_or_else(bad)?;
        let old = id.parse::<usize>().map_err(|_| bad())?;
        seats.push(ids.iter().find(|(v, _)| *v == old).map(|(_, slot)| {
            kept.push(format!("{slot}\t{tail}"));
            kept.len() - 1
        }));
    }
    if kept.is_empty() {
        return Ok(());
    }
    fs::create_dir(dir)?;
    store(
        &dir.join("results.tsv"),
        format!(
            "DeathHandLite.Rust.1\t{}\n{}\nend\n",
            kept.len(),
            kept.join("\n")
        )
        .as_bytes(),
    )?;
    let mut out = BufWriter::new(File::create_new(dir.join("actions.tsv"))?);
    let mut lines = BufReader::new(actions).lines();
    let first = lines.next().ok_or_else(bad)??;
    let parts = first.split('\t').collect::<Vec<_>>();
    let ["#DeathHandLite.Match.1", map, mode, players, _] = parts.as_slice() else {
        return Err(bad());
    };
    let players = players.parse::<usize>().map_err(|_| bad())?;
    if !(1..=2).contains(&players)
        || seats
            .get(players..)
            .is_none_or(|tail| tail.iter().any(Option::is_some))
    {
        return Err(bad());
    }
    writeln!(
        out,
        "#DeathHandLite.Match.1\t{map}\t{mode}\t{}\t0",
        kept.len()
    )?;
    let mut ended = false;
    for line in lines {
        let line = line?;
        if ended {
            return Err(bad());
        }
        if line.starts_with("#end\t") {
            writeln!(out, "{line}")?;
            ended = true;
        } else if !line.starts_with("#bot\t") {
            let (prefix, row) = line
                .strip_prefix("#player\t")
                .map_or(("", line.as_str()), |s| ("#player\t", s));
            let (key, detail) = row.split_once('\t').ok_or_else(bad)?;
            let seat = key.parse::<usize>().map_err(|_| bad())?;
            if let Some(index) = seats.get(seat).ok_or_else(bad)? {
                // Earlier journals encode side in the original seat order.
                // Preserve it before a Blue-only import renumbers seat 1 to 0.
                if !prefix.is_empty() && matches!(*mode, "team" | "search" | "hardpoint") {
                    let mut fields: Vec<_> = detail.split('\t').collect();
                    if fields.len() < 6 {
                        return Err(bad());
                    }
                    if fields.len() < 10 {
                        fields.resize(9, "-");
                        fields.push(if seat % 2 == 0 { "0" } else { "1" });
                    }
                    writeln!(out, "{prefix}{index}\t{}", fields.join("\t"))?;
                } else {
                    writeln!(out, "{prefix}{index}\t{detail}")?;
                }
            }
        }
    }
    if !ended {
        return Err(bad());
    }
    out.flush()?;
    out.get_ref().sync_all()
}
