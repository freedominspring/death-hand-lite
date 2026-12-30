//! Offline Lite GOLD. All wallet values are integer hundred-millionths.
//! The store owns the transaction; this module never performs I/O.
pub const UNIT: i64 = 100_000_000;
pub const CAP: i64 = 21_000_000 * UNIT;
pub const BLOCK_MS: i64 = 600_000;
const EPOCH: i64 = 210_000;

/// End of the payable interval, evaluated *before* a trade changes power.
/// No active rig means even a fraction of an idle block is discarded.
/// Moving a save to a device with an earlier clock must never pay twice.
pub fn settled_through(last: i64, now: i64, active: bool) -> Option<i64> {
    if last < 0 || now < 0 {
        return None;
    }
    let elapsed = (now - last).max(0);
    Some(last + if active { elapsed - elapsed % BLOCK_MS } else { elapsed })
}

// Stable indices: the Windows receipt uses a combined index; Android
// SQLite uses separate zero-based miner and card indices. Never reorder.
pub const POWER: [i64; 5] = [2, 9, 30, 90, 240]; // half units
pub const RIGS: usize = POWER.len();
pub const SUPPLY: [i64; 2] = [5, 1000];
pub const COST: [i64; RIGS + SUPPLY.len()] =
    [2500, 12000, 45000, 140000, 420000, 1000 * UNIT, 250 * UNIT];
pub fn catalog(column: i64, index: i64) -> Option<i64> {
    let i = usize::try_from(index).ok()?;
    match column {
        0 => COST[..RIGS].get(i).copied(),
        1 => POWER.get(i).copied(),
        2 => SUPPLY.get(i).copied(),
        3 => COST[RIGS..].get(i).map(|price| price / UNIT),
        _ => None,
    }
}

pub fn subsidy(height: i64, minted: i64) -> i64 {
    if height < 0 || !(0..CAP).contains(&minted) {
        return 0;
    }
    (50 * UNIT)
        .checked_shr((height / EPOCH).min(63) as u32)
        .unwrap_or(0)
        .min(CAP - minted)
}
pub fn transfer_fee(amount: i64) -> i64 {
    let amount = amount.clamp(0, CAP);
    (UNIT / 100 + (amount + 399) / 400)
        .min((amount + 49) / 50)
        .clamp(1, 25 * UNIT)
}
pub fn market_fee(minted: i64, price: i64) -> i64 {
    let ppm = minted.clamp(0, CAP) / (CAP / 1_000_000);
    let rate = 2 + 36 * ppm.min(1_000_000 - ppm) / 1_000_000;
    ((price.clamp(0, CAP) * rate + 9999) / 10000).clamp(1, 5 * UNIT)
}
pub fn estimate(pool: i64, personal: i64, total: i64) -> i64 {
    if pool <= 0 || personal <= 0 || total <= 0 {
        return 0;
    }
    (pool as i128 * personal.min(total) as i128 / total as i128) as i64
}

#[derive(Debug, PartialEq)]
pub struct BlockGroup {
    pub count: i64,
    pub minted: i64,
    pub credits: Vec<i64>,
}
/// Only group identical blocks. Each block is apportioned before multiplication.
/// Ties follow the canonical crew order (name then ID), just like the old store.
pub fn distribute(
    height: i64,
    minted: i64,
    pool: i64,
    due: i64,
    power: &[i64],
) -> Option<BlockGroup> {
    if height < 0
        || due <= 0
        || height.checked_add(due).is_none()
        || !(0..=CAP).contains(&minted)
        || !(0..=minted).contains(&pool)
        || power.is_empty()
        || power.iter().any(|&n| n <= 0)
    {
        return None;
    }
    let weight = power.iter().try_fold(0i64, |n, &w| n.checked_add(w))?;
    let reward = subsidy(height, minted);
    let total = reward + pool;
    if total == 0 {
        return Some(BlockGroup {
            count: due,
            minted: 0,
            credits: vec![0; power.len()],
        });
    }
    let count = if pool > 0 {
        1
    } else {
        due.min(EPOCH - height % EPOCH).min((CAP - minted) / reward)
    };
    let mut credits = Vec::with_capacity(power.len());
    let mut order = Vec::with_capacity(power.len());
    let mut left = total;
    for (i, &w) in power.iter().enumerate() {
        let value = total as i128 * w as i128;
        let units = (value / weight as i128) as i64;
        credits.push(units);
        order.push((std::cmp::Reverse(value % weight as i128), i));
        left -= units;
    }
    order.sort_unstable();
    for (_, i) in order.into_iter().take(left as usize) {
        credits[i] += 1;
    }
    for n in &mut credits {
        *n = n.checked_mul(count)?;
    }
    Some(BlockGroup {
        count,
        minted: reward * count,
        credits,
    })
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn mining_clock_preserves_only_active_time_and_never_rewinds() {
        let start = 9 * BLOCK_MS;
        let installed = settled_through(start, start + BLOCK_MS - 1, false).unwrap();
        assert_eq!(installed, 10 * BLOCK_MS - 1);
        assert_eq!(settled_through(installed, 10 * BLOCK_MS, true), Some(installed));
        assert_eq!(settled_through(installed, installed + BLOCK_MS, true), Some(installed + BLOCK_MS));
        assert_eq!(settled_through(installed, installed + 7 * BLOCK_MS + 9, true), Some(installed + 7 * BLOCK_MS));
        for active in [false, true] {
            assert_eq!(settled_through(installed, start, active), Some(installed));
            assert_eq!(settled_through(-1, 0, active), None);
            assert_eq!(settled_through(0, -1, active), None);
            assert_eq!(settled_through(i64::MAX, i64::MAX, active), Some(i64::MAX));
        }
    }

    #[test]
    fn android_and_windows_keep_the_old_serial_and_price_tables() {
        for (column, expected) in [
            (0, &[2500, 12000, 45000, 140000, 420000][..]),
            (1, &[2, 9, 30, 90, 240][..]),
            (2, &[5, 1000][..]),
            (3, &[1000, 250][..]),
        ] {
            for (i, &n) in expected.iter().enumerate() {
                assert_eq!(catalog(column, i as i64), Some(n));
            }
            assert_eq!(catalog(column, -1), None);
            assert_eq!(catalog(column, expected.len() as i64), None);
        }
        assert_eq!(catalog(4, 0), None);
    }
    #[test]
    fn subsidy_limits_rounding_and_costs() {
        assert_eq!(subsidy(209999, 0), 50 * UNIT);
        assert_eq!(subsidy(210000, 0), 25 * UNIT);
        assert_eq!(subsidy(0, CAP - 1), 1);
        assert_eq!(subsidy(0, CAP), 0);
        assert_eq!(market_fee(0, 250 * UNIT), 5_000_000);
        assert_eq!(market_fee(CAP / 2, 250 * UNIT), 50_000_000);
        assert_eq!(market_fee(CAP, 250 * UNIT), 5_000_000);
        assert_eq!(transfer_fee(1), 1);
        assert_eq!(transfer_fee(CAP), 25 * UNIT);
        assert_eq!(estimate(CAP, CAP / 2, CAP), CAP / 2);
    }
    #[test]
    fn residuals_epoch_boundaries_and_no_double_payout() {
        let first = distribute(209999, 100, 1, 9, &[1, 1, 1]).unwrap();
        assert_eq!(first.count, 1);
        assert_eq!(first.credits, [1666666667; 3]);
        let next = distribute(210000, 100 + first.minted, 0, 8, &[1, 1, 1]).unwrap();
        assert_eq!(next.count, 8);
        assert_eq!(next.credits, [833333334 * 8, 833333333 * 8, 833333333 * 8]);
        assert_eq!(next.credits.iter().sum::<i64>(), next.minted);
        assert_eq!(
            distribute(7, CAP, 2, 50, &[1, 1, 1]).unwrap().credits,
            [1, 1, 0]
        );
        assert_eq!(distribute(7, CAP, 0, 50, &[1, 1, 1]).unwrap().count, 50);
        assert!(distribute(0, 0, 1, 1, &[1]).is_none());
        assert!(distribute(0, 0, 0, 1, &[0]).is_none());
        assert!(distribute(0, 0, 0, 1, &[i64::MAX, 1]).is_none());
    }
    #[test]
    fn long_catchup_conserves_supply_and_old_pool() {
        let mut minted = 9_000_000;
        let mut pool = minted;
        let mut height = 0;
        let mut sum = 0;
        while height < 10_000_000 {
            let g = distribute(
                height,
                minted,
                pool,
                10_000_000 - height,
                &[2, 9, 30, 90, 240],
            )
            .unwrap();
            assert!(g.count > 0);
            height += g.count;
            minted += g.minted;
            pool = 0;
            sum += g.credits.iter().sum::<i64>();
            assert_eq!(sum, minted);
            assert!(sum <= CAP);
        }
    }
}
