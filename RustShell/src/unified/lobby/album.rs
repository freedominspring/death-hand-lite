//! A read-only snapshot of the owner's card indices. No trades can run while browsing.
use super::*;
use KeyCode::*;
use farm::{Market, RIGS, SUPPLY};

const PAGE: usize = 9;
const TOP: f32 = 135.;
const STEP: f32 = 34.;

#[derive(Clone, Copy)]
struct CopyRef {
    item: usize,
    inventory: usize,
}

pub(super) struct Album {
    groups: [Vec<CopyRef>; SUPPLY.len()],
    slot: usize,
    row: usize,
    owner: usize,
}
pub(super) enum Choice {
    Browse,
    Cancel,
    Select(usize),
}
impl Album {
    pub fn open(m: &Market, owner: usize, selected: usize) -> Self {
        let mut groups: [Vec<CopyRef>; SUPPLY.len()] = Default::default();
        let mut slot = None;
        for (inventory, (item, card)) in m
            .items
            .iter()
            .enumerate()
            .filter(|(_, item)| item.owner == owner)
            .enumerate()
        {
            if let Some(kind) = card.kind.checked_sub(RIGS) {
                groups[kind].push(CopyRef { item, inventory });
                if inventory == selected {
                    slot = Some(kind);
                }
            }
        }
        for stack in &mut groups {
            stack.sort_unstable_by_key(|entry| m.items[entry.item].serial);
        }
        let slot = slot
            .or_else(|| groups.iter().position(|g| !g.is_empty()))
            .unwrap_or(0);
        let row = groups[slot]
            .iter()
            .position(|c| c.inventory == selected)
            .unwrap_or(0);
        Self {
            groups,
            slot,
            row,
            owner,
        }
    }
    fn stack(&self) -> &[CopyRef] {
        &self.groups[self.slot]
    }
    fn offset(&self) -> usize {
        self.row / PAGE * PAGE
    }
    pub fn preview(&self, m: &Market) -> (usize, Option<i64>) {
        (
            self.slot,
            self.stack().get(self.row).map(|c| m.items[c.item].serial),
        )
    }
    pub fn nav(&mut self, key: KeyCode) -> Choice {
        let n = self.stack().len();
        match key {
            Escape | KeyX => return Choice::Cancel,
            Enter | Space if n > 0 => return Choice::Select(self.stack()[self.row].inventory),
            ArrowLeft | KeyA | ArrowRight | KeyD => {
                let step = if matches!(key, ArrowLeft | KeyA) {
                    -1
                } else {
                    1
                };
                self.slot = cycle(self.slot, step, self.groups.len());
                self.row = 0;
            }
            ArrowUp | KeyW if n > 0 => self.row = cycle(self.row, -1, n),
            ArrowDown | KeyS if n > 0 => self.row = cycle(self.row, 1, n),
            PageUp => self.row = self.row.saturating_sub(PAGE),
            PageDown if n > 0 => self.row = (self.row + PAGE).min(n - 1),
            Home => self.row = 0,
            End => self.row = n.saturating_sub(1),
            _ => {}
        }
        Choice::Browse
    }
    pub fn hit(&mut self, x: f32, y: f32) -> Option<KeyCode> {
        if (5.0..48.).contains(&y) && (456.0..582.).contains(&x) {
            return Some(Escape);
        }
        if !(0.0..582.).contains(&x) {
            return None;
        }
        if (62.0..108.).contains(&y) {
            let tab = (x / 302.) as usize;
            return (x % 302. < 280. && self.slot != tab).then_some(ArrowRight);
        }
        if (449.0..484.).contains(&y) {
            return if x < 110. {
                Some(PageUp)
            } else if x > 472. {
                Some(PageDown)
            } else {
                None
            };
        }
        if y < TOP || (y - TOP) % STEP >= STEP - 2. {
            return None;
        }
        let index = ((y - TOP) / STEP) as usize;
        let row = self.offset() + index;
        if index >= PAGE || row >= self.stack().len() {
            return None;
        }
        self.row = row;
        Some(Enter)
    }
    pub fn paint(&self, ui: &mut Canvas, m: &Market, roster: &Roster, (x, y, k): (f32, f32, f32)) {
        ui.text(x, y + 9. * k, 3.4 * k, "CARD ALBUM", WHITE);
        ui.centered(
            x + 334. * k,
            y + 15. * k,
            208. * k,
            1.9 * k,
            &roster[self.owner].label(self.owner),
            CYAN,
        );
        ui.rect(x + 456. * k, y + 5. * k, 126. * k, 43. * k, SLATE, 1.);
        ui.centered(x + 519. * k, y + 19. * k, 110. * k, 1.85 * k, "BACK", WHITE);
        for (i, stack) in self.groups.iter().enumerate() {
            let on = self.slot == i;
            let l = x + (i as f32 * 302.) * k;
            ui.rect(
                l,
                y + 62. * k,
                280. * k,
                46. * k,
                if on { GOLD } else { SLATE },
                1.,
            );
            let name = format!("{}  ({})", farm::NAMES[RIGS + i], stack.len());
            ui.centered(
                l + 140. * k,
                y + 78. * k,
                254. * k,
                2. * k,
                &name,
                if on { INK } else { WHITE },
            );
        }
        let count = self.stack().len();
        let start = self.offset();
        let supply = SUPPLY[self.slot];
        let cx = x + 758. * k;
        ui.rect(x + 604. * k, y + 4. * k, 308. * k, 466. * k, SLATE, 1.);
        ui.centered(
            cx,
            y + 23. * k,
            288. * k,
            2. * k,
            farm::NAMES[RIGS + self.slot],
            WHITE,
        );
        if count == 0 {
            ui.centered(
                x + 291. * k,
                y + 229. * k,
                520. * k,
                2. * k,
                "NO COPIES OWNED",
                GRAY,
            );
            ui.centered(cx, y + 350. * k, 280. * k, 1.8 * k, "PREVIEW", GRAY);
        }
        for (i, copy) in self.stack().iter().enumerate().skip(start).take(PAGE) {
            let item = &m.items[copy.item];
            let on = i == self.row;
            let top = y + (TOP + (i - start) as f32 * STEP) * k;
            let state = if item.price > 0 {
                format!("LISTED   {} GOLD", farm::gold(item.price))
            } else if item.equipped {
                "EQUIPPED".into()
            } else {
                "OWNED".into()
            };
            let serial = format!("{} / {supply}", item.serial);
            ui.rect(
                x,
                top,
                582. * k,
                (STEP - 2.) * k,
                if on { GOLD } else { SLATE },
                1.,
            );
            ui.text(
                x + 13. * k,
                top + 9. * k,
                2. * k,
                &serial,
                if on { INK } else { WHITE },
            );
            ui.centered(
                x + 396. * k,
                top + 10. * k,
                351. * k,
                1.8 * k,
                &state,
                if on { INK } else { CYAN },
            );
            if on {
                ui.centered(cx, y + 340. * k, 286. * k, 2.6 * k, &serial, GOLD);
                ui.centered(cx, y + 387. * k, 284. * k, 1.8 * k, &state, CYAN);
            }
        }
        if count > PAGE {
            for (l, label) in [(0., "< PREV"), (472., "NEXT >")] {
                ui.rect(x + l * k, y + 449. * k, 110. * k, 35. * k, SLATE, 1.);
                ui.centered(
                    x + (l + 55.) * k,
                    y + 461. * k,
                    98. * k,
                    1.6 * k,
                    label,
                    CYAN,
                );
            }
            ui.centered(
                x + 291. * k,
                y + 461. * k,
                300. * k,
                1.7 * k,
                &format!("{} - {} OF {count}", start + 1, (start + PAGE).min(count)),
                GRAY,
            );
        }
        ui.menu_actions(x, y+500.*k, k, "SELECT", "BACK");
        ui.text(x+350.*k, y+494.*k, 1.65*k, "LEFT / RIGHT   CARD", GRAY);
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn album_maps_page_mouse_and_pad_to_original_inventory_not_sorted_position() {
        let mut farm =
            farm::Farm::from_base(Path::new("."), &Roster::default(), None, None).unwrap();
        let m = &mut farm.state;
        let mut add = |owner, kind, serial| {
            m.items.push(farm::Item {
                miner_id: None,
                owner,
                kind,
                serial,
                equipped: false,
                price: 0,
            })
        };
        add(0, 0, 0);
        add(1, RIGS + 1, 75);
        add(0, RIGS, 1);
        for serial in (1..=21).rev() {
            add(0, RIGS + 1, serial);
        }
        let mut a = Album::open(m, 0, 2);
        assert_eq!(a.preview(m), (1, Some(21)));
        a.nav(Home);
        a.nav(PageDown);
        assert_eq!(a.preview(m), (1, Some(10)));
        assert_eq!(a.hit(64., TOP + STEP * 2. + 1.), Some(Enter));
        assert_eq!(a.preview(m), (1, Some(12)));
        assert!(matches!(a.nav(Enter), Choice::Select(11)));
        a.nav(ArrowLeft);
        assert_eq!(a.preview(m), (0, Some(1)));
        assert_eq!(a.hit(163., 88.), None);
        assert_eq!(a.hit(430., 88.), Some(ArrowRight));
        assert!(matches!(a.nav(Escape), Choice::Cancel));
        let mut empty = Album::open(m, 1, 0);
        empty.nav(ArrowRight);
        assert_eq!(empty.preview(m), (0, None));
        assert!(matches!(empty.nav(Enter), Choice::Browse));
    }
}
