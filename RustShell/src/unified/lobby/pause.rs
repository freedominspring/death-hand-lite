//! Shared lobby editors over a frozen match. Only the two deployed profiles
//! are in scope. Visiting settings never directly writes a career.
use super::*;

#[derive(Clone, Copy, PartialEq, Debug)]
pub(in super::super) enum Action {
    Stay,
    Resume,
    Lobby,
    Exit,
}

#[derive(Clone, Copy, PartialEq)]
enum Tab {
    Main,
    Audio,
    Display,
    Scores,
    Confirm(Action),
}

const MAIN: [&str; 13] = [
    "RESUME",
    "STANDINGS",
    "P1 CONTROLS",
    "P2 CONTROLS",
    "AUDIO",
    "DISPLAY",
    "CREDITS",
    "WHAT'S NEW",
    "REPORT A BUG",
    "SUGGEST AN IMPROVEMENT",
    "HOW TO PLAY",
    "RETURN TO LOBBY",
    "EXIT GAME",
];
const TOP: f32 = 79.;
const STEP: f32 = 33.;

pub(in super::super) struct Menu {
    tab: Tab,
    index: usize,
    main: usize,
    split: bool,
    editing: Option<controls::Editor>,
    reading: Option<page::Page>,
    reader_stick: page::ReaderStick,
    monitors: display::Screens,
    pub layouts: [bindings::Layout; 2],
    pub display: display::Settings,
    pub mix: audio::Mix,
    pub pointer: [f32; 2],
    pub missing: bool,
    error: bool,
}

impl Menu {
    pub fn new(
        split: bool,
        monitors: display::Screens,
        layouts: [bindings::Layout; 2],
        display: display::Settings,
        mix: audio::Mix,
    ) -> Self {
        Self {
            tab: Tab::Main,
            index: 0,
            main: 0,
            split,
            editing: None,
            reading: None,
            reader_stick: Default::default(),
            monitors,
            layouts,
            display,
            mix,
            pointer: [-1.; 2],
            missing: false,
            error: false,
        }
    }
    fn count(&self) -> usize {
        match self.tab {
            Tab::Main => MAIN.len() - usize::from(!self.split),
            Tab::Display => DISPLAY.len(),
            Tab::Audio => AUDIO.len(),
            Tab::Confirm(_) => 2,
            Tab::Scores => 0,
        }
    }
    fn row_step(&self) -> f32 {
        // Keep the Back row above the footer, with identical pointer bounds.
        STEP.min((486. - TOP) / self.count().max(1) as f32)
    }
    fn item(&self, index: usize) -> usize {
        if !self.split && index >= 3 {
            index + 1
        } else {
            index
        }
    }
    fn back(&mut self) {
        self.tab = Tab::Main;
        self.index = self.main;
        self.editing = None;
        self.reading = None;
        self.reader_stick = Default::default();
    }
    pub fn scores(&self) -> bool {
        self.tab == Tab::Scores
    }
    pub fn reading_input(&mut self, axes: [Option<f64>; 2], nav: u16, now: Instant) -> u16 {
        if self.reading.as_ref().is_some_and(|p| !p.is_notice()) && nav == 0 {
            self.reader_stick.sample(&axes, now)
        } else {
            self.reader_stick = Default::default();
            nav
        }
    }
    pub fn reset_reading_input(&mut self) {
        self.reader_stick = Default::default();
    }
    pub fn pad(&mut self, raw: u16, nav: u16, root: &Path) -> Action {
        if let Some(panel) = &mut self.editing
            && panel.pad(raw, self.missing)
        {
            return Action::Stay;
        }
        let key = if nav & XINPUT_GAMEPAD_START != 0 {
            KeyCode::Escape
        } else if nav & XINPUT_GAMEPAD_LEFT_SHOULDER != 0 {
            KeyCode::PageUp
        } else if nav & XINPUT_GAMEPAD_RIGHT_SHOULDER != 0 {
            KeyCode::PageDown
        } else if let Some(key) = navigation(nav) {
            key
        } else {
            return Action::Stay;
        };
        self.key(key, root)
    }
    pub fn keyboard(&mut self, key: KeyCode, root: &Path) -> Action {
        // Controller and pointer navigation also use synthetic key codes.
        // Only a physical solo key should activate a custom pause binding.
        if !self.split && self.tab == Tab::Main && self.editing.is_none()
            && self.reading.is_none() && self.layouts[0].pause(key)
        {
            return self.key(KeyCode::Escape, root);
        }
        self.key(key, root)
    }
    pub fn key(&mut self, key: KeyCode, root: &Path) -> Action {
        let key = if key == KeyCode::NumpadEnter && !self.editing.as_ref().is_some_and(controls::Editor::capturing) {
            KeyCode::Enter
        } else { key };
        use KeyCode::{
            ArrowDown, ArrowLeft, ArrowRight, ArrowUp, Enter, Escape, KeyA, KeyD, KeyS, KeyW,
            Pause, Space,
        };
        self.error = false;
        if let Some(editor) = &mut self.editing {
            match editor.nav(key) {
                controls::Action::Stay => {}
                controls::Action::Save => {
                    let seat = self.index - 2;
                    self.layouts[seat] = editor.draft.clone();
                    self.back();
                }
                controls::Action::Cancel => self.back(),
            }
            return Action::Stay;
        }
        if let Some(page) = &mut self.reading {
            if page.closes(key) {
                self.back()
            } else {
                page.nav(key)
            }
            return Action::Stay;
        }
        if matches!(key, Escape | Pause) {
            if self.tab == Tab::Main {
                return if self.missing {
                    Action::Stay
                } else {
                    Action::Resume
                };
            }
            self.back();
            return Action::Stay;
        }
        let activate = matches!(key, Enter | Space);
        if self.scores() {
            if activate {
                self.back()
            }
            return Action::Stay;
        }
        match key {
            ArrowDown | KeyS => self.index = cycle(self.index, 1, self.count()),
            ArrowUp | KeyW => self.index = cycle(self.index, -1, self.count()),
            ArrowLeft | KeyA | ArrowRight | KeyD | Enter | Space => {
                let delta = if matches!(key, ArrowLeft | KeyA) {
                    -1
                } else {
                    1
                };
                match self.tab {
                    Tab::Main if activate => {
                        self.main = self.index;
                        let item = self.item(self.index);
                        self.tab = match item {
                            0 => {
                                return if self.missing {
                                    Action::Stay
                                } else {
                                    Action::Resume
                                };
                            }
                            1 => Tab::Scores,
                            2 | 3 => {
                                self.editing =
                                    Some(controls::Editor::new(self.layouts[item - 2].clone()));
                                return Action::Stay;
                            }
                            4 => Tab::Audio,
                            5 => Tab::Display,
                            6 | 7 => {
                                match page::Page::load(root, item == 7) {
                                    Ok(p) => self.reading = Some(p.scaled(self.display.text_scale())),
                                    Err(e) => {
                                        self.error = true;
                                        eprintln!("Pause information: {e}");
                                    }
                                }
                                return Action::Stay;
                            }
                            8 | 9 => {
                                if cfg!(test) || !feedback::compose(item == 8) {
                                    self.reading = Some(page::Page::feedback(item == 8)
                                        .scaled(self.display.text_scale()));
                                }
                                return Action::Stay;
                            }
                            10 => {
                                self.reading = Some(page::Page::help(&self.layouts, self.split)
                                    .scaled(self.display.text_scale()));
                                return Action::Stay;
                            }
                            11 => Tab::Confirm(Action::Lobby),
                            _ => Tab::Confirm(Action::Exit),
                        };
                        self.index = 0;
                    }
                    Tab::Confirm(action) if activate => {
                        if self.index == 1 {
                            return action;
                        }
                        self.back();
                    }
                    Tab::Display | Tab::Audio => {
                        let row = if self.tab == Tab::Display {
                            DISPLAY[self.index]
                        } else {
                            AUDIO[self.index]
                        };
                        if row == Row::Back {
                            if activate {
                                self.back()
                            }
                        } else if let Some(field) = row.setting() {
                            self.monitors.change(&mut self.display, field, delta)
                        } else {
                            row.adjust_audio(&mut self.mix, delta)
                        }
                    }
                    _ => {}
                }
            }
            _ => {}
        }
        Action::Stay
    }
    pub fn wheel(&mut self, up: bool, root: &Path) {
        if self.editing.as_ref().is_some_and(|e| e.capturing()) {
            return;
        }
        self.key(
            if up {
                KeyCode::ArrowUp
            } else {
                KeyCode::ArrowDown
            },
            root,
        );
    }
    pub fn click_at(&mut self, at: [f32; 2], size: PhysicalSize<u32>, root: &Path) -> Action {
        self.pointer = at;
        self.pointer(size, true, root)
    }
    pub fn verify_first_click(&mut self, size: PhysicalSize<u32>, root: &Path) -> Result<(), String> {
        let (x, y, k) = layout(size);
        let at = display::fixture_click(size, x + 44. * k, y + (TOP + self.row_step() + 10.) * k)?;
        // A stale pointer on Resume must not win over the first Standings click.
        self.pointer = [x + 44. * k, y + (TOP + 10.) * k];
        if self.click_at(at, size, root) != Action::Stay || !self.scores() {
            return Err("First click missed Standings after a scene change".into());
        }
        println!("First click opened Standings without CursorMoved");
        Ok(())
    }
    pub fn pointer(&mut self, size: PhysicalSize<u32>, click: bool, root: &Path) -> Action {
        let pos = layout(size);
        if let Some(editor) = &mut self.editing {
            if let Some(key) = editor.hit(self.pointer, pos, click)
                && click
            {
                return self.key(key, root);
            }
            return Action::Stay;
        }
        if let Some(page) = &mut self.reading {
            if click && page.hit(self.pointer, pos) {
                self.back()
            }
            return Action::Stay;
        }
        if self.scores() {
            if click {
                self.back()
            }
            return Action::Stay;
        }
        let (x, y, k) = pos;
        if k <= 0. {
            return Action::Stay;
        }
        let u = (self.pointer[0] - x) / k;
        let local_y = (self.pointer[1] - y) / k;
        if click && !self.missing && !self.error && (486.0..516.).contains(&local_y) {
            if (0.0..144.).contains(&u) {
                return self.key(KeyCode::Enter, root);
            }
            if (148.0..292.).contains(&u) {
                return self.key(KeyCode::Escape, root);
            }
        }
        let v = local_y - TOP;
        let step = self.row_step();
        if !(0.0..584.).contains(&u) || v < 0. || v % step >= step - 4. {
            return Action::Stay;
        }
        let row = (v / step) as usize;
        if row >= self.count() {
            return Action::Stay;
        }
        self.index = row;
        if !click {
            return Action::Stay;
        }
        let left = matches!(self.tab, Tab::Display | Tab::Audio)
            && (261.0..321.).contains(&u)
            && self.index + 1 < self.count();
        self.key(
            if left {
                KeyCode::ArrowLeft
            } else {
                KeyCode::Enter
            },
            root,
        )
    }
    pub fn paint(&self, ui: &mut Canvas, size: PhysicalSize<u32>) {
        let (x, y, k) = layout(size);
        if k <= 0. {
            return;
        }
        ui.rect(0., 0., size.width as f32, size.height as f32, INK, 1.);
        let pad = self.display.controller_hints && ui.gamepads.iter().any(|&on| on);
        ui.menu_pad = pad;
        if let Some(ref editor) = self.editing {
            let seat = self.index - 2;
            let name = ui.operators.get(seat).cloned().unwrap_or_default();
            editor.paint(ui, (x, y, k), &name, seat, pad);
            return;
        }
        if let Some(ref page) = self.reading {
            page.paint(ui, (x, y, k));
            return;
        }
        let title = match self.tab {
            Tab::Main => "PAUSED",
            Tab::Display => "PAUSED  /  DISPLAY",
            Tab::Audio => "PAUSED  /  AUDIO",
            Tab::Confirm(Action::Exit) => "EXIT GAME?",
            Tab::Confirm(_) => "RETURN TO LOBBY?",
            Tab::Scores => return,
        };
        let zoom = self.display.text_scale();
        ui.text(x, y + 8. * k, 3.4 * k * zoom, title, WHITE);
        ui.rect(x, y + 54. * k, 912. * k, 2. * k, CYAN, 1.);
        let step = self.row_step();
        for i in 0..self.count() {
            let top = y + (TOP + step * i as f32) * k;
            let selected = i == self.index;
            let fg = if selected { INK } else { WHITE };
            ui.rect(
                x,
                top,
                584. * k,
                (step - 4.) * k,
                if selected { CYAN } else { SLATE },
                1.,
            );
            let row = match self.tab {
                Tab::Display => Some(DISPLAY[i]),
                Tab::Audio => Some(AUDIO[i]),
                _ => None,
            };
            let label = match row {
                Some(row) => LABELS[row as usize],
                None if self.tab == Tab::Main => MAIN[self.item(i)],
                None if i == 0 => "CANCEL",
                None if self.tab == Tab::Confirm(Action::Exit) => "EXIT GAME",
                _ => "LEAVE MATCH",
            };
            let font = (1.87 * zoom).min((step - 6.) / 9.);
            let baseline = top + (step - 4. - font * 7.) * 0.5 * k;
            ui.text(x + 14. * k, baseline, k * font, label, fg);
            if let Some(row) = row
                && row != Row::Back
            {
                let value = if let Some(field) = row.setting() {
                    self.monitors.label(&self.display, field)
                } else {
                    row.audio_label(self.mix)
                };
                let accent = if selected { INK } else { CYAN };
                ui.text(x + 284. * k, top + 8. * k, k * 1.9, "<", accent);
                ui.centered(
                    x + 424. * k,
                    baseline,
                    k * 222.,
                    k * font,
                    &value,
                    accent,
                );
                ui.text(x + 552. * k, top + 8. * k, k * 1.9, ">", accent);
            }
        }
        let side = x + 615. * k;
        ui.text(
            side,
            y + 86. * k,
            2.1 * k,
            if self.split { "SPLIT SCREEN" } else { "SOLO" },
            GOLD,
        );
        for i in 0..ui.operators.len().min(if self.split { 2 } else { 1 }) {
            let name = &ui.operators[i];
            ui.centered(
                side + 140. * k,
                y + (128. + i as f32 * 29.) * k,
                k * 280.,
                k * 1.85,
                &format!("P{} / {name}", i + 1),
                WHITE,
            );
        }
        if matches!(self.tab, Tab::Confirm(_)) {
            ui.text(side, y + 226. * k, 1.75 * k, "ENDS THE CURRENT MATCH", RED);
            if self.split {
                ui.text(side, y + 255. * k, 1.75 * k, "FOR BOTH PLAYERS", RED);
            }
        }
        let (message, color) = if self.missing {
            ("RECONNECT BOTH PADS   /   NEW PAD: PRESS START TO JOIN", GOLD)
        } else if self.error {
            ("COULD NOT OPEN INFORMATION", RED)
        } else {
            ui.commands(x,y+500.*k,k,pad,if self.tab==Tab::Main{"RESUME"}else{"BACK"});
            return;
        };
        ui.text(x, y + 494. * k, 1.8 * k, message, color);
    }
}

impl Options {
    // Compare to defaults first: untouched seats must not acquire a new override.
    pub(in super::super) fn keep_match_settings(&mut self, session: &Session<'_>) -> bool {
        self.keep_settings(
            &session.controls.layout[..session.game.players.len()],
            &session.display,
            session.mix,
        )
    }
    fn keep_settings(
        &mut self,
        layouts: &[bindings::Layout],
        display: &display::Settings,
        mix: audio::Mix,
    ) -> bool {
        let mut changed = false;
        for (seat, layout) in layouts.iter().enumerate() {
            let owner = self.owners[seat];
            if self.layout_for(owner) != *layout {
                self.layouts.insert(owner, layout.clone());
                changed = true;
            }
        }
        let owner = self.owners[0];
        if self.mix_for(owner) != mix {
            self.mixes.insert(owner, mix);
            changed = true;
        }
        if self.display_for(owner) != *display {
            self.displays.insert(owner, display.clone());
            changed = true;
        }
        changed
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use KeyCode::{ArrowDown, ArrowRight, ArrowUp, Enter, Escape};
    fn menu(split: bool) -> Menu {
        Menu::new(
            split,
            display::Screens::default(),
            Default::default(),
            Default::default(),
            audio::Mix::from_percent(50),
        )
    }
    fn press(menu: &mut Menu, b: u16) -> Action {
        menu.pad(b, b, Path::new("."))
    }
    #[test]
    fn windows_audit_pause_binding_toggles_without_stealing_pad_navigation() {
        let mut m = menu(false);
        let root = Path::new(".");
        assert_eq!(m.keyboard(KeyCode::KeyP, root), Action::Resume);
        m.layouts[0].rekey(9, ArrowDown);
        assert_eq!(press(&mut m, XINPUT_GAMEPAD_DPAD_DOWN), Action::Stay);
        assert_eq!(m.index, 1);
        assert_eq!(m.keyboard(ArrowDown, root), Action::Resume);
        m.missing = true;
        assert_eq!(m.keyboard(ArrowDown, root), Action::Stay);
        assert_eq!(menu(true).keyboard(KeyCode::KeyP, root), Action::Stay);
    }
    #[test]
    fn feedback_fallback_stays_paused_and_restores_the_row() {
        for split in [false, true] {
            for item in [8, 9] {
                let mut m = menu(split);
                m.index = item - usize::from(!split);
                for close in [XINPUT_GAMEPAD_B, XINPUT_GAMEPAD_A] {
                    assert_eq!(press(&mut m, XINPUT_GAMEPAD_A), Action::Stay);
                    assert!(m.reading.is_some());
                    assert_eq!(press(&mut m, close), Action::Stay);
                    assert!(m.reading.is_none() && m.tab == Tab::Main);
                    assert_eq!(m.item(m.index), item);
                }
            }
        }
    }
    #[test]
    fn pause_guide_returns_to_its_row_and_never_quits_play() {
        for split in [false, true] {
            let mut m = menu(split);
            for _ in 0..3 {
                press(&mut m, XINPUT_GAMEPAD_DPAD_UP);
            }
            let row = m.index;
            assert_eq!(press(&mut m, XINPUT_GAMEPAD_A), Action::Stay);
            assert!(m.reading.is_some());
            let now = Instant::now();
            let axes = if split { [None, Some(-1.)] } else { [Some(-1.), None] };
            assert_eq!(m.reading_input(axes, 0, now), 0);
            assert_eq!(m.reading_input([Some(0.); 2], 0, now), 0);
            let scroll = m.reading_input(axes, 0, now);
            assert_eq!(scroll, XINPUT_GAMEPAD_DPAD_DOWN);
            assert_eq!(press(&mut m, scroll), Action::Stay);
            assert_eq!(press(&mut m, XINPUT_GAMEPAD_B), Action::Stay);
            assert_eq!(press(&mut m, XINPUT_GAMEPAD_A), Action::Stay);
            assert_eq!(m.reading_input(axes, 0, now + std::time::Duration::from_secs(1)), 0);
            assert_eq!(press(&mut m, XINPUT_GAMEPAD_RIGHT_SHOULDER), Action::Stay);
            assert_eq!(press(&mut m, XINPUT_GAMEPAD_B), Action::Stay);
            assert!(m.reading.is_none() && m.tab == Tab::Main);
            assert_eq!(m.index, row);
        }
    }
    #[test]
    fn exit_requires_an_explicit_choice_even_after_two_confirms() {
        for split in [false, true] {
            for (up, action) in [(1, Action::Exit), (2, Action::Lobby)] {
                let mut m = menu(split);
                for _ in 0..up {
                    press(&mut m, XINPUT_GAMEPAD_DPAD_UP);
                }
                assert_eq!(press(&mut m, XINPUT_GAMEPAD_A), Action::Stay);
                assert_eq!(press(&mut m, XINPUT_GAMEPAD_A), Action::Stay);
                assert!(m.tab == Tab::Main);
                press(&mut m, XINPUT_GAMEPAD_A);
                press(&mut m, XINPUT_GAMEPAD_DPAD_DOWN);
                assert_eq!(press(&mut m, XINPUT_GAMEPAD_A), action);
            }
        }
    }
    #[test]
    fn disconnect_and_back_from_standings_cannot_end_or_auto_resume_match() {
        let mut m = menu(true);
        m.missing = true;
        for b in [XINPUT_GAMEPAD_START, XINPUT_GAMEPAD_A, XINPUT_GAMEPAD_B] {
            assert_eq!(press(&mut m, b), Action::Stay);
        }
        press(&mut m, XINPUT_GAMEPAD_DPAD_DOWN);
        press(&mut m, XINPUT_GAMEPAD_A);
        assert!(m.scores());
        m.missing = false;
        assert_eq!(press(&mut m, 0), Action::Stay);
        assert_eq!(press(&mut m, XINPUT_GAMEPAD_B), Action::Stay);
        assert!(!m.scores());
        assert_eq!(press(&mut m, XINPUT_GAMEPAD_START), Action::Resume);
    }
    #[test]
    fn settings_route_only_to_the_correct_owner_and_preserve_inactive_layouts() {
        let mut o = Options::default();
        o.owners = [2, 0];
        o.split = true;
        let mut m = menu(true);
        m.layouts = o.owners.map(|id| o.layout_for(id));
        assert!(!o.keep_settings(&m.layouts, &m.display, m.mix));
        let initial = m.layouts[0].clone();
        let root = Path::new(".");
        for k in [
            ArrowDown, ArrowDown, ArrowDown, Enter, ArrowDown, ArrowRight, Escape,
        ] {
            assert_eq!(m.key(k, root), Action::Stay);
        }
        assert_eq!(m.layouts[1], initial, "cancel leaked P2 binding");
        for k in [
            Enter, ArrowDown, ArrowRight, ArrowUp, ArrowUp, ArrowUp, Enter,
        ] {
            assert_eq!(m.key(k, root), Action::Stay);
        }
        assert_eq!(m.layouts[1].sensitivity, initial.sensitivity + 5);
        assert_eq!(m.layouts[0], initial);
        for k in [
            ArrowDown, Enter, ArrowRight, Escape, ArrowDown, Enter, ArrowUp, ArrowUp, Enter, Escape,
        ] {
            assert_eq!(m.key(k, root), Action::Stay);
        }
        assert!(m.display.mobile_hud);
        assert_eq!(m.mix.master, 600);
        assert!(o.keep_settings(&m.layouts, &m.display, m.mix));
        assert_eq!(o.layout_for(0), m.layouts[1]);
        assert_eq!(o.layout_for(2), initial);
        assert_eq!(o.mix_for(2), m.mix);
        assert_eq!(o.mix_for(0).master, 500);
        assert!(o.display_for(2).mobile_hud);
        assert!(!o.display_for(0).mobile_hud);
        assert!(!o.has_personal_settings(1));
        assert!(!o.keep_settings(&m.layouts[..1], &m.display, m.mix));
        assert_eq!(o.layout_for(0), m.layouts[1]);
    }
    #[test]
    fn display_rows_reachable_by_pad_and_scaled_mouse_without_hitting_footer() {
        let mut m = menu(true);
        for _ in 0..5 {
            press(&mut m, XINPUT_GAMEPAD_DPAD_DOWN);
        }
        press(&mut m, XINPUT_GAMEPAD_A);
        assert!(m.tab == Tab::Display);
        for _ in 0..4 {
            press(&mut m, XINPUT_GAMEPAD_DPAD_UP);
        }
        assert!(DISPLAY[m.index] == Row::SplitQuality);
        press(&mut m, XINPUT_GAMEPAD_DPAD_LEFT);
        assert_eq!(m.display.match_presentation(2).0, 67);
        press(&mut m, XINPUT_GAMEPAD_DPAD_DOWN);
        press(&mut m, XINPUT_GAMEPAD_A);
        assert!(m.display.diagnostics);
        let size = PhysicalSize::new(1281, 721);
        let (x, y, k) = layout(size);
        let step = m.row_step();
        let bottom = TOP + step * m.count() as f32;
        assert!(bottom < 494.);
        for (row, offset) in [(Row::Diagnostics, 11.), (Row::Back, 13.)] {
            m.pointer = [x + 44. * k, y + (TOP + step * offset + 8.) * k];
            assert_eq!(m.pointer(size, true, Path::new(".")), Action::Stay);
            if row == Row::Diagnostics {
                assert!(!m.display.diagnostics);
            }
        }
        assert!(m.tab == Tab::Main);
        assert_eq!(m.index, 5);
    }
    #[test]
    fn windows_audit_pause_footer_select_and_back_follow_visible_prompts() {
        for size in [PhysicalSize::new(1281, 721), PhysicalSize::new(2560, 1080)] {
            let mut m = menu(false);
            let (x, y, k) = layout(size);
            let click = |m: &mut Menu, at: f32| {
                m.pointer = [x + at * k, y + 500. * k];
                m.pointer(size, true, Path::new("."))
            };
            m.index = 3;
            assert_eq!(click(&mut m, 90.), Action::Stay);
            assert!(m.tab == Tab::Audio);
            assert_eq!(click(&mut m, 210.), Action::Stay);
            assert!(m.tab == Tab::Main);
            assert_eq!(click(&mut m, 210.), Action::Resume);
            m.missing = true;
            assert_eq!(click(&mut m, 90.), Action::Stay);
            assert!(m.tab == Tab::Main);
        }
    }
    #[test]
    fn solo_menu_respects_scaled_mouse_hits_and_separators() {
        for size in [
            PhysicalSize::new(960, 564),
            PhysicalSize::new(1281, 721),
            PhysicalSize::new(2560, 1080),
        ] {
            let mut m = menu(false);
            let (x, y, k) = layout(size);
            let mut click = |a, b| {
                m.pointer = [x + a * k, y + (TOP + b) * k];
                m.pointer(size, true, Path::new("."))
            };
            assert_eq!(click(44., STEP - 1.), Action::Stay);
            assert_eq!(click(44., 3. * STEP + 4.), Action::Stay);
            assert_eq!(click(281., 4.), Action::Stay);
            assert_eq!(click(44., 5. * STEP + 4.), Action::Stay);
            assert_eq!(click(44., 4.), Action::Resume);
            assert_eq!(m.mix.master, 400);
        }
    }
}
