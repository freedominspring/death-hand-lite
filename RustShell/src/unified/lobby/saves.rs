//! File browsing stays in the same focus/input system as the rest of the lobby.
use super::*;
use library::{Career, Library};
use std::{io, path::PathBuf};

pub(super) enum Action {
    Stay,
    Close,
    Switch(Career),
}
#[derive(Clone, Copy, PartialEq)]
enum Page {
    Welcome,
    Home,
    Files,
    Users,
    Careers,
}
#[derive(Clone, Copy)]
enum Confirm {
    Full,
    Some,
    Resume,
}

const VISIBLE: usize = 8;
const TOP: f32 = 100.;
const ROW: f32 = 40.;
pub(super) struct Panel {
    page: Page,
    row: usize,
    top: usize,
    files: Vec<PathBuf>,
    careers: Vec<String>,
    file_row: Option<usize>,
    preview: Option<import::Preview>,
    backup: Option<transfer::Backup>,
    flags: Vec<bool>,
    confirm: Option<(Confirm, usize)>,
    status: String,
    error: bool,
    welcome: bool,
}

impl Panel {
    pub fn capture_id(&self) -> u8 {
        if self.confirm.is_some() {
            211
        } else if self.page == Page::Careers {
            212
        } else if self.page == Page::Users && self.backup.is_some() {
            224
        } else {
            210
        }
    }
    pub fn new() -> Self {
        Self {
            page: Page::Home,
            row: 0,
            top: 0,
            files: vec![],
            careers: vec![],
            file_row: None,
            preview: None,
            backup: None,
            flags: vec![],
            confirm: None,
            status: String::new(),
            error: false,
            welcome: false,
        }
    }
    pub(super) fn welcome() -> Self {
        Self { page: Page::Welcome, welcome: true, ..Self::new() }
    }
    fn count(&self) -> usize {
        if self.confirm.is_some() {
            return 2;
        }
        match self.page {
            Page::Welcome => 3,
            Page::Home => 5,
            Page::Files => self.files.len() + 1,
            Page::Careers => self.careers.len() + 1,
            Page::Users => self.flags.len() + 3,
        }
    }
    fn focus(&mut self, row: usize) {
        self.row = row.min(self.count() - 1);
        self.top = self
            .top
            .min(self.row)
            .max((self.row + 1).saturating_sub(VISIBLE));
    }
    fn page(&mut self, page: Page, row: usize) {
        self.page = page;
        self.top = 0;
        self.focus(row);
    }
    fn ask(&mut self, kind: Confirm) {
        self.confirm = Some((kind, self.row));
        self.focus(0);
    }
    fn back(&mut self) -> Action {
        if let Some((_, row)) = self.confirm.take() {
            self.focus(row);
        } else {
            match self.page {
                Page::Home | Page::Welcome => return Action::Close,
                Page::Careers => self.page(Page::Home, 2),
                Page::Files if self.welcome => self.page(Page::Welcome, 1),
                Page::Files => self.page(Page::Home, 1),
                Page::Users => {
                    self.backup = None;
                    self.preview = None;
                    self.flags.clear();
                    match self.file_row.take() {
                        Some(row) => self.page(Page::Files, row),
                        None if self.welcome => self.page(Page::Welcome, 0),
                        None => self.page(Page::Home, 3),
                    }
                }
            }
        }
        Action::Stay
    }
    fn accept(
        &mut self,
        lib: &Library,
        active: &Career,
        flush: impl FnOnce() -> io::Result<()>,
    ) -> io::Result<Action> {
        if let Some((kind, index)) = self.confirm {
            if self.row == 0 {
                return Ok(self.back());
            }
            flush()?;
            let target = match kind {
                Confirm::Resume => lib.resume(&self.careers[index])?,
                Confirm::Full | Confirm::Some => {
                    let users = matches!(kind, Confirm::Some).then_some(self.flags.as_slice());
                    lib.import(|parent| match self.backup.as_mut() {
                        Some(backup) => backup.save(parent, users),
                        None => self.preview.as_ref().unwrap().save(parent, users),
                    })?
                }
            };
            return Ok(Action::Switch(target));
        }
        if self.row == self.count() - 1 {
            return Ok(self.back());
        }
        match self.page {
            Page::Welcome | Page::Home => match self.row {
                0 if self.page == Page::Home => {
                    flush()?;
                    self.status = format!("Exported to Downloads / {}", lib.export(active)?);
                }
                1 => {
                    self.files = lib.files()?;
                    self.page(Page::Files, 0);
                    if self.files.is_empty() {
                        self.status = "No .dhlsave or .dhlrust files in Downloads".into();
                    }
                }
                0 | 3 => {
                    let preview = lib.earlier_windows()?;
                    self.file_row = None;
                    self.flags = vec![false; preview.people.len()];
                    self.preview = Some(preview);
                    self.page(Page::Users, 0);
                }
                _ => {
                    self.careers = lib.list()?;
                    self.page(Page::Careers, 0);
                }
            },
            Page::Careers => {
                if self.careers[self.row] == active.id {
                    self.status = "This career is already active".into();
                } else {
                    self.ask(Confirm::Resume);
                }
            }
            Page::Files => {
                self.file_row = Some(self.row);
                let path = &self.files[self.row];
                if transfer::is_backup(path)? {
                    let backup = transfer::Backup::open(path)?;
                    self.flags = vec![false; backup.people.len()];
                    self.backup = Some(backup);
                } else {
                    let preview = import::Preview::open(path)?;
                    self.flags = vec![false; preview.people.len()];
                    self.preview = Some(preview);
                }
                self.page(Page::Users, 0);
            }
            Page::Users => match self.row {
                0 => self.ask(Confirm::Full),
                1 if self.flags.contains(&true) => self.ask(Confirm::Some),
                1 => self.status = "Select at least one profile".into(),
                i => self.flags[i - 2] = !self.flags[i - 2],
            },
        }
        Ok(Action::Stay)
    }
    pub fn nav(
        &mut self,
        key: KeyCode,
        lib: &Library,
        active: &Career,
        flush: impl FnOnce() -> io::Result<()>,
    ) -> Action {
        self.status.clear();
        self.error = false;
        match key {
            KeyCode::Escape => return self.back(),
            KeyCode::Enter | KeyCode::Space => match self.accept(lib, active, flush) {
                Ok(action) => return action,
                Err(e) => {
                    self.error = true;
                    self.status = format!("Transfer failed: {e}");
                    if self.confirm.is_some() {
                        self.back();
                    }
                }
            },
            KeyCode::ArrowDown | KeyCode::KeyS => self.focus(cycle(self.row, 1, self.count())),
            KeyCode::ArrowUp | KeyCode::KeyW => self.focus(cycle(self.row, -1, self.count())),
            KeyCode::PageUp | KeyCode::ArrowLeft | KeyCode::KeyA => {
                self.focus(self.row.saturating_sub(VISIBLE))
            }
            KeyCode::PageDown | KeyCode::ArrowRight | KeyCode::KeyD => {
                self.focus(self.row + VISIBLE)
            }
            KeyCode::Home => self.focus(0),
            KeyCode::End => self.focus(self.count() - 1),
            _ => {}
        }
        Action::Stay
    }
    pub fn hit(&mut self, [px, py]: [f32; 2], (x, y, k): (f32, f32, f32)) -> Option<KeyCode> {
        if k <= 0. {
            return None;
        }
        let (u, v) = ((px - x) / k, (py - y) / k);
        if (788.0..912.).contains(&u) && (0.0..45.).contains(&v) {
            return Some(KeyCode::Escape);
        }
        if !(0.0..912.).contains(&u) || v < TOP {
            return None;
        }
        let line = ((v - TOP) / ROW) as usize;
        if line >= VISIBLE || self.top + line >= self.count() || (v - TOP) % ROW >= ROW - 4. {
            return None;
        }
        self.focus(self.top + line);
        Some(KeyCode::Enter)
    }
    fn filename(&self) -> String {
        let Some(index) = self.file_row else {
            return "Earlier Windows Lite profiles".into();
        };
        self.files[index]
            .file_name()
            .unwrap()
            .to_string_lossy()
            .into_owned()
    }
    fn entry(&self, i: usize, active: &Career) -> (String, String) {
        if let Some((kind, _)) = self.confirm {
            let name = if i == 0 {
                "Cancel"
            } else if matches!(kind, Confirm::Resume) {
                "Open career"
            } else {
                "Import as new career"
            };
            return (name.into(), String::new());
        }
        if i == self.count() - 1 {
            if self.page == Page::Welcome {
                return ("Start fresh".into(), "Import later".into());
            }
            return ("Return".into(), String::new());
        }
        match self.page {
            Page::Welcome if i == 0 => ("Bring over Windows Lite profiles".into(), "Review first".into()),
            Page::Welcome => ("Import a save".into(), "Downloads".into()),
            Page::Home => {
                let (title, hint) = [
                    ("Export all profiles", "Downloads"),
                    ("Import a save", "Downloads"),
                    ("Switch career", "Local"),
                    ("Import earlier Windows profiles", "Copy only"),
                ][i];
                (title.into(), hint.into())
            }
            Page::Files => {
                let path = &self.files[i];
                let kind = if path.extension().unwrap().eq_ignore_ascii_case("dhlrust") {
                    "Full backup"
                } else {
                    "Lite save"
                };
                (
                    path.file_name().unwrap().to_string_lossy().into_owned(),
                    kind.into(),
                )
            }
            Page::Careers => (
                library::label(&self.careers[i]),
                if self.careers[i] == active.id {
                    "Active"
                } else {
                    "Open"
                }
                .into(),
            ),
            Page::Users => match i {
                0 => (
                    "All profiles and farm".into(),
                    format!("{} profiles", self.flags.len()),
                ),
                1 => (
                    "Selected profiles only".into(),
                    format!("{} selected", self.flags.iter().filter(|&&v| v).count()),
                ),
                _ => {
                    let people = match &self.backup {
                        Some(b) => &b.people,
                        None => &self.preview.as_ref().unwrap().people,
                    };
                    let (name, xp) = &people[i - 2];
                    (
                        format!(
                            "{}  {}",
                            if self.flags[i - 2] { "[X]" } else { "[ ]" },
                            name
                        ),
                        format!("{xp} XP"),
                    )
                }
            },
        }
    }
    pub fn paint(&self, ui: &mut Canvas, active: &Career, (x, y, k): (f32, f32, f32)) {
        let (title, detail) = if let Some((kind, i)) = self.confirm {
            match kind {
                Confirm::Resume => ("Switch career", library::label(&self.careers[i])),
                Confirm::Some => (
                    "Profiles only",
                    format!(
                        "{} selected. Shared GOLD, farm and cards excluded.",
                        self.flags.iter().filter(|&&f| f).count()
                    ),
                ),
                _ => ("Full restore", self.filename()),
            }
        } else {
            match self.page {
                Page::Welcome => ("Continue your career", "Earlier Windows Lite profiles found".into()),
                Page::Home => ("Saves", format!("Active / {}", library::label(&active.id))),
                Page::Careers => ("Local careers", "Original and imported saves".into()),
                Page::Files => ("Downloads", "Windows and Android Lite saves".into()),
                Page::Users => ("Lite profiles", self.filename()),
            }
        };
        ui.text(x, y + 6. * k, k * 3.5, title, WHITE);
        ui.centered(
            x + 850. * k,
            y + 14. * k,
            118. * k,
            1.75 * k,
            "< Back",
            CYAN,
        );
        ui.centered(x + 355. * k, y + 56. * k, 710. * k, 1.8 * k, &detail, GRAY);
        ui.centered(
            x + 850. * k,
            y + 56. * k,
            118. * k,
            1.7 * k,
            &format!("{} / {}", self.row + 1, self.count()),
            GOLD,
        );
        for i in self.top..self.count().min(self.top + VISIBLE) {
            let top = y + (TOP + (i - self.top) as f32 * ROW) * k;
            let (left, right) = self.entry(i, active);
            let focus = i == self.row;
            ui.rect(
                x,
                top,
                912. * k,
                (ROW - 4.) * k,
                if focus { GOLD } else { SLATE },
                1.,
            );
            let end = if right.is_empty() { 912. } else { 670. };
            let unit = (1.95 * k).min((end - 32.) * k / (6. * left.chars().count().max(1) as f32));
            ui.text(
                x + 16. * k,
                top + 12. * k,
                unit,
                &left,
                if focus { INK } else { WHITE },
            );
            if !right.is_empty() {
                ui.centered(
                    x + 790. * k,
                    top + 12. * k,
                    219. * k,
                    1.7 * k,
                    &right,
                    if focus { INK } else { CYAN },
                );
            }
        }
        let msg = if self.status.is_empty() {
            if self.confirm.is_some() {
                "Current career stays available under Switch career"
            } else if self.page == Page::Welcome {
                "Your earlier saves stay untouched. You can also import later from Saves."
            } else if self.page == Page::Users {
                "Only full imports include the shared farm and bot careers"
            } else {
                ""
            }
        } else {
            &self.status
        };
        ui.centered(
            x + 456. * k,
            y + 448. * k,
            912. * k,
            1.75 * k,
            msg,
            if self.error { RED } else { GREEN },
        );
        ui.menu_actions(x, y+500.*k, k, "SELECT", "BACK");
        if self.count() > VISIBLE {
            ui.text(x+350.*k, y+494.*k, 1.65*k, "LEFT / RIGHT   PAGE", GRAY);
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::fs;

    #[test]
    fn first_launch_offers_an_explicit_copy_only_to_empty_careers() {
        use KeyCode::*;
        let root = std::env::temp_dir().join(format!(
            "lite-welcome-{}-{}", std::process::id(),
            std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).unwrap().as_nanos()
        ));
        let lib = Library::open(root.clone(), true).unwrap();
        let active = lib.initial().unwrap();
        let old = root.join("fixture-earlier/profiles");
        assert!(!lib.offer_import(&active));
        assert!(!old.exists());
        fs::create_dir_all(&old).unwrap();
        fs::write(old.join("sample.pin"), b"not a profile").unwrap();
        assert!(!lib.offer_import(&active));
        fs::write(old.join("sample.txt"), b"not a valid save").unwrap();
        assert!(lib.offer_import(&active));
        let mut panel = Panel::welcome();
        let press = |p: &mut Panel, key| p.nav(key, &lib, &active, || panic!("unexpected write"));
        assert_eq!(panel.entry(2, &active).0, "Start fresh");
        press(&mut panel, ArrowDown);
        press(&mut panel, Enter);
        assert!(panel.page == Page::Files);
        press(&mut panel, Escape);
        assert!(panel.page == Page::Welcome && panel.row == 1);
        press(&mut panel, End);
        assert!(matches!(press(&mut panel, Enter), Action::Close));
        assert_eq!(fs::read(old.join("sample.txt")).unwrap(), b"not a valid save");
        assert!(lib.offer_import(&active));
        fs::write(active.path.join("existing-career"), b"keep").unwrap();
        assert!(!lib.offer_import(&active));
    }

    #[test]
    #[ignore = "requires disposable Windows fixture"]
    fn earlier_windows_copy_matches_csharp_export_with_no_writes() {
        use KeyCode::*;
        let fixture = PathBuf::from(std::env::var_os("DHLITE_PROFILE_FIXTURE").unwrap());
        assert_eq!(
            fs::read_to_string(fixture.join("DISPOSABLE")).unwrap(),
            "Lite.Profile.Test.1"
        );
        let root = fixture.join("earlier-picker");
        let lib = Library::open(root.clone(), true).unwrap();
        let active = lib.initial().unwrap();
        let old = root.join("fixture-earlier");
        let mut panel = Panel::new();
        let press = |p: &mut Panel, k| p.nav(k, &lib, &active, || Ok(()));
        for key in [End, ArrowUp, Enter] {
            press(&mut panel, key);
        }
        assert!(panel.error && !old.exists());
        fs::create_dir_all(old.join("profiles")).unwrap();
        fs::create_dir_all(old.join("offline_json")).unwrap();
        let members = [
            "profiles/rust_one.txt",
            "profiles/rust_two.txt",
            "profiles/rust_one.achievements",
            "profiles/rust_one.pin",
            "offline_json/local_state.json",
        ];
        for item in members {
            fs::copy(fixture.join(item), old.join(item)).unwrap();
        }
        assert!(lib.offer_import(&active));
        let mut welcome = Panel::welcome();
        press(&mut welcome, Enter);
        assert!(welcome.page == Page::Users && welcome.flags.len() == 2);
        press(&mut welcome, Enter);
        assert!(welcome.confirm.is_some());
        press(&mut welcome, Escape);
        press(&mut welcome, Escape);
        assert!(welcome.page == Page::Welcome && welcome.row == 0);
        assert!(matches!(press(&mut welcome, Escape), Action::Close));
        assert_eq!(lib.list().unwrap().len(), 1);
        let interrupted = old.join("offline_json/local_state.json.tmp");
        fs::write(&interrupted, b"unfinished").unwrap();
        press(&mut panel, Enter);
        assert!(panel.error && panel.page == Page::Home);
        assert_eq!(fs::read(&interrupted).unwrap(), b"unfinished");
        fs::rename(interrupted, root.join("interrupted-evidence")).unwrap();
        press(&mut panel, Enter);
        assert!(panel.page == Page::Users, "{}", panel.status);
        assert_eq!(panel.flags.len(), 2);
        assert_eq!(panel.filename(), "Earlier Windows Lite profiles");
        press(&mut panel, Escape);
        assert!(panel.page == Page::Home && panel.row == 3);
        let click = panel.hit([60., TOP + 3. * ROW + 8.], (0., 0., 1.)).unwrap();
        for key in [click, Enter, ArrowDown] {
            press(&mut panel, key);
        }
        let Action::Switch(all) = press(&mut panel, Enter) else {
            panic!("{}", panel.status)
        };
        let actual: serde_json::Value =
            serde_json::from_slice(&fs::read(all.path.join("base.dhlsave")).unwrap()).unwrap();
        let expected: serde_json::Value =
            serde_json::from_slice(&fs::read(fixture.join("farm.dhlsave")).unwrap()).unwrap();
        for key in ["Format", "Profiles", "World"] {
            assert!(actual[key] == expected[key], "Snapshot differs: {key}");
        }
        let players = records::read(&all.path).unwrap();
        assert!(players[0].pin.as_ref().unwrap().verify(b"0428"));
        assert_eq!(
            farm::Farm::load(&all.path, &players).unwrap().state.items[1].label(),
            "Red Pistol #1"
        );
        assert!(!active.path.join("base.dhlsave").exists());
        for item in members {
            assert!(fs::read(old.join(item)).unwrap() == fs::read(fixture.join(item)).unwrap());
        }

        // A partial import carries over the selected human, not shared assets.
        let mut panel = Panel::new();
        for key in [
            End, ArrowUp, Enter, End, ArrowUp, Enter, Home, ArrowDown, Enter, ArrowDown,
        ] {
            press(&mut panel, key);
        }
        let Action::Switch(one) = press(&mut panel, Enter) else {
            panic!("{}", panel.status)
        };
        let p = records::read(&one.path).unwrap();
        assert_eq!(p[0].name, "rust_two");
        assert!(p[1].name.is_empty());
        assert_eq!(farm::Farm::load(&one.path, &p).unwrap().state.minted, 0);
        fs::write(old.join("offline_json/local_state.json"), b"{").unwrap();
        assert!(lib.earlier_windows().is_err());
        assert_eq!(lib.list().unwrap().len(), 3);
    }

    #[test]
    #[ignore = "requires disposable Windows fixture"]
    fn windows_picker_profiles_and_full_restore() {
        let dir = PathBuf::from(std::env::var_os("DHLITE_PROFILE_FIXTURE").unwrap());
        assert_eq!(
            fs::read_to_string(dir.join("DISPOSABLE")).unwrap(),
            "Lite.Profile.Test.1"
        );
        let lib = Library::open(dir.join("picker"), true).unwrap();
        let active = lib.initial().unwrap();
        let file = lib.downloads().unwrap().join("test.DHLSAVE");
        let data = fs::read(dir.join("farm.dhlsave")).unwrap();
        fs::write(&file, &data).unwrap();
        let mut panel = Panel::new();
        let press = |p: &mut Panel, k| p.nav(k, &lib, &active, || Ok(()));
        use KeyCode::*;
        for k in [ArrowDown, Enter, Enter] {
            press(&mut panel, k);
        }
        assert!(panel.page == Page::Users);
        let id = panel
            .preview
            .as_ref()
            .unwrap()
            .people
            .iter()
            .position(|(s, _)| s == "rust_one")
            .unwrap();
        fs::write(&file, b"wrong data").unwrap();
        let key = panel
            .hit([60., TOP + (id + 2) as f32 * ROW + 10.], (0., 0., 1.))
            .unwrap();
        press(&mut panel, key);
        assert!(panel.flags[id]);
        for k in [Home, ArrowDown, Enter, ArrowDown] {
            press(&mut panel, k);
        }
        assert!(matches!(
            panel.nav(Enter, &lib, &active, || Err(io::Error::other("disk full"))),
            Action::Stay
        ));
        assert!(panel.error && panel.confirm.is_none());
        assert_eq!(lib.list().unwrap().len(), 1);
        for k in [Enter, ArrowDown] {
            press(&mut panel, k);
        }
        let Action::Switch(one) = press(&mut panel, Enter) else {
            panic!("{}", panel.status)
        };
        let roster = records::read(&one.path).unwrap();
        assert_eq!(roster[0].name, "rust_one");
        assert!(roster[0].pin.as_ref().unwrap().verify(b"0428"));
        assert!(roster[1].name.is_empty());
        let wallet = farm::Farm::load(&one.path, &roster).unwrap();
        assert_eq!(wallet.state.wallets[0].points, 21);
        assert!(wallet.state.items.is_empty());
        assert_eq!(wallet.state.minted, 0);
        for k in [Escape, Home, Enter, ArrowDown] {
            press(&mut panel, k);
        }
        let Action::Switch(all) = press(&mut panel, Enter) else {
            panic!("{}", panel.status)
        };
        assert_eq!(fs::read(all.path.join("base.dhlsave")).unwrap(), data);
        let complete = farm::Farm::load(&all.path, &records::read(&all.path).unwrap()).unwrap();
        assert_eq!(complete.state.height, 6);
        assert_eq!(complete.state.items[1].label(), "Red Pistol #1");
        let mut players = records::read(&all.path).unwrap();
        let id = players.iter().position(|p| p.name == "rust_one").unwrap();
        let old_pin = players[id].pin.clone();
        players.edit(&all.path, id, Some("ACE"), old_pin).unwrap();
        assert!(
            players
                .edit(&all.path, (id + 1) % players.humans(), Some("Ace"), None)
                .is_err()
        );
        let changed = records::read(&all.path).unwrap();
        assert_eq!(changed[id].label(id), "ACE");
        assert!(changed[id].pin.as_ref().unwrap().verify(b"0428"));
        assert_eq!(
            farm::Farm::load(&all.path, &changed).unwrap().state,
            complete.state
        );
        players.edit(&all.path, id, None, None).unwrap();
        assert!(records::read(&all.path).unwrap()[id].pin.is_none());
        let new_pin = super::super::super::pin::Pin::create(b"008041").unwrap();
        players.edit(&all.path, id, None, Some(new_pin)).unwrap();
        let backup = lib.downloads().unwrap().join(lib.export(&all).unwrap());
        let restored = dir.join("restore-identity");
        transfer::restore(&backup, &restored).unwrap();
        let dest = restored.join("LiteRust-v1");
        let copy = records::read(&dest).unwrap();
        assert_eq!(copy[id].label(id), "ACE");
        assert_eq!(copy[id].name, "rust_one");
        assert!(copy[id].pin.as_ref().unwrap().verify(b"008041"));
        assert!(!copy[id].pin.as_ref().unwrap().verify(b"0428"));
        assert_eq!(
            farm::Farm::load(&dest, &copy).unwrap().state,
            complete.state
        );
        assert_eq!(fs::read(dest.join("base.dhlsave")).unwrap(), data);
        fs::write(dest.join(format!("operator-{id:03}.json")), b"{}").unwrap();
        assert!(records::read(&dest).is_err());
        assert_eq!(lib.list().unwrap().len(), 3);
        let mut p = Panel::new();
        press(&mut p, ArrowDown);
        press(&mut p, Enter);
        p.focus(p.files.iter().position(|f| f == &backup).unwrap());
        press(&mut p, Enter);
        assert_eq!(p.capture_id(), 224);
        assert_eq!(p.backup.as_ref().unwrap().people[id].0, "ACE");
        p.focus(id + 2);
        press(&mut p, Enter);
        p.focus(1);
        for k in [Enter, Escape, Enter, ArrowDown] {
            press(&mut p, k);
        }
        let Action::Switch(selected) = press(&mut p, Enter) else {
            panic!("{}", p.status)
        };
        let one = records::read(&selected.path).unwrap();
        assert_eq!(one[0], copy[id]);
        assert!(one[0].pin.as_ref().unwrap().verify(b"008041"));
        let farm = farm::Farm::load(&selected.path, &one).unwrap();
        assert_eq!(farm.state.wallets[0].points, 21);
        assert!(farm.state.items.is_empty());
        assert_eq!(farm.state.minted, 0);
    }
}
