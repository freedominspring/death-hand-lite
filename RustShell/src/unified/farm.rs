//! A career owns one market. Never write through to the original .dhlsave.
//! Each confirmed action is a new record; the imported base and run receipts
//! remain the sources of points. Wallet updates always follow durable writes.
mod legacy;
pub(super) use legacy::{IDS, instant};
#[cfg(test)]
mod tests;
use super::records::Roster;
use death_hand_lite_shell::economy::{self, CAP, UNIT};
use serde::{Deserialize, Serialize};
use std::{
    fs::{self, File},
    io::{self, Write},
    path::{Path, PathBuf},
    time::{SystemTime, UNIX_EPOCH},
};

pub use economy::{COST, POWER, RIGS, SUPPLY};
pub const NAMES: [&str; 7] = [
    "Hand-Crank Miner",
    "Vacuum Tube Rig",
    "Neon Hash Array",
    "Cold Core Tower",
    "Quantum Relay Farm",
    "Pink Pistol",
    "Red Pistol",
];
pub fn power(kind: usize) -> f64 {
    POWER[kind] as f64 / 2.0
}
use economy::BLOCK_MS as BLOCK;
pub fn gold(v: i64) -> String {
    let sign = if v < 0 { "-" } else { "" };
    let units = v.unsigned_abs();
    format!("{sign}{}.{:08}", units / UNIT as u64, units % UNIT as u64)
        .trim_end_matches('0')
        .trim_end_matches('.')
        .to_owned()
}
fn invalid() -> io::Error {
    io::Error::new(
        io::ErrorKind::InvalidData,
        "Invalid farm save. Original files unchanged.",
    )
}
fn now() -> io::Result<i64> {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map_err(io::Error::other)?
        .as_millis()
        .try_into()
        .map_err(io::Error::other)
}
pub fn lock(path: &Path) -> io::Result<File> {
    fs::create_dir_all(path)?;
    let f = File::options()
        .create(true)
        .truncate(false)
        .read(true)
        .write(true)
        .open(path.join(".career.lock"))?;
    f.try_lock().map_err(|e| {
        io::Error::other(format!(
            "Cannot lock this career. Close other copies first. {e}"
        ))
    })?;
    Ok(f)
}

#[derive(Default, Clone, Debug, PartialEq)]
pub struct Wallet {
    pub points: i64,
    pub gold: i64,
    pub crew: bool,
    pub earned: bool,
}
#[derive(Clone, Debug, PartialEq)]
pub struct Item {
    pub miner_id: Option<String>,
    pub owner: usize,
    pub kind: usize,
    pub serial: i64,
    pub equipped: bool,
    pub price: i64,
}
impl Item {
    pub fn label(&self) -> String {
        if self.kind >= RIGS {
            format!("{} #{}", NAMES[self.kind], self.serial)
        } else {
            NAMES[self.kind].into()
        }
    }
}
#[derive(Debug, Clone, Copy, Serialize, Deserialize, PartialEq)]
pub enum Action {
    Settle,
    Activate,
    Order(usize),
    Equip(usize),
    List(usize, i64),
    Cancel(usize),
    Buy(usize, i64),
    SendGold(usize, i64),
    Gift(usize, usize),
}
#[derive(Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
struct Trade {
    sequence: u64,
    at_ms: i64,
    actor: usize,
    action: Action,
}
// A journal entry is one action, but mining and transfers may create many
// wallet entries. Derive them from the replay without changing the file.
#[derive(Debug, PartialEq)]
pub(super) struct Receipt {
    pub at_ms: i64,
    pub owner: usize,
    pub what: String,
    pub units: i64,
    pub blocks: Option<(i64, i64)>,
    display: String,
}
impl Trade {
    fn receipt(
        &self,
        owner: usize,
        what: String,
        units: i64,
        blocks: Option<(i64, i64)>,
    ) -> Receipt {
        let mut display = format!("LOCAL {}   P{}   {what}", self.sequence, owner + 1);
        if units != 0 {
            display.push_str(&format!("   {} GOLD", gold(units)));
        }
        if let Some((first, count)) = blocks {
            display.push_str(&format!("   BLOCKS {first}-{}", first + (count - 1)));
        }
        Receipt {
            at_ms: self.at_ms,
            owner,
            what,
            units,
            blocks,
            display,
        }
    }
}
#[derive(Clone, Debug, PartialEq)]
pub struct Market {
    pub wallets: Vec<Wallet>,
    pub items: Vec<Item>,
    pub height: i64,
    pub minted: i64,
    pub pool: i64,
    pub(super) last: i64,
    order: Vec<usize>,
}
impl Market {
    // Mining credits live in farm journals, separate from match awards.
    pub(super) fn apply_mining_awards(&self, roster: &mut Roster) {
        for (profile, wallet) in roster.iter_mut().zip(&self.wallets) {
            if wallet.earned {
                profile.awards |= 1 << 7; // Miners Keepers
            }
        }
    }
    fn new(roster: &Roster) -> Self {
        let mut order: Vec<_> = (0..roster.humans()).collect();
        // Rounding order must be stable across a display-name change and replay.
        order.sort_by_key(|&i| roster[i].owner_label(i).to_lowercase());
        Self {
            wallets: (0..roster.humans())
                .map(|i| Wallet {
                    points: roster[i].score,
                    ..Default::default()
                })
                .collect(),
            items: vec![],
            height: 0,
            minted: 0,
            pool: 0,
            last: 0,
            order,
        }
    }
    pub fn power(&self, id: usize) -> i64 {
        if !self.wallets[id].crew {
            return 0;
        }
        self.items
            .iter()
            .filter(|a| a.owner == id && a.price == 0 && a.kind < RIGS)
            .map(|a| POWER[a.kind])
            .sum()
    }
    pub fn skin(&self, id: usize) -> usize {
        self.items
            .iter()
            .find(|a| a.owner == id && a.equipped)
            .map_or(0, |a| a.kind - RIGS + 1)
    }
    fn balanced(&self) -> bool {
        (0..=CAP).contains(&self.minted)
            && (0..=CAP).contains(&self.pool)
            && self
                .wallets
                .iter()
                .all(|w| (0..=CAP).contains(&w.gold) && w.points >= 0)
            && self.wallets.iter().map(|w| w.gold).sum::<i64>() + self.pool == self.minted
    }
    fn miners(&self) -> Vec<(usize, i64)> {
        self.order
            .iter()
            .copied()
            .map(|i| (i, self.power(i)))
            .filter(|&(_, w)| w > 0)
            .collect()
    }
    fn accrue(&mut self, t: &Trade, receipts: &mut Vec<Receipt>) -> io::Result<()> {
        let miners = self.miners();
        let end = economy::settled_through(self.last, t.at_ms, !miners.is_empty()).ok_or_else(invalid)?;
        if miners.is_empty() {
            self.last = end;
            return Ok(());
        }
        let mut due = (end - self.last) / BLOCK;
        if due == 0 {
            return Ok(());
        }
        let weights: Vec<_> = miners.iter().map(|m| m.1).collect();
        while due > 0 {
            let batch = economy::distribute(self.height, self.minted, self.pool, due, &weights)
                .ok_or_else(invalid)?;
            for (&(id, _), credit) in miners.iter().zip(batch.credits) {
                self.wallets[id].gold += credit;
                self.wallets[id].earned |= credit > 0;
                if credit > 0 {
                    receipts.push(t.receipt(
                        id,
                        "Mining".into(),
                        credit,
                        Some((self.height + 1, batch.count)),
                    ));
                }
            }
            self.minted += batch.minted;
            self.height += batch.count;
            self.pool = 0;
            self.last += batch.count * BLOCK;
            due -= batch.count;
        }
        Ok(())
    }
    fn owned(&self, id: usize, i: usize) -> io::Result<&Item> {
        self.items
            .get(i)
            .filter(|a| a.owner == id && a.price == 0)
            .ok_or_else(invalid)
    }
    fn pay(
        &mut self,
        id: usize,
        amount: i64,
        fee: i64,
        recipient: Option<usize>,
    ) -> io::Result<()> {
        if !(0..=CAP).contains(&amount)
            || !(0..=CAP).contains(&fee)
            || recipient.is_some_and(|r| r == id || r >= self.wallets.len())
        {
            return Err(invalid());
        }
        if self.wallets[id].gold < amount + fee {
            return Err(io::Error::other("Not enough GOLD including fees"));
        }
        self.wallets[id].gold -= amount + fee;
        if let Some(r) = recipient {
            self.wallets[r].gold += amount;
        } else {
            self.pool += amount;
        }
        self.pool += fee;
        Ok(())
    }
    pub fn fee(&self, kind: usize, price: i64) -> i64 {
        if kind < RIGS {
            0
        } else {
            economy::market_fee(self.minted, price)
        }
    }
    // Call only on a private candidate or during replay, never on live state.
    fn apply(&mut self, t: &Trade) -> io::Result<Vec<Receipt>> {
        use Action::*;
        let id = t.actor;
        if id >= self.wallets.len() {
            return Err(invalid());
        }
        let mut receipts = vec![];
        let old_height = self.height;
        self.accrue(t, &mut receipts)?;
        // Sample after mining so a credit cannot hide the cost of a purchase.
        let before = self.wallets[id].gold;
        let mut payee = None;
        match t.action {
            Settle => {}
            Activate => self.wallets[id].crew = true,
            Order(kind) if kind < NAMES.len() => {
                let cost = COST[kind];
                let mut serial = 0;
                if kind < RIGS {
                    let w = &mut self.wallets[id];
                    if !w.crew {
                        return Err(io::Error::other("Activate your crew first"));
                    }
                    if w.points < cost {
                        return Err(io::Error::other("Not enough score points"));
                    }
                    w.points -= cost;
                } else {
                    let owned: std::collections::HashSet<_> = self
                        .items
                        .iter()
                        .filter(|a| a.kind == kind)
                        .map(|a| a.serial)
                        .collect();
                    serial = (1..=SUPPLY[kind - RIGS])
                        .find(|n| !owned.contains(n))
                        .ok_or_else(|| io::Error::other("Sold out"))?;
                    self.pay(id, cost, self.fee(kind, cost), None)?;
                }
                self.items.push(Item {
                    miner_id: None,
                    owner: id,
                    kind,
                    serial,
                    price: 0,
                    equipped: false,
                });
            }
            Equip(i) => {
                let card = self.owned(id, i)?;
                if card.kind < RIGS {
                    return Err(invalid());
                }
                let enable = !card.equipped;
                for a in &mut self.items {
                    if a.owner == id {
                        a.equipped = false;
                    }
                }
                self.items[i].equipped = enable;
            }
            List(i, price) if (1..=CAP).contains(&price) => {
                self.owned(id, i)?;
                self.items[i].equipped = false;
                self.items[i].price = price;
            }
            Cancel(i) => {
                self.items
                    .get_mut(i)
                    .filter(|a| a.owner == id && a.price > 0)
                    .ok_or_else(invalid)?
                    .price = 0;
            }
            Buy(i, price) if price > 0 => {
                let item = self
                    .items
                    .get(i)
                    .filter(|a| a.price == price)
                    .ok_or_else(invalid)?;
                self.pay(id, price, self.fee(item.kind, price), Some(item.owner))?;
                payee = Some((self.items[i].owner, price));
                self.items[i].owner = id;
                self.items[i].price = 0;
            }
            SendGold(to, value) if (1..=CAP).contains(&value) => {
                self.pay(id, value, economy::transfer_fee(value), Some(to))?;
                payee = Some((to, value));
            }
            Gift(i, to) if to < self.wallets.len() && to != id => {
                let kind = self.owned(id, i)?.kind;
                self.pay(id, 0, self.fee(kind, COST[kind]), None)?;
                self.items[i].equipped = false;
                self.items[i].owner = to;
            }
            _ => return Err(invalid()),
        }
        if !self.balanced() {
            return Err(invalid());
        }
        if let Some((to, units)) = payee {
            let reason = match t.action {
                Buy(i, _) => format!("Sold {} to P{}", self.items[i].label(), id + 1),
                _ => format!("Received from P{}", id + 1),
            };
            receipts.push(t.receipt(to, reason, units, None));
        }
        if t.action != Settle || receipts.is_empty() {
            let what = match t.action {
                Settle => format!("{} blocks settled", self.height - old_height),
                Activate => "Crew activated".into(),
                Order(k) if k < RIGS => format!("Ordered {} for {} points", NAMES[k], COST[k]),
                Order(_) => format!("Ordered {}", self.items.last().ok_or_else(invalid)?.label()),
                Equip(i) => format!("Skin changed: {}", self.items[i].label()),
                List(i, p) => format!("Listed {} at {} GOLD", self.items[i].label(), gold(p)),
                Cancel(i) => format!("Withdrew {}", self.items[i].label()),
                Buy(i, _) => format!("Bought {} incl fee", self.items[i].label()),
                Gift(i, to) => format!("Sent {} to P{}", self.items[i].label(), to + 1),
                SendGold(to, _) => format!("Sent to P{} incl fee", to + 1),
            };
            receipts.push(t.receipt(id, what, self.wallets[id].gold - before, None));
        }
        Ok(receipts)
    }
}

pub fn check_import(bytes: &[u8], roster: &Roster) -> io::Result<()> {
    Market::new(roster).import(bytes, roster, None)
}
pub struct Farm {
    root: PathBuf,
    pub state: Market,
    // Display only. Never count these as local trade files or replay them.
    imported: Vec<String>,
    pub(super) history: Vec<Receipt>,
    pub(super) trades: u64,
}
impl Farm {
    pub fn ledger_len(&self) -> usize {
        self.history.len() + self.imported.len()
    }
    pub fn receipt(&self, offset: usize) -> Option<&str> {
        let index = self.ledger_len().checked_sub(1)?.checked_sub(offset)?;
        if index < self.imported.len() {
            Some(&self.imported[index])
        } else {
            Some(&self.history[index - self.imported.len()].display)
        }
    }
    pub fn new_profile(&mut self, roster: &mut Roster, name: &str) -> io::Result<usize> {
        if self.state.wallets.len() != roster.humans() {
            return Err(invalid());
        }
        let id = roster.create(&self.root, name)?;
        self.state.wallets.push(Wallet::default());
        self.state.order.push(id);
        self.state
            .order
            .sort_by_key(|&i| roster[i].owner_label(i).to_lowercase());
        Ok(id)
    }
    pub fn load(root: &Path, roster: &Roster) -> io::Result<Self> {
        let base = root.join("base.dhlsave");
        let points = root.join("points.json");
        let mut farm = Self::from_base(
            root,
            roster,
            base.try_exists()?
                .then(|| super::import::bytes(&base))
                .transpose()?
                .as_deref(),
            points
                .try_exists()?
                .then(|| super::import::bytes(&points))
                .transpose()?
                .as_deref(),
        )?;
        let mut files = vec![];
        for entry in fs::read_dir(root)? {
            let p = entry?.path();
            if p.file_name()
                .unwrap()
                .to_string_lossy()
                .starts_with("trade-")
            {
                files.push(p);
            }
        }
        files.sort();
        for file in files {
            if file != farm.path() {
                return Err(invalid());
            }
            farm.replay(&fs::read(&file)?)?;
        }
        Ok(farm)
    }
    pub(super) fn from_base(
        root: &Path,
        roster: &Roster,
        base: Option<&[u8]>,
        points: Option<&[u8]>,
    ) -> io::Result<Self> {
        let mut state = Market::new(roster);
        let mut imported = Vec::new();
        if let Some(doc) = base {
            state.import(doc, roster, Some(&mut imported))?;
        }
        // Subset saves have no rig ledger. Subtract the historical spend
        // once, keeping later match earnings additive on every replay.
        if let Some(bytes) = points {
            let prior: Vec<(i64, bool, bool)> = serde_json::from_slice(bytes)?;
            if prior.len() > roster.humans() {
                return Err(invalid());
            }
            for (w, (spent, crew, earned)) in state.wallets.iter_mut().zip(prior) {
                if !(0..=w.points).contains(&spent) {
                    return Err(invalid());
                }
                w.points -= spent;
                w.crew = crew;
                w.earned = earned;
            }
        }
        Ok(Self {
            root: root.into(),
            state,
            imported,
            history: vec![],
            trades: 0,
        })
    }
    pub(super) fn replay(&mut self, bytes: &[u8]) -> io::Result<()> {
        if bytes.len() > 1024 {
            return Err(invalid());
        }
        let trade: Trade = serde_json::from_slice(bytes)?;
        if trade.sequence != self.next() {
            return Err(invalid());
        }
        self.history.extend(self.state.apply(&trade)?);
        self.trades = trade.sequence;
        Ok(())
    }
    fn next(&self) -> u64 {
        self.trades + 1
    }
    fn path(&self) -> PathBuf {
        self.root.join(format!("trade-{:020}.json", self.next()))
    }
    pub fn trade(&mut self, id: usize, action: Action) -> io::Result<()> {
        self.commit(id, action, now()?)
    }
    fn commit(&mut self, id: usize, action: Action, at_ms: i64) -> io::Result<()> {
        if action == Action::Settle
            && ((at_ms - self.state.last) < BLOCK || self.state.miners().is_empty())
        {
            return Ok(());
        }
        let t = Trade {
            sequence: self.next(),
            actor: id,
            at_ms,
            action,
        };
        let mut state = self.state.clone();
        let receipts = state.apply(&t)?;
        let target = self.path();
        if target.try_exists()? {
            return Err(io::Error::other("Career changed. Reopen before trading."));
        }
        let pending = self.root.join(format!(
            ".pending-{}-{}-{}",
            std::process::id(),
            t.sequence,
            SystemTime::now()
                .duration_since(UNIX_EPOCH)
                .map_err(io::Error::other)?
                .as_nanos()
        ));
        let mut file = File::create_new(&pending)?;
        file.write_all(&serde_json::to_vec(&t)?)?;
        file.sync_all()?;
        drop(file);
        super::transfer::publish(&pending, &target)?;
        self.state = state;
        self.history.extend(receipts);
        self.trades = t.sequence;
        Ok(())
    }
}
