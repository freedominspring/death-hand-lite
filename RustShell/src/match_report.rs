//! Shared simulation-to-host snapshot and post-match adjudication.
//! The Android UI thread passes frozen rows, never references to the GL thread.
use crate::arena::Match;

pub const STATUS_LEN: usize = 36;
pub fn status(g: &Match<'_>, seat: usize) -> Option<[i32; STATUS_LEN]> {
    actor_status(g, seat, g.players.get(seat)?)
}

// Keep the spectator snapshot separate: results, unlocks, input and sounds
// must always belong to the seat, even when its HUD belongs to a teammate.
pub fn display_status(g: &Match<'_>, seat: usize) -> Option<[i32; STATUS_LEN]> {
    if let Some(camera) = g.observer_camera(seat) {
        actor_status(g, seat, &camera)
    } else {
        status(g, seat)
    }
}

fn actor_status(g: &Match<'_>, seat: usize, p: &crate::arena::Player) -> Option<[i32; STATUS_LEN]> {
    let killcam = g.replay(seat).is_some();
    let watching = g.observer(seat).map_or(0, |i| i as i32 + 1);
    let (clip, reserve) = p.ammunition();
    let reticle = p.reticle(&g.rules.weapons[p.weapon]);
    let values = [
        p.hp.ceil() as i32,
        clip,
        reserve,
        p.weapon as i32,
        p.score,
        p.points,
        p.kills,
        p.deaths,
        g.wave as i32,
        g.intermission.ceil() as i32,
        g.seconds as i32,
        g.finished as i32,
        p.damage_flash.gt(&0.) as i32,
        [3, 1, 2, 0]
            .into_iter()
            .find(|&i| p.hit_feedback[i] > 0.)
            .map_or(0, |i| i as i32 + 1),
        p.sound_flags as i32,
        p.reload.gt(&0.) as i32,
        p.ads.gt(&0.52) as i32,
        if killcam {
            -(p.respawn.ceil() as i32)
        } else {
            p.respawn.ceil() as i32
        },
        p.headshots,
        p.buys,
        p.energy.round() as i32,
        p.healed.round() as i32,
        (p.dots[p.weapon] && p.ads > 0.52) as i32,
        p.items.iter().map(|v| *v as i32).sum::<i32>() + 100 * (p.upgrades[p.weapon] as i32),
        (p.ads * 1000.).round() as i32,
        (p.selected_item * 10 + p.items[p.selected_item] as usize) as i32,
        p.nearby_shot.0,
        (p.nearby_shot.1 * 1000.).round() as i32,
        g.scene
            .cells
            .get(
                (p.xy[1] as usize)
                    .saturating_mul(g.scene.width)
                    .saturating_add(p.xy[0] as usize),
            )
            .map_or(-1, |c| c.room as i32),
        p.armor.round() as i32,
        reticle[0],
        reticle[1],
        p.contact_xp,
        p.xp_notice.0,
        ((p.xp_notice.1 - g.seconds).clamp(0., 0.85) * 1000.) as i32,
        watching,
    ];

    Some(values)
}

pub fn take_status(g: &mut Match<'_>, seat: usize) -> Option<[i32; STATUS_LEN]> {
    let values = status(g, seat)?;
    let p = &mut g.players[seat];
    p.sound_flags = 0;
    p.nearby_shot = (0, 0.);
    Some(values)
}

pub fn prompt(g: &Match<'_>, i: usize) -> String {
    prompt_with_action(g, i).0
}

pub fn prompt_with_action(g: &Match<'_>, i: usize) -> (String, bool) {
    if i >= g.players.len() || g.observer(i).is_some() {
        return (String::new(), false);
    }
    let notice = if let Some((w, lv, _)) = g.players[i].upgrade_notice.filter(|n| n.2 > g.seconds) {
        format!("{} upgraded  |  Level {lv}/10", g.rules.weapons[w].name)
    } else if g.players[i].holiday_notice > 0. {
        "You spread the spirit of Christmas".into()
    } else if g.message_time > 0. {
        g.message.clone()
    } else {
        return g.interaction_hint(i).unwrap_or_default();
    };
    (notice, false)
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Contest {
    Survival,
    Points,
    Solo,
    Teams([i32; 2]),
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
#[repr(i32)]
pub enum Outcome {
    Left,
    Survived,
    Draw,
    Won,
    Lost,
}
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Placement {
    pub outcome: Outcome,
    pub bonus: i32,
    pub place: usize,
}

/// Rows are [kills, deaths, score, spendable points], humans then bots.
/// Equal scores keep their shared place, e.g. first, first, third.
pub fn standings(contest: Contest, humans: usize, left: bool, rows: &[[i32; 4]]) -> Vec<Placement> {
    use Outcome::*;
    let key = |r: &[i32; 4]| (r[0], std::cmp::Reverse(r[1]), r[2]);
    let points = if humans == 2 && rows.len() >= 2 {
        [rows[0][3], rows[1][3]]
    } else {
        [0; 2]
    };
    let mut result = Vec::with_capacity(rows.len());
    for (i, row) in rows.iter().enumerate() {
        let mut rank = 0;
        let mut bonus = 0;
        let side = |scores: [i32; 2]| match scores[i % 2].cmp(&scores[1 - i % 2]) {
            std::cmp::Ordering::Equal => Draw,
            std::cmp::Ordering::Greater => Won,
            _ => Lost,
        };
        let outcome = if left {
            Left
        } else {
            match contest {
                Contest::Survival => Survived,
                Contest::Points => {
                    if points[0] == points[1] {
                        Draw
                    } else if i >= humans {
                        Lost
                    } else {
                        side(points)
                    }
                }
                Contest::Teams(totals) => side(totals),
                Contest::Solo => {
                    rank = 1 + rows.iter().filter(|other| key(other) > key(row)).count();
                    if i < humans && row[0] > 0 {
                        bonus = [1500, 750, 350].get(rank - 1).copied().unwrap_or(0);
                    }
                    if rank != 1 {
                        Lost
                    } else if rows.iter().filter(|other| key(other) == key(row)).count() > 1 {
                        Draw
                    } else {
                        Won
                    }
                }
            }
        };
        result.push(Placement {
            outcome,
            bonus,
            place: rank,
        });
    }
    result
}

pub fn contest(g: &Match<'_>) -> Contest {
    use crate::arena::Mode;
    match g.mode {
        Mode::Survival => Contest::Survival,
        Mode::Competitive => Contest::Points,
        Mode::Deathmatch if !g.team_deathmatch => Contest::Solo,
        Mode::Deathmatch => {
            let s = g.search_hud();
            Contest::Teams(if s[0] > 0 {
                [s[2], s[3]]
            } else {
                g.team_score()
            })
        }
    }
}

/// Each Android result row is seven combat totals and three action counters.
/// Snapshot only after draining the final actions and validating the whole roster.
pub fn combat_details(g: &Match<'_>, activity: &[crate::career::Activity], out: &mut [i32]) -> usize {
    let count = g.players.len() + g.enemies.iter()
        .filter(|e| e.crew || g.mode == crate::arena::Mode::Deathmatch).count();
    if !g.actions.is_empty() || count > 12 || activity.len() < count || out.len() != count * 10 {
        return 0;
    }
    for (slot, row) in out.chunks_exact_mut(10).enumerate() {
        let a = activity[slot];
        row[..7].copy_from_slice(&g.combat_totals(slot));
        row[7..].copy_from_slice(&[a.shots.min(i32::MAX as u64) as i32, a.headshots, a.buys]);
    }
    count
}

pub fn rows(g: &Match<'_>) -> Vec<[i32; 4]> {
    g.players
        .iter()
        .map(|p| [p.kills, p.deaths, p.score, p.points])
        .chain(
            g.enemies
                .iter()
                .filter(|e| e.crew || g.mode == crate::arena::Mode::Deathmatch)
                .map(|e| e.record),
        )
        .collect()
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn ties_skip_places_and_only_humans_collect() {
        let s = standings(
            Contest::Solo,
            2,
            false,
            &[[5, 1, 90, 0], [5, 2, 91, 0], [5, 1, 90, 0], [5, 2, 90, 0]],
        );
        assert_eq!(
            s.iter().map(|p| (p.place, p.bonus)).collect::<Vec<_>>(),
            [(1, 1500), (3, 350), (1, 0), (4, 0)]
        );
        assert_eq!(s[0].outcome, Outcome::Draw);
        assert_eq!(standings(Contest::Solo, 1, false, &[[0; 4]])[0].bonus, 0);
    }
    #[test]
    fn competitive_counts_wallet_not_score_and_team_uses_objectives() {
        let rows = [[7, 0, 2000, 100], [2, 2, 800, 600], [12, 0, 4500, 3200]];
        let results = |c| {
            standings(c, 2, false, &rows)
                .into_iter()
                .map(|p| p.outcome)
                .collect::<Vec<_>>()
        };
        use Outcome::*;
        assert_eq!(results(Contest::Points), [Lost, Won, Lost]);
        assert_eq!(results(Contest::Teams([4, 2])), [Won, Lost, Won]);
        assert_eq!(results(Contest::Teams([3, 3])), [Draw; 3]);
        assert_eq!(results(Contest::Survival), [Survived; 3]);
        assert!(
            standings(Contest::Solo, 2, true, &rows)
                .iter()
                .all(|p| p.bonus == 0 && p.outcome == Left)
        );
    }
}
