//! Strict adapter for Lite Windows.Save.1. IDs, not display order, link listings.
use super::*;
use serde_json::Value;
use std::collections::{HashMap, HashSet};
pub(crate) const IDS: [&str; 7] = [
    "hand_crank_miner",
    "vacuum_tube_rig",
    "neon_hash_array",
    "cold_core_tower",
    "quantum_relay_farm",
    "pink_pistol",
    "red_pistol",
];

fn money(value: &Value) -> io::Result<i64> {
    let s = value.as_str().ok_or_else(invalid)?;
    let (whole, frac) = s.split_once('.').unwrap_or((s, ""));
    if frac.len() > 8
        || whole.is_empty()
        || !whole
            .bytes()
            .chain(frac.bytes())
            .all(|b| b.is_ascii_digit())
    {
        return Err(invalid());
    }
    format!("{whole}{frac:0<8}")
        .parse::<i64>()
        .ok()
        .filter(|v| (0..=CAP).contains(v))
        .ok_or_else(invalid)
}
fn flag(obj: &Value, key: &str) -> io::Result<bool> {
    obj.get(key)
        .map_or(Ok(false), |v| v.as_bool().ok_or_else(invalid))
}
fn field<'a>(obj: &'a Value, key: &str) -> io::Result<&'a str> {
    obj[key]
        .as_str()
        .filter(|s| !s.is_empty())
        .ok_or_else(invalid)
}
fn array<'a>(obj: &'a Value, key: &str) -> io::Result<&'a [Value]> {
    match obj.get(key) {
        None => Ok(&[]),
        Some(Value::Array(a)) => Ok(a),
        _ => Err(invalid()),
    }
}
// Windows DateTime.UtcNow.ToString("o") is UTC, not the current PC's timezone.
pub(crate) fn instant(s: &str) -> io::Result<i64> {
    let s = s
        .strip_suffix('Z')
        .filter(|s| s.is_ascii())
        .ok_or_else(invalid)?;
    let (stamp, sub) = s.split_once('.').unwrap_or((s, ""));
    if stamp.len() != 19
        || &stamp[4..5] != "-"
        || &stamp[7..8] != "-"
        || &stamp[10..11] != "T"
        || &stamp[13..14] != ":"
        || &stamp[16..17] != ":"
        || sub.len() > 7
        || !sub.bytes().all(|b| b.is_ascii_digit())
    {
        return Err(invalid());
    }
    let n = |v: &str| v.parse::<i64>().map_err(|_| invalid());
    let (y, m, d, h, min, sec) = (
        n(&stamp[..4])?,
        n(&stamp[5..7])?,
        n(&stamp[8..10])?,
        n(&stamp[11..13])?,
        n(&stamp[14..16])?,
        n(&stamp[17..])?,
    );
    let leap = |y: i64| y % 4 == 0 && (y % 100 != 0 || y % 400 == 0);
    let months = [
        31,
        28 + i64::from(leap(y)),
        31,
        30,
        31,
        30,
        31,
        31,
        30,
        31,
        30,
        31,
    ];
    if !(1970..=9999).contains(&y)
        || !(1..=12).contains(&m)
        || !(1..=months[m as usize - 1]).contains(&d)
        || !(0..24).contains(&h)
        || !(0..60).contains(&min)
        || !(0..60).contains(&sec)
    {
        return Err(invalid());
    }
    let days = (y - 1970) * 365
        + (1970..y).filter(|&i| leap(i)).count() as i64
        + months[..m as usize - 1].iter().sum::<i64>()
        + d
        - 1;
    Ok((((days * 24 + h) * 60 + min) * 60 + sec) * 1000 + n(&format!("{sub:0<3}")[..3])?)
}

// Android saves table rows in no guaranteed order. The imported owner is a
// one-based human slot or a stable bot key, never the source SQLite row ID.
fn ledger(w: &Value, roster: &Roster, out: &mut Vec<String>) -> io::Result<()> {
    let mut rows: Vec<_> = array(w, "portableLedger")?.iter().collect();
    rows.sort_by_key(|row| row[0].as_i64());
    for row in rows {
        let name = if let Some(slot) = row[1].as_u64().and_then(|n| n.checked_sub(1))
            && slot < roster.humans() as u64
        {
            roster[slot as usize].label(slot as usize)
        } else if let Some(bot) = row[1]
            .as_str()
            .and_then(|s| s.strip_prefix("bot:"))
            .and_then(|s| s.parse::<usize>().ok())
            .and_then(|id| super::super::records::BOT.get(id))
        {
            format!("BOT {bot}")
        } else {
            "SYSTEM".into()
        };
        let what = row[2].as_str().unwrap_or("Transaction");
        let mut entry = format!("{}   {name}   {what}", row[0].as_i64().unwrap_or_default());
        if let Some(amount) = row[3].as_i64().filter(|&n| n != 0) {
            entry.push_str(&format!("   {} GOLD", gold(amount)));
        }
        if let (Some(first), Some(count)) = (row[4].as_i64(), row[5].as_i64())
            && count > 0
        {
            entry.push_str(&format!(
                "   BLOCKS {first}-{}",
                first.saturating_add(count - 1)
            ));
        }
        entry.retain(|c| !c.is_control());
        out.push(entry);
    }
    Ok(())
}
impl Market {
    pub(super) fn import(
        &mut self,
        bytes: &[u8],
        roster: &Roster,
        receipts: Option<&mut Vec<String>>,
    ) -> io::Result<()> {
        let doc: Value =
            serde_json::from_slice(bytes.strip_prefix(&[239, 187, 191]).unwrap_or(bytes))?;
        let w = &doc["World"];
        self.minted = money(&w["totalMinedGold"])?;
        self.height = w["blockHeight"]
            .as_i64()
            .filter(|&v| v >= 0)
            .ok_or_else(invalid)?;
        self.last = instant(field(w, "lastMiningAt")?)?;
        let mut prices = HashMap::new();
        for (list, field_id) in [
            ("cardListings", "cardInstanceId"),
            ("minerListings", "minerInstanceId"),
        ] {
            for l in array(w, list)? {
                if field(l, "status")? != "active" {
                    continue;
                }
                let price = money(&l["priceGold"])?;
                if price == 0
                    || prices
                        .insert(
                            (field(l, "sellerKey")?, field_id, field(l, field_id)?),
                            price,
                        )
                        .is_some()
                {
                    return Err(invalid());
                }
            }
        }
        let mut wallets = HashSet::new();
        let mut serials = HashSet::new();
        let mut instances = HashSet::new();
        let mut collected = 0;
        let owners =
            super::super::import::Owners::new(doc["Profiles"].as_array().ok_or_else(invalid)?);
        for (key, user) in w["users"].as_object().ok_or_else(invalid)? {
            let funds = user.get("gold").map(money).transpose()?.unwrap_or(0);
            let points = user
                .get("scorePoints")
                .map_or(Some(0), Value::as_i64)
                .filter(|&p| p >= 0)
                .ok_or_else(invalid)?;
            let cards = array(user, "cards")?;
            let miners = array(user, "miners")?;
            field(user, "username")?;
            let slot = owners.wallet(key, user).filter(|&id| id < roster.humans());
            if flag(user, "isBot")? || slot.is_none() {
                if funds != 0 || !cards.is_empty() || !miners.is_empty() || points != 0 {
                    return Err(io::Error::other(
                        "Unmatched Windows wallet. No balances transferred.",
                    ));
                }
                continue;
            }
            let owner = slot.unwrap();
            if !wallets.insert(owner) {
                return Err(invalid());
            }
            let wallet = &mut self.wallets[owner];
            wallet.crew = flag(user, "liteFarmCrew")?;
            wallet.gold = funds;
            wallet.points = wallet.points.checked_add(points).ok_or_else(invalid)?;
            let mut wearing = false;
            for (items, card) in [(miners, false), (cards, true)] {
                for item in items {
                    let instance = field(item, "instanceId")?;
                    let (id, listing) = if card {
                        ("cardId", "cardInstanceId")
                    } else {
                        ("minerId", "minerInstanceId")
                    };
                    let key_id = field(item, id)?;
                    let kind = IDS
                        .iter()
                        .position(|s| s.eq_ignore_ascii_case(key_id))
                        .ok_or_else(invalid)?;
                    let price = prices
                        .remove(&(key.as_str(), listing, instance))
                        .unwrap_or(0);
                    let equipped = flag(item, "equipped")?;
                    if !instances.insert(instance)
                        || (kind >= RIGS) != card
                        || flag(item, "listed")? != (price > 0)
                        || equipped && (!card || wearing || price > 0)
                    {
                        return Err(invalid());
                    }
                    wearing |= equipped;
                    let mut serial = 0;
                    if card {
                        serial = item
                            .get("serialNumber")
                            .or_else(|| item.get("serial"))
                            .and_then(Value::as_i64)
                            .filter(|s| (1..=SUPPLY[kind - RIGS]).contains(s))
                            .ok_or_else(invalid)?;
                        if !serials.insert((kind, serial)) {
                            return Err(invalid());
                        }
                        if item.get("acquiredFrom").is_none_or(|v| v == "official") {
                            collected += COST[kind];
                        }
                    }
                    self.items.push(Item {
                        miner_id: (!card).then(|| instance.to_owned()),
                        owner,
                        kind,
                        serial,
                        equipped,
                        price,
                    });
                }
            }
        }
        let paid = money(&w["officialMarketRewardedGold"])?;
        self.pool = money(&w["pendingTransferFeeGold"])? + collected - paid;
        if !prices.is_empty() || paid > collected || !self.balanced() {
            return Err(io::Error::other(
                "Windows wallet or listing mismatch. Original save unchanged.",
            ));
        }
        if let Some(out) = receipts {
            ledger(w, roster, out)?;
        }
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn exact_windows_units_and_time() {
        assert_eq!(gold(-1), "-0.00000001");
        assert_eq!(gold(-150000000), "-1.5");
        assert_eq!(gold(i64::MIN), "-92233720368.54775808");
        assert_eq!(
            instant("2000-02-29T00:00:00.9999999Z").unwrap(),
            951782400999
        );
        assert!(instant("2026-02-29T00:00:00Z").is_err());
        assert_eq!(money(&Value::from("20999999.99999999")).unwrap(), CAP - 1);
        for bad in ["-0.003", "1.000000001", "0.1e7", "21000000.01"] {
            assert!(money(&Value::from(bad)).is_err())
        }
    }
}
