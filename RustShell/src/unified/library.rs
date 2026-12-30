//! Each import has a fresh home. The only mutable library metadata is the
//! last successfully opened career; saves are never swapped or overwritten.
use super::{farm, transfer};
use std::{
    ffi::OsString,
    fs::{self, File},
    io::{self, Write},
    os::windows::ffi::OsStringExt,
    path::{Path, PathBuf},
    ptr::null_mut,
};
use windows_sys::{Win32::Foundation::SYSTEMTIME, core::GUID};

#[link(name = "shell32")]
unsafe extern "system" {
    fn SHGetKnownFolderPath(id: *const GUID, flags: u32, token: isize, path: *mut *mut u16) -> i32;
}
#[link(name = "ole32")]
unsafe extern "system" {
    fn CoTaskMemFree(p: *mut std::ffi::c_void);
}
#[link(name = "kernel32")]
unsafe extern "system" {
    fn GetSystemTime(time: *mut SYSTEMTIME);
}

fn known_folder(id: GUID) -> io::Result<PathBuf> {
    let mut p = null_mut();
    // The shell owns the redirection. The returned buffer uses the COM allocator.
    unsafe {
        let result = SHGetKnownFolderPath(&id, 0, 0, &mut p);
        if result < 0 || p.is_null() {
            CoTaskMemFree(p.cast());
            return Err(io::Error::other("Cannot locate the Windows user folder"));
        }
        let mut n = 0;
        while *p.add(n) != 0 {
            n += 1;
        }
        let path = OsString::from_wide(std::slice::from_raw_parts(p, n));
        CoTaskMemFree(p.cast());
        Ok(path.into())
    }
}
fn utc_time() -> SYSTEMTIME {
    let mut time = std::mem::MaybeUninit::uninit();
    unsafe {
        GetSystemTime(time.as_mut_ptr());
        time.assume_init()
    }
}
fn utc() -> String {
    let t = utc_time();
    format!(
        "{:04}{:02}{:02}-{:02}{:02}{:02}-{:03}",
        t.wYear, t.wMonth, t.wDay, t.wHour, t.wMinute, t.wSecond, t.wMilliseconds
    )
}

const ORIGINAL: &str = "original";
const INDEX: &str = "active-rust-career.txt";
const FOLDER: &str = "LiteRust-v1";
fn imported(id: &str) -> bool {
    id.len() == 19
        && id.bytes().enumerate().all(|(i, b)| {
            if i == 8 || i == 15 {
                b == b'-'
            } else {
                b.is_ascii_digit()
            }
        })
}
pub fn label(id: &str) -> String {
    if !imported(id) {
        return "Original career".into();
    }
    format!(
        "{}-{}-{}  {}:{}:{}.{} UTC",
        &id[..4],
        &id[4..6],
        &id[6..8],
        &id[9..11],
        &id[11..13],
        &id[13..15],
        &id[16..]
    )
}

pub struct Library {
    root: PathBuf,
    fixture: bool,
    _guard: File,
}
pub struct Career {
    pub path: PathBuf,
    pub id: String,
    _guard: File,
}
impl Library {
    pub fn open(root: PathBuf, fixture: bool) -> io::Result<Self> {
        Ok(Self {
            _guard: farm::lock(&root)?,
            root,
            fixture,
        })
    }
    pub fn downloads(&self) -> io::Result<PathBuf> {
        if !self.fixture {
            return known_folder(GUID::from_u128(0x374de290_123f_4565_9164_39c4925e467b));
        }
        let dir = self.root.join("fixture-downloads");
        fs::create_dir_all(&dir)?;
        Ok(dir)
    }
    fn earlier_dir(&self) -> io::Result<PathBuf> {
        Ok(if self.fixture {
            self.root.join("fixture-earlier")
        } else {
            // Same LocalApplicationData subfolder as Profile.DataRoot. Never
            // search the other editions or create the old game's directories.
            known_folder(GUID::from_u128(0xf1b32785_6fba_4fcf_9d55_7b8e7f157091))?
                .join("Melodium House")
                .join("Death Hand Lite")
        })
    }
    pub fn offer_import(&self, career: &Career) -> bool {
        if career.id != ORIGINAL || self.root.join(INDEX).exists()
            || !fs::read_dir(&career.path).is_ok_and(|mut entries|
                entries.all(|e| e.is_ok_and(|f| f.file_name() == ".career.lock")))
        {
            return false;
        }
        // An unavailable previous installation must not prevent a fresh start.
        self.earlier_dir().and_then(|p| super::import::earlier_available(&p)).unwrap_or(false)
    }
    pub fn earlier_windows(&self) -> io::Result<super::import::Preview> {
        let dir = self.earlier_dir()?;
        let t = utc_time();
        let stamp = format!(
            "{:04}-{:02}-{:02}T{:02}:{:02}:{:02}.{:03}Z",
            t.wYear, t.wMonth, t.wDay, t.wHour, t.wMinute, t.wSecond, t.wMilliseconds
        );
        super::import::earlier_windows(&dir, stamp)
    }
    pub fn export(&self, career: &Career) -> io::Result<String> {
        let name = format!("Death-Hand-Lite-{}Z.dhlsave", utc());
        transfer::export_locked(&career.path, &self.downloads()?.join(&name))?;
        Ok(name)
    }
    pub fn files(&self) -> io::Result<Vec<PathBuf>> {
        let mut files = Vec::new();
        for f in fs::read_dir(self.downloads()?)? {
            let f = f?;
            let path = f.path();
            if path.extension().and_then(|s| s.to_str()).is_some_and(|s| {
                s.eq_ignore_ascii_case("dhlsave") || s.eq_ignore_ascii_case("dhlrust")
            }) && f.file_type()?.is_file()
            {
                files.push((f.metadata()?.modified()?, path));
            }
        }
        files.sort_unstable_by(|a, b| b.cmp(a));
        Ok(files.into_iter().map(|(_, p)| p).collect())
    }
    fn path(&self, id: &str) -> io::Result<PathBuf> {
        if id == ORIGINAL {
            return Ok(self.root.join(FOLDER));
        }
        if !imported(id) {
            return Err(io::Error::other("Invalid career selection"));
        }
        Ok(self.root.join("careers").join(id).join(FOLDER))
    }
    pub fn list(&self) -> io::Result<Vec<String>> {
        let dir = self.root.join("careers");
        let mut entries = vec![];
        if dir.try_exists()? {
            for f in fs::read_dir(dir)? {
                let f = f?;
                let Some(id) = f.file_name().to_str().map(str::to_owned) else {
                    continue;
                };
                if imported(&id) && f.file_type()?.is_dir() && self.path(&id)?.is_dir() {
                    entries.push(id);
                }
            }
        }
        entries.sort_unstable_by(|a, b| b.cmp(a));
        entries.insert(0, ORIGINAL.to_owned());
        Ok(entries)
    }
    pub fn initial(&self) -> io::Result<Career> {
        let file = self.root.join(INDEX);
        if file.try_exists()? {
            self.resume(&fs::read_to_string(file)?)
        } else {
            self.lock(ORIGINAL)
        }
    }
    fn lock(&self, id: &str) -> io::Result<Career> {
        let path = self.path(id)?;
        Ok(Career {
            _guard: farm::lock(&path)?,
            id: id.into(),
            path,
        })
    }
    pub fn resume(&self, id: &str) -> io::Result<Career> {
        let path = self.path(id)?;
        if !path.symlink_metadata()?.is_dir()
            || fs::read_dir(&path)?.all(|e| e.is_ok_and(|f| f.file_name() == ".career.lock"))
        {
            return Err(io::Error::other("Missing career data. No save replaced."));
        }
        let target = self.lock(id)?;
        transfer::validate(&target.path)?;
        Ok(target)
    }
    pub fn import(&self, load: impl FnOnce(&Path) -> io::Result<()>) -> io::Result<Career> {
        let id = utc();
        let dir = self.root.join("careers");
        fs::create_dir_all(&dir)?;
        let parent = dir.join(&id);
        fs::create_dir(&parent)?;
        load(&parent)?;
        self.resume(&id)
    }
    // Called after the new roster, settings, wallet and level all loaded.
    pub fn remember(&self, career: &Career) -> io::Result<()> {
        let path = self.root.join(INDEX);
        if path.try_exists()? && fs::read_to_string(&path)? == career.id {
            return Ok(());
        }
        let tmp = self
            .root
            .join(format!(".active-{}-{}", utc(), std::process::id()));
        let mut out = File::create_new(&tmp)?;
        out.write_all(career.id.as_bytes())?;
        out.sync_all()?;
        drop(out);
        fs::rename(tmp, path)
    }
}

#[cfg(test)]
mod tests {
    use super::super::{farm::Farm, records, transfer};
    use super::*;
    #[test]
    fn restart_never_replaces_a_slot_or_defaults_a_damaged_selection() {
        let base = std::env::temp_dir().join(format!("library-{}-{}", std::process::id(), utc()));
        let lib = Library::open(base.clone(), true).unwrap();
        assert!(Library::open(base.clone(), true).is_err());
        let active = lib.initial().unwrap();
        let mut shop = Farm::load(&active.path, &records::read(&active.path).unwrap()).unwrap();
        shop.trade(1, farm::Action::Activate).unwrap();
        let path = lib.downloads().unwrap().join(lib.export(&active).unwrap());
        let backup = fs::read(&path).unwrap();
        fs::write(lib.downloads().unwrap().join("notes.txt"), "test").unwrap();
        fs::create_dir(lib.downloads().unwrap().join("not-a-file.dhlsave")).unwrap();
        assert_eq!(lib.files().unwrap(), [path.clone()]);
        fs::write(&path, &backup[..backup.len() - 1]).unwrap();
        assert!(lib.import(|dir| transfer::restore(&path, dir)).is_err());
        assert_eq!(lib.list().unwrap(), [ORIGINAL]);
        assert!(!base.join(INDEX).exists());
        fs::write(&path, &backup).unwrap();
        let next = lib.import(|dir| transfer::restore(&path, dir)).unwrap();
        let id = next.id.clone();
        let mut moved = Farm::load(&next.path, &records::read(&next.path).unwrap()).unwrap();
        moved.trade(2, farm::Action::Activate).unwrap();
        lib.remember(&next).unwrap();
        assert!(lib.resume(ORIGINAL).is_err());
        drop((next, active, lib));
        let lib = Library::open(base.clone(), true).unwrap();
        let selected = lib.initial().unwrap();
        assert_eq!(selected.id, id);
        let orig = lib.resume(ORIGINAL).unwrap();
        for (career, expected) in [(&orig, shop), (&selected, moved)] {
            assert_eq!(
                Farm::load(&career.path, &records::read(&career.path).unwrap())
                    .unwrap()
                    .state,
                expected.state
            );
        }
        lib.remember(&orig).unwrap();
        drop((selected, orig));
        assert_eq!(lib.initial().unwrap().id, ORIGINAL);
        for bad in ["../escape", "00000000-000000-000", ""] {
            fs::write(base.join(INDEX), bad).unwrap();
            assert!(lib.initial().is_err());
        }
        assert!(!base.join("careers/00000000-000000-000").exists());
    }
}
