//! One wallet per visit, with an explicit confirmation for each change.
use super::super::farm::{Action, COST, Farm, Market, RIGS, gold};
use super::*;
use death_hand_lite_shell::economy::{UNIT, transfer_fee};

const LABELS: [&str; 12] = [
    "CREW",
    "STORE",
    "INVENTORY",
    "LISTING",
    "PLAYER MARKET",
    "RECIPIENT",
    "SEND GOLD",
    "GIFT ITEM",
    "LEDGER",
    "REFRESH",
    "CARD ALBUM",
    "RETURN",
];
const AMOUNTS: [i64; 15] = [
    UNIT / 100,
    UNIT / 10,
    UNIT,
    5 * UNIT,
    10 * UNIT,
    20 * UNIT,
    25 * UNIT,
    50 * UNIT,
    100 * UNIT,
    250 * UNIT,
    500 * UNIT,
    1000 * UNIT,
    2500 * UNIT,
    5000 * UNIT,
    10000 * UNIT,
];
pub(super) struct Panel {
    album: Option<album::Album>,
    receipt: Option<page::Page>,
    text_scale: f32,
    id: usize,
    row: usize,
    store: usize,
    owned: usize,
    sale: usize,
    recipient: usize,
    amount: usize,
    price: usize,
    offset: usize,
    confirm: Option<Action>,
    status: String,
    error: bool,
}
impl Panel {
    pub fn new(id: usize, shop: &mut Farm, text_scale: f32) -> Self {
        let mut p = Self {
            album: None,
            receipt: None,
            text_scale,
            id,
            row: 0,
            store: 0,
            owned: 0,
            sale: 0,
            recipient: (id + 1) % shop.state.wallets.len(),
            amount: 2,
            price: 8,
            offset: 0,
            confirm: None,
            status: String::new(),
            error: false,
        };
        p.execute(shop, Action::Settle);
        p
    }
    fn execute(&mut self, shop: &mut Farm, action: Action) {
        self.confirm = None;
        match shop.trade(self.id, action) {
            Ok(()) => {
                self.status = if action == Action::Settle {
                    "BALANCES UP TO DATE"
                } else {
                    "TRANSACTION SAVED"
                }
                .into();
                self.error = false;
                self.offset = 0;
                if matches!(action, Action::Gift(..) | Action::Buy(..)) {
                    self.owned = 0;
                    self.sale = 0;
                }
            }
            Err(e) => {
                self.status = e.to_string();
                self.error = true;
            }
        }
    }
    fn selection(&self, m: &Market, market: bool) -> Option<usize> {
        m.items
            .iter()
            .enumerate()
            .filter(|(_, a)| {
                if market {
                    a.price > 0 && a.owner != self.id
                } else {
                    a.owner == self.id
                }
            })
            .nth(if market { self.sale } else { self.owned })
            .map(|(i, _)| i)
    }
    pub(super) fn browsing(&self) -> bool {
        self.album.is_some() || self.receipt.is_some()
    }
    pub(super) fn viewing_receipt(&self) -> bool {
        self.receipt.is_some()
    }
    pub(super) fn card(&self, m: &Market) -> Option<(usize, Option<i64>)> {
        if let Some(album) = &self.album {
            return Some(album.preview(m));
        }
        match self.row {
            1 => self.store.checked_sub(RIGS).map(|slot| (slot, None)),
            2..=4 | 7 => {
                let item = &m.items[self.selection(m, self.row == 4)?];
                item.kind
                    .checked_sub(RIGS)
                    .map(|slot| (slot, Some(item.serial)))
            }
            _ => None,
        }
    }
    fn action(&self, m: &Market) -> Option<Action> {
        let i = || self.selection(m, false);
        Some(match self.row {
            0 if !m.wallets[self.id].crew => Action::Activate,
            1 => Action::Order(self.store),
            2 if m.items[i()?].kind >= RIGS && m.items[i()?].price == 0 => Action::Equip(i()?),
            3 if m.items[i()?].price > 0 => Action::Cancel(i()?),
            3 => Action::List(i()?, AMOUNTS[self.price]),
            4 => {
                let j = self.selection(m, true)?;
                Action::Buy(j, m.items[j].price)
            }
            6 => Action::SendGold(self.recipient, AMOUNTS[self.amount]),
            7 if m.items[i()?].price == 0 => Action::Gift(i()?, self.recipient),
            9 => Action::Settle,
            _ => return None,
        })
    }
    fn focus(&mut self, r: usize) {
        if self.row != r {
            self.confirm = None;
            self.status.clear();
            self.row = r;
        }
    }
    pub fn nav(&mut self, key: KeyCode, shop: &mut Farm) -> bool {
        use KeyCode::*;
        let m = &shop.state;
        if let Some(detail) = &mut self.receipt {
            if key == Escape {
                self.receipt = None;
            } else {
                detail.nav(key);
            }
            return false;
        }
        if let Some(album) = self.album.as_mut() {
            match album.nav(key) {
                album::Choice::Cancel => self.album = None,
                album::Choice::Select(i) => {
                    self.owned = i;
                    self.album = None;
                    self.focus(2);
                }
                album::Choice::Browse => {}
            }
            return false;
        }
        if key == KeyX || self.row == 10 && matches!(key, Enter | Space) {
            self.confirm = None;
            self.status.clear();
            self.album = Some(album::Album::open(m, self.id, self.owned));
            return false;
        }
        match key {
            Escape => {
                if self.confirm.take().is_none() {
                    return true;
                }
                self.status.clear();
            }
            ArrowUp | KeyW => self.focus(cycle(self.row, -1, LABELS.len())),
            ArrowDown | KeyS => self.focus(cycle(self.row, 1, LABELS.len())),
            ArrowLeft | KeyA | ArrowRight | KeyD => {
                self.confirm = None;
                self.status.clear();
                let step = if matches!(key, ArrowLeft | KeyA) {
                    -1
                } else {
                    1
                };
                let advance = |v: &mut usize, n: usize| *v = cycle(*v, step, n.max(1));
                match self.row {
                    1 => advance(&mut self.store, COST.len()),
                    2 => advance(
                        &mut self.owned,
                        m.items.iter().filter(|a| a.owner == self.id).count(),
                    ),
                    3 => advance(&mut self.price, AMOUNTS.len()),
                    4 => advance(
                        &mut self.sale,
                        m.items
                            .iter()
                            .filter(|a| a.price > 0 && a.owner != self.id)
                            .count(),
                    ),
                    5 => {
                        advance(&mut self.recipient, m.wallets.len());
                        if self.recipient == self.id {
                            advance(&mut self.recipient, m.wallets.len());
                        }
                    }
                    6 => advance(&mut self.amount, AMOUNTS.len()),
                    8 => advance(&mut self.offset, shop.ledger_len()),
                    _ => {}
                }
            }
            Enter | Space => {
                if self.row == LABELS.len() - 1 {
                    return true;
                }
                if let Some(a) = self.action(m) {
                    if a == Action::Settle || self.confirm == Some(a) {
                        self.execute(shop, a);
                    } else {
                        self.status.clear();
                        self.confirm = Some(a);
                    }
                } else if self.row == 8 {
                    self.receipt = shop.receipt(self.offset)
                        .map(|entry| page::Page::receipt(entry).scaled(self.text_scale));
                } else if self.row == 5 {
                    return self.nav(ArrowRight, shop);
                }
            }
            _ => {}
        }
        false
    }
    pub fn hit(&mut self, at: [f32; 2], (x, y, k): (f32, f32, f32)) -> Option<KeyCode> {
        if k <= 0. {
            return None;
        }
        let l = (at[0] - x) / k;
        let t = (at[1] - y) / k - 90.;
        if let Some(detail) = &mut self.receipt {
            return detail.hit(at, (x, y, k)).then_some(KeyCode::Escape);
        }
        if let Some(album) = &mut self.album {
            return album.hit(l, t + 90.);
        }
        if self.confirm.is_none() && self.row != 8 && (350. ..462.).contains(&l)
            && (398. ..422.).contains(&t) {
            return Some(KeyCode::KeyX);
        }
        if !(0.0..582.).contains(&l) || !(0.0..384.).contains(&t) || t % 32. >= 30. {
            return None;
        }
        self.focus((t / 32.) as usize);
        Some(if !matches!(self.row, 1..=6 | 8) {
            KeyCode::Enter
        } else if (144.0..195.).contains(&l) {
            KeyCode::ArrowLeft
        } else if l >= 535. {
            KeyCode::ArrowRight
        } else {
            KeyCode::Enter
        })
    }
    pub fn paint(&self, ui: &mut Canvas, shop: &Farm, roster: &Roster, (x, y, k): (f32, f32, f32)) {
        if let Some(detail) = &self.receipt {
            detail.paint(ui, (x, y, k));
            return;
        }
        let m = &shop.state;
        if let Some(album) = &self.album {
            album.paint(ui, m, roster, (x, y, k));
            return;
        }
        let owner = self.id;
        let wallet = &m.wallets[owner];
        let label = |i: usize| roster[i].label(i);
        let mine = self.selection(m, false).map(|i| &m.items[i]);
        let offer = self.selection(m, true).map(|i| &m.items[i]);
        let store = if self.store < RIGS {
            format!("{}  /  {} PTS", farm::NAMES[self.store], COST[self.store])
        } else {
            format!(
                "{}  /  {} GOLD",
                farm::NAMES[self.store],
                gold(COST[self.store])
            )
        };
        let values = [
            if wallet.crew {
                format!("ONLINE   /   {:.1} POWER", m.power(owner) as f64 / 2.)
            } else {
                "ACTIVATE".into()
            },
            store,
            mine.map_or("EMPTY".into(), |a| {
                format!(
                    "{}{}",
                    a.label(),
                    if a.equipped {
                        "   ON"
                    } else if a.price > 0 {
                        "   LISTED"
                    } else {
                        ""
                    }
                )
            }),
            mine.map_or("-".into(), |a| {
                if a.price > 0 {
                    format!("WITHDRAW  /  {} GOLD", gold(a.price))
                } else {
                    format!("SELL  /  {} GOLD", gold(AMOUNTS[self.price]))
                }
            }),
            offer.map_or("NO OFFERS".into(), |a| {
                format!("{}   /   {} GOLD", a.label(), gold(a.price))
            }),
            label(self.recipient),
            format!("{} GOLD", gold(AMOUNTS[self.amount])),
            mine.filter(|a| a.price == 0)
                .map_or("-".into(), |a| a.label()),
            format!(
                "{} {}",
                shop.ledger_len(),
                if shop.ledger_len() == 1 {
                    "ENTRY"
                } else {
                    "ENTRIES"
                }
            ),
            format!("BLOCK  {}", m.height),
            "BROWSE   >".into(),
            "".into(),
        ];
        ui.text(x, y + 4. * k, 3.5 * k, "MINING FARM", WHITE);
        ui.centered(
            x + 422. * k,
            y + 14. * k,
            310. * k,
            2.1 * k,
            &label(owner),
            CYAN,
        );
        ui.text(
            x,
            y + 53. * k,
            2. * k,
            &format!("{} PTS    /    {} GOLD", wallet.points, gold(wallet.gold)),
            GOLD,
        );
        for (i, name) in LABELS.iter().enumerate() {
            let top = y + (90. + i as f32 * 32.) * k;
            let on = self.row == i;
            let ink = if on { INK } else { WHITE };
            ui.rect(x, top, 582. * k, 30. * k, if on { GOLD } else { SLATE }, 1.);
            ui.text(x + 7. * k, top + 10. * k, k * 1.55, name, ink);
            if matches!(i, 1..=6 | 8) {
                ui.text(x + 163. * k, top + 10. * k, 1.8 * k, "<", ink);
                ui.text(x + 551. * k, top + 10. * k, 1.8 * k, ">", ink);
            }
            ui.centered(
                x + 363. * k,
                top + 10. * k,
                342. * k,
                k * 1.75,
                &values[i],
                if on { INK } else { CYAN },
            );
        }
        let left = x + 604. * k;
        let cx = left + 154. * k;
        ui.rect(left, y + 4. * k, 308. * k, 466. * k, SLATE, 1.);
        if let Some((slot, serial)) = self.card(m) {
            let kind = slot + RIGS;
            let supply = farm::SUPPLY[slot];
            let stock = m.items.iter().filter(|item| item.kind == kind);
            let owned = stock.clone().filter(|item| item.owner == owner).count();
            let issued = stock.map(|item| item.serial).max().unwrap_or(0);
            let caption = match serial {
                Some(n) => format!("COPY  {n} / {supply}"),
                None => format!("{} / {supply} LEFT", supply - issued),
            };
            ui.centered(cx, y + 23. * k, 288. * k, 2. * k, farm::NAMES[kind], WHITE);
            ui.centered(cx, y + 330. * k, 288. * k, 2. * k, &caption, CYAN);
            ui.centered(
                cx,
                y + 363. * k,
                288. * k,
                1.7 * k,
                &format!("{owned} OWNED"),
                GRAY,
            );
        } else {
            ui.centered(cx, y + 24. * k, 286. * k, 2. * k, "NEXT BLOCK", GRAY);
            ui.centered(
                cx,
                y + 55. * k,
                282. * k,
                2. * k,
                &format!(
                    "{} GOLD",
                    gold(death_hand_lite_shell::economy::subsidy(m.height, m.minted) + m.pool)
                ),
                GOLD,
            );
            ui.centered(cx, y + 113. * k, 286. * k, 1.9 * k, "TRANSACTIONS", WHITE);
            for i in 0..7 {
                let Some(entry) = shop.receipt(self.offset + i) else {
                    break;
                };
                let mut preview: String = entry.chars().take(31).collect();
                if preview.len() < entry.len() {
                    preview.push_str("...");
                }
                ui.centered(
                    cx,
                    y + (151. + 30. * i as f32) * k,
                    289. * k,
                    1.5 * k,
                    &preview,
                    if i == 0 { CYAN } else { GRAY },
                );
            }
        }
        let detail = match self.action(m) {
            Some(Action::Order(i)) if i >= RIGS => {
                format!("FEE   {} GOLD", gold(m.fee(i, COST[i])))
            }
            Some(Action::Order(i)) => format!("+{:.1} POWER", farm::power(i)),
            Some(Action::SendGold(_, v)) => format!("FEE   {} GOLD", gold(transfer_fee(v))),
            Some(Action::Buy(i, v)) => format!(
                "{}  /  FEE {}",
                label(m.items[i].owner),
                gold(m.fee(m.items[i].kind, v))
            ),
            Some(Action::Gift(i, _)) => format!(
                "TO {}  /  FEE {}",
                label(self.recipient),
                gold(m.fee(m.items[i].kind, COST[m.items[i].kind]))
            ),
            Some(Action::Equip(i)) => if m.items[i].equipped {
                "UNEQUIP SKIN"
            } else {
                "EQUIP SKIN"
            }
            .into(),
            Some(Action::List(i, _)) => format!("LIST {}", m.items[i].label()),
            _ => String::new(),
        };
        ui.centered(cx, y + 401. * k, 290. * k, 1.7 * k, &detail, GOLD);
        if self.confirm.is_some() {
            ui.centered(
                cx,
                y + 435. * k,
                290. * k,
                1.9 * k,
                "CONFIRM TRANSACTION?",
                WHITE,
            );
        } else {
            ui.centered(
                cx,
                y + 435. * k,
                290. * k,
                1.7 * k,
                &self.status,
                if self.error { RED } else { GREEN },
            );
        }
        if self.confirm.is_some() {
            ui.menu_actions(x, y+500.*k, k, "CONFIRM", "CANCEL");
        } else if self.row == 8 && shop.ledger_len() > 0 {
            ui.menu_actions(x, y+500.*k, k, "DETAILS", "BACK");
            ui.text(x+350.*k, y+494.*k, 1.6*k, "LEFT / RIGHT   TRANSACTION", GRAY);
        } else if self.row == 8 {
            ui.menu_actions(x, y+500.*k, k, "DETAILS", "BACK");
        } else {
            ui.menu_actions(x, y+500.*k, k, "SELECT", "BACK");
            ui.command(x+350.*k, y+500.*k, k, ui.menu_pad, ("X","X","ALBUM",BLUE));
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn ledger_details_return_to_the_same_receipt_without_debiting_or_confirming() {
        let mut shop = Farm::from_base(Path::new("."), &Roster::default(), None, None).unwrap();
        for i in 0..2 {
            shop.replay(
                format!(
                    r#"{{"sequence":{},"at_ms":1000,"actor":{},"action":"Activate"}}"#,
                    i + 1,
                    i
                )
                .as_bytes(),
            )
            .unwrap();
        }
        let mut panel = Panel::new(0, &mut shop, 1.);
        let before = shop.state.clone();
        let layout = (0., 0., 1.);
        let next = panel.hit([555., 350.], layout).unwrap();
        assert_eq!(next, KeyCode::ArrowRight);
        assert!(!panel.nav(next, &mut shop));
        assert_eq!(
            shop.receipt(panel.offset),
            Some("LOCAL 1   P1   Crew activated")
        );
        assert!(!panel.nav(KeyCode::Enter, &mut shop));
        assert!(panel.viewing_receipt());
        let back = panel.hit([830., 495.], layout).unwrap();
        assert_eq!(back, KeyCode::Escape);
        assert!(!panel.nav(back, &mut shop));
        assert_eq!(
            shop.receipt(panel.offset),
            Some("LOCAL 1   P1   Crew activated")
        );
        assert!(!panel.viewing_receipt());
        assert_eq!(shop.state, before);
        assert!(panel.confirm.is_none());
        assert_eq!(shop.ledger_len(), 2);
    }
    #[test]
    fn exact_serial_selects_the_right_trade_and_never_auto_confirms() {
        let path = std::env::temp_dir().join(format!("album-{}", std::process::id()));
        std::fs::create_dir(&path).unwrap();
        let mut shop = Farm::from_base(&path, &Roster::default(), None, None).unwrap();
        let mut p = Panel::new(0, &mut shop, 1.);
        for (owner, kind, serial) in [
            (0, 0, 0),
            (0, RIGS + 1, 81),
            (1, RIGS + 1, 74),
            (0, RIGS + 1, 60),
            (0, RIGS + 1, 75),
        ] {
            shop.state.items.push(farm::Item {
                miner_id: None,
                owner,
                kind,
                serial,
                equipped: false,
                price: if serial == 60 { UNIT } else { 0 },
            });
        }
        let before = shop.state.clone();
        let ledger = shop.history.len();
        for key in [KeyCode::KeyX, KeyCode::ArrowDown, KeyCode::Enter] {
            assert!(!p.nav(key, &mut shop));
        }
        assert_eq!(p.card(&shop.state), Some((1, Some(75))));
        assert_eq!(p.action(&shop.state), Some(Action::Equip(4)));
        assert!(p.confirm.is_none());
        p.nav(KeyCode::Enter, &mut shop);
        assert_eq!(p.confirm, Some(Action::Equip(4)));
        p.nav(KeyCode::KeyX, &mut shop);
        p.nav(KeyCode::ArrowUp, &mut shop);
        p.nav(KeyCode::Enter, &mut shop);
        assert!(p.confirm.is_none());
        assert_eq!(p.action(&shop.state), None);
        p.nav(KeyCode::ArrowDown, &mut shop);
        assert_eq!(p.action(&shop.state), Some(Action::Cancel(3)));
        assert_eq!(shop.state, before);
        assert_eq!(shop.history.len(), ledger);
    }
}
