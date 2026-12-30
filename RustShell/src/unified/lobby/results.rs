use super::*;
use death_hand_lite_shell::match_report::Outcome;

#[derive(Debug, PartialEq)]
pub(super) enum Action {
    Stay,
    Close,
    Records,
    Again,
}
const ITEMS: [&str; 5] = ["PREVIOUS", "NEXT", "RECORDS", "PLAY AGAIN", "LOBBY"];
pub(in super::super) struct Results {
    rows: Vec<records::Debrief>,
    current: usize,
    focus: usize,
}
impl Results {
    pub(in super::super) fn new(rows: Vec<records::Debrief>) -> Option<Self> {
        (!rows.is_empty()).then_some(Self {
            rows,
            current: 0,
            focus: 1,
        })
    }

    pub(super) fn input(&mut self, key: KeyCode) -> Action {
        use KeyCode::*;
        match key {
            ArrowUp | KeyW => self.focus = cycle(self.focus, -1, ITEMS.len()),
            ArrowDown | KeyS => self.focus = cycle(self.focus, 1, ITEMS.len()),
            ArrowLeft | KeyA | PageUp => self.current = cycle(self.current, -1, self.rows.len()),
            ArrowRight | KeyD | PageDown => self.current = cycle(self.current, 1, self.rows.len()),
            Escape => return Action::Close,
            Enter | Space => match self.focus {
                0 | 1 => {
                    self.current = cycle(
                        self.current,
                        if self.focus == 0 { -1 } else { 1 },
                        self.rows.len(),
                    )
                }
                2 => return Action::Records,
                3 => return Action::Again,
                _ => return Action::Close,
            },
            _ => {}
        }
        Action::Stay
    }

    pub(super) fn hit(&mut self, [px, py]: [f32; 2], (x, y, k): (f32, f32, f32)) -> bool {
        if k <= 0. {
            return false;
        }
        let (a, b) = ((px - x) / k, (py - y) / k);
        if !(684. ..912.).contains(&a) || !(154. ..374.).contains(&b) {
            return false;
        }
        let offset = b - 154.;
        if offset % 44. >= 38. {
            return false;
        }
        self.focus = (offset / 44.) as usize;
        true
    }

    pub(super) fn paint(
        &self,
        ui: &mut Canvas,
        roster: &Roster,
        levels: &LevelTable,
        (x, y, k): (f32, f32, f32),
    ) {
        let row = &self.rows[self.current];
        let name = roster[row.owner].label(row.owner);
        let team = match row.team {
            Some(0) => "RED  /  ",
            Some(_) => "BLUE  /  ",
            None => "",
        };
        let outcome = match row.outcome {
            Outcome::Won => "VICTORY",
            Outcome::Lost => "DEFEAT",
            Outcome::Draw => "DRAW",
            Outcome::Survived => "SURVIVAL COMPLETE",
            Outcome::Left => "LEFT MATCH",
        };
        let accent = match row.team {
            Some(0) => RED,
            Some(_) => CYAN,
            None => GOLD,
        };
        ui.text(x, y + 8. * k, 3.2 * k, "AFTER ACTION", WHITE);
        ui.text(
            x,
            y + 47. * k,
            1.85 * k,
            &format!(
                "{team}{outcome}     /     {} OF {}",
                self.current + 1,
                self.rows.len()
            ),
            accent,
        );
        ui.rect(x, y + 77. * k, 912. * k, 2. * k, accent, 1.);
        ui.text(x, y + 102. * k, 3.8 * k, &name, WHITE);
        let highlight = match row.kills {
            25.. => "25+ ELIMINATIONS",
            10.. => "DOUBLE DIGITS",
            1.. => "ON THE BOARD",
            _ => "MATCH COMPLETE",
        };
        ui.text(x, y + 146. * k, 1.8 * k, highlight, GOLD);
        for (j, (label, value)) in [
            ("KILLS", row.kills),
            ("DEATHS", row.deaths),
            ("SCORE", row.score),
            ("POINTS LEFT", row.points),
        ]
        .into_iter()
        .enumerate()
        {
            let a = x + 162. * j as f32 * k;
            ui.text(a, y + 199. * k, 1.6 * k, label, GRAY);
            let number = value.to_string();
            ui.text(
                a,
                y + 223. * k,
                k * 3.1_f32.min(24. / number.len() as f32),
                &number,
                WHITE,
            );
        }
        ui.text(
            x,
            y + 266. * k,
            1.75 * k,
            &format!(
                "{} SHOTS    {} HEADSHOTS    {} REVIVES",
                row.shots, row.headshots, row.revives
            ),
            GRAY,
        );
        let (lv, progress) = levels.progress(row.before as i64 + row.xp as i64);
        let mut xp = format!("LEVEL {lv}   /   +{} XP", row.xp);
        if row.bonus > 0 {
            xp.push_str(&format!("   /   +{} PODIUM", row.bonus));
        }
        ui.text(x, y + 308. * k, 1.93 * k, &xp, GOLD);
        ui.rect(x, y + 332. * k, 642. * k, 5. * k, SLATE, 1.);
        ui.rect(
            x,
            y + 332. * k,
            642. * k * progress as f32 / 1_000_000.,
            5. * k,
            GOLD,
            1.,
        );
        let unlocked = records::AWARDS
            .iter()
            .enumerate()
            .filter(|(i, _)| row.fresh & (1 << i) != 0);
        for (n, (_, (_, title))) in unlocked.enumerate() {
            let dx = x + (n % 2) as f32 * 329. * k;
            let dy = y + (363. + 23. * (n / 2) as f32) * k;
            ui.text(dx, dy, 1.53 * k, &format!("NEW  {title}"), CYAN);
        }
        for (i, label) in ITEMS.iter().enumerate() {
            let active = i == self.focus;
            let top = y + (154. + 44. * i as f32) * k;
            ui.rect(
                x + 684. * k,
                top,
                228. * k,
                38. * k,
                if active { GOLD } else { SLATE },
                1.,
            );
            ui.text(
                x + 699. * k,
                top + 12. * k,
                1.97 * k,
                label,
                if active { INK } else { WHITE },
            );
        }
        ui.menu_actions(x, y+500.*k, k, "SELECT", "LOBBY");
        ui.text(x+350.*k, y+494.*k, 1.75*k, "LEFT / RIGHT   PLAYER", GRAY);
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn debrief_pages_wrap_and_mouse_gaps_do_not_replay() {
        assert!(Results::new(vec![]).is_none());
        let mut page = Results::new(
            (0..12)
                .map(|owner| records::Debrief {
                    owner,
                    team: Some(owner % 2),
                    outcome: Outcome::Draw,
                    kills: 4,
                    deaths: 1,
                    score: 400,
                    points: 300,
                    bonus: 0,
                    xp: 200,
                    before: 0,
                    fresh: 4,
                    headshots: 1,
                    shots: 28,
                    revives: 0,
                })
                .collect(),
        )
        .unwrap();
        assert_eq!(page.input(KeyCode::ArrowLeft), Action::Stay);
        assert_eq!(page.current, 11);
        assert_eq!(page.input(KeyCode::Enter), Action::Stay);
        assert_eq!(page.current, 0);
        assert_eq!(page.input(KeyCode::ArrowDown), Action::Stay);
        assert_eq!(page.input(KeyCode::Space), Action::Records);
        let layout = (24., 22., 1.);
        assert!(!page.hit([720., 306.], layout));
        assert!(page.hit([720., 320.], layout));
        assert_eq!(page.input(KeyCode::Enter), Action::Again);
        assert_eq!(page.input(KeyCode::Escape), Action::Close);
    }
}
