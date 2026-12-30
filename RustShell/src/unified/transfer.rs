//! One private, self-contained Rust career file. No paths from a transfer are
//! used until they match an exact known filename. SHA-256 detects damage, not
//! authorship. Originals are never overwritten, including on a failed retry.
use super::{farm, lobby::Options, records};
use std::io::Seek;
mod selection;
pub(super) use selection::Backup;
use std::{
    fs::{self, File},
    io::{self, Read, Write},
    path::Path,
    ptr::{null, null_mut},
    time::{SystemTime, UNIX_EPOCH},
};
use windows_sys::Win32::Security::Cryptography::*;

const MAGIC: &[u8] = b"DeathHandLite.Windows.Rust.1\n";
const PORTABLE: &str = "portable.json";
pub(super) fn is_backup(path: &Path) -> io::Result<bool> {
    let mut head = [0; MAGIC.len()];
    let mut f = File::open(path)?;
    Ok(f.read_exact(&mut head).is_ok() && head == MAGIC)
}
fn bad() -> io::Error {
    io::Error::new(
        io::ErrorKind::InvalidData,
        "Incomplete or damaged Rust career; no save replaced",
    )
}
struct Digest(BCRYPT_ALG_HANDLE, BCRYPT_HASH_HANDLE);
impl Drop for Digest {
    fn drop(&mut self) {
        unsafe {
            if !self.1.is_null() {
                BCryptDestroyHash(self.1);
            }
            if !self.0.is_null() {
                BCryptCloseAlgorithmProvider(self.0, 0);
            }
        }
    }
}
impl Digest {
    fn start() -> io::Result<Self> {
        let mut d = Self(null_mut(), null_mut());
        unsafe {
            if BCryptOpenAlgorithmProvider(&mut d.0, BCRYPT_SHA256_ALGORITHM, null(), 0) < 0
                || BCryptCreateHash(d.0, &mut d.1, null_mut(), 0, null(), 0, 0) < 0
            {
                return Err(bad());
            }
        }
        Ok(d)
    }
    fn add(&self, b: &[u8]) -> io::Result<()> {
        if unsafe { BCryptHashData(self.1, b.as_ptr(), b.len() as u32, 0) } < 0 {
            Err(bad())
        } else {
            Ok(())
        }
    }
    fn finish(self) -> io::Result<[u8; 32]> {
        let mut b = [0; 32];
        if unsafe { BCryptFinishHash(self.1, b.as_mut_ptr(), 32, 0) } < 0 {
            return Err(bad());
        }
        Ok(b)
    }
}
fn copy_section(
    input: &mut File,
    out: &mut impl Write,
    digest: &Digest,
    mut bytes: u64,
) -> io::Result<()> {
    let mut buf = [0; 32768];
    while bytes > 0 {
        let n = bytes.min(buf.len() as u64) as usize;
        input.read_exact(&mut buf[..n])?;
        digest.add(&buf[..n])?;
        out.write_all(&buf[..n])?;
        bytes -= n as u64;
    }
    Ok(())
}
fn digits(s: &str) -> bool {
    !s.is_empty() && s.bytes().all(|v| v.is_ascii_digit())
}
fn run(s: &str) -> bool {
    s.strip_prefix("run-")
        .and_then(|s| s.split_once('-'))
        .is_some_and(|(stamp, pid)| digits(stamp) && digits(pid))
}
fn allowed(s: &str) -> bool {
    matches!(s, "base.dhlsave" | "preferences.json" | "points.json")
        || records::identity_file(s).is_some()
        || s.strip_prefix("trade-")
            .and_then(|s| s.strip_suffix(".json"))
            .is_some_and(|s| s.len() == 20 && digits(s))
        || s.split_once('/')
            .is_some_and(|(dir, name)| run(dir) && matches!(name, "results.tsv" | "actions.tsv"))
}
fn list(dir: &Path) -> io::Result<Vec<String>> {
    let mut members = vec![];
    for f in fs::read_dir(dir)? {
        let entry = f?;
        let name = entry.file_name().into_string().map_err(|_| bad())?;
        if name == ".career.lock" || name.starts_with(".options-") || name.starts_with(".pending-")
        {
            continue;
        }
        if entry.file_type()?.is_dir() && run(&name) {
            if fs::read_dir(entry.path())?.count() != 2 {
                return Err(bad());
            }
            for part in ["actions.tsv", "results.tsv"] {
                if !entry.path().join(part).symlink_metadata()?.is_file() {
                    return Err(bad());
                }
                members.push(format!("{name}/{part}"));
            }
        } else if entry.file_type()?.is_file() && allowed(&name) {
            members.push(name);
        } else {
            return Err(io::Error::other(
                "Unrecognized career files. Original folder unchanged.",
            ));
        }
    }
    members.sort();
    if members.is_empty() {
        return Err(io::Error::other("Nothing saved yet"));
    }
    Ok(members)
}
pub(super) fn validate(dir: &Path) -> io::Result<()> {
    let profiles = records::read(dir)?;
    if Options::load(dir)?
        .owners
        .iter()
        .any(|&id| id >= profiles.humans())
    {
        return Err(bad());
    }
    farm::Farm::load(dir, &profiles)?;
    Ok(())
}
fn unique() -> String {
    format!(
        ".transfer-{}-{}",
        std::process::id(),
        SystemTime::now()
            .duration_since(UNIX_EPOCH)
            .unwrap_or_default()
            .as_nanos()
    )
}
fn fresh(path: &Path) -> io::Result<()> {
    if path.try_exists()? {
        return Err(io::Error::new(
            io::ErrorKind::AlreadyExists,
            "Choose a fresh destination; existing saves cannot be replaced",
        ));
    }
    Ok(())
}
pub fn export(parent: &Path, target: &Path) -> io::Result<()> {
    let dir = parent.join("LiteRust-v1");
    if !dir.is_dir() {
        return Err(bad());
    }
    let _guard = farm::lock(&dir)?;
    export_locked(&dir, target)
}
pub(super) fn export_locked(dir: &Path, target: &Path) -> io::Result<()> {
    fresh(target)?;
    let parent = target.parent().ok_or_else(bad)?;
    let parent = if parent.as_os_str().is_empty() { Path::new(".") } else { parent };
    if parent.canonicalize()?.starts_with(dir.canonicalize()?) {
        return Err(io::Error::other("Export outside the career folder"));
    }
    let files = list(dir)?;
    validate(dir)?;
    // Never drop Android compatibility because a filename was changed.
    // Native members stay lossless for Windows and are still read first.
    let mobile = super::portable::encode(dir, &files)?;
    let stage = parent.join(unique());
    let mut out = File::create_new(&stage)?;
    let digest = Digest::start()?;
    out.write_all(MAGIC)?;
    for member in files {
        let mut input = File::open(dir.join(&member))?;
        let len = input.metadata()?.len();
        let size = u8::try_from(member.len()).map_err(|_| bad())?;
        for bytes in [&[size][..], member.as_bytes(), &len.to_le_bytes()] {
            digest.add(bytes)?;
            out.write_all(bytes)?;
        }
        copy_section(&mut input, &mut out, &digest, len)?;
        if input.read(&mut [0])? != 0 {
            return Err(bad());
        }
    }
    for bytes in [
        &[PORTABLE.len() as u8][..],
        PORTABLE.as_bytes(),
        &(mobile.len() as u64).to_le_bytes(),
        &mobile,
    ] {
        digest.add(bytes)?;
        out.write_all(bytes)?;
    }
    out.write_all(&[0])?;
    out.write_all(&digest.finish()?)?;
    out.sync_all()?;
    drop(out);
    publish(&stage, target)
}
// Windows std::fs::rename can replace another file. MoveFileW has no replace
// flag, so even a racing save/export never replaces the other file.
pub(super) fn publish(stage: &Path, target: &Path) -> io::Result<()> {
    use std::os::windows::ffi::OsStrExt;
    #[link(name = "kernel32")]
    unsafe extern "system" {
        fn MoveFileW(existing: *const u16, new: *const u16) -> i32;
    }
    let wide = |p: &Path| p.as_os_str().encode_wide().chain([0]).collect::<Vec<_>>();
    if unsafe { MoveFileW(wide(stage).as_ptr(), wide(target).as_ptr()) } == 0 {
        Err(io::Error::last_os_error())
    } else {
        Ok(())
    }
}
pub fn restore(source: &Path, parent: &Path) -> io::Result<()> {
    restore_file(File::open(source)?, parent)
}
pub(super) fn restore_file(mut input: File, parent: &Path) -> io::Result<()> {
    let dir = parent.join("LiteRust-v1");
    fresh(&dir)?;
    fs::create_dir_all(parent)?;
    let stage = parent.join(unique());
    fs::create_dir(&stage)?;
    let members = scan(&mut input, Some(&stage))?;
    if members.contains_key(PORTABLE) {
        let data = converted(&mut input, &members)?;
        fs::remove_dir(&stage)?;
        return super::import::install(&data, parent);
    }
    if list(&stage)?.into_iter().ne(members.into_keys()) {
        return Err(bad());
    }
    validate(&stage)?;
    publish(&stage, &dir)
}
type Index = std::collections::BTreeMap<String, (u64, u64)>;
fn converted(input: &mut File, members: &Index) -> io::Result<Vec<u8>> {
    let (offset, len) = members[PORTABLE];
    input.seek(io::SeekFrom::Start(offset))?;
    let mut payload = vec![0; len as usize];
    input.read_exact(&mut payload)?;
    super::portable::decode(&payload)
}
// Preview and full restore share exactly one format and checksum reader.
fn scan(input: &mut File, stage: Option<&Path>) -> io::Result<Index> {
    input.rewind()?;
    let size = input.metadata()?.len();
    let mut head = [0; MAGIC.len()];
    input.read_exact(&mut head)?;
    if head != MAGIC {
        return Err(bad());
    }
    let digest = Digest::start()?;
    let mut members = std::collections::BTreeMap::<String, (u64, u64)>::new();
    let mut remaining = size.checked_sub(MAGIC.len() as u64 + 33).ok_or_else(bad)?;
    let mut portable = None;
    loop {
        let mut n = [0];
        input.read_exact(&mut n)?;
        if n == [0] {
            break;
        }
        let mut name = vec![0; n[0] as usize];
        input.read_exact(&mut name)?;
        let mut length = [0; 8];
        input.read_exact(&mut length)?;
        digest.add(&n)?;
        digest.add(&name)?;
        digest.add(&length)?;
        let name = String::from_utf8(name).map_err(|_| bad())?;
        if portable.is_some()
            || (name != PORTABLE
                && (!allowed(&name) || members.last_key_value().is_some_and(|(s, _)| s >= &name)))
        {
            return Err(bad());
        }
        let len = u64::from_le_bytes(length);
        remaining = remaining
            .checked_sub(9 + name.len() as u64)
            .and_then(|v| v.checked_sub(len))
            .ok_or_else(bad)?;
        let offset = input.stream_position()?;
        // The shared snapshot is always last. Windows archives also carry
        // the lossless native journal. Never restore both and double-credit.
        if name == PORTABLE {
            if len == 0 || len > super::portable::LIMIT as u64 {
                return Err(bad());
            }
            portable = Some((offset, len));
            copy_section(input, &mut io::sink(), &digest, len)?;
            continue;
        }
        if let Some(stage) = stage {
            if let Some((run, _)) = name.split_once('/') {
                fs::create_dir_all(stage.join(run))?;
            }
            let mut dest = File::create_new(stage.join(&name))?;
            copy_section(input, &mut dest, &digest, len)?;
            dest.sync_all()?;
        } else {
            copy_section(input, &mut io::sink(), &digest, len)?;
        }
        members.insert(name, (offset, len));
    }
    let mut expected = [0; 32];
    input.read_exact(&mut expected)?;
    if remaining != 0 || input.read(&mut [0])? != 0 || digest.finish()? != expected {
        return Err(bad());
    }
    if members.is_empty() {
        members.insert(PORTABLE.into(), portable.ok_or_else(bad)?);
    }
    Ok(members)
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn legacy_native_archive_restores_before_portable_reexport() {
        let tmp = std::env::temp_dir().join(unique());
        let root = tmp.join("LiteRust-v1");
        Options::default().save_subset(&root, &[0]).unwrap();
        let prefs = fs::read(root.join("preferences.json")).unwrap();
        // This fixture uses the original desktop wire format, not the new writer.
        let name = b"preferences.json";
        let mut body = vec![name.len() as u8];
        body.extend(name);
        body.extend((prefs.len() as u64).to_le_bytes());
        body.extend(&prefs);
        let digest = Digest::start().unwrap();
        digest.add(&body).unwrap();
        let old = tmp.join("original.dhlrust");
        let bytes = [MAGIC, &body, &[0], &digest.finish().unwrap()].concat();
        fs::write(&old, &bytes).unwrap();
        let restored = tmp.join("restored");
        restore(&old, &restored).unwrap();
        assert_eq!(fs::read(restored.join("LiteRust-v1/preferences.json")).unwrap(), prefs);
        let new = tmp.join("next.dhlsave");
        export(&restored, &new).unwrap();
        assert!(fs::metadata(new).unwrap().len() > bytes.len() as u64);
        assert_eq!(fs::read(old).unwrap(), bytes);
    }

    #[test]
    fn extension_cannot_disable_portable_save() {
        let tmp = std::env::temp_dir().join(unique());
        let root = tmp.join("LiteRust-v1");
        Options::default().save_subset(&root, &[0, 1]).unwrap();
        for name in ["career.dhlrust", "latest", "desktop.DHLSAVE"] {
            let file = tmp.join(name);
            export(&tmp, &file).unwrap();
            let mut input = File::open(&file).unwrap();
            let members = scan(&mut input, None).unwrap();
            // Windows chooses the native journal. Android reads the next,
            // final member instead, without replaying both sets of records.
            assert_eq!(members.len(), 1);
            let (start, len) = members["preferences.json"];
            input.seek(io::SeekFrom::Start(start + len)).unwrap();
            let mut header = [0; 1 + PORTABLE.len() + 8];
            input.read_exact(&mut header).unwrap();
            assert_eq!(header[0] as usize, PORTABLE.len());
            assert_eq!(&header[1..=PORTABLE.len()], PORTABLE.as_bytes());
            let size = u64::from_le_bytes(header[1+PORTABLE.len()..].try_into().unwrap());
            let index = Index::from([(PORTABLE.into(), (input.stream_position().unwrap(),size))]);
            let data = converted(&mut input, &index).unwrap();
            assert_eq!(super::super::import::parse(&data).unwrap()[0].xp, 0);
        }
    }

    #[test]
    fn appending_players_keeps_bot_ids_across_full_and_selected_transfers() {
        let tmp = std::env::temp_dir().join(unique());
        let root = tmp.join("LiteRust-v1");
        let old = root.join("run-1-1");
        fs::create_dir_all(&old).unwrap();
        fs::write(old.join("actions.tsv"),b"#DeathHandLite.Match.1\tbunker\tdm\t1\t1\n#player\t0\t1\t0\t1\t20\t20\t11\n#bot\t1\t0\t1\t0\t0\n#end\t1\tfinished\n").unwrap();
        fs::write(
            old.join("results.tsv"),
            b"DeathHandLite.Rust.1\t2\n0\t11\t0\t1\t20\t0\n4\t12\t1\t0\t100\t0\nend\n",
        )
        .unwrap();
        let mut r = records::read(&root).unwrap();
        let bot = r[4].clone();
        let mut market = farm::Farm::load(&root, &r).unwrap();
        assert_eq!(market.new_profile(&mut r, "LARK").unwrap(), 4);
        assert!(market.new_profile(&mut r, "lark").is_err());
        assert!(market.new_profile(&mut r, "").is_err());
        assert_eq!(market.new_profile(&mut r, "NIGHT").unwrap(), 5);
        assert_eq!(market.state.wallets.len(), 6);
        assert_eq!(r.record_id(6), 4);
        assert_eq!(r.record_id(4), 15);
        assert_eq!(r[6], bot);
        let new = root.join("run-2-1");
        fs::create_dir(&new).unwrap();
        fs::write(new.join("actions.tsv"),b"#DeathHandLite.Match.1\tbunker\tdm\t1\t1\n0\t1\t1799999999999\tshot\tshotgun\t12\n#player\t0\t1\t0\t1\t3000\t20\t99\n#bot\t1\t0\t1\t0\t0\n#end\t1\tfinished\n").unwrap();
        fs::write(new.join("results.tsv"),b"DeathHandLite.Rust.1\t2\n15\t99\t0\t1\t3000\t2\tshotgun=99\n4\t45\t1\t0\t100\t0\nend\n").unwrap();
        let r = records::read(&root).unwrap();
        assert_eq!((r[4].xp, r[5].xp, r[6].xp), (99, 0, 57));
        let archive = tmp.join("people.dhlrust");
        export(&tmp, &archive).unwrap();
        let mut b = Backup::open(&archive).unwrap();
        let full = tmp.join("full");
        b.save(&full, None).unwrap();
        let all = records::read(&full.join("LiteRust-v1")).unwrap();
        assert_eq!(all[..], r[..]);
        let single = tmp.join("single");
        b.save(&single, Some(&[false, false, false, false, true, false]))
            .unwrap();
        let one = records::read(&single.join("LiteRust-v1")).unwrap();
        assert_eq!(one[0], r[4]);
        assert!(one[1..].iter().all(|p| p.games == 0));
        let many = tmp.join("many");
        b.save(&many, Some(&[true, true, true, true, true, false]))
            .unwrap();
        let five = records::read(&many.join("LiteRust-v1")).unwrap();
        assert_eq!(five[..5], r[..5]);
        assert!(five[5..].iter().all(|p| p.games == 0));
    }
    #[test]
    fn select_second_seat_twice_preserves_spending_utc_and_only_their_history() {
        let tmp = std::env::temp_dir().join(unique());
        let root = tmp.join("LiteRust-v1");
        let run = root.join("run-987-653");
        fs::create_dir_all(&run).unwrap();
        fs::write(run.join("actions.tsv"), b"#DeathHandLite.Match.1\tbunker\tdm\t2\t1\n0\t0\t1799999999998\tshot\tsmg\n1\t1\t1799999999999\tshot\tshotgun\t12\n#player\t0\t1\t1\t0\t20\t20\t11\n#player\t1\t1\t0\t1\t3000\t20\t99\n#bot\t2\t0\t1\t0\t0\n#end\t1\tfinished\n").unwrap();
        fs::write(run.join("results.tsv"),b"DeathHandLite.Rust.1\t3\n3\t11\t1\t0\t20\t0\n1\t99\t0\t1\t3000\t2\tshotgun=99\n4\t12\t2\t0\t100\t0\nend\n").unwrap();
        let original = records::read(&root).unwrap();
        let mut market = farm::Farm::load(&root, &original).unwrap();
        market.trade(1, farm::Action::Activate).unwrap();
        market.trade(1, farm::Action::Order(0)).unwrap();
        let mut source = tmp.clone();
        for (step, id) in [(1, 1), (2, 0)] {
            let archive = tmp.join(format!("transfer-{step}.dhlrust"));
            export(&source, &archive).unwrap();
            let mut b = Backup::open(&archive).unwrap();
            assert!(File::options().write(true).open(&archive).is_err());
            let dest = tmp.join(step.to_string());
            let mut flags = [false; 4];
            assert!(b.save(&dest, Some(&flags)).is_err());
            flags[id] = true;
            b.save(&dest, Some(&flags)).unwrap();
            assert!(b.save(&dest, Some(&flags)).is_err());
            let dir = dest.join("LiteRust-v1");
            let roster = records::read(&dir).unwrap();
            assert_eq!(roster[0], original[1]);
            assert!(roster[1..].iter().all(|p| p.games == 0));
            let market = farm::Farm::load(&dir, &roster).unwrap();
            assert_eq!(market.state.wallets[0].points, 500);
            assert!(market.state.wallets[0].crew);
            assert!(market.state.items.is_empty());
            assert_eq!(
                fs::read_to_string(dir.join("run-987-653/actions.tsv")).unwrap(),
                "#DeathHandLite.Match.1\tbunker\tdm\t1\t0\n0\t1\t1799999999999\tshot\tshotgun\t12\n#player\t0\t1\t0\t1\t3000\t20\t99\n#end\t1\tfinished\n"
            );
            source = dest;
        }
        assert_eq!(original[3].games, 1);
    }
    #[test]
    fn restore_preserves_runs_and_rejects_interruption_and_replacement() {
        let tmp = std::env::temp_dir().join(unique());
        let root = tmp.join("LiteRust-v1");
        let run = root.join("run-987-654");
        fs::create_dir_all(&run).unwrap();
        fs::write(run.join("actions.tsv"),b"#DeathHandLite.Match.1\tbunker\tdm\t1\t2\n0\t0\t1799999999999\tshot\n#end\t1\tfinished\n").unwrap();
        fs::write(
            run.join("results.tsv"),
            b"DeathHandLite.Rust.1\t1\n1\t99\t10\t2\t3000\t2\tbunker_shotgun=99\nend\n",
        )
        .unwrap();
        fs::write(root.join(".pending-test"), "not committed").unwrap();
        let mut before = farm::Farm::load(&root, &records::read(&root).unwrap()).unwrap();
        before.trade(1, farm::Action::Activate).unwrap();
        before.trade(1, farm::Action::Order(0)).unwrap();
        let backup = tmp.join("career.dhlrust");
        export(&tmp, &backup).unwrap();
        assert!(export(&tmp, &backup).is_err());
        assert!(restore(&backup, &tmp).is_err());
        let other = tmp.join("fresh");
        restore(&backup, &other).unwrap();
        let copy = other.join("LiteRust-v1");
        for file in list(&root).unwrap() {
            assert_eq!(
                fs::read(root.join(&file)).unwrap(),
                fs::read(copy.join(&file)).unwrap()
            );
        }
        assert!(!copy.join(".pending-test").exists());
        let players = records::read(&copy).unwrap();
        assert_eq!(players[1].xp, 99);
        assert_eq!(
            farm::Farm::load(&copy, &players).unwrap().state,
            before.state
        );
        let mut bytes = fs::read(&backup).unwrap();
        let broken = tmp.join("damaged.dhlrust");
        let last = bytes.len() - 1;
        bytes[last] ^= 8;
        for n in [last + 1, last, bytes.len() / 2] {
            fs::write(&broken, &bytes[..n]).unwrap();
            let bad = tmp.join("invalid");
            assert!(restore(&broken, &bad).is_err());
            assert!(!bad.join("LiteRust-v1").exists());
        }
        for s in [
            "../base.dhlsave",
            "run-../actions.tsv",
            "run-2-3/../actions.tsv",
            "run-7-7/other",
            "C:/base.dhlsave",
        ] {
            assert!(!allowed(s))
        }
    }
}
