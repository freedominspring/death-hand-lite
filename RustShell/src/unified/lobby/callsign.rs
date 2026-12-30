//! A single keyboard grid for mouse and pad, plus direct physical typing.
use super::*;
const KEYS: &[u8; 40] = b"ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_- <";
const COLS: usize = 10;
pub(super) enum Action {
    Stay,
    Cancel,
    Saved(usize),
}
pub(super) struct Editor {
    text: String,
    at: usize,
    error: String,
}
impl Editor {
    pub fn new() -> Self {
        Self {
            text: String::new(),
            at: 0,
            error: String::new(),
        }
    }
    fn add(&mut self, c: u8) {
        self.error.clear();
        if c == b'<' {
            self.text.pop();
            return;
        }
        if self.text.len() < 18 && (c.is_ascii_alphanumeric() || b" _-".contains(&c)) {
            self.text.push(c.to_ascii_uppercase() as char);
        }
    }
    pub fn typed(&mut self, s: &str) {
        if s.len() == 1 {
            self.add(s.as_bytes()[0]);
        }
    }
    pub fn nav(
        &mut self,
        key: KeyCode,
        save: impl FnOnce(&str) -> std::io::Result<usize>,
    ) -> Action {
        use KeyCode::*;
        let mut submit = false;
        match key {
            Escape => return Action::Cancel,
            Enter | NumpadEnter => submit = true,
            Backspace => self.add(b'<'),
            ArrowUp => self.at = cycle(self.at, -10, 50),
            ArrowDown => self.at = cycle(self.at, 10, 50),
            ArrowLeft | ArrowRight => {
                let step = if key == ArrowRight { 1 } else { -1 };
                self.at = self.at / COLS * COLS
                    + cycle(
                        self.at % COLS,
                        if self.at >= 40 { step * 5 } else { step },
                        COLS,
                    );
            }
            Space if self.at >= 45 => submit = true,
            Space if self.at >= 40 => return Action::Cancel,
            Space => self.add(KEYS[self.at]),
            _ => {}
        }
        if submit {
            let alias = self.text.trim();
            if alias.is_empty() {
                self.error = "Enter a name".into();
                return Action::Stay;
            }
            match save(alias) {
                Err(e) => self.error = e.to_string(),
                Ok(id) => return Action::Saved(id),
            }
        }
        Action::Stay
    }
    pub fn hit(&mut self, [px, py]: [f32; 2], (x, y, k): (f32, f32, f32)) -> bool {
        if k <= 0. {
            return false;
        }
        let (u, v) = ((px - x) / k - 136., (py - y) / k - 156.);
        if !(0.0..640.).contains(&u) || !(0.0..290.).contains(&v) || v % 58. >= 53. {
            return false;
        }
        let row = (v / 58.) as usize;
        let width = if row == 4 { 320. } else { 64. };
        if u % width >= width - 5. {
            return false;
        }
        self.at = row * COLS + (u / 64.) as usize;
        true
    }
    pub fn paint(&self, ui: &mut Canvas, layout: (f32, f32, f32), label: &str) {
        self.paint_as(ui, layout, &format!("CALLSIGN  /  {label}"), "SAVE");
    }
    pub fn paint_as(&self, ui: &mut Canvas, (x, y, k): (f32, f32, f32), title: &str, action: &str) {
        ui.rect(x + 108. * k, y + 26. * k, 696. * k, 462. * k, SLATE, 1.);
        ui.centered(x + 456. * k, y + 54. * k, 630. * k, 2. * k, title, GRAY);
        ui.centered(
            x + 456. * k,
            y + 97. * k,
            630. * k,
            3. * k,
            &format!("{}_", self.text),
            CYAN,
        );
        for i in 0..42 {
            let row = i / COLS;
            let col = i % COLS;
            let w = if row == 4 { 320. } else { 64. };
            let l = x + (136. + col as f32 * w) * k;
            let t = y + (156. + row as f32 * 58.) * k;
            let on = if i >= 40 {
                self.at / 5 == 8 + col
            } else {
                self.at == i
            };
            let label = match i {
                38 => "SPACE".into(),
                39 => "DEL".into(),
                40 => "CANCEL".into(),
                41 => action.into(),
                _ => (KEYS[i] as char).to_string(),
            };
            ui.rect(l, t, (w - 5.) * k, 53. * k, if on { GOLD } else { INK }, 1.);
            ui.centered(
                l + (w - 5.) * 0.5 * k,
                t + 19. * k,
                (w - 9.) * k,
                2.1 * k,
                &label,
                if on { INK } else { WHITE },
            );
        }
        ui.centered(
            x + 456. * k,
            y + 457. * k,
            650. * k,
            1.75 * k,
            &self.error,
            RED,
        );
    }
}
