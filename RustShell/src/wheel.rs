//! Position is an ordinal among owned weapons, never a weapon-bank ID.
//! Both platforms supply normalized stick coordinates with positive Y down.
pub const PAGE: usize = 8;
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Wheel {
    pub page: usize,
    pub choice: Option<usize>,
}

pub fn origin(visible: usize) -> f64 {
    if visible == 2 {
        std::f64::consts::PI
    } else {
        -std::f64::consts::FRAC_PI_2
    }
}
impl Wheel {
    pub fn from_inventory(
        previous: Option<Self>,
        slots: &[i32],
        turn: i32,
        x: f64,
        y: f64,
    ) -> Option<Self> {
        let (&n, rest) = slots.split_first()?;
        let (&active, items) = rest.split_first()?;
        let count = usize::try_from(n).ok()?;
        if !(1..=64).contains(&count) || items.len() < 3 * count {
            return None;
        }
        let equipped = items
            .chunks_exact(3)
            .take(count)
            .position(|item| item[0] == active)
            .unwrap_or(0);
        Self::update(previous, count, equipped, turn, x, y)
    }
    pub fn update(
        previous: Option<Self>,
        owned: usize,
        equipped: usize,
        turn: i32,
        x: f64,
        y: f64,
    ) -> Option<Self> {
        if !(1..=64).contains(&owned) {
            return None;
        }
        let pages = owned.div_ceil(PAGE);
        let mut state = previous.unwrap_or(Self {
            page: equipped.min(owned - 1) / PAGE,
            choice: None,
        });
        state.page =
            ((state.page % pages) as i32 + turn.signum()).rem_euclid(pages as i32) as usize;
        let first = state.page * PAGE;
        let visible = (owned - first).min(PAGE);
        let r2 = x * x + y * y;
        if !r2.is_finite() || r2 < 0.28 * 0.28 || turn != 0 {
            state.choice = None;
        } else if r2 >= 0.45 * 0.45 {
            let segment = (y.atan2(x) - origin(visible)) * visible as f64 / std::f64::consts::TAU;
            state.choice =
                Some(first + ((segment + 0.5).floor() as i32).rem_euclid(visible as i32) as usize);
        } else {
            state.choice = state
                .choice
                .filter(|i| (first..first + visible).contains(i));
        }
        Some(state)
    }
    // Low byte zero means no selection. A negative value means closed.
    pub fn pack(self) -> i32 {
        ((self.page as i32) << 8) | self.choice.map_or(0, |i| i as i32 + 1)
    }
    pub fn unpack(value: i32) -> Option<Self> {
        (0..=0x740).contains(&value).then(|| Self {
            page: value as usize >> 8,
            choice: ((value & 255) as usize).checked_sub(1),
        })
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn every_owned_slot_is_selectable_in_the_direction_it_is_drawn() {
        for count in 1..=64 {
            for target in 0..count {
                let first = target / PAGE * PAGE;
                let n = (count - first).min(PAGE);
                let angle = origin(n) + std::f64::consts::TAU * (target - first) as f64 / n as f64;
                let v = Wheel::update(None, count, target, 0, angle.cos(), angle.sin()).unwrap();
                assert_eq!((v.page, v.choice), (first / PAGE, Some(target)));
                assert_eq!(Wheel::unpack(v.pack()), Some(v));
            }
        }
        assert_eq!(Wheel::update(None, 0, 0, 0, 0., 0.), None);
        assert_eq!(Wheel::update(None, 65, 0, 0, 0., 0.), None);
        assert_eq!(Wheel::unpack(-1), None);
    }
    #[test]
    fn repeat_gestures_match_both_original_wheels_and_cancel_stale_choices() {
        let step = |prior, n, turn, x, y| Wheel::update(prior, n, 0, turn, x, y).unwrap();
        let a = step(None, 2, 0, 1., 0.);
        assert_eq!(a.choice, Some(1));
        assert_eq!(step(None, 2, 0, -1., 0.).choice, Some(0));
        assert_eq!(step(Some(a), 2, 0, 0.34, 0.), a);
        assert_eq!(step(Some(a), 2, 0, 0.27, 0.).choice, None);
        let b = step(None, 12, 1, 0., -1.);
        assert_eq!((b.page, b.choice), (1, None));
        let c = step(Some(b), 12, 0, 0., -1.);
        assert_eq!(c.choice, Some(8));
        assert_eq!(step(Some(c), 12, 1, 1., 0.).page, 0);
        assert_eq!(step(Some(c), 7, 0, 0., 0.3).choice, None);
        assert_eq!(step(Some(c), 12, 0, f64::NAN, 0.).choice, None);
        assert_eq!(step(None, 29, -1, 0., 0.).page, 3);
    }
}
