//! Only gameplay bindings change. Navigation, Start, Back, triggers, mouse and
//! Escape stay available regardless of what is loaded from a career.
use death_hand_lite_shell::arena::*;
use serde::{Deserialize, Serialize};
use std::collections::HashSet;
use windows_sys::Win32::UI::Input::XboxController::*;
use winit::keyboard::KeyCode::{self, *};
mod portable;

const KEY_NAMES: &[(KeyCode, &str)] = &[
    (KeyA, "A"),
    (KeyB, "B"),
    (KeyC, "C"),
    (KeyD, "D"),
    (KeyE, "E"),
    (KeyF, "F"),
    (KeyG, "G"),
    (KeyH, "H"),
    (KeyI, "I"),
    (KeyJ, "J"),
    (KeyK, "K"),
    (KeyL, "L"),
    (KeyM, "M"),
    (KeyN, "N"),
    (KeyO, "O"),
    (KeyP, "P"),
    (KeyQ, "Q"),
    (KeyR, "R"),
    (KeyS, "S"),
    (KeyT, "T"),
    (KeyU, "U"),
    (KeyV, "V"),
    (KeyW, "W"),
    (KeyX, "X"),
    (KeyY, "Y"),
    (KeyZ, "Z"),
    (Digit0, "D0"),
    (Digit1, "D1"),
    (Digit2, "D2"),
    (Digit3, "D3"),
    (Digit4, "D4"),
    (Digit5, "D5"),
    (Digit6, "D6"),
    (Digit7, "D7"),
    (Digit8, "D8"),
    (Digit9, "D9"),
    (F1, "F1"),
    (F2, "F2"),
    (F3, "F3"),
    (F4, "F4"),
    (F5, "F5"),
    (F6, "F6"),
    (F7, "F7"),
    (F8, "F8"),
    (F9, "F9"),
    (F10, "F10"),
    (F11, "F11"),
    (F12, "F12"),
    (ArrowUp, "Up"),
    (ArrowDown, "Down"),
    (ArrowLeft, "Left"),
    (ArrowRight, "Right"),
    (Backquote, "Oemtilde"),
    (ShiftLeft, "ShiftKey"),
    (ControlLeft, "ControlKey"),
    (AltLeft, "Menu"),
    (Space, "Space"),
    (Tab, "Tab"),
    (Backspace, "Back"),
    (PageUp, "PageUp"),
    (PageDown, "PageDown"),
    (Home, "Home"),
    (End, "End"),
    (Insert, "Insert"),
    (Delete, "Delete"),
    (Minus, "OemMinus"),
    (Equal, "Oemplus"),
    (Comma, "Oemcomma"),
    (Period, "OemPeriod"),
    (Slash, "OemQuestion"),
    (BracketLeft, "OemOpenBrackets"),
    (BracketRight, "OemCloseBrackets"),
    (Backslash, "OemPipe"),
    (Semicolon, "OemSemicolon"),
    (Quote, "OemQuotes"),
];
pub fn physical(key: KeyCode) -> KeyCode {
    match key {
        ShiftRight => ShiftLeft,
        ControlRight => ControlLeft,
        AltRight => AltLeft,
        _ => key,
    }
}
fn named(s: &str) -> Option<KeyCode> {
    KEY_NAMES
        .iter()
        .find_map(|&(k, n)| n.eq_ignore_ascii_case(s).then_some(k))
}
fn name(key: KeyCode) -> Option<&'static str> {
    KEY_NAMES.iter().find_map(|&(k, n)| (k == key).then_some(n))
}
pub fn label(key: KeyCode) -> String {
    match key {
        ShiftLeft => "Shift".into(),
        ControlLeft => "Ctrl".into(),
        AltLeft => "Alt".into(),
        Backquote => "Backtick".into(),
        BracketLeft => "[".into(),
        BracketRight => "]".into(),
        Slash => "/".into(),
        Backslash => "\\".into(),
        Backspace => "Backspace".into(),
        _ => {
            let s = name(key).unwrap_or("?");
            if s.len() == 2 && s.starts_with('D') {
                s[1..].into()
            } else {
                s.trim_start_matches("Oem").to_owned()
            }
        }
    }
}
const N: usize = 36;
// Windows export name, displayed action, default physical key and game bit.
// The first ten keys are axes, map and pause, not simulation button bits.
pub const KEYS: [(&str, &str, KeyCode, u32); N] = [
    ("moveForward", "Forward", KeyW, 0),
    ("moveBackward", "Back", KeyS, 0),
    ("moveLeft", "Left", KeyA, 0),
    ("moveRight", "Right", KeyD, 0),
    ("lookLeft", "Look left", ArrowLeft, 0),
    ("lookRight", "Look right", ArrowRight, 0),
    ("lookUp", "Look up", ArrowUp, 0),
    ("lookDown", "Look down", ArrowDown, 0),
    ("map", "Map", Tab, 0),
    ("pause", "Pause", KeyP, 0),
    ("sprint", "Sprint", ShiftLeft, RUN),
    ("slide", "Slide", ControlLeft, SLIDE),
    ("jump", "Jump", Space, JUMP),
    ("crouch", "Crouch", KeyC, CROUCH),
    ("prone", "Prone", KeyZ, PRONE),
    ("interact", "Interact", KeyE, USE),
    ("reload", "Reload", KeyR, RELOAD),
    ("fire", "Fire", KeyF, FIRE),
    ("aim", "Aim", KeyQ, ADS),
    ("switch", "Swap weapon", Backquote, SWITCH),
    ("melee", "Melee", KeyV, MELEE),
    ("amuletHeal", "Heal", KeyT, HEAL),
    ("throwItem", "Throw", KeyG, THROW),
    ("cycleThrowable", "Cycle item", KeyH, CYCLE_ITEM),
    ("wallSight", "Wall sight", KeyO, SIGHT),
    ("camera", "Camera", F5, VIEW),
    ("leanLeft", "Lean left", KeyJ, LEAN_LEFT),
    ("leanRight", "Lean right", KeyL, LEAN_RIGHT),
    ("streak", "Support", KeyK, SUPPORT),
    ("board", "Standings", KeyM, 0),
    ("weapon1", "Weapon 1", Digit1, SLOT_ONE),
    ("weapon2", "Weapon 2", Digit2, SLOT_ONE << 1),
    ("weapon3", "Weapon 3", Digit3, SLOT_ONE << 2),
    ("weapon4", "Weapon 4", Digit4, SLOT_ONE << 3),
    ("weapon5", "Weapon 5", Digit5, SLOT_ONE << 4),
    ("weapon6", "Weapon 6", Digit6, SLOT_ONE << 5),
];
pub const PAD: [(&str, &str, u16, u32); 12] = [
    ("Jump / skip", "A", XINPUT_GAMEPAD_A, JUMP),
    ("Stance", "B", XINPUT_GAMEPAD_B, STANCE),
    ("Use / reload", "X", XINPUT_GAMEPAD_X, SMART_USE),
    ("Swap / wheel", "Y", XINPUT_GAMEPAD_Y, SWITCH),
    ("Heal", "LB", XINPUT_GAMEPAD_LEFT_SHOULDER, HEAL),
    ("Throw", "RB", XINPUT_GAMEPAD_RIGHT_SHOULDER, THROW),
    (
        "Sprint / slide",
        "LS",
        XINPUT_GAMEPAD_LEFT_THUMB,
        RUN | SLIDE,
    ),
    ("Melee", "RS", XINPUT_GAMEPAD_RIGHT_THUMB, MELEE),
    ("Support", "Up", XINPUT_GAMEPAD_DPAD_UP, SUPPORT),
    ("Camera", "Down", XINPUT_GAMEPAD_DPAD_DOWN, VIEW),
    ("Wall sight", "Left", XINPUT_GAMEPAD_DPAD_LEFT, SIGHT),
    ("Cycle item", "Right", XINPUT_GAMEPAD_DPAD_RIGHT, CYCLE_ITEM),
];
pub const VERTICAL: [u16; 5] = [65, 80, 100, 125, 150];
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq, Serialize, Deserialize)]
pub enum Device {
    #[default]
    Auto,
    Keyboard,
    Pad1,
    Pad2,
    Pad3,
    Pad4,
}
impl Device {
    const ALL: [Self; 6] = [Self::Auto, Self::Keyboard, Self::Pad1, Self::Pad2, Self::Pad3, Self::Pad4];

    fn automatic(&self) -> bool { *self == Self::Auto }

    pub fn slot(self) -> Option<usize> {
        (self as usize).checked_sub(2)
    }

    pub fn step(self, delta: isize) -> Self {
        Self::ALL[(self as isize + delta).rem_euclid(Self::ALL.len() as isize) as usize]
    }
}
#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
pub struct Layout {
    #[serde(default, skip_serializing_if = "Device::automatic")]
    pub device: Device,
    #[serde(with = "key_file")]
    pub keys: [KeyCode; N],
    pub pad: [u16; PAD.len()],
    pub sensitivity: u32,
    pub vertical: u16,
    pub invert: bool,
    pub toggle: bool,
    pub accel: u32,
}

mod key_file {
    use super::*;
    pub fn serialize<S: serde::Serializer>(keys: &[KeyCode; N], s: S) -> Result<S::Ok, S::Error> {
        let pairs: std::collections::BTreeMap<_, _> = KEYS
            .iter()
            .zip(keys)
            .map(|(a, &k)| (a.0, name(k)))
            .collect();
        pairs.serialize(s)
    }
    pub fn deserialize<'de, D: serde::Deserializer<'de>>(d: D) -> Result<[KeyCode; N], D::Error> {
        use serde::de::Error;
        let values = std::collections::BTreeMap::<String, String>::deserialize(d)?;
        let mut keys = KEYS.map(|a| a.2);
        if values.len() != N {
            return Err(D::Error::custom("Incomplete key map"));
        }
        for (key, action) in keys.iter_mut().zip(KEYS) {
            *key = values
                .get(action.0)
                .and_then(|v| named(v))
                .ok_or_else(|| D::Error::custom("Unknown key"))?;
        }
        Ok(keys)
    }
}
impl Default for Layout {
    fn default() -> Self {
        Self {
            device: Device::Auto,
            keys: KEYS.map(|a| a.2),
            pad: PAD.map(|a| a.2),
            sensitivity: 100,
            vertical: 100,
            invert: false,
            toggle: true,
            accel: 35,
        }
    }
}
impl Layout {
    pub fn action_hint(&self, action: u32, gamepad: bool) -> String {
        if gamepad {
            let key = PAD.iter().position(|p| p.3 == action).map(|i| self.pad[i]);
            PAD.iter()
                .find(|p| Some(p.2) == key)
                .map_or("?", |p| p.1)
                .to_owned()
        } else {
            KEYS.iter()
                .position(|k| k.3 == action)
                .map_or_else(|| "?".to_owned(), |i| label(self.keys[i]))
        }
    }
    pub fn valid(&self) -> bool {
        VERTICAL.contains(&self.vertical)
            && self.accel <= 100
            && (45..=200).contains(&self.sensitivity)
            && self.keys.iter().copied().collect::<HashSet<_>>().len() == N
            && PAD.iter().all(|p| self.pad.contains(&p.2))
    }
    pub fn legacy(data: &str) -> Self {
        let mut ret = Self::default();
        let mut enabled = None;
        let mut slot = None;
        let mut requested = [None; N];
        let percent = |v: &str, default: u32, lo: u32, hi: u32| {
            v.parse::<f64>()
                .ok()
                .filter(|x| x.is_finite())
                .map_or(default, |x| ((x * 100.).round() as u32).clamp(lo, hi))
        };
        for (key, v) in data.lines().filter_map(|l| l.split_once('=')) {
            match key {
                "Sensitivity" => ret.sensitivity = percent(v, 100, 45, 200),
                "MouseAcceleration" => ret.accel = percent(v, 35, 0, 100),
                "AimMode" => ret.toggle = !v.trim().eq_ignore_ascii_case("hold"),
                "ControllerEnabled" => enabled = v.trim().to_ascii_lowercase().parse::<bool>().ok(),
                "ControllerSlot" => slot = v.trim().parse::<usize>().ok().filter(|&s| s < 4),
                _ => {
                    if let Some(action) = key.strip_prefix("Bind_")
                        && let Some(i) = KEYS.iter().position(|a| a.0 == action)
                    {
                        requested[i] = named(v);
                    }
                }
            }
        }
        ret.device = match (enabled, slot) {
            (Some(false), _) => Device::Keyboard,
            (Some(true), Some(s)) => Device::ALL[2 + s],
            _ => Device::Auto,
        };
        // Claim actual bindings before filling defaults. In Windows E and T
        // were each used twice; keep interact/heal ahead of lean/cycle.
        let mut used = HashSet::new();
        for k in &mut requested {
            if k.is_some_and(|key| !used.insert(key)) {
                *k = None;
            }
        }
        for (i, k) in requested.iter_mut().enumerate() {
            if k.is_none() && used.insert(ret.keys[i]) {
                *k = Some(ret.keys[i]);
            }
        }
        for (i, k) in requested.into_iter().enumerate() {
            ret.keys[i] =
                k.unwrap_or_else(|| KEY_NAMES.iter().find(|p| used.insert(p.0)).unwrap().0);
        }
        ret
    }
    pub fn rekey(&mut self, action: usize, key: KeyCode) -> bool {
        let k = physical(key);
        if action >= N || name(k).is_none() {
            return false;
        }
        if let Some(i) = self.keys.iter().position(|&x| x == k) {
            self.keys.swap(i, action);
        } else {
            self.keys[action] = k;
        }
        true
    }
    pub fn cycle_key(&mut self, action: usize, d: isize) {
        let index = KEY_NAMES
            .iter()
            .position(|p| p.0 == self.keys[action])
            .unwrap();
        let i = (index as isize + d).rem_euclid(KEY_NAMES.len() as isize) as usize;
        self.rekey(action, KEY_NAMES[i].0);
    }
    pub fn rebutton(&mut self, action: usize, key: u16) -> bool {
        if action >= PAD.len() {
            return false;
        }
        if let Some(i) = self.pad.iter().position(|&k| k == key) {
            self.pad.swap(i, action);
            true
        } else {
            false
        }
    }
    pub fn pause(&self, key: KeyCode) -> bool {
        self.keys[9] == physical(key)
    }
    pub fn keyboard(
        &self,
        held: &HashSet<KeyCode>,
        pressed: &HashSet<KeyCode>,
        v: &mut Input,
        dt: f64,
    ) -> (bool, bool) {
        let down = |i: usize| i32::from(held.contains(&self.keys[i])) as f64;
        v.forward = down(0) - down(1);
        v.strafe = down(3) - down(2);
        v.look += (down(5) - down(4)) * dt * 2.2 * self.sensitivity as f64 / 100.;
        v.pitch += (down(6) - down(7)) * dt * 0.85 * self.sensitivity as f64 / 100.;
        let active = |key| held.contains(&key) || pressed.contains(&key);
        for ((_, _, _, bit), key) in KEYS.iter().zip(self.keys) {
            if *bit != 0 && active(key) {
                v.buttons |= *bit;
            }
        }
        // Original Windows keypad shortcuts remain independent of remaps.
        if let Some(slot) = [Numpad1, Numpad2, Numpad3, Numpad4, Numpad5, Numpad6]
            .into_iter().position(active)
        {
            v.buttons |= SLOT_ONE << slot;
        }
        (active(self.keys[8]), active(self.keys[29]))
    }
    pub fn mouse(&self, x: f64, y: f64, ads: f64) -> [f64; 2] {
        if !x.is_finite() || !y.is_finite() || x.abs() > 260. || y.abs() > 260. {
            return [0.; 2];
        }
        let gain = self.sensitivity as f64 / 100.
            * (1. - 0.38 * ads.clamp(0., 1.))
            * (1. + self.accel as f64 / 100. * (x.hypot(y) / 24.).min(2.4));
        [
            (x * 0.0042 * gain).clamp(-0.62, 0.62),
            (-y * 0.84 * gain).clamp(-72., 72.) / 540.,
        ]
    }
}
