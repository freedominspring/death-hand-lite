use super::*;
use bindings::{KEYS, Layout, PAD, VERTICAL};

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn mouse_ignores_gaps_between_controls_and_categories() {
        let mut e = Editor::new(Layout::default());
        let pos = (10., 20., 2.);
        assert_eq!(e.hit([120., 20.+2.*(TOP+25.)], pos, true), None);
        assert_eq!(e.hit([120., 20.+2.*(TOP+27.)], pos, true), Some(KeyCode::Enter));
        assert_eq!(e.row, 2);
        e.hit([10.+2.*181., 144.], pos, true);
        assert_eq!(e.row, 2);
    }
    #[test]
    fn controls_footer_clicks_match_glyphs_without_capturing_mouse_hover() {
        let mut editor = Editor::new(Layout::default());
        let pos = (8.,12.,1.5);
        let at = |u: f32| [8.+1.5*u,12.+1.5*508.];
        for (x,key) in [(25.,KeyCode::Enter),(185.,KeyCode::Escape),
                        (374.,KeyCode::PageUp),(432.,KeyCode::PageDown)] {
            assert_eq!(editor.hit(at(x),pos,false),None);
            assert_eq!(editor.hit(at(x),pos,true),Some(key));
        }
        assert_eq!(editor.hit(at(320.),pos,true),None);
        editor.waiting = true;
        assert_eq!(editor.hit(at(432.),pos,true),None);
        assert_eq!(editor.hit(at(25.),pos,true),Some(KeyCode::Escape));
    }
    #[test]
    fn every_row_captures_the_displayed_action() {
        for (index, (_, _, key, _)) in KEYS.iter().enumerate() {
            let mut e = Editor::new(Layout::default());
            e.select(2 + index / 12);
            e.row = index % 12 + 1;
            e.nav(KeyCode::Enter);
            e.nav(KeyCode::KeyI);
            assert_eq!(e.draft.keys[index], KeyCode::KeyI);
            assert!(e.draft.valid());
            e.nav(KeyCode::Enter);
            e.nav(*key);
            assert_eq!(e.draft, Layout::default());
        }
        for i in 0..PAD.len() {
            let mut e = Editor::new(Layout::default());
            e.select(1);
            e.row = i + 1;
            e.nav(KeyCode::Enter);
            let key = PAD[(i + 1) % PAD.len()].2;
            assert!(e.pad(key, false));
            assert_eq!(e.draft.pad[i], key);
            assert!(e.draft.valid());
            e.nav(KeyCode::Enter);
            assert!(e.pad(0, true));
            assert!(!e.capturing());
        }
    }
}

const TABS: [&str; 5] = ["LOOK", "CONTROLLER", "MOVEMENT", "COMBAT", "GEAR"];
const SETTINGS: [&str; 5] = [
    "Look speed",
    "Vertical speed",
    "Invert stick Y",
    "Aim down sights",
    "Mouse acceleration",
];
const TOP: f32 = 103.;
const HEIGHT: f32 = 26.;
pub(super) enum Action {
    Stay,
    Save,
    Cancel,
}
pub(super) struct Editor {
    pub draft: Layout,
    tab: usize,
    row: usize,
    waiting: bool,
    note: &'static str,
}
pub(super) fn speed(layout: &mut Layout, delta: isize) {
    layout.sensitivity = (layout.sensitivity as isize + delta * 5).clamp(45, 200) as u32;
}
impl Editor {
    pub fn new(draft: Layout) -> Self {
        Self {
            draft,
            tab: 0,
            row: 0,
            waiting: false,
            note: "",
        }
    }
    pub fn capture_id(&self) -> u8 {
        219 + self.tab as u8
    }
    fn count(&self) -> usize {
        if self.tab == 0 { SETTINGS.len() } else { 12 }
    }
    fn action(&self) -> usize {
        self.tab.saturating_sub(2) * 12 + (self.row - 1)
    }
    fn select(&mut self, tab: usize) {
        self.tab = tab;
        self.row = 0;
        self.note = "";
    }
    fn adjust(&mut self, d: isize) {
        let n = self.action();
        let draft = &mut self.draft;
        match self.tab {
            0 => match self.row - 1 {
                0 => speed(draft, d),
                1 => {
                    let index = VERTICAL.iter().position(|v| *v == draft.vertical).unwrap();
                    draft.vertical = VERTICAL[cycle(index, d, VERTICAL.len())];
                }
                2 => draft.invert = !draft.invert,
                3 => draft.toggle = !draft.toggle,
                _ => draft.accel = (draft.accel as isize + d * 5).clamp(0, 100) as u32,
            },
            1 => {
                let index = PAD.iter().position(|v| v.2 == draft.pad[n]).unwrap();
                draft.rebutton(n, PAD[cycle(index, d, PAD.len())].2);
            }
            _ => {
                draft.cycle_key(n, d);
            }
        }
    }
    pub fn nav(&mut self, key: KeyCode) -> Action {
        use KeyCode::*;
        if self.waiting {
            if key == Escape {
                self.waiting = false;
                self.note = "";
            } else if self.tab >= 2 {
                if self.draft.rekey(self.action(), key) {
                    self.waiting = false;
                    self.note = "";
                } else {
                    self.note = "Reserved key. Choose another.";
                }
            }
            return Action::Stay;
        }
        self.note = "";
        let count = self.count();
        match key {
            Escape => return Action::Cancel,
            ArrowDown | KeyS => self.row = cycle(self.row, 1, count + 4),
            ArrowUp | KeyW => self.row = cycle(self.row, -1, count + 4),
            PageUp => self.select(cycle(self.tab, -1, TABS.len())),
            PageDown | Tab => self.select(cycle(self.tab, 1, TABS.len())),
            ArrowLeft | ArrowRight | KeyA | KeyD | Space | Enter => {
                let activate = matches!(key, Space | Enter);
                let d = if matches!(key, KeyA | ArrowLeft) {
                    -1
                } else {
                    1
                };
                if self.row == 0 {
                    self.select(cycle(self.tab, d, TABS.len()));
                } else if self.row <= count {
                    if self.tab != 0 && activate {
                        self.waiting = true;
                    } else {
                        self.adjust(d);
                    }
                } else if activate {
                    if self.row == count + 1 {
                        let default = Layout::default();
                        match self.tab {
                            0 => {
                                self.draft = Layout {
                                    device: self.draft.device,
                                    keys: self.draft.keys,
                                    pad: self.draft.pad,
                                    ..default
                                }
                            }
                            1 => self.draft.pad = default.pad,
                            _ => self.draft.keys = default.keys,
                        }
                        self.note = "Defaults restored in preview.";
                    } else if self.row == count + 2 {
                        return Action::Save;
                    } else {
                        return Action::Cancel;
                    }
                }
            }
            _ => {}
        }
        Action::Stay
    }
    pub fn pad(&mut self, edges: u16, disconnected: bool) -> bool {
        if !self.waiting {
            return false;
        }
        if disconnected
            || edges & (XINPUT_GAMEPAD_START | XINPUT_GAMEPAD_BACK) != 0
            || self.tab != 1 && edges & XINPUT_GAMEPAD_B != 0
        {
            self.waiting = false;
            self.note = "";
        } else if self.tab == 1
            && edges.count_ones() == 1
            && self.draft.rebutton(self.action(), edges)
        {
            self.waiting = false;
            self.note = "";
        }
        true
    }
    pub fn capturing(&self) -> bool {
        self.waiting
    }
    pub fn hit(
        &mut self,
        [px, py]: [f32; 2],
        (x, y, k): (f32, f32, f32),
        click: bool,
    ) -> Option<KeyCode> {
        if k <= 0. {
            return None;
        }
        let (u, v) = ((px - x) / k, (py - y) / k);
        if !(0.0..912.).contains(&u) {
            return None;
        }
        if click && (493. ..523.).contains(&v) {
            if self.waiting { return (u < 246.).then_some(KeyCode::Escape); }
            if u < 144. { return Some(KeyCode::Enter); }
            if (148. ..292.).contains(&u) { return Some(KeyCode::Escape); }
            if (346. ..402.).contains(&u) { return Some(KeyCode::PageUp); }
            if (404. ..460.).contains(&u) { return Some(KeyCode::PageDown); }
        }
        if self.waiting { return None; }
        if (51.0..89.).contains(&v) && u % 182.4 < 180. {
            self.row = 0;
            if click {
                self.select(((u / 182.4) as usize).min(TABS.len() - 1));
            }
            return None;
        }
        if u >= 539. || v < TOP || (v - TOP) % HEIGHT >= 24. {
            return None;
        }
        let row = ((v - TOP) / HEIGHT) as usize + 1;
        if row > self.count() + 3 {
            return None;
        }
        self.row = row;
        Some(if row <= self.count() && (260.0..331.).contains(&u) {
            KeyCode::ArrowLeft
        } else if row <= self.count() && u >= 475. {
            KeyCode::ArrowRight
        } else {
            KeyCode::Enter
        })
    }
    fn value(&self, row: usize) -> (&'static str, String) {
        let p = &self.draft;
        match self.tab {
            0 => (
                SETTINGS[row],
                match row {
                    0 => format!("{}%", p.sensitivity),
                    1 => format!("{}%", p.vertical),
                    2 => if p.invert { "On" } else { "Off" }.into(),
                    3 => if p.toggle { "Toggle" } else { "Hold" }.into(),
                    _ => format!("{}%", p.accel),
                },
            ),
            1 => (
                PAD[row].0,
                PAD.iter().find(|v| v.2 == p.pad[row]).unwrap().1.into(),
            ),
            _ => {
                let n = (self.tab - 2) * 12 + row;
                (KEYS[n].1, bindings::label(p.keys[n]))
            }
        }
    }
    pub fn paint(&self, ui: &mut Canvas, (x, y, k): (f32, f32, f32), label: &str, seat: usize, pad: bool) {
        ui.text(x, y + 6. * k, 3.2 * k, "CONTROLS", WHITE);
        ui.centered(
            x + 716. * k,
            y + 13. * k,
            392. * k,
            2.2 * k,
            &format!("P{}  /  {label}", seat + 1),
            GOLD,
        );
        for (i, name) in TABS.iter().enumerate() {
            let left = x + 182.4 * i as f32 * k;
            let selected = i == self.tab;
            ui.rect(
                left,
                y + 51. * k,
                180. * k,
                38. * k,
                if selected {
                    if self.row == 0 { GOLD } else { CYAN }
                } else {
                    SLATE
                },
                1.,
            );
            ui.centered(
                left + 90. * k,
                y + 64. * k,
                170. * k,
                1.87 * k,
                name,
                if selected { INK } else { WHITE },
            );
        }
        let n = self.count();
        for i in 0..n + 3 {
            let chosen = self.row == i + 1;
            let top = y + (TOP + i as f32 * HEIGHT) * k;
            ui.rect(
                x,
                top,
                539. * k,
                24. * k,
                if chosen { GOLD } else { SLATE },
                1.,
            );
            let fg = if chosen { INK } else { WHITE };
            if i < n {
                let (name, mut value) = self.value(i);
                if self.waiting && chosen {
                    value = "...".into();
                }
                ui.text(x + 13. * k, top + 6. * k, 1.85 * k, name, fg);
                if self.tab != 0 && !(self.waiting && chosen) {
                    ui.button(x+403.*k,top+12.*k,118.*k,25.*k,self.tab==1,&value);
                } else {
                    ui.centered(x+403.*k,top+6.*k,140.*k,1.85*k,&value,if chosen {INK} else {CYAN});
                }
                ui.text(x + 290. * k, top + 6. * k, 1.85 * k, "<", fg);
                ui.text(x + 499. * k, top + 6. * k, 1.85 * k, ">", fg);
            } else {
                let reset = match self.tab {
                    0 => "Reset look",
                    1 => "Reset controller",
                    _ => "Reset all keys",
                };
                ui.text(
                    x + 13. * k,
                    top + 6. * k,
                    1.85 * k,
                    [reset, "Apply", "Cancel"][i - n],
                    if !chosen && i == n + 1 { GREEN } else { fg },
                );
            }
        }
        let left = x + 561. * k;
        ui.rect(left, y + TOP * k, 351. * k, 388. * k, SLATE, 1.);
        let heading = if self.waiting {
            if self.tab == 1 {
                "PRESS A BUTTON"
            } else {
                "PRESS A KEY"
            }
        } else {
            "GAMEPLAY"
        };
        ui.text(left + 19. * k, y + 126. * k, k * 2.45, heading, GOLD);
        let controller = self.tab == 1 || (self.tab == 0 && pad);
        use death_hand_lite_shell::arena::{SMART_USE, RELOAD, SWITCH};
        let reload = self.draft.action_hint(if controller { SMART_USE } else { RELOAD },controller);
        let swap = self.draft.action_hint(SWITCH,controller);
        let hints = if controller {
            [("RT","Fire"), ("LT","Aim"), (&*reload,"Use / reload"),
             (&*swap,"Swap / hold for wheel"), ("START","Pause"), ("VIEW","Map / hold for scores")]
        } else {
            [("LMB","Fire"), ("RMB","Aim"), (&*reload,"Reload"),
             (&*swap,"Swap weapon"), ("ESC","Pause"), ("ARROWS","Navigate menus")]
        };
        for (i, (button, action)) in hints.into_iter().enumerate() {
            let cy = y+(166.+i as f32*29.)*k;
            ui.button(left+58.*k,cy,92.*k,30.*k,controller,button);
            ui.menu_text([left+110.*k,cy,225.*k,1.85*k],false,action,WHITE);
        }
        for (i, line) in [
            "Shared keys swap actions.",
            "Menu buttons stay fixed.",
            self.note,
        ]
        .iter()
        .enumerate()
        {
            ui.text(
                left + 19. * k,
                y + (340. + i as f32 * 28.) * k,
                k * 1.7,
                line,
                if i == 2 { GOLD } else { GRAY },
            );
        }
        if self.waiting {
            ui.button(x+32.*k,y+508.*k,62.*k,30.*k,pad,if pad {"VIEW"} else {"ESC"});
            ui.menu_text([x+76.*k,y+508.*k,240.*k,1.8*k],false,"CANCEL BINDING",WHITE);
        } else {
            ui.commands(x,y+508.*k,k,pad,"CANCEL");
            ui.paging(x+346.*k,y+508.*k,k,pad,"CATEGORY");
        }
    }
}
