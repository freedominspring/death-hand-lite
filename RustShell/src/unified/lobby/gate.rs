//! Gate each protected seat at deployment. The dialog is ephemeral and never
//! writes entered digits or a verification result into the options file.
use super::super::pin::Pin;
use super::*;

#[derive(Default, Clone, Copy)]
pub(super) enum Purpose {
    #[default]
    Deploy,
    Wallet,
    Controls,
    Rename,
    Remove,
    Set,
    Confirm,
    Kit(isize, bool),
}

#[derive(Default)]
pub(super) struct Gate {
    purpose: Purpose,
    pending: Option<Pin>,
    seat: usize,
    selected: usize,
    entered: Vec<u8>,
    error: Option<&'static str>,
}
const KEYS: [&str; 12] = [
    "1", "2", "3", "4", "5", "6", "7", "8", "9", "DEL", "0", "OK",
];
impl Gate {
    pub(super) fn new(seat: usize, purpose: Purpose) -> Self {
        let mut g = Self::default();
        g.purpose = purpose;
        g.seat = seat;
        g
    }
    pub(super) fn needed(o: &Options, roster: &Roster, from: usize) -> Option<Self> {
        let seats = 1 + usize::from(o.split);
        (from..seats)
            .find(|&i| roster[o.owners[i]].pin.is_some())
            .map(|seat| Self::new(seat, Purpose::Deploy))
    }
    pub(super) fn paint(&self, ui: &mut Canvas, x: f32, y: f32, k: f32, profile: &str) {
        ui.rect(x + 199. * k, y + 14. * k, 514. * k, 480. * k, SLATE, 1.);
        ui.centered(
            x + 456. * k,
            y + 40. * k,
            460. * k,
            2.6 * k,
            &format!("P{}  /  {}", self.seat + 1, profile),
            GOLD,
        );
        ui.centered(
            x + 456. * k,
            y + 89. * k,
            420. * k,
            1.8 * k,
            self.error.unwrap_or(match self.purpose {
                Purpose::Set => "NEW PIN / 4 TO 8 DIGITS",
                Purpose::Confirm => "CONFIRM NEW PIN",
                Purpose::Remove => "CURRENT PIN TO REMOVE",
                _ => "PROFILE PIN",
            }),
            if self.error.is_some() { RED } else { WHITE },
        );
        for i in 0..8 {
            ui.rect(
                x + (340. + i as f32 * 30.) * k,
                y + 127. * k,
                21. * k,
                7. * k,
                if i < self.entered.len() { CYAN } else { GRAY },
                1.,
            );
        }
        for (i, label) in KEYS.iter().enumerate() {
            let l = x + (261. + (i % 3) as f32 * 132.) * k;
            let t = y + (162. + (i / 3) as f32 * 68.) * k;
            let on = i == self.selected;
            ui.rect(l, t, 126. * k, 62. * k, if on { GOLD } else { INK }, 1.);
            ui.centered(
                l + 63. * k,
                t + 22. * k,
                118. * k,
                k * 2.6,
                label,
                if on { INK } else { WHITE },
            );
        }
        ui.centered(
            x + 456. * k,
            y + 450. * k,
            435. * k,
            k * 1.6,
            "B / ESC   CANCEL",
            GRAY,
        );
    }
    pub(super) fn hit(&mut self, at: [f32; 2], (x, y, k): (f32, f32, f32)) -> bool {
        if k <= 0. {
            return false;
        }
        let col = (at[0] - x) / k - 261.;
        let row = (at[1] - y) / k - 162.;
        if !(0.0..396.).contains(&col)
            || !(0.0..272.).contains(&row)
            || col % 132. >= 126.
            || row % 68. >= 62.
        {
            return false;
        }
        self.selected = (row / 68.) as usize * 3 + (col / 132.) as usize;
        true
    }
    fn key(&mut self, key: KeyCode, pin: Option<&Pin>) -> bool {
        use KeyCode::*;
        let selected = self.selected;
        match key {
            ArrowLeft | KeyA => self.selected = selected / 3 * 3 + cycle(selected % 3, -1, 3),
            ArrowRight | KeyD => self.selected = selected / 3 * 3 + cycle(selected % 3, 1, 3),
            ArrowUp | KeyW => self.selected = cycle(selected, -3, 12),
            ArrowDown | KeyS => self.selected = cycle(selected, 3, 12),
            _ => {
                let i = match key {
                    Digit0 | Numpad0 => 10,
                    Digit1 | Numpad1 => 0,
                    Digit2 | Numpad2 => 1,
                    Digit3 | Numpad3 => 2,
                    Digit4 | Numpad4 => 3,
                    Digit5 | Numpad5 => 4,
                    Digit6 | Numpad6 => 5,
                    Digit7 | Numpad7 => 6,
                    Digit8 | Numpad8 => 7,
                    Digit9 | Numpad9 => 8,
                    Backspace => 9,
                    Enter | NumpadEnter => 11,
                    Space => selected,
                    _ => return false,
                };
                self.error = None;
                match i {
                    9 => {
                        self.entered.pop();
                    }
                    11 => {
                        let ok = match self.purpose {
                            Purpose::Set => {
                                if self.entered.len() < 4 {
                                    self.error = Some("USE 4 TO 8 DIGITS");
                                } else if let Ok(new) = Pin::create(&self.entered) {
                                    self.pending = Some(new);
                                    self.purpose = Purpose::Confirm;
                                    self.selected = 0;
                                } else {
                                    self.error = Some("PIN COULD NOT BE CREATED");
                                }
                                false
                            }
                            Purpose::Confirm => {
                                let matched = self
                                    .pending
                                    .as_ref()
                                    .is_some_and(|p| p.verify(&self.entered));
                                if !matched {
                                    self.error = Some("DID NOT MATCH / ENTER NEW PIN");
                                    self.pending = None;
                                    self.purpose = Purpose::Set;
                                }
                                matched
                            }
                            _ => {
                                let matched = pin.is_some_and(|p| p.verify(&self.entered));
                                if !matched {
                                    self.error = Some("PIN NOT ACCEPTED")
                                }
                                matched
                            }
                        };
                        self.entered.fill(0);
                        self.entered.clear();
                        return ok;
                    }
                    _ if self.entered.len() < 8 => self.entered.push(KEYS[i].as_bytes()[0]),
                    _ => {}
                }
            }
        }
        false
    }
    pub(super) fn profile(&self, o: &Options) -> usize {
        o.owners[self.seat]
    }
}
impl Lobby<'_> {
    pub(super) fn request_start(&mut self, from: usize, events: &ActiveEventLoop) {
        // Check before touching the solo layout or starting a journal. This is
        // also the Play Again path and is re-entered after each accepted PIN.
        let split_tab = from == 0 && self.section == 1 && self.results.is_none();
        if self.options.split || split_tab {
            let ready = if self.check { self.connected() >= 2 } else { input::split_ready() };
            if !ready {
                self.gate = None;
                let scale = self.options.display_for(self.options.owners[0]).text_scale();
                self.page = Some(page::Page::controllers_required().scaled(scale));
                return;
            }
        }
        if split_tab {
            self.options.forced_split = false;
            if !self.options.split {
                self.options.split = true;
                self.options.select_count();
            }
        }
        self.gate = Gate::needed(self.options, self.roster, from);
        if self.gate.is_none() {
            self.start = true;
            events.set_control_flow(winit::event_loop::ControlFlow::Poll);
        }
    }
    pub(super) fn gate_key(&mut self, key: KeyCode, events: &ActiveEventLoop) {
        if key == KeyCode::Escape {
            self.gate = None;
            return;
        }
        let Some(gate) = self.gate.as_mut() else {
            return;
        };
        let id = gate.profile(self.options);
        if !gate.key(key, self.roster[id].pin.as_ref()) {
            return;
        }
        match gate.purpose {
            Purpose::Controls => {
                self.gate = None;
                self.controls = Some(controls::Editor::new(self.options.layout_for(id)));
            }
            Purpose::Wallet => {
                self.gate = None;
                self.open_market(id);
            }
            Purpose::Deploy => {
                let next = gate.seat + 1;
                self.request_start(next, events);
            }
            Purpose::Set => unreachable!(),
            Purpose::Remove | Purpose::Confirm => {
                if self
                    .roster
                    .edit(&self.career.path, id, None, gate.pending.clone())
                    .is_err()
                {
                    gate.error = Some("PIN NOT SAVED / RETRY");
                    return;
                }
                self.gate = None;
                self.unlocked = None;
            }
            Purpose::Rename => {
                self.gate = None;
                self.rename = Some(callsign::Editor::new());
            }
            Purpose::Kit(delta, activate) => {
                self.gate = None;
                self.unlocked = Some(id);
                self.act(delta, activate, events);
            }
        }
    }
}

impl Drop for Gate {
    fn drop(&mut self) {
        self.entered.fill(0);
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn pin_pad_requires_confirmation_and_existing_access() {
        use KeyCode::*;
        let mut pad = Gate::new(1, Purpose::Set);
        for key in [
            Digit1, Digit2, Enter, Digit0, Digit1, Digit2, Digit3, Enter, Digit1, Digit1, Digit2,
            Digit3, Enter,
        ] {
            assert!(!pad.key(key, None));
        }
        assert!(pad.pending.is_none());
        // D-pad and confirm only: 1111 (four taps), up, left, OK.
        for _ in 0..2 {
            for key in [Space, Space, Space, Space, ArrowUp, ArrowLeft] {
                assert!(!pad.key(key, None));
            }
            let ready = matches!(pad.purpose, Purpose::Confirm);
            assert_eq!(pad.key(Space, None), ready);
        }
        let mut remove = Gate::new(1, Purpose::Remove);
        for key in [
            Digit1, Digit1, Digit1, Digit2, Enter, Digit1, Digit1, Digit1, Digit1,
        ] {
            assert!(!remove.key(key, pad.pending.as_ref()));
        }
        assert!(remove.key(Enter, pad.pending.as_ref()));
        assert!(remove.entered.is_empty());
    }
}
