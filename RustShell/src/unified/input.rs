use super::bindings::{Device, Layout, PAD};
use death_hand_lite_shell::aim::controller_axis;
use death_hand_lite_shell::arena::*;
use death_hand_lite_shell::wheel::Wheel;
use std::collections::HashSet;
use std::time::{Duration, Instant};
use windows_sys::Win32::UI::Input::XboxController::*;

// Match the Windows Back button: a tap toggles the map, a hold
// temporarily shows standings. A cancelled press must never count as a tap.
#[derive(Default, Clone, Copy)]
struct Select {
    elapsed: Option<f64>,
    expanded: bool,
}
impl Select {
    fn sample(&mut self, down: bool, dt: f64) -> (bool, bool) {
        const HOLD: f64 = 0.28;
        let elapsed = self.elapsed.map(|t| t + dt);
        let held = elapsed.is_some_and(|t| t >= HOLD);
        if held {
            self.expanded = false;
        } else if !down && elapsed.is_some() {
            self.expanded = !self.expanded;
        }
        self.elapsed = down.then_some(elapsed.unwrap_or(0.));
        (self.expanded, held && down)
    }
}

#[derive(Clone, Copy)]
pub(super) struct WheelView {
    pub state: Wheel,
    pub hints: [&'static str; 3],
}

#[derive(Default)]
pub(super) struct Controls {
    pub layout: [Layout; 2],
    pub board: [bool; 2],
    select: [Select; 2],
    direct_switch: bool,
    keys: HashSet<winit::keyboard::KeyCode>,
    pressed_keys: HashSet<winit::keyboard::KeyCode>,
    pub mouse: [f64; 2],
    buttons: u32,
    mouse_presses: u32,
    slots: [Option<u32>; 2],
    spare_ready: [bool; 4],
    pads: [Option<u16>; 2],
    menu: [Option<u16>; 2],
    triggers: [u32; 2],
    blocked_triggers: [u32; 2],
    suppressed: [u16; 2],
    pub pressed: u16,
    pub navigation: u16,
    pub map: [bool; 2],
    wheel: [Option<Wheel>; 2],
    wheel_edges: [u16; 2],
    held: [f64; 2],
    axes: [(f64, f64); 2],
    move_axes: [(f64, f64); 2],
}

fn read(slot: u32) -> Option<XINPUT_GAMEPAD> {
    let mut state: XINPUT_STATE = unsafe { std::mem::zeroed() };
    (unsafe { XInputGetState(slot, &mut state) } == 0).then_some(state.Gamepad)
}

// Deployment can also come from a mouse or keyboard between menu samples.
// Probe the current XInput slots without consuming edges or the absence cache.
pub(super) fn split_ready() -> bool {
    (0..4).filter_map(read).nth(1).is_some()
}

// Only cache absence. Input on assigned controllers and a loss of connection
// must reach the very next sample, including a trigger release.
#[derive(Default)]
pub(super) struct PadPoll {
    absent_until: [Option<Instant>; 4],
}
impl PadPoll {
    pub fn read(&mut self, slot: u32, now: Instant) -> Option<XINPUT_GAMEPAD> {
        self.probe(slot, now, read)
    }
    fn probe(
        &mut self,
        slot: u32,
        now: Instant,
        read: impl FnOnce(u32) -> Option<XINPUT_GAMEPAD>,
    ) -> Option<XINPUT_GAMEPAD> {
        let until = &mut self.absent_until[slot as usize];
        if until.is_some_and(|deadline| now < deadline) {
            return None;
        }
        let state = read(slot);
        *until = state.is_none().then(|| now + Duration::from_millis(250));
        state
    }
}

pub(super) fn menu_buttons(pad: &XINPUT_GAMEPAD) -> u16 {
    let mut b = pad.wButtons;
    if pad.sThumbLY > 18500 {
        b |= XINPUT_GAMEPAD_DPAD_UP;
    }
    if pad.sThumbLY < -18500 {
        b |= XINPUT_GAMEPAD_DPAD_DOWN;
    }
    if pad.sThumbLX > 18500 {
        b |= XINPUT_GAMEPAD_DPAD_RIGHT;
    }
    if pad.sThumbLX < -18500 {
        b |= XINPUT_GAMEPAD_DPAD_LEFT;
    }
    b
}

fn thumb(raw: i16) -> f64 {
    raw as f64 / if raw < 0 { 32768. } else { 32767. }
}
fn trigger(value: u8) -> bool {
    value as f64 / 255. >= 0.28
}

// The original Windows lobby accepts a trigger as well as a bumper.
// Keep these outside the rebindable button mask and gameplay pause input.
pub(super) fn lobby_tabs(pad: &XINPUT_GAMEPAD) -> u16 {
    u16::from(trigger(pad.bLeftTrigger)) * XINPUT_GAMEPAD_LEFT_SHOULDER
        | u16::from(trigger(pad.bRightTrigger)) * XINPUT_GAMEPAD_RIGHT_SHOULDER
}

impl Controls {
    pub fn key_event(&mut self, key: winit::keyboard::KeyCode, down: bool) {
        if down {
            if self.keys.insert(key) {
                self.pressed_keys.insert(key);
            }
        } else {
            self.keys.remove(&key);
        }
    }
    pub fn mouse_button(&mut self, bit: u32, down: bool) {
        if down {
            self.mouse_presses |= bit & !self.buttons;
            self.buttons |= bit;
        } else {
            self.buttons &= !bit;
        }
    }
    pub fn using_pad(&self, seat: usize) -> bool {
        self.pads[seat].is_some()
    }
    // Only the assigned gameplay seats can scroll a paused reading page.
    pub fn reading_axes(&self) -> [Option<f64>; 2] {
        std::array::from_fn(|i| self.pads[i].map(|_| self.axes[i].1))
    }
    pub fn wheel_view(&self, i: usize) -> Option<WheelView> {
        let state = self.wheel[i]?;
        let hints = [4usize, 5, 1].map(|a| {
            PAD.iter()
                .find(|p| p.2 == self.layout[i].pad[a])
                .map_or("?", |p| p.1)
        });
        Some(WheelView { state, hints })
    }
    pub fn look(&self, seat: usize, seconds: f64) -> death_hand_lite_shell::aim::Look {
        let layout = &self.layout[seat];
        let (x, up) = self.axes[seat];
        death_hand_lite_shell::aim::Look {
            stick: [controller_axis(x), controller_axis(up)],
            seconds,
            sensitivity: layout.sensitivity as f64 / 100.,
            vertical: layout.vertical as f64 / 100.,
            invert: layout.invert,
            toggle: layout.toggle,
        }
    }
    pub fn release(&mut self) {
        self.direct_switch = false;
        self.board = [false; 2];
        self.select = [Select::default(); 2];
        self.suppressed = self.pads.map(|b| b.unwrap_or(0));
        for i in 0..2 {
            self.blocked_triggers[i] |= self.triggers[i];
        }
        self.keys.clear();
        self.pressed_keys.clear();
        self.buttons = 0;
        self.mouse_presses = 0;
        self.mouse = [0.; 2];
        self.held = [0.; 2];
        self.wheel = [None; 2];
        self.wheel_edges = [0; 2];
        self.map = [false; 2];
    }
    pub fn reset_focus(&mut self) {
        self.release();
        // Start the next foreground sample with no pending menu edge. Keep
        // seat reservations, but never treat a held trigger as a new shot.
        self.pads = [None; 2];
        self.menu = [None; 2];
        self.blocked_triggers = [FIRE | ADS; 2];
        self.spare_ready = [false; 4];
    }
    pub fn weapon_select(&mut self, game: &Match<'_>, inputs: &mut [Input; 2], dt: f64) {
        for (i, p) in game.players.iter().enumerate() {
            let v = &mut inputs[i];
            if p.hp <= 0. && v.buttons & JUMP != 0 {
                v.buttons = (v.buttons & !JUMP) | USE;
            }
            if i == 0 && game.players.len() == 1 && self.direct_switch {
                self.held[i] = 0.;
                self.wheel[i] = None;
                continue;
            }
            let held = v.buttons & SWITCH != 0;
            v.buttons &= !SWITCH;
            let pad = &self.layout[i].pad;
            let edge = self.wheel_edges[i];
            let cancel = self.wheel[i].is_some() && edge & pad[1] != 0;
            if p.hp <= 0.
                || game.support_cursor(i).is_some()
                || self.map[i]
                || self.board[i]
                || cancel
            {
                if held {
                    self.suppressed[i] |= pad[3];
                }
                if self.wheel[i].is_some() {
                    self.suppressed[i] |= self.pads[i].unwrap_or(0);
                    self.blocked_triggers[i] |= self.triggers[i] & FIRE;
                    self.axes[i] = (0., 0.);
                    *v = Input::default();
                }
                self.held[i] = 0.;
                self.wheel[i] = None;
                continue;
            }
            if held {
                self.held[i] += dt;
                if self.held[i] >= 0.25 {
                    let mut slots = [0; 2 + 3 * WEAPON_CAP];
                    p.wheel_inventory(&mut slots);
                    let (mut x, mut y) = self.axes[i];
                    if x.hypot(y) < 0.28 {
                        (x, y) = self.move_axes[i];
                    }
                    let turn = i32::from(edge & pad[5] != 0) - i32::from(edge & pad[4] != 0);
                    self.wheel[i] = Wheel::from_inventory(self.wheel[i], &slots, turn, x, -y);
                    self.suppressed[i] |= self.pads[i].unwrap_or(0) & !pad[3];
                    self.blocked_triggers[i] |= self.triggers[i] & FIRE;
                    self.axes[i] = (0., 0.);
                    *v = Input {
                        buttons: v.buttons & ADS,
                        ..Input::default()
                    };
                }
            } else if self.held[i] > 0. {
                if let Some(wheel) = self.wheel[i].take() {
                    let mut slots = [0; 2 + 3 * WEAPON_CAP];
                    p.wheel_inventory(&mut slots);
                    self.axes[i] = (0., 0.);
                    *v = Input::default();
                    if let Some(n) = wheel.choice.filter(|&j| j < slots[0] as usize) {
                        let id = slots[2 + 3 * n];
                        if id != slots[1] {
                            v.buttons = WHEEL_SELECT | (id as u32) * SLOT_ONE;
                        }
                    }
                } else if self.held[i] < 0.25 {
                    v.buttons |= SWITCH;
                }
                self.held[i] = 0.;
            }
        }
    }
    pub fn sample(&mut self, split: bool, dt: f64, pads: &mut PadPoll, now: Instant) -> Option<[Input; 2]> {
        self.route(split, dt, |slot| pads.read(slot, now))
    }

    fn route(
        &mut self,
        split: bool,
        dt: f64,
        mut pad_at: impl FnMut(u32) -> Option<XINPUT_GAMEPAD>,
    ) -> Option<[Input; 2]> {
        let mut out = [Input::default(); 2];
        self.pressed = 0;
        self.wheel_edges = [0; 2];
        self.navigation = 0;
        self.map = [false; 2];
        self.axes = [(0., 0.); 2];
        self.move_axes = [(0., 0.); 2];
        self.board = [false; 2];
        self.direct_switch = false;
        let mut select_down = [false; 2];
        if !split {
            let v = &mut out[0];
            [v.look, v.pitch] = self.mouse;
            // Both edges can arrive before a redraw. Keep a press for one sample,
            // without making brief movement or look taps last a full frame.
            v.buttons = self.buttons | self.mouse_presses;
            (select_down[0], self.board[0]) =
                self.layout[0].keyboard(&self.keys, &self.pressed_keys, v, dt);
            self.direct_switch = v.buttons & SWITCH != 0;
        }
        self.pressed_keys.clear();
        self.mouse_presses = 0;
        self.mouse = [0.; 2];
        let mut active = [false; 2];
        // Bind explicit choices before auto assignment. Once a split match
        // has started, keep its slots reserved through disconnects.
        let solo = self.layout[0].device;
        let devices: [_; 4] = std::array::from_fn(|i| {
            if !split && (solo == Device::Keyboard || solo.slot().is_some_and(|s| s != i)) {
                None
            } else {
                pad_at(i as u32)
            }
        });
        if split && self.slots == [None; 2] {
            for (seat, layout) in self.layout.iter().enumerate() {
                if let Some(s) = layout.device.slot()
                    && devices[s].is_some() && !self.slots.contains(&Some(s as u32))
                {
                    self.slots[seat] = Some(s as u32);
                }
            }
        }
        // XInput can give a reconnected controller a different slot. Reserve
        // both original slots first, then let an unassigned pad explicitly
        // claim a missing seat. Never infer ownership from enumeration order.
        let mut claimed = false;
        for (slot, pad) in devices.iter().enumerate() {
            let spare = split && !self.slots.contains(&Some(slot as u32));
            let start = pad.as_ref().map(|p| p.wButtons & XINPUT_GAMEPAD_START != 0);
            let claim = spare && self.spare_ready[slot] && start == Some(true);
            self.spare_ready[slot] = spare && start == Some(false);
            if claim
                && !claimed
                && !self.slots.contains(&None)
                && let Some(seat) = self.slots.iter().enumerate().position(|(i, old)| {
                    self.pads[i].is_none() && old.is_some_and(|s| devices[s as usize].is_none())
                })
            {
                self.slots[seat] = Some(slot as u32);
                claimed = true;
            }
        }
        for (slot, device) in devices.into_iter().enumerate() {
            let Some(pad) = device else {
                continue;
            };
            let slot = slot as u32;
            let seat = self
                .slots
                .iter()
                .position(|s| *s == Some(slot))
                .or_else(|| self.slots.iter().position(Option::is_none));
            let Some(i) = seat else { continue };
            if !split && i != 0 {
                continue;
            }
            self.slots[i] = Some(slot);
            self.spare_ready[slot as usize] = false;
            active[i] = true;
            let menu = menu_buttons(&pad);
            if let Some(prev) = self.menu[i] {
                self.navigation |= menu & !prev;
            }
            self.menu[i] = Some(menu);
            if let Some(previous) = self.pads[i] {
                self.wheel_edges[i] = pad.wButtons & !previous;
                self.pressed |= self.wheel_edges[i];
            } else {
                // A held across Deploy must not also jump in the new match.
                self.suppressed[i] = pad.wButtons;
            }
            self.suppressed[i] &= pad.wButtons;
            let gameplay = pad.wButtons & !self.suppressed[i];
            self.pads[i] = Some(pad.wButtons);
            select_down[i] |= gameplay & XINPUT_GAMEPAD_BACK != 0;
            let v = &mut out[i];
            let (x, y) = (thumb(pad.sThumbLX), thumb(pad.sThumbLY));
            self.move_axes[i] = (x, y);
            self.axes[i] = (thumb(pad.sThumbRX), thumb(pad.sThumbRY));
            v.forward += controller_axis(y);
            v.strafe += controller_axis(x);
            let triggers = u32::from(trigger(pad.bRightTrigger)) * FIRE
                | u32::from(trigger(pad.bLeftTrigger)) * ADS;
            self.triggers[i] = triggers;
            self.blocked_triggers[i] &= triggers;
            v.buttons |= triggers & !self.blocked_triggers[i];
            for (key, (_, _, _, bit)) in self.layout[i].pad.iter().zip(PAD) {
                if gameplay & key != 0 {
                    v.buttons |= bit;
                }
            }
        }
        for (i, here) in active.iter().enumerate() {
            if !here {
                self.held[i] = 0.;
                self.wheel[i] = None;
                if self.pads[i].is_some() {
                    // A controller can come back already squeezed. Do not
                    // fire or latch ADS until that trigger has gone neutral.
                    self.blocked_triggers[i] = FIRE | ADS;
                }
                if self.pads[i].is_some_and(|b| b & XINPUT_GAMEPAD_BACK != 0) && !select_down[i] {
                    self.select[i].elapsed = None;
                }
                self.pads[i] = None;
                self.menu[i] = None;
                self.triggers[i] = 0;
                if !split {
                    self.slots[i] = None;
                }
            }
            let (map, board) = self.select[i].sample(select_down[i], dt);
            self.board[i] |= board;
            self.map[i] = map && !self.board[i];
        }
        if claimed {
            // No simultaneous Start/A from the other seat may leave pause.
            self.navigation = 0;
            self.pressed = 0;
            self.release();
        }
        (!split || active == [true, true]).then_some(out)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use winit::keyboard::KeyCode::*;
    #[test]
    fn windows_audit_only_empty_slots_back_off_and_reconnect_is_live() {
        let mut poll = PadPoll::default();
        let start = Instant::now();
        let mut reads = [0; 4];
        for frame in 0..120 {
            let now = start + Duration::from_secs_f64(frame as f64 / 120.);
            for slot in 0..4 {
                let input = poll.probe(slot, now, |i| {
                    reads[i as usize] += 1;
                    let mut pad: XINPUT_GAMEPAD = unsafe { std::mem::zeroed() };
                    pad.bRightTrigger = frame;
                    (i == 0 || i == 1 && frame >= 30 && frame < 46).then_some(pad)
                });
                let connected = slot == 0 || slot == 1 && (30..46).contains(&frame);
                assert_eq!(input.map(|p| p.bRightTrigger), connected.then_some(frame));
            }
        }
        assert_eq!(reads, [120, 20, 4, 4]);
    }
    #[test]
    fn original_thumb_endpoints_dead_zone_and_trigger_travel() {
        assert_eq!((thumb(i16::MIN), thumb(i16::MAX)), (-1., 1.));
        let mut c = Controls::default();
        let out = c
            .route(true, 0.01, |i| {
                let mut p: XINPUT_GAMEPAD = unsafe { std::mem::zeroed() };
                p.sThumbRX = 20316;
                p.sThumbRY = -7000;
                p.sThumbLX = -7000;
                p.sThumbLY = 20316;
                p.bLeftTrigger = 71 + i as u8;
                p.bRightTrigger = 72 - i as u8;
                (i < 2).then_some(p)
            })
            .unwrap();
        assert_eq!((out[0].buttons, out[1].buttons), (FIRE, ADS));
        for i in 0..2 {
            let aim = c.look(i, 0.01);
            assert_eq!(out[i].strafe, 0.);
            assert_eq!(aim.stick, [out[i].forward, 0.]);
            assert!((out[i].forward - 0.4125).abs() < 0.0001);
        }
    }
    #[test]
    fn wheel_controls_are_per_seat_and_do_not_leak_button_presses() {
        use death_hand_lite_shell::content::Content;
        let path = std::path::PathBuf::from(std::env::var_os("DHLITE_MOBILE_DATA").unwrap());
        let bank = Content::load(&path, "colditz", Mode::Deathmatch).unwrap();
        let game = Match::seeded(
            &bank.scene,
            &bank.rules,
            Mode::Deathmatch,
            true,
            2,
            0,
            71,
            false,
        );
        let mut inv = [0; 2 + WEAPON_CAP * 3];
        game.players[1].wheel_inventory(&mut inv);
        assert_eq!(inv[0], 2);
        let first = inv[2] != inv[1];
        // Enough raw travel for selection, but not enough after the aim curve.
        let dir = if first { -16384 } else { 16384 };
        let mut c = Controls::default();
        c.layout[1].rebutton(4, XINPUT_GAMEPAD_X);
        let step = |c: &mut Controls, buttons, x, dt| {
            let mut input = c
                .route(true, dt, |i| {
                    let mut pad: XINPUT_GAMEPAD = unsafe { std::mem::zeroed() };
                    pad.wButtons = if i == 1 {
                        buttons
                    } else if buttons != 0 {
                        XINPUT_GAMEPAD_A
                    } else {
                        0
                    };
                    if i == 1 {
                        pad.sThumbRX = x;
                    }
                    (i < 2).then_some(pad)
                })
                .unwrap();
            c.weapon_select(&game, &mut input, dt);
            if buttons != 0 {
                assert_eq!(input[0].buttons, JUMP);
            }
            assert!(c.wheel_view(0).is_none());
            input[1].buttons
        };
        let y = XINPUT_GAMEPAD_Y;
        step(&mut c, 0, 0, 0.01);
        assert_eq!(step(&mut c, y, 0, 0.05), 0);
        assert_eq!(step(&mut c, 0, 0, 0.02), SWITCH);
        assert_eq!(step(&mut c, y, dir, 0.26), 0);
        let view = c.wheel_view(1).unwrap();
        assert_eq!(view.hints, ["X", "RB", "B"]);
        assert_eq!(view.state.choice, Some(if first { 0 } else { 1 }));
        assert_eq!(
            step(&mut c, 0, dir, 0.01),
            WHEEL_SELECT | (if first { inv[2] } else { inv[5] }) as u32 * SLOT_ONE
        );
        step(&mut c, y, dir, 0.26);
        step(&mut c, y, 0, 0.01);
        assert_eq!(step(&mut c, 0, 0, 0.01), 0);
        step(&mut c, y, dir, 0.26);
        assert_eq!(step(&mut c, y | XINPUT_GAMEPAD_X, dir, 0.01), 0);
        assert_eq!(c.wheel_view(1).unwrap().state.choice, None);
        assert_eq!(step(&mut c, y | XINPUT_GAMEPAD_B, dir, 0.01), 0);
        assert!(c.wheel_view(1).is_none());
        assert_eq!(step(&mut c, y, dir, 0.28), 0);
        assert_eq!(step(&mut c, 0, 0, 0.01), 0);
        step(&mut c, y, dir, 0.26);
        assert!(c.route(true, 0.01, |_| None).is_none());
        assert!(c.wheel_view(1).is_none());
    }
    #[test]
    fn pad_binds_follow_seats_and_stick_up_is_positive() {
        let mut c = Controls::default();
        c.layout[1].rebutton(0, XINPUT_GAMEPAD_Y);
        c.layout[1].invert = true;
        let pad = |i, button| {
            let mut v: XINPUT_GAMEPAD = unsafe { std::mem::zeroed() };
            v.sThumbRY = i16::MAX;
            v.wButtons = button;
            (i < 2).then_some(v)
        };
        c.route(true, 0.01, |i| pad(i, 0)).unwrap();
        assert!(c.using_pad(0) && c.using_pad(1));
        let mut samples = c.route(true, 0.01, |i| pad(i, XINPUT_GAMEPAD_A)).unwrap();
        assert_eq!((samples[0].buttons, samples[1].buttons), (JUMP, SWITCH));
        for (i, s) in samples.iter_mut().enumerate() {
            let mut aim = death_hand_lite_shell::aim::Aim::NEW;
            aim.update(s, c.look(i, 0.01), 0., true);
        }
        assert!(samples[0].pitch > 0. && samples[1].pitch < 0.);
        assert!(c.layout[0].mouse(0., -10., 1.)[1] > 0.);
        assert!(
            c.route(true, 0.01, |i| (i == 0).then(|| pad(i, 0)).flatten())
                .is_none()
        );
        assert!(c.using_pad(0) && !c.using_pad(1));
    }
    #[test]
    fn select_tap_hold_and_pause_are_independent_per_seat() {
        let mut c = Controls::default();
        let mut step = |buttons: [u16; 2], dt: f64, cancel: bool| {
            if cancel {
                c.release();
            }
            c.route(true, dt, |i| {
                let mut p: XINPUT_GAMEPAD = unsafe { std::mem::zeroed() };
                p.wButtons = *buttons.get(i as usize)?;
                Some(p)
            })
            .unwrap();
            (c.map, c.board)
        };
        let key = XINPUT_GAMEPAD_BACK;
        let none = [false; 2];
        let p1 = [true, false];
        let p2 = [false, true];
        assert_eq!(step([0, 0], 0., false), (none, none));
        assert_eq!(step([key, key], 0.01, false), (none, none));
        assert_eq!(step([0, key], 0.06, false), (p1, none));
        for _ in 0..4 {
            assert_eq!(step([0, key], 0.06, false).0, p1);
        }
        assert_eq!(step([0, key], 0.01, false), (p1, p2));
        assert_eq!(step([0, 0], 0.01, false), (p1, none));
        step([key, 0], 0.01, false);
        for _ in 0..5 {
            step([key, 0], 0.06, false);
        }
        assert_eq!(step([key, 0], 0.01, false), (none, p1));
        assert_eq!(step([0, 0], 0.01, false), (none, none));
        step([0, key], 0.01, false);
        assert_eq!(step([0, key], 0.01, true), (none, none));
        assert_eq!(step([0, 0], 0.01, false), (none, none));
    }
    #[test]
    fn windows_audit_short_clicks_and_rebound_keys_are_consumed_once() {
        let mut c = Controls::default();
        assert!(c.layout[0].rekey(16, KeyB));
        for button in [FIRE, ADS] {
            c.mouse_button(button, true);
            c.mouse_button(button, false);
            c.key_event(KeyB, true);
            c.key_event(KeyB, false);
            assert_eq!(c.route(false, 0.02, |_| None).unwrap()[0].buttons, button | RELOAD);
            assert_eq!(c.route(false, 0.02, |_| None).unwrap()[0].buttons, 0);
        }
        c.mouse_button(FIRE, true);
        c.key_event(KeyB, true);
        c.release();
        assert_eq!(c.route(false, 0.02, |_| None).unwrap()[0].buttons, 0);
    }
    #[test]
    fn windows_audit_keypad_slots_preserve_rebound_number_row() {
        let mut c = Controls::default();
        c.layout[0].rekey(16, Digit1);
        for (slot, key) in [Numpad1, Numpad2, Numpad3, Numpad4, Numpad5, Numpad6]
            .into_iter().enumerate()
        {
            c.key_event(key, true);
            c.key_event(key, false);
            assert_eq!(c.route(false, 0.01, |_| None).unwrap()[0].buttons, SLOT_ONE << slot);
        }
        c.key_event(Digit1, true);
        assert_eq!(c.route(false, 0.01, |_| None).unwrap()[0].buttons, RELOAD);
        c.key_event(Numpad1, true);
        let split = c.route(true, 0.01, |i| (i < 2).then(|| unsafe { std::mem::zeroed() }));
        assert_eq!(split.unwrap().map(|v| v.buttons), [0, 0]);
    }
    #[test]
    fn windows_audit_map_tap_hold_and_dedicated_standings() {
        let mut c = Controls::default();
        for key in [Tab, KeyB] {
            c.layout[0].rekey(8, key);
            c.key_event(key, true);
            c.key_event(key, false);
            for _ in 0..2 {
                c.route(false, 0.02, |_| None).unwrap();
            }
            assert!(c.map[0] && !c.board[0]);
            c.key_event(KeyM, true);
            c.route(false, 0.02, |_| None).unwrap();
            assert!(c.board[0] && !c.map[0]);
            c.key_event(KeyM, false);
            c.key_event(key, true);
            for _ in 0..7 {
                c.route(false, 0.05, |_| None).unwrap();
            }
            assert!(c.board[0] && !c.map[0]);
            c.key_event(key, false);
            c.route(false, 0.02, |_| None).unwrap();
            assert!(!c.board[0] && !c.map[0]);
        }
    }
    #[test]
    fn unplug_cancels_a_pending_tap_and_preserves_solo_keys() {
        let mut c = Controls::default();
        let pad = |key| {
            move |i| {
                let mut p: XINPUT_GAMEPAD = unsafe { std::mem::zeroed() };
                p.wButtons = key;
                (i == 0).then_some(p)
            }
        };
        c.route(false, 0., pad(0)).unwrap();
        c.route(false, 0.02, pad(XINPUT_GAMEPAD_BACK)).unwrap();
        c.route(false, 0.02, |_| None).unwrap();
        c.route(false, 0.02, pad(0)).unwrap();
        assert_eq!((c.map, c.board), ([false; 2], [false; 2]));
        c.key_event(Tab, true);
        c.route(false, 0.02, pad(0)).unwrap();
        c.key_event(Tab, false);
        c.route(false, 0.02, pad(0)).unwrap();
        assert_eq!(c.map, [true, false]);
        c.key_event(KeyM, true);
        c.route(false, 0.02, pad(0)).unwrap();
        assert_eq!(c.board, [true, false]);
    }
    #[test]
    fn menu_confirm_does_not_jump_and_releasing_rearms() {
        let mut c = Controls::default();
        for (down, expected) in [(true, 0), (true, 0), (false, 0), (true, JUMP)] {
            let inputs = c
                .route(false, 0., |slot| {
                    let mut p: XINPUT_GAMEPAD = unsafe { std::mem::zeroed() };
                    p.wButtons = if down { XINPUT_GAMEPAD_A } else { 0 };
                    (slot == 0).then_some(p)
                })
                .unwrap();
            assert_eq!(inputs[0].buttons, expected);
        }
        c.release();
        assert_eq!(c.suppressed[0], XINPUT_GAMEPAD_A);
    }
    #[test]
    fn pause_navigation_is_distinct_from_remapping_and_held_triggers_rearm() {
        let mut c = Controls::default();
        let pad = |y, t| {
            move |i| {
                let mut p: XINPUT_GAMEPAD = unsafe { std::mem::zeroed() };
                p.sThumbLY = y;
                p.bRightTrigger = t;
                p.bLeftTrigger = t;
                (i == 0).then_some(p)
            }
        };
        c.route(false, 0., pad(0, 0)).unwrap();
        c.route(false, 0., pad(-22000, 255)).unwrap();
        assert_eq!((c.navigation, c.pressed), (XINPUT_GAMEPAD_DPAD_DOWN, 0));
        c.release();
        let held = c.route(false, 0., pad(-22000, 255)).unwrap();
        assert_eq!((c.navigation, held[0].buttons), (0, 0));
        c.route(false, 0., pad(0, 0)).unwrap();
        let fresh = c.route(false, 0., pad(22000, 255)).unwrap();
        assert_eq!(
            (c.navigation, fresh[0].buttons),
            (XINPUT_GAMEPAD_DPAD_UP, FIRE | ADS)
        );
    }
    #[test]
    fn windows_audit_switching_windows_does_not_confirm_or_fire() {
        let mut c = Controls::default();
        let sample = |c: &mut Controls, down| {
            c.route(false, 0.016, |slot| {
                let mut pad: XINPUT_GAMEPAD = unsafe { std::mem::zeroed() };
                if down {
                    pad.wButtons = XINPUT_GAMEPAD_A;
                    pad.bRightTrigger = 255;
                }
                (slot == 0).then_some(pad)
            }).unwrap()[0].buttons
        };
        sample(&mut c, false);
        c.reset_focus();
        assert_eq!(sample(&mut c, true), 0);
        assert_eq!((c.pressed, c.navigation), (0, 0));
        assert_eq!(sample(&mut c, false), 0);
        assert_eq!(sample(&mut c, true), JUMP | FIRE);
        assert_eq!(c.navigation, XINPUT_GAMEPAD_A);
    }
    #[test]
    fn pause_requires_an_edge_even_after_reconnect() {
        let mut c = Controls::default();
        for (down, edge) in [
            (Some(true), false),
            (Some(false), false),
            (Some(true), true),
            (Some(true), false),
            (None, false),
            (Some(true), false),
        ] {
            c.route(false, 0., |slot| {
                if slot != 0 {
                    return None;
                }
                let mut p: XINPUT_GAMEPAD = unsafe { std::mem::zeroed() };
                if down? {
                    p.wButtons = XINPUT_GAMEPAD_START;
                }
                Some(p)
            });
            assert_eq!(c.pressed != 0, edge);
        }
    }
    #[test]
    fn solo_pad_preference_filters_unwanted_input_without_disabling_keyboard() {
        for (device, fire, slot) in [
            (Device::Auto, FIRE, Some(0)),
            (Device::Keyboard, 0, None),
            (Device::Pad3, ADS, Some(2)),
            (Device::Pad2, 0, None),
        ] {
            let mut c = Controls::default();
            c.layout[0].device = device;
            c.keys.insert(KeyW);
            let out = c.route(false, 0.016, |i| {
                let mut pad: XINPUT_GAMEPAD = unsafe { std::mem::zeroed() };
                match i {
                    0 => pad.bRightTrigger = 255,
                    2 => pad.bLeftTrigger = 255,
                    _ => return None,
                }
                Some(pad)
            }).unwrap();
            assert_eq!((out[0].buttons, out[0].forward, c.slots[0]), (fire, 1., slot));
        }
    }

    #[test]
    fn prompt_source_tracks_idle_controller_hotplug_without_a_button_press() {
        let mut controls = Controls::default();
        for slot in [None,Some(2),Some(2),None,Some(0),None] {
            controls.route(false,0.016,|i| (Some(i)==slot).then(||unsafe {std::mem::zeroed()})).unwrap();
            assert_eq!(controls.using_pad(0),slot.is_some());
            assert!(!controls.using_pad(1));
        }
    }

    #[test]
    fn both_split_preferences_resolve_before_auto_and_survive_reconnect() {
        use Device::*;
        for (a, b, expected) in [
            (Auto, Pad1, [3, 0]),
            (Pad4, Pad1, [3, 0]),
            (Pad4, Pad4, [3, 0]),
            (Keyboard, Pad4, [0, 3]),
            (Pad2, Pad3, [0, 3]),
        ] {
            let mut c = Controls::default();
            c.layout[0].device = a;
            c.layout[1].device = b;
            c.keys.insert(KeyW);
            let sample = |c: &mut Controls, unplug: bool| c.route(true, 0.016, |i| {
                let mut pad: XINPUT_GAMEPAD = unsafe { std::mem::zeroed() };
                match i {
                    0 => pad.bRightTrigger = 255,
                    3 if !unplug => pad.bLeftTrigger = 255,
                    _ => return None,
                }
                Some(pad)
            });
            let input = sample(&mut c, false).unwrap();
            assert_eq!(c.slots, expected.map(Some));
            assert_eq!(input[0].forward, 0.);
            assert_eq!(input.map(|v| v.buttons), expected.map(|s| if s==0 { FIRE } else { ADS }));
            assert!(sample(&mut c, true).is_none());
            assert!(sample(&mut c, false).is_some());
            assert_eq!(c.slots, expected.map(Some));
        }
    }

    #[test]
    fn split_replacement_requires_fresh_start_and_never_takes_a_connected_seat() {
        let mut c = Controls::default();
        let sample = |c: &mut Controls, buttons: [Option<u16>; 4]| {
            c.route(true, 0.016, |slot| {
                let mut pad: XINPUT_GAMEPAD = unsafe { std::mem::zeroed() };
                pad.wButtons = buttons[slot as usize]?;
                Some(pad)
            })
        };
        let idle = Some(0);
        let start = Some(XINPUT_GAMEPAD_START);
        let jump = Some(XINPUT_GAMEPAD_A);
        sample(&mut c, [None, idle, None, idle]).unwrap();
        assert!(sample(&mut c, [start, idle, None, None]).is_none());
        assert!(sample(&mut c, [start, idle, None, None]).is_none());
        assert!(sample(&mut c, [idle, idle, None, None]).is_none());
        sample(&mut c, [start, idle, None, idle]).unwrap();
        assert_eq!(c.slots, [Some(1), Some(3)], "returning P2 has priority");
        assert!(sample(&mut c, [idle, idle, None, None]).is_none());
        sample(&mut c, [start, start, None, None]).unwrap();
        assert_eq!(c.slots, [Some(1), Some(0)]);
        assert_eq!((c.pressed, c.navigation), (0, 0));
        sample(&mut c, [start, idle, None, None]).unwrap();
        assert_eq!(c.navigation, 0);
        sample(&mut c, [idle, idle, None, None]).unwrap();
        let now = sample(&mut c, [jump, idle, None, start]).unwrap();
        assert_eq!((now[0].buttons, now[1].buttons), (0, JUMP));
        assert_eq!(c.slots, [Some(1), Some(0)]);
        assert!(sample(&mut c, [None, None, idle, idle]).is_none());
        assert!(sample(&mut c, [None, None, idle, start]).is_none());
        sample(&mut c, [None, None, start, idle]).unwrap();
        assert_eq!(c.slots, [Some(3), Some(2)]);
        assert_eq!(c.navigation, 0);
    }

    #[test]
    fn solo_reconnect_ignores_held_triggers_but_not_fresh_mouse_clicks() {
        let mut c = Controls::default();
        let sample = |c: &mut Controls, triggers: Option<(u8,u8)>| {
            c.route(false, 0.016, |i| {
                let (lt, rt) = triggers?;
                let mut pad: XINPUT_GAMEPAD = unsafe { std::mem::zeroed() };
                pad.bLeftTrigger = lt;
                pad.bRightTrigger = rt;
                (i == 0).then_some(pad)
            }).unwrap()[0].buttons
        };
        let both = Some((255,255));
        assert_eq!(sample(&mut c, Some((0,0))), 0);
        assert_eq!(sample(&mut c, both), ADS | FIRE);
        assert_eq!(sample(&mut c, None), 0);
        c.release();
        c.mouse_button(FIRE,true);
        c.mouse_button(FIRE,false);
        assert_eq!(sample(&mut c, both), FIRE);
        assert_eq!(sample(&mut c, both), 0);
        assert_eq!(sample(&mut c, Some((0,255))), 0);
        assert_eq!(sample(&mut c, both), ADS);
        assert_eq!(sample(&mut c, Some((0,0))), 0);
        assert_eq!(sample(&mut c, both), ADS | FIRE);
    }
    #[test]
    fn split_reserves_seats_across_disconnect_and_ignores_mouse_and_keys() {
        let mut c = Controls::default();
        c.keys.insert(KeyW);
        c.buttons = FIRE;
        let pad = |i| {
            let mut p: XINPUT_GAMEPAD = unsafe { std::mem::zeroed() };
            if i == 3 {
                p.bLeftTrigger = 255;
            } else {
                p.bRightTrigger = 255;
            }
            Some(p)
        };
        assert!(
            c.route(true, 0., |i| if i == 3 { pad(i) } else { None })
                .is_none()
        );
        let join = |i| if i == 1 || i == 3 { pad(i) } else { None };
        let sample = c.route(true, 0., join).unwrap();
        assert_eq!((sample[0].buttons, sample[1].buttons), (ADS, FIRE));
        assert_eq!(sample[0].forward, 0.);
        assert!(
            c.route(true, 0., |i| if i == 1 { pad(i) } else { None })
                .is_none()
        );
        let rejoined = c.route(true, 0., join).unwrap();
        assert_eq!(rejoined.map(|v| v.buttons), [0, FIRE]);
        c.route(true, 0., |i| join(i).map(|mut p| {p.bLeftTrigger=0; p})).unwrap();
        assert_eq!(c.route(true, 0., join).unwrap()[0].buttons, ADS);
        assert_eq!(c.route(false, 0., |_| None).unwrap()[0].forward, 1.);
    }
}
