//! Physical input glyphs. Keep the device explicit: keyboard X is not Xbox X.
use super::{Canvas, GOLD, INK, RED, WHITE, typeface};
use death_hand_lite_shell::arena::{RELOAD, SMART_USE, SWITCH, USE};
use std::path::Path;

const CELL: usize = 96;
pub(super) const WIDTH: usize = CELL * 8;
pub(super) const HEIGHT: usize = CELL * 3;
const ART: i32 = 12;

pub(super) fn read_sheet(root: &Path) -> Result<Vec<u8>, String> {
    let data = std::fs::read(root.join("input-prompts.bgra"))
        .map_err(|e| format!("Cannot load input prompts: {e}"))?;
    if data.len() != WIDTH * HEIGHT * 4 {
        return Err("Incomplete input prompt sheet".into());
    }
    Ok(data)
}

fn tile(pad: bool, label: &str) -> usize {
    if !pad {
        return match label {
            "ARROWS" => 17,
            "LMB" => 19,
            "RMB" => 20,
            _ => 18,
        };
    }
    match label {
        "A" => 0,
        "B" => 1,
        "X" => 2,
        "Y" => 3,
        "LB" => 4,
        "RB" => 5,
        "LT" => 6,
        "RT" => 7,
        "Up" => 8,
        "Down" => 9,
        "Left" => 10,
        "Right" => 11,
        "LS" => 12,
        "RS" => 13,
        "START" => 14,
        "VIEW" => 15,
        "D-PAD" => 16,
        "MOVE" => 22,
        "LOOK" => 23,
        _ => 18,
    }
}

fn ammo_hint(clip: i32, reserve: i32, capacity: i32, sprint: bool) -> Option<(&'static str, u32)> {
    if clip >= capacity || clip > (capacity / 4).max(1) {
        None
    } else if reserve > 0 {
        (!sprint).then_some((
            if clip == 0 {
                "EMPTY  /  RELOAD"
            } else {
                "LOW AMMO  /  RELOAD"
            },
            RELOAD,
        ))
    } else if clip == 0 {
        Some(("OUT OF AMMO", 0))
    } else {
        Some(("LAST ROUNDS", 0))
    }
}

impl Canvas {
    pub(in crate::unified) fn paging(&mut self, x: f32, y: f32, k: f32, pad: bool, label: &str) {
        self.button(
            x + 28. * k,
            y,
            56. * k,
            31. * k,
            pad,
            if pad { "LB" } else { "PGUP" },
        );
        self.button(
            x + 86. * k,
            y,
            56. * k,
            31. * k,
            pad,
            if pad { "RB" } else { "PGDN" },
        );
        self.menu_text([x + 122. * k, y, 128. * k, 1.72 * k], false, label, WHITE);
    }

    pub(super) fn paired_strip(
        &mut self,
        [cx, cy, max, k]: [f32; 4],
        pad: bool,
        left: &str,
        label: &str,
        right: &str,
    ) {
        let width = ((label.chars().count() as f32 * 11. + 166.) * k).min(max);
        let half = width * 0.5;
        self.rect(cx - half, cy - 17. * k, width, 34. * k, INK, 0.9);
        self.button(cx - half + 41. * k, cy, 74. * k, 31. * k, pad, left);
        self.button(cx + half - 41. * k, cy, 74. * k, 31. * k, pad, right);
        self.menu_text([cx, cy, width - 160. * k, 1.86 * k], true, label, GOLD);
    }

    fn art(&mut self, cell: usize, cx: f32, cy: f32, width: f32, height: f32) {
        // Existing text UVs span 0..1; the shader halves V for the two atlas regions.
        let dx = CELL as f32 / typeface::WIDTH as f32;
        let dy = CELL as f32 / typeface::HEIGHT as f32;
        let u = (cell % 8) as f32 * dx;
        let v = 1. + (cell / 8) as f32 * dy;
        self.quad(
            [
                (cx - width * 0.5).round(),
                (cy - height * 0.5).round(),
                width,
                height,
            ],
            [u, v, u + dx, v + dy],
            ART,
            1.,
        );
    }

    pub(in crate::unified) fn button(
        &mut self,
        x: f32,
        y: f32,
        width: f32,
        height: f32,
        pad: bool,
        label: &str,
    ) {
        let index = tile(pad, label);
        if index == 18 {
            let cap = width.min(height * (0.70 + 0.31 * label.len() as f32).max(1.12));
            self.art(index, x, y, cap, height);
            self.menu_text(
                [x, y - height * 0.045, cap * 0.78, height * 0.061],
                true,
                label,
                WHITE,
            );
        } else {
            let side = width.min(if matches!(index, 4 | 5 | 14 | 15) {
                height * 1.35
            } else {
                height
            });
            self.art(index, x, y, side, side);
        }
    }

    pub(super) fn hint_key(&self, i: usize, action: u32) -> String {
        let pad = self.gamepads[i];
        let binding = if pad && matches!(action, USE | RELOAD) {
            SMART_USE
        } else {
            action
        };
        self.layouts[i].action_hint(binding, pad)
    }

    pub(super) fn action_strip(
        &mut self,
        [cx, cy, max, k]: [f32; 4],
        i: usize,
        text: &str,
        key: Option<&str>,
        warning: bool,
    ) {
        let key_width = key.map_or(0., |s| if s.len() < 3 { 36. } else { 80. });
        let badge = if warning { 34. } else { 0. };
        let width = ((text.chars().count() as f32 * 11. + 24. + key_width + badge) * k).min(max);
        let left = cx - width * 0.5;
        self.rect(left, cy - 17. * k, width, 34. * k, INK, 0.91);
        self.rect(
            left,
            cy - 17. * k,
            2. * k,
            34. * k,
            if warning { RED } else { GOLD },
            1.,
        );
        if warning {
            self.art(21, left + 20. * k, cy, 29. * k, 29. * k);
        }
        if let Some(key) = key {
            self.button(
                left + (badge + key_width * 0.5 + 5.) * k,
                cy,
                key_width * k,
                31. * k,
                self.gamepads[i],
                key,
            );
        }
        let inset = (badge + key_width) * k;
        self.menu_text(
            [cx + inset * 0.5, cy, width - inset - 14. * k, 1.95 * k],
            true,
            text,
            if warning { WHITE } else { GOLD },
        );
    }

    pub(super) fn ammo_strip(&mut self, pos: [f32; 4], i: usize, game: &super::Match<'_>) {
        let p = &game.players[i];
        let (clip, reserve) = p.ammunition();
        let mag = game.rules.weapons[p.weapon].magazine_capacity();
        if let Some((mut text, mut action)) = ammo_hint(clip, reserve, mag, p.sprinting) {
            if clip == 0 && reserve == 0 && p.has_loaded_alternative() {
                text = "EMPTY  /  SWAP WEAPON";
                action = SWITCH;
            }
            let key = (action != 0).then(|| self.hint_key(i, action));
            self.action_strip(pos, i, text, key.as_deref(), true);
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::unified::bindings::{KEYS, PAD};
    use winit::keyboard::KeyCode;

    #[test]
    fn keyboard_x_and_controller_x_are_different_art() {
        assert_eq!(tile(false, "X"), 18);
        assert_eq!(tile(true, "X"), 2);
        assert_ne!(tile(false, "LMB"), tile(false, "RMB"));
        for (_, name, _, _) in PAD {
            assert_ne!(tile(true, name), 18);
        }
    }

    #[test]
    fn prompts_follow_seat_binding_and_disconnect() {
        let mut ui = Canvas::with_font(0);
        assert_eq!(ui.hint_key(0, RELOAD), "R");
        assert_eq!(ui.hint_key(0, USE), "E");
        ui.gamepads = [true, true];
        let slot = PAD.iter().position(|p| p.3 == SMART_USE).unwrap();
        assert!(ui.layouts[1].rebutton(slot, PAD[4].2));
        assert_eq!(ui.hint_key(0, RELOAD), "X");
        assert_eq!(ui.hint_key(1, USE), "LB");
        assert_eq!(ui.hint_key(1, RELOAD), "LB");
        ui.gamepads[0] = false;
        let slot = KEYS.iter().position(|p| p.3 == RELOAD).unwrap();
        assert!(ui.layouts[0].rekey(slot, KeyCode::KeyI));
        assert_eq!(ui.hint_key(0, RELOAD), "I");
        assert_eq!(ui.hint_key(1, RELOAD), "LB");
    }

    #[test]
    fn reload_only_when_possible_and_low() {
        assert_eq!(ammo_hint(2, 9, 8, false).unwrap().1, RELOAD);
        assert_eq!(ammo_hint(0, 1, 1, false).unwrap().1, RELOAD);
        assert_eq!(ammo_hint(0, 0, 12, false).unwrap().1, 0);
        assert_eq!(ammo_hint(1, 0, 12, false).unwrap().1, 0);
        assert!(ammo_hint(3, 9, 8, false).is_none());
        assert!(ammo_hint(1, 9, 1, false).is_none());
        assert!(ammo_hint(0, 9, 12, true).is_none());
    }

    #[test]
    fn narrow_split_action_stays_inside_own_half() {
        let mut ui = Canvas::with_font(0);
        ui.begin(960, 540);
        ui.action_strip(
            [720., 440., 448., 1.],
            1,
            "LOW AMMO  /  RELOAD",
            Some("Backspace"),
            true,
        );
        assert!(ui.batch.iter().all(|v| (0.0..=1.0).contains(&v[0])));
        assert!(ui.batch.iter().any(|v| v[5] == ART as f32 && v[4] >= 1.));
    }
}
