//! The two hosts store inventories differently. Resolve unlocks and AI choices
//! in roster order before either host attaches career XP to the selected slots.
use crate::arena::WEAPON_CAP;

pub const GATES: [usize; 4] = [1, 5, 12, 20];
pub const SECOND_PERK: usize = 10;
pub const DOT_XP: i32 = 300;

// Signed weapon levels match the bot selector. Preserve a locked class in
// storage, but resolve the actual deployment from its owner's current XP.
pub fn player(gates: &[i32], level: usize, requested: [i32; 4]) -> [i32; 4] {
    let mut out = [-1; 4];
    for slot in 0..2 {
        let i = requested[slot];
        if let Some(&gate) = gates.get(i as usize)
            && gate != 0
            && (gate < 0) == (slot == 1)
            && gate.unsigned_abs() as usize <= level
            && (slot == 0 || out[0] >= 0)
        {
            out[slot] = i;
        }
    }
    for slot in 2..4 {
        let perk = requested[slot];
        if let Some(&required) = GATES.get(perk as usize)
            && level >= required
            && (slot == 2 || (level >= SECOND_PERK && out[2] != perk))
        {
            out[slot] = perk;
        }
    }
    out
}

pub fn unlock(index: usize, authored: i32, beacon: bool, legacy: usize, levels: usize) -> usize {
    if beacon {
        return 45;
    }
    if authored > 0 {
        return authored as usize;
    }
    if index <= 1 || legacy <= 2 {
        return 1;
    }
    let remaining = legacy - 2;
    1 + ((index - 1).min(remaining) as f64 * levels.clamp(1, 100).saturating_sub(1) as f64
        / remaining as f64)
        .round_ties_even() as usize
}

/// Positive = primary level, negative = sidearm level, zero = excluded.
pub fn bot_gate(dm: bool, side: bool, index: usize, authored: i32, required: usize) -> i32 {
    if !dm && authored != 0 {
        return 0;
    }
    let threshold = if dm {
        required
    } else if side {
        1
    } else {
        1 + 4 * index.saturating_sub(1)
    };
    if side {
        -(threshold as i32)
    } else {
        threshold as i32
    }
}

#[derive(Debug, PartialEq)]
pub struct Selection {
    pub primary: Option<usize>,
    pub side: Option<usize>,
    pub perks: [bool; 4],
}
pub fn select(gates: &[i32], level: usize, slot: usize, career_rotation: usize) -> Selection {
    let pick = slot + career_rotation % WEAPON_CAP;
    let choose = |side| {
        let mut eligible = gates.iter().enumerate().filter(|(_, gate)| {
            **gate != 0 && (**gate < 0) == side && gate.unsigned_abs() as usize <= level
        });
        let n = eligible.clone().count();
        eligible.nth(pick % n.max(1)).map(|(i, _)| i)
    };
    let mut perks = [false; 4];
    let mut left = if level >= SECOND_PERK { 2 } else { 1 };
    for j in 0..4 {
        let i = (slot + j) % 4;
        if left > 0 && level >= GATES[i] {
            left -= 1;
            perks[i] = true;
        }
    }
    Selection {
        primary: choose(false),
        side: choose(true),
        perks,
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn stored_human_kit_is_filtered_without_erasing_earned_choices() {
        let gates = [-1, 1, 12, -5, 45];
        let saved = [2, 3, 0, 2];
        assert_eq!(player(&gates, 1, saved), [-1, -1, 0, -1]);
        assert_eq!(player(&gates, 12, saved), saved);
        assert_eq!(player(&gates, 9, [1, 3, 0, 1]), [1, 3, 0, -1]);
        assert_eq!(player(&gates, 10, [1, 3, 0, 1]), [1, 3, 0, 1]);
        assert_eq!(player(&gates, 20, [1, 0, 3, 3]), [1, 0, 3, -1]);
        assert_eq!(player(&gates, 45, [0, 1, -2, 99]), [-1; 4]);
        assert_eq!(player(&gates, 4, [1, 3, 3, 1]), [1, -1, -1, -1]);
        assert_eq!(player(&gates, 1, [1, 0, -1, -1]), [1, 0, -1, -1]);
        assert_eq!(player(&gates, 70, [999, 3, 3, 1]), [-1, -1, 3, 1]);
    }
    #[test]
    fn gates_match_original_unlocks_and_bot_rotation() {
        assert_eq!(unlock(9, 70, true, 11, 101), 45);
        assert_eq!(unlock(2, 0, false, 12, 100), 11);
        // Windows clamps late indices to the last available level.
        assert_eq!(unlock(4, 0, false, 4, 8), 8);
        assert_eq!(unlock(2, 0, false, 5, 105), 34);
        assert_eq!(unlock(2, 0, false, 6, 105), 26);
        assert_eq!(unlock(2, 24, false, 12, 100), 24);
        assert_eq!(bot_gate(false, false, 7, 2, 2), 0);
        assert_eq!(bot_gate(false, false, 7, 0, 45), 25);
        assert_eq!(bot_gate(false, true, 3, 0, 30), -1);
        let list = [-1, 1, 8, 0, -5, 25];
        assert_eq!(
            select(&list, 1, 1, 1),
            Selection {
                primary: Some(1),
                side: Some(0),
                perks: [true, false, false, false]
            }
        );
        assert_eq!(
            select(&list, 10, 0, 1),
            Selection {
                primary: Some(2),
                side: Some(4),
                perks: [true, true, false, false]
            }
        );
        assert_eq!(select(&list, 25, 2, 0).perks, [false, false, true, true]);
        assert_eq!(select(&list, 25, 2, WEAPON_CAP).primary, Some(5));
        assert_eq!(select(&[0, -1], 10, 0, 0).primary, None);
    }
}
