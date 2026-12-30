//! Keep the visible seat and the active profile distinct while browsing.
use super::*;
const PAGE: usize = 8;
pub(super) struct Picker {
    row: usize,
    count: usize,
    active: usize,
    occupied: Option<usize>,
    page: usize,
}
#[derive(Debug, PartialEq)]
pub(super) enum Action {
    Stay,
    Close,
    Select(usize),
    Create,
}
impl Picker {
    pub fn new(active: usize, count: usize, occupied: Option<usize>) -> Self {
        Self {
            row: active + 1,
            count,
            active,
            occupied,
            page: active / PAGE,
        }
    }
    pub fn nav(&mut self, key: KeyCode) -> Action {
        use KeyCode::*;
        match key {
            Escape => return Action::Close,
            Enter | NumpadEnter | Space => {
                return match self.row {
                    0 if self.count < MAX_PROFILES => Action::Create,
                    0 => Action::Stay,
                    row if row > self.count => Action::Close,
                    row if self.occupied == Some(row - 1) => Action::Stay,
                    row => Action::Select(row - 1),
                };
            }
            Home => self.row = 0,
            End => self.row = self.count + 1,
            ArrowUp | KeyW => self.row = cycle(self.row, -1, self.count + 2),
            ArrowDown | KeyS => self.row = cycle(self.row, 1, self.count + 2),
            ArrowLeft | KeyA | PageUp => self.row = self.row.saturating_sub(PAGE),
            ArrowRight | KeyD | PageDown => self.row = (self.row + PAGE).min(self.count + 1),
            _ => return Action::Stay,
        }
        self.page = (self.row.clamp(1, self.count) - 1) / PAGE;
        Action::Stay
    }
    pub fn hit(&mut self, [px, py]: [f32; 2], (x, y, k): (f32, f32, f32)) -> Option<KeyCode> {
        if k <= 0. {
            return None;
        }
        let (u, v) = ((px - x) / k, (py - y) / k);
        if !(54.0..858.).contains(&u) {
            return None;
        }
        if (65.0..101.).contains(&v) {
            self.row = 0;
        } else if (455.0..491.).contains(&v) {
            self.row = self.count + 1;
        } else if (115.0..443.).contains(&v) && (v - 115.) % 41. < 37. {
            let id = self.page * PAGE + ((v - 115.) / 41.) as usize;
            if id >= self.count {
                return None;
            }
            self.row = id + 1;
        } else {
            return None;
        }
        Some(KeyCode::Enter)
    }
    pub fn paint(
        &self,
        ui: &mut Canvas,
        roster: &Roster,
        table: &LevelTable,
        seat: usize,
        (x, y, k): (f32, f32, f32),
    ) {
        ui.text(
            x + 54. * k,
            y + 16. * k,
            3. * k,
            &format!("P{}  /  PROFILES", seat + 1),
            WHITE,
        );
        ui.text(
            x + 660. * k,
            y + 24. * k,
            1.65 * k,
            &format!("PAGE {} / {}", self.page + 1, self.count.div_ceil(PAGE)),
            GRAY,
        );
        let row = |ui: &mut Canvas, slot: usize, top: f32, blocked: bool| {
            let focus = self.row == slot;
            ui.rect(
                x + 54. * k,
                y + top * k,
                804. * k,
                36. * k,
                if focus { CYAN } else { SLATE },
                if blocked { 0.45 } else { 1. },
            );
            if focus {
                INK
            } else if blocked {
                GRAY
            } else {
                WHITE
            }
        };
        for (slot, top, name) in [
            (
                0,
                65.,
                if self.count >= MAX_PROFILES {
                    "PROFILE LIMIT REACHED"
                } else {
                    "+  NEW PROFILE"
                },
            ),
            (self.count + 1, 455., "BACK"),
        ] {
            let ink = row(ui, slot, top, slot == 0 && self.count >= MAX_PROFILES);
            ui.text(x + 73. * k, y + (top + 11.) * k, 1.8 * k, name, ink);
        }
        let start = self.page * PAGE;
        for id in start..self.count.min(start + PAGE) {
            let p = &roster[id];
            let top = 115. + (id - start) as f32 * 41.;
            let other = self.occupied == Some(id);
            let ink = row(ui, id + 1, top, other);
            let cy = y + (top + 11.) * k;
            ui.centered(x + 232. * k, cy, 328. * k, 1.85 * k, &p.label(id), ink);
            ui.centered(
                x + 453. * k,
                cy,
                90. * k,
                1.65 * k,
                &format!("LV {}", table.level(p.xp)),
                ink,
            );
            ui.centered(
                x + 585. * k,
                cy,
                154. * k,
                1.55 * k,
                &format!("{} XP", p.xp),
                ink,
            );
            if p.pin.is_some() {
                ui.text(x + 685. * k, cy, 1.6 * k, "PIN", ink);
            }
            let status = if other {
                "IN USE"
            } else if self.active == id {
                "ACTIVE"
            } else {
                ""
            };
            ui.text(x + 755. * k, cy, 1.6 * k, status, ink);
        }
        ui.menu_actions(x, y+508.*k, k, "SELECT", "BACK");
        ui.paging(x+350.*k,y+508.*k,k,ui.menu_pad,"PAGE");
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn page_mouse_and_pad_exclude_other_seat() {
        let mut panel = Picker::new(7, 10, Some(8));
        panel.nav(KeyCode::ArrowDown);
        assert_eq!(panel.page, 1);
        assert_eq!(panel.nav(KeyCode::Enter), Action::Stay);
        let k = panel.hit([90., 165.], (0., 0., 1.)).unwrap();
        assert_eq!(panel.nav(k), Action::Select(9));
        assert_eq!(panel.hit([90., 220.], (0., 0., 1.)), None);
        panel.nav(KeyCode::Home);
        assert_eq!(panel.nav(KeyCode::Enter), Action::Create);
        panel.nav(KeyCode::ArrowUp);
        assert_eq!(panel.nav(KeyCode::Enter), Action::Close);
        let mut full = Picker::new(MAX_PROFILES - 1, MAX_PROFILES, None);
        full.nav(KeyCode::Home);
        assert_eq!(full.nav(KeyCode::Enter), Action::Stay);
    }
}
