//! KeyboardLayout and PadLayout wire formats. PC binds action -> physical
//! button. Android pads encode the reverse and reserve different chords.
use super::*;
use serde_json::{Map, Value};

// Frozen names in KeyboardLayout.LABELS order, including the two older ends.
const ACTIONS: [&str; 35] = [
    "moveForward",
    "moveBackward",
    "moveLeft",
    "moveRight",
    "sprint",
    "crouch",
    "prone",
    "jump",
    "lookLeft",
    "lookRight",
    "lookUp",
    "lookDown",
    "reload",
    "interact",
    "fire",
    "aim",
    "melee",
    "amuletHeal",
    "throwItem",
    "cycleThrowable",
    "camera",
    "map",
    "switch",
    "wallSight",
    "pause",
    "slide",
    "weapon1",
    "weapon2",
    "weapon3",
    "weapon4",
    "weapon5",
    "weapon6",
    "leanLeft",
    "leanRight",
    "streak",
];
const EXTRA: [(u16, KeyCode); 16] = [
    (59, ShiftLeft),
    (62, Space),
    (21, ArrowLeft),
    (22, ArrowRight),
    (19, ArrowUp),
    (20, ArrowDown),
    (135, F5),
    (61, Tab),
    (68, Backquote),
    (113, ControlLeft),
    (57, AltLeft),
    (92, PageUp),
    (93, PageDown),
    (55, Comma),
    (56, Period),
    (76, Slash),
];
fn keys() -> impl Iterator<Item = (u16, KeyCode)> {
    // The first 36 Windows assignable keys are A-Z, then 0-9, in order.
    (29..=54)
        .chain(7..=16)
        .zip(KEY_NAMES.iter().map(|p| p.0))
        .chain(EXTRA)
}
fn index(action: &str) -> usize {
    KEYS.iter()
        .position(|k| k.0 == action)
        .expect("shared key action")
}
type Keyboard = [KeyCode; ACTIONS.len()];
fn keyboard(text: &str) -> Keyboard {
    let default = ACTIONS.map(|a| KEYS[index(a)].2);
    if text.is_empty() || text.len() > 160 {
        return default;
    }
    let mut out = default;
    let n = text.split(',').count();
    if !matches!(n, 32 | 34 | 35) {
        return default;
    }
    let mut used = HashSet::new();
    for (slot, code) in out.iter_mut().zip(text.split(',')) {
        let Some(key) = code
            .parse::<u16>()
            .ok()
            .and_then(|k| keys().find(|p| p.0 == k))
        else {
            return default;
        };
        if !used.insert(key.1) {
            return default;
        }
        *slot = key.1;
    }
    // Older phones could already be using J/L/K before lean/support existed.
    for key in &mut out[n..] {
        if !used.insert(*key) {
            *key = keys().find(|p| used.insert(p.1)).unwrap().1;
        }
    }
    out
}
const DEFAULT_PAD: [u8; 10] = *b"0123596784";
fn pad(text: &str) -> [u8; 10] {
    if !matches!(text.len(), 8 | 10) {
        return DEFAULT_PAD;
    }
    let mut out = *b"0123456789";
    let mut used = [false; 10];
    for (i, c) in text.bytes().enumerate() {
        let k = c.wrapping_sub(b'0') as usize;
        if k >= text.len() || used[k] {
            return DEFAULT_PAD;
        }
        used[k] = true;
        out[i] = c;
    }
    out
}
// A/B/X/Y and the stick clicks have equivalent gameplay roles. D-pad and
// shoulders differ (including the heal and support chords) and stay local.
const SHARED: [usize; 6] = [0, 1, 2, 3, 6, 7];
fn physical_for(p: &[u8; 10], action: usize) -> usize {
    p.iter().position(|&c| c == b'0' + action as u8).unwrap()
}

impl Layout {
    pub(in crate::unified) fn read_mobile_bindings(&mut self, prefs: &Map<String, Value>) {
        let get = |k: &str| prefs.get(k).and_then(Value::as_str);
        // Before the projection existed the two layouts were independent.
        // Respect an earlier explicit PC layout on its first return trip.
        let pc = get("portable:0:bindings").is_some();
        if !pc || get("portable:0:keyMirror").is_some() {
            let old = keyboard(get("portable:0:keyMirror").unwrap_or(""));
            let current = keyboard(get("keyboard.v1.0").unwrap_or(""));
            for (i, &key) in current.iter().enumerate() {
                if key != old[i] {
                    self.rekey(index(ACTIONS[i]), key);
                }
            }
        }
        if !pc || get("portable:0:padMirror").is_some() {
            let old = pad(get("portable:0:padMirror").unwrap_or(""));
            let current = pad(get("pad:0:keys").unwrap_or(""));
            for a in SHARED {
                let b = physical_for(&current, a);
                if b != physical_for(&old, a)
                    && SHARED.contains(&b)
                    && SHARED.iter().any(|&j| self.pad[j] == PAD[b].2)
                    && SHARED.iter().any(|&j| self.pad[a] == PAD[j].2)
                {
                    self.rebutton(a, PAD[b].2);
                }
            }
        }
    }

    pub(in crate::unified) fn write_mobile_bindings(
        &self,
        all: &mut Map<String, Value>,
        id: usize,
    ) {
        let key_name = format!("keyboard.v1.{id}");
        let pad_name = format!("pad:{id}:keys");
        let get = |k: &str| all.get(k).and_then(Value::as_str).unwrap_or("");
        let mut phone = keyboard(get(&key_name));
        let mut buttons = pad(get(&pad_name));
        for (i, a) in ACTIONS.iter().enumerate() {
            let key = self.keys[index(a)];
            if keys().any(|p| p.1 == key) {
                if let Some(j) = phone.iter().position(|&k| k == key) {
                    phone.swap(i, j);
                } else {
                    phone[i] = key;
                }
            }
        }
        for a in SHARED {
            let Some(b) = SHARED.into_iter().find(|&j| self.pad[a] == PAD[j].2) else {
                continue;
            };
            let from = physical_for(&buttons, a);
            if SHARED.contains(&from) && SHARED.contains(&((buttons[b] - b'0') as usize)) {
                buttons.swap(from, b);
            }
        }
        let encoded = phone
            .iter()
            .map(|&k| keys().find(|p| p.1 == k).unwrap().0.to_string())
            .collect::<Vec<_>>()
            .join(",");
        let encoded_pad = String::from_utf8(buttons.to_vec()).unwrap();
        // A later phone reset removes the active key. Keep its last projection
        // to distinguish reset from an unchanged Windows-only assignment.
        for (key, marker, text) in [
            (key_name, "keyMirror", encoded),
            (pad_name, "padMirror", encoded_pad),
        ] {
            all.insert(
                format!("portable:{id}:{marker}"),
                Value::String(text.clone()),
            );
            all.insert(key, Value::String(text));
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn shared_assignments_survive_repeated_trips_and_phone_edits() {
        let mut pc = Layout::default();
        assert!(pc.rekey(index("moveForward"), KeyI));
        assert!(pc.rekey(index("board"), F9));
        assert!(pc.rekey(index("reload"), F10));
        assert!(pc.rebutton(0, PAD[3].2));
        assert!(pc.rebutton(4, PAD[8].2));
        let mut prefs = Map::new();
        pc.write_mobile_bindings(&mut prefs, 0);
        assert_eq!(prefs["pad:0:keys"], "3120596784");
        let keys = prefs["keyboard.v1.0"].as_str().unwrap().to_owned();
        assert_eq!(
            keys,
            "37,47,29,32,59,31,54,62,21,22,19,20,46,33,34,45,50,48,35,36,135,61,68,43,44,113,8,9,10,11,12,13,38,40,39"
        );
        prefs.insert(
            "portable:0:bindings".into(),
            Value::String(serde_json::to_string(&pc).unwrap()),
        );
        let mut result = pc.clone();
        result.read_mobile_bindings(&prefs);
        assert_eq!(pc, result);
        prefs.insert("pad:0:keys".into(), Value::String("1320596784".into()));
        prefs.insert(
            "keyboard.v1.0".into(),
            Value::String(keys.replacen("37,", "30,", 1)),
        );
        result.read_mobile_bindings(&prefs);
        assert!(result.valid());
        assert_eq!(result.keys[0], KeyB);
        assert_eq!(result.keys[index("board")], F9);
        assert_eq!(result.keys[index("reload")], F10);
        assert_eq!(result.pad[4], PAD[8].2);
        assert_eq!(result.pad[1], PAD[0].2);
        assert_eq!(result.pad[3], PAD[1].2);
        result.write_mobile_bindings(&mut prefs, 0);
        assert_eq!(prefs["pad:0:keys"], "1320596784");
    }

    #[test]
    fn phone_defaults_legacy_and_invalid_mappings() {
        let mut prefs = Map::new();
        let layout = Layout::default();
        layout.write_mobile_bindings(&mut prefs, 0);
        assert_eq!(prefs["pad:0:keys"], "0123596784");
        assert_eq!(pad("31204567"), *b"3120456789");
        assert_eq!(pad("11111111"), DEFAULT_PAD);
        assert_eq!(pad("0100456789"), DEFAULT_PAD);
        for (code, key) in keys() {
            if let Some(letter) = name(key).filter(|s| s.len() == 1) {
                assert_eq!(code, 29 + (letter.as_bytes()[0] - b'A') as u16);
            }
        }
        let text = prefs["keyboard.v1.0"].as_str().unwrap();
        for n in [32, 34, 35] {
            let old = text.split(',').take(n).collect::<Vec<_>>().join(",");
            assert_eq!(keyboard(&old), keyboard(""));
        }
        let collision = text
            .replacen("51,", "38,", 1)
            .split(',')
            .take(32)
            .collect::<Vec<_>>()
            .join(",");
        assert_eq!(keyboard(&collision)[0], KeyJ);
        assert_eq!(keyboard(&collision)[32], KeyB);
        assert_eq!(keyboard(&text.replacen("51,", "47,", 1)), keyboard(""));
        assert_eq!(keyboard(&text.replacen("51,", "65535,", 1)), keyboard(""));
    }
}
