//! Zombies shop and amulet rules used by both hosts.
use super::*;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(super) enum Offer {
    Door(usize),
    Station(usize),
    Wall(usize),
    Sight(usize),
    Upgrade(usize),
}

fn sight_cost(w: &Weapon) -> i32 {
    500 + ((w.price + 199) / 200) * 50
}

pub(super) fn channel_amulet(hp: &mut f64, energy: &mut f64, left: &mut f64, dt: f64) -> f64 {
    let slice = (*left).min(dt).min(*energy / 18.);
    let restored = (slice * 48. / 3.25).min(100. - *hp);
    *hp += restored;
    *energy = (*energy - slice * 18.).max(0.);
    tick(left, dt);
    if *hp >= 100. || *energy <= 0. {
        *left = 0.;
    }
    restored
}

impl Match<'_> {
    // The caller resolves a reachable interaction. Only this code may charge it.
    pub(super) fn checkout(&mut self, seat: usize, offer: Offer) -> bool {
        let human = seat < self.players.len();
        let p = if human {
            &mut self.players[seat]
        } else {
            &mut self.crew_packs[seat - self.players.len()]
        };
        match offer {
            Offer::Station(i) => {
                let s = &self.rules.stations[i];
                if s.room.is_some_and(|r| !self.rooms[r])
                    || p.points < s.cost
                    || self.station_wait[i] > 0.
                {
                    return false;
                }
                let mut prize = None;
                match s.kind.as_str() {
                    "ammo" => {
                        for (j, item) in p.inventory.iter_mut().enumerate().filter(|(_, a)| a.owned)
                        {
                            let w = &self.rules.weapons[j];
                            item.reserve = item.reserve.saturating_add(
                                (w.magazine * 2).max((w.reserve as f64 * 0.35).ceil() as i32),
                            );
                            if j == p.weapon {
                                let fill = (w.magazine - item.clip).min(item.reserve);
                                item.clip += fill;
                                item.reserve -= fill;
                                p.reload = 0.;
                            }
                        }
                    }
                    "power" if !self.power => self.power = true,
                    "perk" if p.quick == 1. => p.quick = s.factor.clamp(0.25, 1.),
                    "box" => {
                        let j = ((roll(&mut self.random) * self.rules.weapons.len() as f64)
                            as usize)
                            .min(self.rules.weapons.len() - 1);
                        let w = &self.rules.weapons[j];
                        prize = Some((w.id.clone(), w.name.clone()));
                        p.inventory[j] = Ammo {
                            owned: true,
                            clip: w.magazine,
                            reserve: w.reserve.max(p.inventory[j].reserve),
                        };
                        p.weapon = j;
                        p.reload = 0.;
                        self.station_wait[i] = 3.;
                    }
                    "trap" if self.power => self.station_wait[i] = 20.,
                    _ => return false,
                }
                p.points -= s.cost;
                p.sound_flags |= 32;
                self.log_action(
                    seat,
                    "station",
                    format!("{}\t{}\t{}", s.kind, s.name, s.cost),
                );
                if let Some((id, name)) = prize {
                    self.log_action(seat, "mystery_weapon", id);
                    if human {
                        self.notice(format!("Mystery box: {name}"));
                    }
                } else if human {
                    self.notice(s.name.clone());
                }
            }
            Offer::Door(index) => {
                let (cost, name, room) = &self.rules.doors[index];
                if self.doors_open[index] {
                    return false;
                }
                if p.points < *cost {
                    if human {
                        self.notice(format!("Need {cost} points"));
                    }
                    return false;
                }
                p.points -= cost;
                self.doors_open[index] = true;
                self.rooms[*room] = true;
                self.grid.set_door_open(index, true);
                self.crew_routes.clear();
                self.routes.clear();
                self.path_sources.clear();
                self.path_timer = 0.;
                p.sound_flags |= 8;
                self.log_action(seat, "door_opened", format!("{name}\t{cost}"));
                self.notice(format!("{name} opened"));
            }
            Offer::Wall(index) => {
                let w = &self.rules.weapons[index];
                let item = &mut p.inventory[index];
                let (action, cost) = if item.owned {
                    ("wall_ammo", w.ammo_price)
                } else {
                    ("wall_buy", w.price)
                };
                if p.points < cost {
                    if human {
                        self.notice(format!("Need {cost} points"));
                    }
                    return false;
                }
                if item.owned && item.reserve >= w.reserve.max(w.magazine * 3) {
                    return false;
                }
                p.points -= cost;
                if !item.owned {
                    item.clip = w.magazine;
                    p.buys += 1;
                }
                item.owned = true;
                item.reserve = w.reserve.max(w.magazine * 3);
                p.weapon = index;
                p.reload = 0.;
                p.sound_flags |= 8;
                self.log_action(seat, action, format!("{}\t{cost}", w.id));
            }
            Offer::Upgrade(target) => {
                if !p.inventory[target].owned || p.upgrades[target] >= 10 {
                    return false;
                }
                let cost = upgrade_cost(&self.rules.weapons[target], p.upgrades[target] + 1);
                if p.points >= cost {
                    p.points -= cost;
                    p.upgrades[target] += 1;
                    p.upgrade_notice = Some((target, p.upgrades[target], self.seconds + 2.6));
                    p.sound_flags |= 32;
                    let detail = format!(
                        "{}\t{}\t{cost}",
                        self.rules.weapons[target].id, p.upgrades[target]
                    );
                    self.log_action(seat, "weapon_upgrade", detail);
                } else {
                    if human {
                        self.notice(format!("Need {cost} points"));
                    }
                    return false;
                }
            }
            Offer::Sight(i) => {
                let cost = sight_cost(&self.rules.weapons[i]);
                if can_mount_red_dot(&self.rules.weapons[i].id)
                    && p.inventory[i].owned
                    && !p.dots[i]
                    && p.points >= cost
                {
                    p.points -= cost;
                    p.dots[i] = true;
                    self.log_action(
                        seat,
                        "optic_purchase",
                        format!("{}\t{cost}", self.rules.weapons[i].id),
                    );
                    if human {
                        self.notice("Red dot fitted".into());
                    }
                } else {
                    return false;
                }
            }
        }
        true
    }

    pub(super) fn crew_field(&self, to: [f64; 2]) -> Vec<u16> {
        let mut blocked = vec![false; self.scene.cells.len()];
        let mut mark = |pos: [f64; 2], r: f64, station: bool| {
            for y in (pos[1] - r).floor() as i32..=(pos[1] + r).ceil() as i32 {
                for x in (pos[0] - r).floor() as i32..=(pos[0] + r).ceil() as i32 {
                    if self.grid.tile_at(x, y) != 0 {
                        continue;
                    }
                    let center = [x as f64 + 0.5, y as f64 + 0.5];
                    if if station {
                        self.ammo_case_entry(center, [0.; 2], 0.22) < 1.
                    } else {
                        distance(pos, center) < r
                    } {
                        blocked[y as usize * self.scene.width + x as usize] = true;
                    }
                }
            }
        };
        for (i, p) in self.rules.props.iter().enumerate() {
            let r = self.prop_radius(i);
            if r > 0. {
                mark(p.xy, r + 0.22, false);
            }
        }
        if let Some(s) = self.rules.stations.iter().find(|s| s.kind == "ammo") {
            let [_, w, l, _] = self.rules.ammo_case;
            mark(s.xy, w.max(l) + 0.5, true);
        }
        build_field_avoiding(&self.grid, self.scene, to, &blocked)
    }

    pub(super) fn crew_kill(&mut self, index: usize, victim: usize, firearm: bool) {
        let class = &self.rules.enemies[self.enemies[victim].class];
        let e = &mut self.enemies[index];
        e.career_elimination(firearm.then_some(false));
        e.record[0] += 1;
        e.record[2] += class.score;
        e.record[3] += class.points;
        self.log_action(
            self.players.len() + index,
            "kill",
            format!("Enemy({victim})"),
        );
    }

    pub(super) fn crew_healing(&mut self, index: usize, dt: f64, rescuing: bool) -> bool {
        if self.mode == Mode::Deathmatch || self.scene.facades.is_empty() {
            return false;
        }
        let slot = self.players.len() + index;
        let e = &self.enemies[index];
        let pack = &self.crew_packs[index];
        let start = pack.heal <= 0.
            && !rescuing
            && e.hp > 0.
            && e.hp < 65.
            && pack.energy >= 18.
            && e.wait <= 0.
            && e.regen_wait <= 3.
            && e.memory <= 0.
            && e.attack <= 0.
            && !self.enemies.iter().any(|z| {
                !z.crew && z.hp > 0. && distance(e.xy, z.xy) < 8. && self.crew_sees(index, z.xy)
            });
        let pack = &mut self.crew_packs[index];
        if start {
            pack.heal = 3.25;
            pack.hold_buy = None;
            self.totals[slot].heals += 1;
            append_match_action(
                &mut self.actions,
                self.seconds,
                slot,
                "heal_started",
                "amulet".into(),
            );
        }
        if pack.heal <= 0. {
            pack.energy = (pack.energy + 8.5 * dt).min(pack.energy_max);
            return false;
        }
        let e = &mut self.enemies[index];
        self.totals[slot].restored +=
            channel_amulet(&mut e.hp, &mut pack.energy, &mut pack.heal, dt);
        true
    }

    fn crew_door_in_reach(&self, xy: [f64; 2], i: usize) -> bool {
        let d = &self.scene.doors[i];
        let x = d.x as f64;
        let y = d.y as f64;
        let dx = x + d.width as f64 * 0.5 - xy[0];
        let dy = y + d.height as f64 * 0.5 - xy[1];
        let len = dx.hypot(dy);
        if len >= 1.9 || len <= 0. || self.closest_door(xy) != Some(i) {
            return false;
        }
        let dir = [dx / len, dy / len];
        let Some(h) = self.grid.cast_wall(xy, dir) else {
            return false;
        };
        let [a, b] = h.cell;
        let t = (h.distance - 0.06).max(0.);
        (x..x + d.width as f64).contains(&(a as f64))
            && (y..y + d.height as f64).contains(&(b as f64))
            && self.crew_segment(xy, [xy[0] + dir[0] * t, xy[1] + dir[1] * t], false)
    }

    fn crew_in_reach(&self, xy: [f64; 2], offer: Offer) -> bool {
        match offer {
            Offer::Door(i) => self.crew_door_in_reach(xy, i),
            Offer::Station(i) => {
                self.station_near(xy) == Some(i)
                    && self.closest_door(xy).is_none()
                    && self.repair_near(xy).is_none()
            }
            Offer::Wall(id) | Offer::Upgrade(id) | Offer::Sight(id) => {
                self.rules.wall_buys.iter().any(|&(pos, w)| {
                    w == id && distance(xy, pos) < 1.45 && self.crew_segment(xy, pos, false)
                }) && self.rules.panels.iter().any(|(v, w)| {
                    if *w != id {
                        return false;
                    }
                    let mid = [(v[0][0] + v[2][0]) * 0.5, (v[0][1] + v[2][1]) * 0.5];
                    (mid[0] - xy[0]) * (v[1][1] - v[0][1]) > (mid[1] - xy[1]) * (v[1][0] - v[0][0])
                        && clear(&self.grid, xy, mid)
                })
            }
        }
    }

    // Reports and gunfire are short-lived leads, not live enemy positions.
    pub(super) fn crew_contact(&mut self, index: usize) -> Option<[f64; 2]> {
        let e = &self.enemies[index];
        let xy = e.xy;
        if let Some((at, until)) = e.mind.estimate
            && until > self.seconds
            && distance(xy, at) > 1.
        {
            return Some(at);
        }
        let report = self
            .enemies
            .iter()
            .take(self.crew_packs.len())
            .enumerate()
            .filter(|(j, p)| {
                *j != index
                    && p.hp > 0.
                    && p.memory > 0.75
                    && (3.0..19.).contains(&distance(xy, p.last_seen))
            })
            .min_by(|(_, a), (_, b)| {
                distance(xy, a.last_seen).total_cmp(&distance(xy, b.last_seen))
            })
            .map(|(_, p)| p.last_seen);
        let sound = self
            .cues
            .iter()
            .rev()
            .take_while(|s| s.serial > e.mind.heard)
            .find(|s| {
                s.until > self.seconds
                    && s.source != Target::Enemy(index)
                    && (4.0..16.).contains(&distance(xy, s.xy))
            })
            .map(|s| [s.xy[0].floor() + 0.5, s.xy[1].floor() + 0.5]);
        let mind = &mut self.enemies[index].mind;
        mind.heard = self.shot_serial;
        mind.estimate = None;
        let at = report.or(sound)?;
        // One relief runner per contact; a second teammate keeps another lane.
        if self
            .enemies
            .iter()
            .enumerate()
            .take(self.crew_packs.len())
            .any(|(j, b)| {
                j != index
                    && b.hp > 0.
                    && b.mind
                        .estimate
                        .is_some_and(|(p, t)| t > self.seconds && distance(p, at) < 3.)
            })
        {
            return None;
        }
        let (steps, _) = self.crew_route(xy, at)?;
        if steps > 22. {
            return None;
        }
        let mind = &mut self.enemies[index].mind;
        mind.estimate = Some((at, self.seconds + if report.is_some() { 3.6 } else { 2.4 }));
        mind.sweep = None;
        mind.supply_goal = None;
        Some(at)
    }

    // Sweep reachable sectors instead of repeating short walks inside one room.
    // Candidates depend only on the map, known entrances and squad assignments.
    pub(super) fn crew_sweep(&mut self, index: usize) -> Option<[f64; 2]> {
        let e = &self.enemies[index];
        let xy = e.xy;
        if e.clip + e.reserve == 0 {
            return None;
        }
        if let Some((at, until)) = e.mind.sweep
            && self.seconds < until
            && distance(at, xy) > 0.7
        {
            return Some(at);
        }
        if self.seconds < e.mind.sweep_check {
            return None;
        }
        let depth = self.crew_field(xy);
        let here = self.scene.cells[xy[1] as usize * self.scene.width + xy[0] as usize].room;
        let mut best = None;
        let mut high = f64::NEG_INFINITY;
        let mut consider = |at: [f64; 2], bonus: f64| {
            if self.grid.tile_at(at[0] as i32, at[1] as i32) != 0 {
                return;
            }
            let k = at[1] as usize * self.scene.width + at[0] as usize;
            let steps = depth[k];
            if !(4..=28).contains(&steps) {
                return;
            }
            let room = self.scene.cells[k].room;
            if !self.rooms[room] {
                return;
            }
            let recent = e
                .mind
                .searched
                .iter()
                .flatten()
                .any(|&old| distance(old, at) < 5.);
            let busy = self
                .enemies
                .iter()
                .enumerate()
                .take(self.crew_packs.len())
                .any(|(j, b)| {
                    j != index
                        && b.hp > 0.
                        && (distance(at, b.xy) < 3.
                            || b.mind
                                .sweep
                                .is_some_and(|(p, end)| end > self.seconds && distance(at, p) < 5.))
                });
            let preferred = 10. + index as f64 * 3.;
            let score = bonus - (steps as f64 - preferred).abs() * 0.55
                + if room != here { 6. } else { 0. }
                - if recent { 12. } else { 0. }
                - if busy { 16. } else { 0. };
            if score > high && self.spawn_clear(at) {
                high = score;
                best = Some((at, self.seconds + 2.4 + steps as f64 * 0.66));
            }
        };
        for (i, b) in self.rules.breaches.iter().enumerate() {
            if self.rooms[b.room] && self.breach_hp[i] < b.max {
                consider(b.xy, 3.);
            }
        }
        // A sparse deterministic lattice covers rooms without a breach.
        for y in (1 + index % 3..self.scene.height).step_by(4) {
            for x in (1 + (index * 2) % 3..self.scene.width).step_by(4) {
                let steps = depth[y * self.scene.width + x];
                if (4..=28).contains(&steps) {
                    consider([x as f64 + 0.5, y as f64 + 0.5], 0.);
                }
            }
        }
        let mind = &mut self.enemies[index].mind;
        mind.sweep_check = self.seconds + 1.1;
        mind.sweep = best;
        if let Some((at, _)) = best {
            mind.searched.rotate_right(1);
            mind.searched[0] = Some(at);
        }
        best.map(|p| p.0)
    }

    // The active clip lives on the actor. Never read an old copy of it back
    // from the pack, even if a box or a wall sold that weapon twice.
    pub(super) fn crew_backup(&mut self, index: usize) {
        let e = &mut self.enemies[index];
        let pack = &mut self.crew_packs[index];
        let next = pack
            .inventory
            .iter()
            .enumerate()
            .filter(|(id, a)| *id != e.weapon && a.owned && (a.clip > 0 || a.reserve > 0))
            .max_by(|(i, a), (j, b)| {
                (a.clip > 0).cmp(&(b.clip > 0)).then_with(|| {
                    crew_output(&self.rules.weapons[*i], pack.upgrades[*i])
                        .total_cmp(&crew_output(&self.rules.weapons[*j], pack.upgrades[*j]))
                })
            })
            .map(|(id, _)| id);
        let Some(id) = next else {
            return;
        };
        pack.inventory[e.weapon] = Ammo {
            owned: true,
            clip: e.clip,
            reserve: e.reserve,
        };
        pack.upgrades[e.weapon] = e.mind.upgrade;
        pack.hold_buy = None;
        pack.weapon = id;
        e.weapon = id;
        e.clip = pack.inventory[id].clip;
        e.reserve = pack.inventory[id].reserve;
        e.mind.upgrade = pack.upgrades[id];
        e.mind.supply_goal = None;
        e.wait = 0.25;
        append_match_action(
            &mut self.actions,
            self.seconds,
            self.players.len() + index,
            "weapon_switched",
            self.rules.weapons[id].id.clone(),
        );
    }

    // Compute at most one reachability field for the entire shopping decision.
    fn crew_choice(&self, index: usize) -> Option<(Offer, [f64; 2])> {
        let e = &self.enemies[index];
        let xy = e.xy;
        let pack = &self.crew_packs[index];
        let cash = e.record[3];
        let gun = &self.rules.weapons[e.weapon];
        let low = e.reserve < gun.magazine;
        let dry = e.clip + e.reserve == 0;
        let spending = self.seconds >= e.mind.next_shop;
        let on_wall = self.rules.wall_buys.iter().any(|&(_, w)| w == e.weapon);
        let reserve = if low { gun.ammo_price } else { 0 };
        let equipped = crew_output(gun, e.mind.upgrade);
        let mut best = None;
        let mut score = f64::INFINITY;
        let mut field = None;
        let mut consider = |offer: Offer, pos: [f64; 2], bias: f64| {
            let near = distance(pos, xy);
            if near > 26. || near + bias - 2. >= score {
                return;
            }
            if near < 1.9 && self.crew_in_reach(xy, offer) {
                if bias < score {
                    best = Some((offer, xy));
                    score = bias;
                }
                return;
            }
            // Approach the edge of a solid station or door, never its center.
            let [x, y] = pos.map(|v| v.floor() as i32);
            for a in x - 2..=x + 2 {
                for b in y - 2..=y + 2 {
                    let at = [a as f64 + 0.5, b as f64 + 0.5];
                    if distance(at, pos) >= 1.9 || self.grid.tile_at(a, b) != 0 {
                        continue;
                    }
                    let depth = field.get_or_insert_with(|| self.crew_field(xy));
                    let steps = depth[b as usize * self.scene.width + a as usize];
                    if steps > 25
                        || steps as f64 + bias >= score
                        || !self.crew_in_reach(at, offer)
                        || !self.crew_segment(at, at, true)
                    {
                        continue;
                    }
                    score = steps as f64 + bias;
                    best = Some((offer, at));
                }
            }
        };
        if !low && spending && self.seconds >= e.mind.next_door {
            for (i, d) in self.scene.doors.iter().enumerate() {
                if self.doors_open[i] || self.rules.doors[i].0 > cash {
                    continue;
                }
                let pos = [
                    d.x as f64 + d.width as f64 * 0.5,
                    d.y as f64 + d.height as f64 * 0.5,
                ];
                consider(Offer::Door(i), pos, if self.wave > 1 { 0.5 } else { 4. });
            }
        }
        for (i, s) in self.rules.stations.iter().enumerate() {
            if !self.station_room_open(s.room) || self.station_wait[i] > 0. || cash < s.cost {
                continue;
            }
            let bias = match s.kind.as_str() {
                "power" if !self.power && spending => 1.,
                "ammo" if low => -12.,
                "perk" if pack.quick == 1. && !low && spending => 1.,
                "box"
                    if dry
                        || spending
                            && self.seconds >= e.mind.next_box
                            && cash >= s.cost + reserve
                            && e.mind.upgrade == 0
                            && (gun.sidearm
                                || !on_wall
                                || self.wave >= 3
                                    && cash >= s.cost + gun.ammo_price * 2
                                    && e.courage > 0.45) =>
                {
                    if dry {
                        -7.
                    } else {
                        3.
                    }
                }
                "trap" if self.power && !dry && self.crew_trap_threat(index, i) => -8.,
                _ => continue,
            };
            consider(Offer::Station(i), s.xy, bias);
        }
        for &(pos, id) in &self.rules.wall_buys {
            let w = &self.rules.weapons[id];
            if id == e.weapon {
                if low && cash >= w.ammo_price {
                    consider(Offer::Wall(id), pos, -14.);
                } else if !low && spending {
                    let lv = e.mind.upgrade;
                    let dot = can_mount_red_dot(&w.id)
                        && !pack.dots[id]
                        && cash >= sight_cost(w) + w.ammo_price;
                    if lv < 10 && cash >= upgrade_cost(w, lv + 1) + w.ammo_price {
                        consider(Offer::Upgrade(id), pos, if lv == 0 { 0. } else { 5. });
                    }
                    if dot {
                        consider(Offer::Sight(id), pos, if lv > 0 { 2. } else { 6. });
                    }
                }
            } else if !pack.inventory[id].owned
                && cash >= w.price
                && (dry
                    || spending
                        && !w.sidearm
                        && cash >= w.price + reserve
                        && (gun.sidearm || crew_output(w, 0) > equipped * 1.25 || !on_wall && low))
            {
                consider(Offer::Wall(id), pos, if dry { -5. } else { 4. });
            }
        }
        best
    }

    fn crew_trap_threat(&self, index: usize, i: usize) -> bool {
        let e = &self.enemies[index];
        let room = self.rules.stations[i].room;
        self.enemies.iter().any(|z| {
            !z.crew
                && z.hp > 0.
                && distance(z.xy, e.xy) < 9.
                && Some(
                    self.scene.cells[z.xy[1] as usize * self.scene.width + z.xy[0] as usize].room,
                ) == room
                && self.crew_sees(index, z.xy)
        })
    }

    pub(super) fn crew_combat_trap(&mut self, index: usize) {
        let e = &self.enemies[index];
        if !self.power || self.seconds < e.mind.supply_check || e.wait > 0. {
            return;
        }
        self.enemies[index].mind.supply_check = self.seconds + 0.55;
        if let Some(i) = self.station_near(self.enemies[index].xy)
            && self.rules.stations[i].kind == "trap"
            && self.station_wait[i] <= 0.
            && self.crew_trap_threat(index, i)
        {
            self.crew_use(index, Offer::Station(i));
        }
    }

    pub(super) fn crew_shop(&mut self, index: usize) -> bool {
        let pack = &mut self.crew_packs[index];
        let e = &self.enemies[index];
        if e.wait > 0. {
            pack.hold_buy = None;
            return false;
        }
        if let Some((id, _)) = pack.hold_buy {
            if self.crew_use(index, Offer::Upgrade(id)) {
                return true;
            }
            self.crew_packs[index].hold_buy = None;
        }
        let Some((offer, at)) = self.crew_choice(index) else {
            return false;
        };
        if at != self.enemies[index].xy {
            self.enemies[index].mind.supply_goal = Some(at);
            return false;
        }
        self.crew_use(index, offer)
    }

    pub(super) fn crew_use(&mut self, index: usize, offer: Offer) -> bool {
        let e = &self.enemies[index];
        if !e.crew || e.hp <= 0. || e.wait > 0. || !self.crew_in_reach(e.xy, offer) {
            return false;
        }
        let pack = &mut self.crew_packs[index];
        if pack.heal > 0. {
            return false;
        }
        pack.xy = e.xy;
        pack.weapon = e.weapon;
        pack.points = e.record[3];
        pack.inventory[e.weapon] = Ammo {
            owned: true,
            clip: e.clip,
            reserve: e.reserve,
        };
        pack.upgrades[e.weapon] = e.mind.upgrade;
        if let Offer::Wall(id) | Offer::Sight(id) | Offer::Upgrade(id) = offer {
            let Some((v, _)) = self.rules.panels.iter().find(|(_, w)| *w == id) else {
                return false;
            };
            pack.yaw =
                ((v[0][1] + v[2][1]) * 0.5 - e.xy[1]).atan2((v[0][0] + v[2][0]) * 0.5 - e.xy[0]);
            if self.facing_panel(&self.crew_packs[index]) != Some(id) {
                return false;
            }
            let pack = &mut self.crew_packs[index];
            self.enemies[index].yaw = pack.yaw;
            if let Offer::Upgrade(id) = offer {
                let w = &self.rules.weapons[id];
                if !pack.inventory[id].owned
                    || pack.upgrades[id] >= 10
                    || pack.points < upgrade_cost(w, pack.upgrades[id] + 1)
                {
                    return false;
                }
                let (_, start) = *pack.hold_buy.get_or_insert((id, self.seconds));
                if self.seconds - start < 2. {
                    return true;
                }
            }
        }
        self.crew_packs[index].hold_buy = None;
        self.crew_packs[index].sound_flags = 0;
        if !self.checkout(self.players.len() + index, offer) {
            return false;
        }
        let e = &mut self.enemies[index];
        let pack = &self.crew_packs[index];
        e.record[3] = pack.points;
        e.weapon = pack.weapon;
        if !self.rules.weapons[e.weapon].sidearm {
            e.primary = e.weapon;
        }
        let item = &pack.inventory[e.weapon];
        e.clip = item.clip;
        e.reserve = item.reserve;
        e.mind.upgrade = pack.upgrades[e.weapon];
        if matches!(offer, Offer::Door(_)) {
            e.mind.next_door = self.seconds + 24.;
        }
        // Give the squad time to clear a lane before another optional detour.
        e.mind.next_shop = self.seconds + 5. + 4. * e.patience;
        e.mind.sweep = None;
        if let Offer::Station(i) = offer
            && self.rules.stations[i].kind == "box"
        {
            e.mind.next_box = self.seconds + 45.;
        }
        e.mind.supply_goal = None;
        e.mind.supply_check = self.seconds + 1.2;
        true
    }
}

fn crew_output(w: &Weapon, upgrade: u8) -> f64 {
    let cycle = w.fire_rate + w.reload / w.magazine.max(1) as f64;
    w.damage * (w.pellets as f64).sqrt() * (1. + 0.085 * upgrade as f64) / cycle.max(0.05)
}

#[cfg(test)]
mod tests {
    use super::*;

    fn maps(mut run: impl FnMut(&str, &mut Match<'_>)) {
        let root = std::env::var("DHLITE_MOBILE_DATA").unwrap();
        for map in ["bunker", "colditz"] {
            for (mode, split) in [(Mode::Survival, false), (Mode::Competitive, true)] {
                let c =
                    crate::content::Content::load(std::path::Path::new(&root), map, mode).unwrap();
                let mut g = Match::seeded(&c.scene, &c.rules, mode, split, 2, 0, 42, false);
                for e in &mut g.enemies {
                    e.wait = 0.;
                }
                run(map, &mut g);
            }
        }
    }

    fn approach(g: &Match<'_>, offer: Offer, at: [f64; 2]) -> Option<[f64; 2]> {
        let field = g.crew_field(g.enemies[0].xy);
        for dy in -8..=8 {
            for dx in -8..=8 {
                let p = [at[0] + dx as f64 * 0.2, at[1] + dy as f64 * 0.2];
                if g.crew_segment(p, p, true)
                    && !g.grid.blocks_radius(p, 0.23)
                    && g.crew_in_reach(p, offer)
                    && (!matches!(offer, Offer::Door(_))
                        || field[p[1] as usize * g.scene.width + p[0] as usize] != u16::MAX)
                {
                    return Some(p);
                }
            }
        }
        None
    }

    #[test]
    #[ignore = "requires exported maps"]
    fn crew_recovers_after_overlap_without_warping() {
        maps(|map, g| {
            let xy = g.enemies[0].xy;
            g.enemies[1].xy = xy;
            g.seconds = 4.;
            g.enemies[0].mind.crew_anchor = Some((xy, 1.));
            let mut previous = xy;
            for _ in 0..45 {
                g.update_opponent(0, 1. / 60.);
                g.seconds += 1. / 60.;
                let next = g.enemies[0].xy;
                assert!(
                    distance(previous, next) <= 2.35 / 60. + 1e-6,
                    "{map}: speed"
                );
                assert!(g.crew_segment(previous, next, true), "{map}: cover");
                previous = next;
            }
            assert!(
                distance(xy, previous) > 0.6,
                "{map}: still pinned at {xy:?}"
            );
        });
    }

    #[test]
    #[ignore = "requires exported maps"]
    fn zombie_search_investigates_stale_reports_then_divides_reachable_sectors() {
        maps(|map, g| {
            for i in 0..g.doors_open.len() {
                g.grid.set_door_open(i, true);
                g.doors_open[i] = true;
            }
            g.rooms.fill(true);
            let a = g.crew_sweep(0).expect("sweep sector");
            let b = g.crew_sweep(1).expect("independent sector");
            assert!(distance(a, b) > 3., "{map} searches {a:?} {b:?}");
            let origin = g.enemies[0].xy;
            assert!(g.crew_route(origin, a).is_some());
            assert_eq!(g.crew_sweep(0), Some(a));
            // The preferred patrol sector can be farther away than either
            // sensory radius. Use a reachable, audible cell for the contact.
            let source = g
                .crew_field(origin)
                .iter()
                .enumerate()
                .find_map(|(i, &steps)| {
                    let at = [
                        (i % g.scene.width) as f64 + 0.5,
                        (i / g.scene.width) as f64 + 0.5,
                    ];
                    ((6..=12).contains(&steps)
                        && (5.0..11.).contains(&distance(origin, at))
                        && g.spawn_clear(at))
                    .then_some(at)
                })
                .expect("reachable sound source");
            g.enemies[1].memory = 1.3;
            g.enemies[1].last_seen = source;
            assert_eq!(g.crew_contact(0), Some(source));
            g.enemies[1].last_seen = b;
            g.enemies[1].memory = 0.;
            g.seconds += 1.;
            assert_eq!(g.crew_contact(0), Some(source));
            g.seconds += 4.;
            assert!(g.crew_contact(0).is_none());
            record_shot(
                &mut g.cues,
                &mut g.shot_serial,
                g.seconds,
                Target::Player(0),
                [source[0] + 0.09, source[1]],
            );
            assert_eq!(g.crew_contact(0), Some(source));
            g.seconds += 3.;
            assert!(g.crew_contact(0).is_none());
            record_shot(
                &mut g.cues,
                &mut g.shot_serial,
                g.seconds,
                Target::Player(0),
                [origin[0] + 16.25, origin[1]],
            );
            assert!(g.crew_contact(0).is_none(), "{map}: out of earshot");
            assert_ne!(g.crew_sweep(0), Some(a));
        });
    }

    #[test]
    #[ignore = "requires exported maps"]
    fn zombie_spectators_cycle_without_borrowing_rewards_or_input() {
        maps(|_, g| {
            let n = g.players.len();
            g.players[0].hp = 0.;
            g.players[0].points = 173;
            g.players[0].score = 200;
            g.players[0].xp_notice = (91, 1.);
            g.enemies[0].record = [6, 1, 987, 414];
            g.enemies[0].hp = 71.;
            g.enemies[0].mind.armor = 85.;
            g.enemies[0].clip = 3;
            g.enemies[0].reserve = 37;
            g.enemies[0].mind.upgrade = 2;
            let button = |game: &mut Match<'_>, buttons| {
                game.control(
                    0,
                    Input {
                        buttons,
                        ..Input::default()
                    },
                    1. / 60.,
                )
            };
            if n == 2 {
                g.players[1].points = 896;
                assert_eq!(g.observer(0), Some(1));
                assert_eq!(crate::match_report::display_status(g, 0).unwrap()[5], 896);
                button(g, FIRE);
                button(g, FIRE);
                button(g, 0);
            }
            assert_eq!(g.observer(0), Some(n));
            let hud = crate::match_report::display_status(g, 0).unwrap();
            assert_eq!(&hud[0..3], &[71, 3, 37]);
            assert_eq!(&hud[4..8], &[987, 414, 6, 1]);
            assert_eq!([hud[23], hud[29], hud[33]], [200, 85, 0]);
            let mine = crate::match_report::status(g, 0).unwrap();
            assert_eq!([mine[0], mine[4], mine[5]], [0, 200, 173]);
            button(g, FIRE);
            assert_eq!(g.observer(0), Some(n + 1));
            button(g, 0);
            button(g, USE);
            assert_eq!(g.observer(0), Some(n));
            if n == 2 {
                g.players[1].hp = 0.;
                g.control(
                    1,
                    Input {
                        buttons: FIRE,
                        ..Input::default()
                    },
                    1. / 60.,
                );
                assert_eq!(g.observer(1), Some(n + 1));
                assert_eq!(g.observer(0), Some(n));
            }
            g.enemies[0].hp = 0.;
            assert_eq!(g.observer(0), Some(n + 1));
            g.players[0].hp = 45.;
            g.update_listeners(0.05);
            assert_eq!(g.observer(0), None);
            assert_eq!(crate::match_report::display_status(g, 0).unwrap()[5], 173);
            assert_eq!(g.enemies[0].clip, 3);
        });
    }

    #[test]
    #[ignore = "requires exported maps"]
    fn bots_share_amulet_rules_with_players_but_only_at_colditz() {
        maps(|map, g| {
            let slot = g.players.len();
            g.players[0].hp = 43.;
            g.enemies[0].hp = 43.;
            let rounds = g.enemies[0].clip;
            for frame in 0..65 {
                g.seconds += 0.05;
                g.control(
                    0,
                    Input {
                        buttons: if frame == 0 { HEAL } else { 0 },
                        ..Input::default()
                    },
                    0.05,
                );
                g.update_opponent(0, 0.05);
                assert_eq!(g.players[0].hp, g.enemies[0].hp);
                assert_eq!(g.players[0].energy, g.crew_packs[0].energy);
            }
            let castle = map == "colditz";
            assert_eq!(g.enemies[0].clip, rounds);
            assert_eq!(g.combat_totals(slot)[4], i32::from(castle));
            assert_eq!(g.combat_totals(slot)[5], if castle { 4800 } else { 0 });
            assert_eq!(
                g.actions
                    .iter()
                    .filter(|a| a.seat == slot && a.kind == "heal_started")
                    .count(),
                usize::from(castle)
            );
            assert!((g.enemies[0].hp - if castle { 91. } else { 43. }).abs() < 1e-6);
            g.enemies[0].hp = 34.;
            g.crew_packs[0].heal = 0.;
            g.crew_packs[0].energy = 0.;
            assert!(!g.crew_healing(0, 0.05, false));
            g.crew_packs[0].energy = 100.;
            assert!(!g.crew_healing(0, 0.05, true));
            g.enemies[0].regen_wait = 4.;
            assert!(!g.crew_healing(0, 0.05, false));
        });
    }

    #[test]
    #[ignore = "requires exported maps"]
    fn zombies_crew_choose_reachable_door_and_pay_only_once() {
        maps(|map, g| {
            let slot = g.players.len();
            let (i, at) = g
                .scene
                .doors
                .iter()
                .enumerate()
                .find_map(|(i, d)| {
                    let center = [
                        d.x as f64 + d.width as f64 / 2.,
                        d.y as f64 + d.height as f64 / 2.,
                    ];
                    approach(g, Offer::Door(i), center).map(|p| (i, p))
                })
                .unwrap_or_else(|| panic!("{map}: no reachable door"));
            let (cost, _, room) = g.rules.doors[i];
            g.enemies[0].record[3] = cost - 1;
            g.enemies[0].xy = at;
            assert!(!g.crew_use(0, Offer::Door(i)));
            assert!(!g.doors_open[i]);
            g.enemies[0].record[3] = cost;
            g.wave = 2;
            let (offer, goal) = g.crew_choice(0).expect("affordable door");
            assert_eq!((offer, goal), (Offer::Door(i), at), "{map}");
            g.crew_plan(0);
            assert!(g.doors_open[i] && g.rooms[room]);
            let d = &g.scene.doors[i];
            assert_eq!(g.grid.tile_at(d.x as i32, d.y as i32), 0);
            assert_eq!(g.enemies[0].record, [0, 0, 0, 0]);
            g.enemies[1].xy = at;
            g.enemies[1].record[3] = cost;
            assert!(!g.crew_use(1, Offer::Door(i)));
            assert_eq!(g.enemies[1].record[3], cost);
            assert!(g.players.iter().all(|p| p.points == 500));
            assert_eq!(
                g.actions
                    .iter()
                    .filter(|a| a.kind == "door_opened" && a.seat == slot)
                    .count(),
                1
            );
        });
    }

    #[test]
    #[ignore = "requires exported maps"]
    fn zombies_crew_stations_use_shared_power_cooldowns_and_inventory() {
        maps(|map, g| {
            let seat = g.players.len();
            let rules = g.rules;
            g.rooms.fill(true);
            for i in 0..g.doors_open.len() {
                g.grid.set_door_open(i, true);
                g.doors_open[i] = true;
            }
            let mut cash = 20000;
            g.enemies[0].record[3] = cash;
            for kind in ["power", "ammo", "perk", "trap", "box"] {
                let (i, s) = rules
                    .stations
                    .iter()
                    .enumerate()
                    .find(|(_, s)| s.kind == kind)
                    .unwrap();
                let offer = Offer::Station(i);
                let at = approach(g, offer, s.xy).unwrap_or_else(|| panic!("{map}: {kind}"));
                g.enemies[0].xy = at;
                if let Some(r) = s.room {
                    g.rooms[r] = false;
                    assert!(!g.crew_use(0, offer));
                    g.rooms[r] = true;
                }
                if kind == "ammo" {
                    g.enemies[0].clip = 0;
                    g.enemies[0].reserve = 0;
                }
                if kind == "trap" {
                    g.power = false;
                    assert!(!g.crew_use(0, offer));
                    g.power = true;
                }
                assert!(g.crew_use(0, offer), "{map}: {kind}");
                cash -= s.cost;
                assert_eq!(g.enemies[0].record[3], cash);
                assert!(
                    g.actions.iter().any(|a| a.seat == seat
                        && a.kind == "station"
                        && a.detail.starts_with(kind))
                );
                match kind {
                    "power" => assert!(g.power),
                    "ammo" => assert_eq!(
                        g.enemies[0].clip,
                        rules.weapons[g.enemies[0].weapon].magazine
                    ),
                    "perk" => assert_eq!(g.crew_packs[0].quick, s.factor),
                    "trap" => assert!(g.trap_running(i)),
                    "box" => assert!(g.actions.iter().any(|a| a.seat == seat
                        && a.kind == "mystery_weapon"
                        && a.detail == rules.weapons[g.enemies[0].weapon].id)),
                    _ => unreachable!(),
                }
                if kind != "ammo" {
                    assert!(!g.crew_use(0, offer));
                }
                assert_eq!(g.enemies[0].record[3], cash);
            }
            assert!(
                g.players
                    .iter()
                    .all(|p| p.points == 500 && !p.quick_reload_active())
            );
            assert_eq!(g.crew_packs[1].quick, 1.);
            assert_eq!(g.enemies[1].record[3], 500);
        });
    }

    #[test]
    #[ignore = "requires exported maps"]
    fn crew_defends_when_dry_without_free_rounds_or_gun_xp() {
        maps(|map, g| {
            g.deploy_bot(0, 2, 0, [0; 4], [0; WEAPON_CAP]);
            g.wave_spawn();
            let victim = g.crew_packs.len();
            let at = g.enemies[0].xy;
            let target = (0..16)
                .map(|i| {
                    let a = i as f64 * PI / 8.;
                    [at[0] + a.cos(), at[1] + a.sin()]
                })
                .find(|&pos| g.crew_segment(at, pos, true))
                .unwrap();
            for a in &mut g.crew_packs[0].inventory {
                a.clip = 0;
                a.reserve = 0;
            }
            g.bot_loot = false;
            let e = &mut g.enemies[0];
            e.clip = 0;
            e.reserve = 0;
            e.record[3] = 0;
            e.memory = 1.;
            e.yaw = (target[1] - at[1]).atan2(target[0] - at[0]);
            g.enemies[victim].xy = target;
            g.enemies[victim].hp = 100.;
            let class = &g.rules.enemies[g.enemies[victim].class];
            g.update_opponent(0, 0.);
            assert_eq!(g.enemies[victim].hp, 28., "{map}");
            assert_eq!(g.bot_pose(&g.enemies[0]).pose, Some(3));
            g.update_opponent(0, 0.05);
            assert_eq!(g.enemies[victim].hp, 28., "cooldown");
            assert_eq!(g.enemies[0].wait, KNIFE_RECOVERY - 0.05);
            g.enemies[0].wait = 0.;
            g.enemies[0].xy = at;
            g.enemies[0].yaw = (target[1] - at[1]).atan2(target[0] - at[0]);
            g.update_opponent(0, 0.);
            assert_eq!(g.enemies[victim].hp, 0.);
            assert_eq!(g.enemies[0].record, [1, 0, class.score, class.points]);
            assert_eq!(&g.enemies[0].career_gains()[..WEAPON_CAP], &[0; WEAPON_CAP]);
            assert_eq!(g.actions.iter().filter(|a| a.kind == "melee").count(), 2);
            assert!(!g.actions.iter().any(|a| a.kind == "shot"));
            assert_eq!(g.enemies[0].clip, 0);
            g.bot_loot = true;
            g.loot.clear();
            g.loot.push((at, 9, 8.));
            g.update_opponent(0, 0.01);
            for id in [0, 2] {
                let ammo = &g.crew_packs[0].inventory[id];
                let gun = &g.rules.weapons[id];
                assert_eq!((ammo.clip, ammo.reserve), (gun.magazine, gun.reserve));
            }
            assert_eq!(g.crew_packs[0].inventory[1].clip, 0);
        });
    }

    #[test]
    #[ignore = "requires exported maps"]
    fn crew_uses_loaded_purchases_without_recycling_a_spent_clip() {
        maps(|map, g| {
            g.deploy_bot(0, 2, 0, [0; 4], [0; WEAPON_CAP]);
            assert!(!g.crew_packs[0].inventory[1].owned);
            let pack = &mut g.crew_packs[0];
            pack.inventory[0].clip = 0;
            pack.inventory[0].reserve = 3;
            pack.inventory[3] = Ammo {
                owned: true,
                clip: 2,
                reserve: 0,
            };
            pack.upgrades[3] = 2;
            let e = &mut g.enemies[0];
            e.clip = 0;
            e.reserve = 0;
            e.mind.upgrade = 1;
            e.record[3] = 0;
            g.update_opponent(0, 1. / 60.);
            let e = &mut g.enemies[0];
            assert_eq!(
                (e.weapon, e.clip, e.reserve, e.mind.upgrade),
                (3, 2, 0, 2),
                "{map}"
            );
            assert!(e.wait > 0.);
            e.clip = 0;
            e.wait = 0.;
            g.update_opponent(0, 1. / 60.);
            let e = &mut g.enemies[0];
            assert_eq!((e.weapon, e.clip, e.reserve), (0, 0, 3));
            e.reserve = 0;
            e.wait = 0.;
            g.update_opponent(0, 1. / 60.);
            assert_eq!(g.enemies[0].weapon, 0);
            assert_eq!(
                g.actions
                    .iter()
                    .filter(|a| a.kind == "weapon_switched" && a.seat == g.players.len())
                    .count(),
                2
            );
            for id in [2, 3] {
                let a = &g.crew_packs[0].inventory[id];
                assert_eq!((a.clip, a.reserve), (0, 0));
            }
            g.wave = 2;
            g.begin_wave();
            for id in [0, 2, 3] {
                assert_eq!(
                    g.crew_packs[0].inventory[id].reserve,
                    2 * g.rules.weapons[id].magazine
                );
            }
            assert_eq!(g.enemies[0].reserve, 2 * g.rules.weapons[0].magazine);
            assert_eq!(g.crew_packs[0].upgrades[2], 1);
        });
    }

    #[test]
    #[ignore = "requires exported maps"]
    fn crew_selects_a_real_wall_gun_or_box_without_an_assigned_offer() {
        maps(|map, g| {
            let rules = g.rules;
            let (i, s) = rules
                .stations
                .iter()
                .enumerate()
                .find(|(_, s)| s.kind == "box")
                .unwrap();
            g.rooms.fill(true);
            for j in 0..g.doors_open.len() {
                g.grid.set_door_open(j, true);
                g.doors_open[j] = true;
            }
            g.power = true;
            let at = approach(g, Offer::Station(i), s.xy).unwrap();
            g.enemies[0].xy = at;
            g.enemies[0].record[3] = s.cost;
            g.crew_plan(0);
            assert_eq!(g.enemies[0].record[3], 0, "{map} box");
            assert!(
                g.actions
                    .iter()
                    .any(|a| a.kind == "mystery_weapon" && a.seat == g.players.len())
            );
            assert!(g.enemies[0].mind.next_box > g.seconds);
            let &(at, id) = rules
                .wall_buys
                .iter()
                .find(|(pos, id)| {
                    !rules.weapons[*id].sidearm
                        && !g.crew_packs[1].inventory[*id].owned
                        && g.crew_in_reach(*pos, Offer::Wall(*id))
                })
                .unwrap();
            g.enemies[1].xy = at;
            g.enemies[1].record[3] = rules.weapons[id].price;
            g.crew_plan(1);
            assert_eq!(g.enemies[1].weapon, id, "{map} wall");
            assert_eq!(g.enemies[1].record[3], 0);
            assert!(
                g.actions
                    .iter()
                    .any(|a| a.kind == "wall_buy" && a.seat == g.players.len() + 1)
            );
            assert!(g.players.iter().all(|p| p.points == 500));
        });
    }

    #[test]
    #[ignore = "requires exported maps"]
    fn crew_wall_ammo_is_not_another_weapon_purchase() {
        maps(|map, g| {
            let &(at, id) = g.rules.wall_buys.iter().find(|(xy, id)| {
                !g.crew_packs[0].inventory[*id].owned
                    && can_mount_red_dot(&g.rules.weapons[*id].id)
                    && g.crew_in_reach(*xy, Offer::Wall(*id))
            }).unwrap();
            let gun = &g.rules.weapons[id];
            g.enemies[0].xy = at;
            g.enemies[0].record[3] = gun.price + gun.ammo_price;
            assert!(g.crew_use(0, Offer::Wall(id)), "{map}");
            g.enemies[0].reserve = 0;
            assert!(g.crew_use(0, Offer::Wall(id)), "{map}");
            assert_eq!(g.enemies[0].record[3], 0);
            assert!(g.enemies[0].reserve > 0);
            let mut activity = [crate::career::Activity::EMPTY; 12];
            for event in &g.actions { crate::career::Activity::record(&mut activity, event); }
            assert_eq!(activity[g.players.len()].buys, 1);
            assert_eq!(activity.iter().map(|a| a.buys).sum::<i32>(), 1);
            assert!(g.actions.iter().any(|a| a.kind == "wall_ammo" && a.seat == g.players.len()));
        });
    }

    #[test]
    #[ignore = "requires exported maps"]
    fn crew_wall_purchase_and_sight_are_local_to_one_bot() {
        maps(|map, g| {
            let rules = g.rules;
            let &(at, id) = rules
                .wall_buys
                .iter()
                .find(|(xy, id)| {
                    !g.crew_packs[0].inventory[*id].owned
                        && can_mount_red_dot(&rules.weapons[*id].id)
                        && g.crew_in_reach(*xy, Offer::Wall(*id))
                })
                .expect("visible wall weapon");
            let gun = &rules.weapons[id];
            g.enemies[0].record[3] = gun.price + sight_cost(gun);
            g.enemies[0].xy = at;
            assert!(!g.crew_use(0, Offer::Sight(id)));
            assert!(g.crew_use(0, Offer::Wall(id)), "{map}");
            assert_eq!(g.enemies[0].weapon, id);
            assert_eq!(g.enemies[0].record[3], sight_cost(gun));
            assert!(g.crew_use(0, Offer::Sight(id)));
            assert_eq!(g.enemies[0].record[3], 0);
            assert!(!g.crew_packs[1].dots[id]);
            for p in &mut g.players {
                assert!(!p.dots[id]);
                p.hp = 0.;
            }
            let camera = g.observer_camera(0).unwrap();
            assert!(camera.dots[id]);
            assert_eq!(camera.magazine_remaining(), gun.magazine);
            g.enemies[0].record[3] = 10000;
            assert!(!g.crew_use(0, Offer::Sight(id)));
            assert!(g.crew_use(0, Offer::Upgrade(id)));
            g.revives = true;
            g.players[0].xy = at;
            g.seconds += 1.;
            g.update_opponent(0, 1. / 60.);
            assert!(g.enemies[0].revive > 0.);
            assert!(g.crew_packs[0].hold_buy.is_none());
            assert!(g.crew_use(0, Offer::Upgrade(id)));
            g.seconds += 1.1;
            assert!(g.crew_use(0, Offer::Upgrade(id)));
            assert_eq!(g.enemies[0].record[3], 10000, "revive interrupted purchase");
            g.enemies[0].xy = [g.scene.spawn[0], g.scene.spawn[1]];
            g.seconds += 2.1;
            if distance(g.enemies[0].xy, at) > 1.5 {
                assert!(!g.crew_use(0, Offer::Upgrade(id)));
                assert_eq!(g.enemies[0].record[3], 10000);
            }
        });
    }
}
