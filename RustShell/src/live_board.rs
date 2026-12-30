//! Shared view of the match scoreboard. Only row indices are sorted; never
//! reorder the simulation, match receipts, team IDs or split-screen owners.
use death_hand_lite_shell::match_report::Contest;
use std::cmp::{Ordering, Reverse};

pub const MAX: usize = 12;
type Stats = [i32; 4]; // kills, deaths, score, points

fn solo_key([kills, deaths, score, _]: Stats) -> (i32, Reverse<i32>, i32) {
    (kills, Reverse(deaths), score)
}

#[cfg(any(windows, test))]
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Lead {
    pub slot: usize,
    pub kills: i32,
    pub tied: bool,
}

/// The compact header is drawn even with the full board closed. No sorting
/// or allocation is needed for a leading name and a shared first place.
#[cfg(any(windows, test))]
pub fn leader(rows: impl Iterator<Item = Stats>) -> Option<Lead> {
    let mut iter = rows.enumerate();
    let (_, first) = iter.next()?;
    let mut best = solo_key(first);
    let mut lead = Lead {
        slot: 0,
        kills: first[0],
        tied: false,
    };
    for (slot, row) in iter {
        let key = solo_key(row);
        match key.cmp(&best) {
            Ordering::Greater => {
                lead = Lead {
                    slot,
                    kills: row[0],
                    tied: false,
                };
                best = key;
            }
            Ordering::Equal => lead.tied = true,
            Ordering::Less => {}
        }
    }
    Some(lead)
}

/// Names are a display tiebreaker only. They never determine a win or payout.
pub fn order(
    contest: Contest,
    humans: usize,
    rows: &[Stats],
    by_name: impl Fn(usize, usize) -> Ordering,
    out: &mut [i32],
) -> Option<bool> {
    if !(1..=2).contains(&humans) || !(humans..=MAX).contains(&rows.len()) {
        return None;
    }
    let slots = out.get_mut(..rows.len())?;
    for (i, slot) in slots.iter_mut().enumerate() {
        *slot = i as i32;
    }
    slots.sort_unstable_by(|&a, &b| {
        let (a, b) = (a as usize, b as usize);
        let (x, y) = (rows[a], rows[b]);
        let stats = || (y[2], y[0], Reverse(y[1])).cmp(&(x[2], x[0], Reverse(x[1])));
        match contest {
            Contest::Solo => solo_key(y).cmp(&solo_key(x)),
            Contest::Points => (a >= humans)
                .cmp(&(b >= humans))
                .then_with(|| y[3].cmp(&x[3]))
                .then_with(stats),
            Contest::Teams(_) | Contest::Survival => stats(),
        }
        .then_with(|| by_name(a, b))
        .then_with(|| a.cmp(&b))
    });
    Some(
        contest == Contest::Solo
            && slots.len() > 1
            && solo_key(rows[slots[0] as usize]) == solo_key(rows[slots[1] as usize]),
    )
}

#[cfg(test)]
mod tests {
    use super::*;
    use death_hand_lite_shell::match_report::{Outcome, standings};

    #[test]
    fn leader_and_order_match_the_reward_rules_even_with_equal_names() {
        let mut rows = [
            [3, 3, 800, 60],
            [3, 3, 800, 50],
            [4, 4, 100, 90],
            [4, 2, 50, 0],
        ];
        let mut out = [-1; 4];
        let names = ["Zulu", "alpha", "alpha", "Bravo"];
        let alpha = |a: usize, b: usize| {
            names[a]
                .to_ascii_lowercase()
                .cmp(&names[b].to_ascii_lowercase())
        };
        for (kills, deaths, score) in [(3, 0, 999), (4, 4, 100), (4, 2, 50), (4, 2, 60), (5, 7, 0)]
        {
            rows[2] = [kills, deaths, score, 90];
            let lead = leader(rows.into_iter()).unwrap();
            assert_eq!(
                order(Contest::Solo, 2, &rows, alpha, &mut out),
                Some(lead.tied)
            );
            let awards = standings(Contest::Solo, 2, false, &rows);
            assert_eq!(awards[lead.slot].place, 1);
            assert_eq!(awards[lead.slot].outcome == Outcome::Draw, lead.tied);
            assert_eq!(lead.kills, rows[out[0] as usize][0]);
            assert!(
                out.windows(2)
                    .all(|pair| awards[pair[0] as usize].place <= awards[pair[1] as usize].place)
            );
            assert!(out.iter().position(|&i| i == 1) < out.iter().position(|&i| i == 0));
        }
        assert!(!leader([[0; 4]].into_iter()).unwrap().tied);
        assert!(leader(std::iter::empty()).is_none());
        let mut full = [[0; 4]; MAX];
        full[MAX - 1][0] = 30;
        let mut out = [-1; MAX];
        assert_eq!(
            order(Contest::Solo, 1, &full, |_, _| Ordering::Equal, &mut out),
            Some(false)
        );
        assert_eq!(out, [11, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);
        assert_eq!(leader(full.into_iter()).unwrap().slot, 11);
    }

    #[test]
    fn competitive_places_humans_first_and_team_uses_score_without_moving_seats() {
        let rows = [
            [6, 2, 100, 75],
            [7, 2, 100, 60],
            [9, 1, 100, 90],
            [9, 0, 100, 100],
        ];
        let mut out = [-1; MAX];
        for (mode, expected) in [
            (Contest::Points, [0, 1, 3, 2]),
            (Contest::Survival, [3, 2, 1, 0]),
            (Contest::Teams([3, 1]), [3, 2, 1, 0]),
        ] {
            assert_eq!(
                order(mode, 2, &rows, |a, b| a.cmp(&b), &mut out),
                Some(false)
            );
            assert_eq!(out[..4], expected);
            assert_eq!(out[4], -1);
        }
        let snapshot = out;
        assert!(order(Contest::Solo, 2, &rows, |a, b| a.cmp(&b), &mut out[..3]).is_none());
        assert_eq!(out, snapshot);
    }
}
