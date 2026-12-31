//! Shared offline career rules. The platform stores still own profile IDs,
//! transactional updates, and the two established save formats.
use crate::arena::MatchAction;
use std::io::{self, Write};

#[derive(Clone, PartialEq, Eq)]
pub struct LevelTable(Vec<i32>);

impl LevelTable {
    pub fn read(data: &str) -> io::Result<Self> {
        let invalid = || io::Error::new(io::ErrorKind::InvalidData, "Invalid level thresholds");
        let table = data
            .trim_start_matches('\u{feff}')
            .split_whitespace()
            .map(|s| s.parse::<i32>().map_err(|_| invalid()))
            .collect::<io::Result<Vec<_>>>()?;
        if table.first() != Some(&0) || !table.is_sorted() {
            return Err(invalid());
        }
        Ok(Self(table))
    }
    pub fn count(&self) -> usize {
        self.0.len()
    }
    pub fn level(&self, xp: i32) -> usize {
        self.0.partition_point(|&required| required <= xp.max(0))
    }
    /// One-based level and progress within this level (millionths).
    /// Reaching the cap leaves a full bar, not an empty one.
    pub fn progress(&self, xp: i64) -> (usize, u32) {
        let xp = xp.clamp(0, i32::MAX as i64) as i32;
        let level = self.level(xp);
        let base = self.0[level - 1];
        let fraction = self.0.get(level).map_or(1_000_000, |&next| {
            ((xp - base) as u64 * 1_000_000 / (next - base) as u64) as u32
        });
        (level, fraction)
    }
}

/// Match C# Math.Round and Java Math.rint (including odd ties).
pub fn score_xp(score: i32) -> i32 {
    (score.max(0) as f64 * 0.5).round_ties_even() as i32
}

pub fn earned_xp(score: i32, healed: i32, contact: i32) -> i64 {
    i64::from(score_xp(score)) + i64::from(healed.max(0)) + i64::from(contact.max(0))
}

/// Keep bit positions stable: these IDs are already in saved careers.
pub fn award_mask(dm: bool, kills: i32, headshots: i32, buys: i32, wave: i32, won: bool) -> i32 {
    let mut mask = 0;
    if kills > 0 {
        mask |= if dm { 4 } else { 1 };
    }
    if headshots > 0 {
        mask |= 2;
    }
    if buys > 0 {
        mask |= 8;
    }
    if !dm && kills >= 25 {
        mask |= 16;
    }
    if !dm && wave > 10 {
        mask |= 32;
    }
    if won {
        mask |= 64;
    }
    mask
}

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct Activity {
    pub shots: u64,
    pub headshots: i32,
    pub buys: i32,
}

impl Activity {
    pub const EMPTY: Self = Self { shots: 0, headshots: 0, buys: 0 };

    pub fn record(totals: &mut [Self], event: &MatchAction) {
        let Some(row) = totals.get_mut(event.seat) else { return };
        match event.kind {
            "shot" => row.shots = row.shots.saturating_add(1),
            "headshot_kill" => row.headshots = row.headshots.saturating_add(1),
            "wall_buy" => row.buys = row.buys.saturating_add(1),
            _ => {}
        }
    }
}

/// Five fields. Additional tabs inside the last field are weapon telemetry.
/// Never split a row across Android's JNI calls or acknowledge a short write.
pub fn write_actions(
    pending: &mut Vec<MatchAction>,
    target: &mut impl Write,
    capacity: usize,
) -> io::Result<usize> {
    write_counted_actions(pending, target, capacity, &mut [])
}

/// Count only acknowledged rows. A short write or a retry of a queued batch
/// must never inflate an award, even when a match spans many JNI buffers.
pub fn write_counted_actions(
    pending: &mut Vec<MatchAction>,
    target: &mut impl Write,
    capacity: usize,
    activity: &mut [Activity],
) -> io::Result<usize> {
    if pending.is_empty() {
        return Ok(0);
    }
    let mut line = Vec::with_capacity(128);
    let mut size = 0;
    let mut rows = 0;
    for a in pending.iter() {
        line.clear();
        write!(
            line,
            "{}\t{}\t{}\t{}\t",
            a.seat, a.tick_ms, a.utc_ms, a.kind
        )?;
        line.extend(
            a.detail
                .bytes()
                .map(|c| if c == b'\r' || c == b'\n' { b' ' } else { c }),
        );
        line.push(b'\n');
        if line.len() > capacity - size {
            if rows == 0 {
                return Err(io::Error::new(
                    io::ErrorKind::InvalidData,
                    "Action exceeds batch capacity",
                ));
            }
            break;
        }
        target.write_all(&line)?;
        rows += 1;
        size += line.len();
    }
    for event in pending.drain(..rows) {
        Activity::record(activity, &event);
    }
    Ok(size)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn levels_roll_over_at_threshold_and_stop_at_cap() {
        let table = LevelTable::read("\u{feff}0\r\n100 200 200 400").unwrap();
        assert_eq!(table.progress(-10), (1, 0));
        assert_eq!(table.progress(99), (1, 990000));
        assert_eq!(table.progress(100), (2, 0));
        assert_eq!(table.progress(300), (4, 500000));
        assert_eq!(table.progress(i64::MAX), (5, 1000000));
        for bad in ["", "99", "0 100 55", "0 100 Z"] {
            assert!(LevelTable::read(bad).is_err())
        }
    }
    #[test]
    #[ignore = "requires exported level data"]
    fn every_bundled_threshold_matches_the_level_index() {
        let root = std::path::PathBuf::from(std::env::var_os("DHLITE_MOBILE_DATA").unwrap());
        let table =
            LevelTable::read(&std::fs::read_to_string(root.join("levels.txt")).unwrap()).unwrap();
        assert_eq!(table.count(), 105);
        for (i, &xp) in table.0.iter().enumerate() {
            assert_eq!(
                table.progress(xp as i64),
                (i + 1, if i + 1 == table.count() { 1000000 } else { 0 })
            );
            if i > 0 {
                assert_eq!(table.progress(xp as i64 - 1).0, i)
            }
        }
    }

    fn action(seat: usize) -> MatchAction {
        MatchAction {
            seat,
            tick_ms: 37,
            utc_ms: 75000,
            kind: "shot",
            detail: "test\t11\t1\r\npose".into(),
        }
    }

    #[test]
    fn split_activity_counts_only_complete_batches_and_final_bot_actions() {
        let mut totals = [Activity::EMPTY; 3];
        let mut pending = vec![
            action(1), action(0), action(1), action(2),
            MatchAction { kind: "headshot_kill", ..action(2) },
            MatchAction { kind: "wall_buy", ..action(2) },
            MatchAction { kind: "wall_ammo", ..action(2) },
            MatchAction { kind: "reload_committed", ..action(1) },
            action(99),
        ];
        let batch_len = pending.len();
        let mut one = Vec::new();
        let size = write_actions(&mut vec![action(1)], &mut one, usize::MAX).unwrap();
        let mut short = vec![0; size + 2];
        assert!(write_counted_actions(&mut pending, &mut short.as_mut_slice(), usize::MAX, &mut totals).is_err());
        assert_eq!(pending.len(), batch_len);
        assert_eq!(totals, [Activity::EMPTY; 3]);
        let mut sink = io::sink();
        assert_eq!(write_counted_actions(&mut pending, &mut sink, size, &mut totals).unwrap(), size);
        assert_eq!(totals.map(|a| a.shots), [0, 1, 0]);
        write_counted_actions(&mut pending, &mut sink, usize::MAX, &mut totals).unwrap();
        assert_eq!(write_counted_actions(&mut pending, &mut sink, size, &mut totals).unwrap(), 0);
        assert_eq!(totals.map(|a| a.shots), [1, 2, 1]);
        assert_eq!(totals.map(|a| a.headshots), [0, 0, 1]);
        assert_eq!(totals.map(|a| a.buys), [0, 0, 1]);
    }

    #[test]
    fn transfer_only_complete_events_and_preserve_utc() {
        let mut q = vec![action(1), action(0)];
        let row = b"1\t37\t75000\tshot\ttest\t11\t1  pose\n";
        let mut block = vec![0; row.len()];
        assert!(write_actions(&mut q, &mut block.as_mut_slice(), row.len() - 1).is_err());
        assert_eq!(q.len(), 2);
        assert_eq!(
            write_actions(&mut q, &mut block.as_mut_slice(), row.len()).unwrap(),
            row.len()
        );
        assert_eq!(block, row);
        assert_eq!(q.len(), 1);
        assert_eq!(q[0].seat, 0);
        assert_eq!(
            write_actions(&mut q, &mut block.as_mut_slice(), row.len()).unwrap(),
            row.len()
        );
        assert_eq!(block[0], b'0');
        assert_eq!(write_actions(&mut q, &mut io::sink(), 0).unwrap(), 0);
    }

    #[test]
    fn io_error_leaves_batch_for_recovery() {
        let mut q = vec![action(0), action(1)];
        assert!(write_actions(&mut q, &mut [0u8; 34].as_mut_slice(), usize::MAX).is_err());
        assert_eq!(q.len(), 2);
    }

    #[test]
    fn reward_and_achievement_compatibility() {
        for score in 0..100_000 {
            let base = score / 2;
            assert_eq!(score_xp(score), base + i32::from(score % 4 == 3));
        }
        assert_eq!(earned_xp(101, 7, 3), 60);
        assert_eq!(earned_xp(103, 7, 3), 62);
        assert_eq!(earned_xp(i32::MAX, i32::MAX, i32::MAX), 5_368_709_118);
        assert_eq!(award_mask(false, 25, 1, 2, 11, true), 123);
        assert_eq!(award_mask(true, 25, 1, 2, 11, false), 14);
        assert_eq!(award_mask(false, 24, 0, 0, 10, false), 1);
        assert_eq!(award_mask(true, 0, 0, 0, 0, false), 0);
    }
}
