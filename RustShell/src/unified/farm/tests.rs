use super::*;
use Action::*;
fn setup() -> (PathBuf, Roster, Farm) {
    let dir = std::env::temp_dir().join(format!(
        "lite-market-{}-{}",
        std::process::id(),
        SystemTime::now()
            .duration_since(UNIX_EPOCH)
            .unwrap()
            .as_nanos()
    ));
    fs::create_dir(&dir).unwrap();
    let mut profiles = Roster::default();
    for w in &mut profiles[..2] {
        w.score = 2500;
    }
    let f = Farm::load(&dir, &profiles).unwrap();
    (dir, profiles, f)
}
#[test]
fn active_crew_only_trades_replay_and_pool_balance() {
    let (dir, mut roster, mut f) = setup();
    let start = 1000 * BLOCK;
    assert!(f.commit(0, Order(0), start).is_err());
    for id in 0..2 {
        f.commit(id, Activate, start).unwrap();
        f.commit(id, Order(0), start).unwrap();
        assert!(f.commit(id, Order(0), start).is_err());
    }
    f.commit(1, List(1, 4 * UNIT), start).unwrap();
    let t = start + 6 * BLOCK;
    f.commit(0, Settle, t).unwrap();
    assert_eq!(
        (f.state.wallets[0].gold, f.state.wallets[1].gold),
        (300 * UNIT, 0)
    );
    f.commit(0, Order(6), t).unwrap();
    assert_eq!(f.state.pool, 250 * UNIT + UNIT / 20);
    f.commit(1, Cancel(1), t).unwrap();
    f.commit(0, Equip(2), t).unwrap();
    assert_eq!(f.state.skin(0), 2);
    f.commit(0, List(2, 2 * UNIT), t).unwrap();
    assert_eq!(f.state.skin(0), 0);
    assert!(f.commit(0, Gift(2, 1), t).is_err());
    assert!(f.commit(0, Buy(2, 2 * UNIT), t).is_err());
    assert!(f.commit(1, Buy(2, 2 * UNIT), t).is_err());
    let t = t + BLOCK;
    f.commit(0, Settle, t).unwrap();
    assert_eq!(f.state.pool, 0);
    assert_eq!(f.state.wallets[1].gold, 150 * UNIT + UNIT / 40);
    let before = f.state.wallets[0].gold;
    assert!(f.commit(1, Buy(2, 1), t).is_err());
    f.commit(1, Buy(2, 2 * UNIT), t).unwrap();
    assert_eq!(f.state.wallets[0].gold, before + 2 * UNIT);
    assert!(f.commit(1, Buy(2, 2 * UNIT), t).is_err());
    f.commit(1, Equip(2), t).unwrap();
    assert_eq!(f.state.skin(1), 2);
    f.commit(1, Gift(2, 0), t).unwrap();
    assert_eq!(f.state.skin(1), 0);
    f.commit(1, SendGold(0, UNIT), t).unwrap();
    f.commit(1, List(1, 5 * UNIT), t).unwrap();
    f.commit(0, Buy(1, 5 * UNIT), t).unwrap();
    assert_eq!(f.state.power(0), 4);
    assert!(f.state.balanced());
    assert_eq!(f.trades, 17);
    let mined: Vec<_> = f.history.iter().filter(|r| r.blocks.is_some()).collect();
    assert_eq!(
        mined
            .iter()
            .filter(|r| r.owner == 0 && r.at_ms == start + 6 * BLOCK)
            .map(|r| r.units)
            .sum::<i64>(),
        300 * UNIT
    );
    assert!(
        mined
            .iter()
            .any(|r| r.owner == 1 && r.blocks == Some((7, 1)) && r.units == 150 * UNIT + UNIT / 40)
    );
    let sent = f
        .history
        .iter()
        .find(|r| r.what == "Sent to P1 incl fee")
        .unwrap();
    assert_eq!(
        (sent.owner, sent.units),
        (1, -UNIT - economy::transfer_fee(UNIT))
    );
    let received = f
        .history
        .iter()
        .find(|r| r.what == "Received from P2")
        .unwrap();
    assert_eq!((received.owner, received.units), (0, UNIT));
    for (id, w) in f.state.wallets.iter().enumerate() {
        assert_eq!(
            f.history
                .iter()
                .filter(|r| r.owner == id)
                .map(|r| r.units)
                .sum::<i64>(),
            w.gold
        );
    }
    let mut after = Farm::load(&dir, &roster).unwrap();
    after.commit(0, Settle, t).unwrap();
    after.commit(0, Settle, t - 5 * BLOCK).unwrap();
    assert_eq!(after.state, f.state);
    assert_eq!(after.history, f.history);
    roster.edit(&dir, 0, Some("ZULU"), None).unwrap();
    roster.edit(&dir, 1, Some("ALPHA"), None).unwrap();
    assert_eq!(Farm::load(&dir, &roster).unwrap().state, f.state);
    roster[1].score += 123;
    let after = Farm::load(&dir, &roster).unwrap();
    assert_eq!(after.state.wallets[1].points, 123);
    assert_eq!(after.state.wallets[0].points, 0);
    assert_eq!(after.state.items[2].serial, 1);
}
#[test]
fn no_backpay_for_new_rigs_or_inactive_blocks() {
    let (_, _, mut f) = setup();
    f.commit(0, Activate, BLOCK * 9).unwrap();
    f.commit(0, Order(0), BLOCK * 10 - 1).unwrap();
    f.commit(0, Settle, BLOCK * 10).unwrap();
    assert_eq!(f.state.height, 0);
    f.commit(0, List(0, UNIT), BLOCK * 11).unwrap();
    f.commit(0, Cancel(0), BLOCK * 50).unwrap();
    f.commit(0, Settle, BLOCK * 51).unwrap();
    assert_eq!(f.state.height, 2);
    assert_eq!(f.state.wallets[0].gold, 100 * UNIT);
}
#[test]
fn mining_before_a_payment_is_not_counted_as_a_purchase_discount() {
    let (dir, roster, mut f) = setup();
    f.commit(0, Activate, BLOCK).unwrap();
    f.commit(0, Order(0), BLOCK).unwrap();
    f.commit(0, SendGold(1, UNIT), BLOCK * 3).unwrap();
    let debit = UNIT + economy::transfer_fee(UNIT);
    assert_eq!(f.trades, 3);
    assert_eq!(f.history.len(), 5);
    assert_eq!(f.history[2].blocks, Some((1, 2)));
    assert_eq!(f.history[2].units, 100 * UNIT);
    assert_eq!(f.history[3].units, UNIT);
    assert_eq!(f.history[4].units, -debit);
    assert_eq!(f.state.wallets[0].gold, 100 * UNIT - debit);
    assert_eq!(f.state.wallets[1].gold, UNIT);
    let after = Farm::load(&dir, &roster).unwrap();
    assert_eq!(after.history, f.history);
    assert_eq!(after.path(), dir.join("trade-00000000000000000004.json"));
}
#[test]
fn second_writer_stale_trade_and_interruption_never_debit() {
    let (dir, roster, mut f) = setup();
    let guard = lock(&dir).unwrap();
    assert!(lock(&dir).is_err());
    let mut stale = Farm::load(&dir, &roster).unwrap();
    f.commit(0, Activate, BLOCK).unwrap();
    assert!(stale.commit(1, Activate, BLOCK).is_err());
    fs::write(dir.join(".pending-1"), "invalid").unwrap();
    assert_eq!(Farm::load(&dir, &roster).unwrap().state, f.state);
    fs::create_dir(f.path()).unwrap();
    let before = f.state.clone();
    assert!(f.commit(0, Order(0), BLOCK).is_err());
    assert_eq!(before, f.state);
    assert!(Farm::load(&dir, &roster).is_err());
    drop(guard);
    assert!(lock(&dir).is_ok());
}
#[test]
fn capped_supply_and_missing_sequence_fail_closed() {
    let (dir, roster, mut f) = setup();
    f.commit(0, Activate, BLOCK).unwrap();
    f.commit(0, Order(0), BLOCK).unwrap();
    f.commit(0, Settle, 200 * BLOCK).unwrap();
    for n in 1..=5 {
        f.commit(0, Order(5), 200 * BLOCK).unwrap();
        assert_eq!(f.state.items[n].serial, n as i64);
    }
    let before = f.state.clone();
    assert!(f.commit(0, Order(5), 200 * BLOCK).is_err());
    assert_eq!(f.state, before);
    fs::write(dir.join("trade-00000000000000000010.json"), "{}").unwrap();
    assert!(Farm::load(&dir, &roster).is_err());
}
