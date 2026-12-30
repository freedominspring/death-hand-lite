//! The local score table reads immutable career snapshots, not live match data.
use super::*;
use std::cell::OnceCell;

struct Found {
    query: String,
    rows: Vec<usize>,
    return_to: usize,
}

#[derive(Default)]
pub(super) struct Standings {
    people: usize,
    selected: usize,
    people_only: bool,
    order: usize,
    weekly: bool,
    week: Option<Vec<history::Totals>>,
    waves: Option<Vec<i64>>,
    pub(super) finder: Option<callsign::Editor>,
    found: Option<Found>,
    // The roster is immutable until this board closes. Scrolling and opening
    // a profile do not change the order or require a sort on every redraw.
    ranking: OnceCell<Vec<usize>>,
}
impl Standings {
    pub(super) fn new(people: usize) -> Self {
        Self {
            people,
            ..Default::default()
        }
    }
    fn offset(&self) -> usize {
        self.selected / 15 * 15
    }
    fn list(&self, roster: &Roster) -> &[usize] {
        if let Some(found) = &self.found {
            return &found.rows;
        }
        self.ranking.get_or_init(|| self.rank(roster))
    }
    // Like Android, Find spans all profiles, not just this week's active players.
    // Keep the rank cache and the caller's selection intact behind the result list.
    pub(super) fn find_key(&mut self, key: KeyCode, roster: &Roster) -> bool {
        if let Some(mut editor) = self.finder.take() {
            let result = editor.nav(key, |query| {
                let end = if self.people_only {
                    self.people
                } else {
                    roster.len()
                };
                let mut names: Vec<_> = (0..end)
                    .filter_map(|id| {
                        let name = roster[id].label(id).to_ascii_uppercase();
                        let name = if id >= self.people {
                            name.strip_prefix("BOT ").unwrap_or(&name)
                        } else {
                            &name
                        };
                        name.contains(query).then(|| (name.to_owned(), id))
                    })
                    .collect();
                if names.is_empty() {
                    return Err(std::io::Error::other("No matching profiles"));
                }
                names.sort_unstable();
                self.found = Some(Found {
                    query: query.to_owned(),
                    rows: names.into_iter().map(|(_, id)| id).collect(),
                    return_to: self.selected,
                });
                self.selected = 0;
                Ok(0)
            });
            if matches!(result, callsign::Action::Stay) {
                self.finder = Some(editor);
            }
            return true;
        }
        if self.found.is_some() {
            match key {
                KeyCode::Escape => self.selected = self.found.take().unwrap().return_to,
                KeyCode::Enter | KeyCode::NumpadEnter | KeyCode::Space => return false,
                KeyCode::PageUp
                | KeyCode::PageDown
                | KeyCode::ArrowUp
                | KeyCode::ArrowDown
                | KeyCode::KeyW
                | KeyCode::KeyS => self.nav(key, roster),
                _ => {}
            }
            return true;
        }
        if key == KeyCode::KeyF {
            self.finder = Some(callsign::Editor::new());
            return true;
        }
        false
    }
    fn rank(&self, roster: &Roster) -> Vec<usize> {
        if (self.weekly && self.week.is_none()) || (self.order == 4 && self.waves.is_none()) {
            return Vec::new();
        }
        let end = if self.people_only {
            self.people
        } else {
            roster.len()
        };
        let mut rows: Vec<_> = (0..end)
            .filter(|&id| {
                if self.weekly {
                    self.week.as_ref().unwrap()[id].games > 0
                } else {
                    let p = &roster[id];
                    id < self.people || p.games > 0 || p.kills > 0 || p.career_score() > 0
                }
            })
            .collect();
        // Match Android's metric, then score, then name. Best match and kills
        // break total-score ties only, never a best-wave or kill tie.
        rows.sort_by_cached_key(|&id| {
            let p = &roster[id];
            let (primary, score, best, kills) = if self.weekly {
                let r = &self.week.as_ref().unwrap()[id];
                (self.metric(r), r.score, r.best, r.kills)
            } else {
                let primary = match self.order {
                    0 => p.xp as i64,
                    1 => p.kills as i64,
                    2 => p.career_score(),
                    4 => self.waves.as_ref().unwrap()[id],
                    _ => p.games as i64,
                };
                (primary, p.career_score(), p.best_score, p.kills as i64)
            };
            let tiebreak = if self.order == 2 {
                (best, kills)
            } else {
                (0, 0)
            };
            let label = if let Some(bot) = id.checked_sub(self.people) {
                records::BOT[bot].to_ascii_uppercase()
            } else {
                p.label(id).to_ascii_uppercase()
            };
            (std::cmp::Reverse((primary, score, tiebreak)), label)
        });
        rows
    }
    fn metric(&self, row: &history::Totals) -> i64 {
        match self.order {
            1 => row.kills,
            3 => row.games,
            4 => row.wave,
            _ => row.score,
        }
    }
    fn load_records(&mut self, root: &Path, roster: &Roster) {
        if self.week.is_none() {
            let now = std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap_or_default()
                .as_millis() as i64;
            if let Ok(history::Rankings { week: rows, waves }) =
                history::rankings(root, roster, now)
            {
                self.week = Some(rows);
                self.waves = Some(waves);
            }
        }
    }
    pub(super) fn period(&mut self, root: &Path, roster: &Roster) {
        self.load_records(root, roster);
        self.weekly = !self.weekly;
        self.ranking.take();
        if self.weekly && self.order == 0 {
            self.order = 2;
        }
        self.selected = 0;
    }
    pub(super) fn weekly(&self) -> bool {
        self.weekly
    }
    pub(super) fn capture_id(&self) -> u8 {
        if self.finder.is_some() {
            244
        } else if self.found.is_some() {
            245
        } else if self.order == 4 {
            246
        } else if self.weekly {
            236
        } else {
            206
        }
    }
    pub(super) fn navigate(&mut self, key: KeyCode, root: &Path, roster: &Roster) {
        let previous = self.order;
        self.nav(key, roster);
        if previous != self.order && self.order == 4 {
            self.load_records(root, roster);
        }
    }
    fn nav(&mut self, key: KeyCode, roster: &Roster) {
        let count = || self.list(roster).len().max(1);
        let base = self.weekly as usize;
        let previous = (self.order, self.people_only);
        match key {
            KeyCode::PageDown => self.selected = (self.selected + 15).min(count() - 1),
            KeyCode::PageUp => self.selected = self.selected.saturating_sub(15),
            KeyCode::ArrowUp | KeyCode::KeyW => self.selected = cycle(self.selected, -1, count()),
            KeyCode::ArrowDown | KeyCode::KeyS => self.selected = cycle(self.selected, 1, count()),
            KeyCode::ArrowLeft | KeyCode::KeyA => {
                self.order = base + cycle(self.order - base, -1, 5 - base)
            }
            KeyCode::ArrowRight | KeyCode::KeyD => {
                self.order = base + cycle(self.order - base, 1, 5 - base)
            }
            KeyCode::KeyX => self.people_only = !self.people_only,
            _ => {}
        }
        if previous != (self.order, self.people_only) {
            self.selected = 0;
            self.ranking.take();
        }
    }
    pub(super) fn profile(&self, roster: &Roster) -> Option<usize> {
        self.list(roster).get(self.selected).copied()
    }
    pub(super) fn click(
        &mut self,
        at: [f32; 2],
        layout: (f32, f32, f32),
        roster: &Roster,
    ) -> Option<KeyCode> {
        if let Some(editor) = &mut self.finder {
            return editor.hit(at, layout).then_some(KeyCode::Space);
        }
        let (x, y, k) = layout;
        if k <= 0. {
            return None;
        }
        let (col, row) = ((at[0] - x) / k, (at[1] - y) / k);
        if self.found.is_some() && (493.0..523.).contains(&row) {
            if (344.0..400.).contains(&col) { return Some(KeyCode::PageUp); }
            if (402.0..458.).contains(&col) { return Some(KeyCode::PageDown); }
        }
        if self.found.is_none() && (492.0..524.).contains(&row) {
            if (690.0..912.).contains(&col) { return Some(KeyCode::KeyF); }
            if (314.0..436.).contains(&col) { return Some(KeyCode::KeyX); }
            if (443.0..565.).contains(&col) { return Some(KeyCode::KeyY); }
            if (576.0..660.).contains(&col) {
                return Some(if col < 594. { KeyCode::ArrowLeft } else { KeyCode::ArrowRight });
            }
        }
        if (6.0..49.).contains(&row) {
            if self.found.is_some() {
                return (810.0..912.).contains(&col).then_some(KeyCode::Escape);
            }
            if (195.0..323.).contains(&col) {
                return Some(KeyCode::KeyY);
            }
            if (810.0..912.).contains(&col) {
                return Some(KeyCode::Escape);
            }
            if (585.0..790.).contains(&col) {
                return Some(KeyCode::KeyX);
            }
            if (335.0..569.).contains(&col) {
                return Some(if col < 452. {
                    KeyCode::ArrowLeft
                } else {
                    KeyCode::ArrowRight
                });
            }
        }
        self.hit(at, layout, roster).then_some(KeyCode::Enter)
    }
    pub(super) fn hit(
        &mut self,
        at: [f32; 2],
        (x, y, k): (f32, f32, f32),
        roster: &Roster,
    ) -> bool {
        if let Some(editor) = &mut self.finder {
            return editor.hit(at, (x, y, k));
        }
        if k <= 0. {
            return false;
        }
        let (col, row) = ((at[0] - x) / k, (at[1] - y) / k);
        if (0.0..536.).contains(&col) && row >= 90. && (row - 90.) % 27. < 25. {
            let i = ((row - 90.) / 27.) as usize;
            if i < 15 && i + self.offset() < self.list(roster).len() {
                self.selected = self.offset() + i;
                return true;
            }
        }
        false
    }
    pub(super) fn paint(
        &self,
        ui: &mut Canvas,
        roster: &Roster,
        table: &LevelTable,
        (x, y, k): (f32, f32, f32),
    ) {
        if let Some(editor) = &self.finder {
            editor.paint_as(
                ui,
                (x, y, k),
                if self.people_only {
                    "FIND PLAYER  /  HUMANS ONLY"
                } else {
                    "FIND PLAYER"
                },
                "FIND",
            );
            return;
        }
        let ranked = self.list(roster);
        let (weekly, order) = if let Some(found) = &self.found {
            ui.centered(
                x + 390. * k,
                y + 14. * k,
                760. * k,
                2.4 * k,
                &format!(
                    "FIND  /  {}    {} RESULTS    ALL TIME",
                    found.query,
                    ranked.len()
                ),
                WHITE,
            );
            (false, 2)
        } else {
            ui.text(x, y + 12. * k, 3. * k, "RECORDS", WHITE);
            ui.rect(x+690.*k, y+492.*k, 222.*k, 32.*k, SLATE, 1.);
            ui.button(x+722.*k,y+508.*k,43.*k,32.*k,ui.menu_pad,if ui.menu_pad {"LS"} else {"F"});
            ui.menu_text([x+752.*k,y+508.*k,148.*k,1.85*k],false,"FIND PLAYER",CYAN);
            (self.weekly, self.order)
        };
        for (l, w, label) in [
            (195., 128., if self.weekly { "7 DAYS" } else { "ALL TIME" }),
            (
                335.,
                234.,
                [
                    "< XP >",
                    "< KILLS >",
                    "< SCORE >",
                    "< MATCHES >",
                    "< BEST WAVE >",
                ][self.order],
            ),
            (
                585.,
                205.,
                if self.people_only {
                    "HUMANS ONLY"
                } else {
                    "INCLUDE BOTS"
                },
            ),
            (810., 102., "BACK"),
        ] {
            if self.found.is_some() && l < 810. {
                continue;
            }
            ui.rect(x + l * k, y + 6. * k, w * k, 43. * k, SLATE, 1.);
            ui.centered(
                x + (l + w * 0.5) * k,
                y + 20. * k,
                w * k,
                1.8 * k,
                label,
                CYAN,
            );
        }
        ui.menu_actions(x, y+508.*k, k, "HISTORY", "BACK");
        if self.found.is_some() {
            ui.paging(x+344.*k,y+508.*k,k,ui.menu_pad,"PAGE");
        } else {
            ui.command(x+314.*k, y+508.*k, k, ui.menu_pad, ("X","X","FILTER",BLUE));
            ui.command(x+443.*k, y+508.*k, k, ui.menu_pad, ("Y","Y","PERIOD",GOLD));
            ui.text(x+576.*k, y+502.*k, 1.55*k, "< > SORT", GRAY);
        }
        if ranked.is_empty() {
            ui.centered(
                x + 456. * k,
                y + 240. * k,
                820. * k,
                2.4 * k,
                if !weekly {
                    "WAVE RECORDS UNAVAILABLE"
                } else if self.week.is_none() {
                    "WEEKLY RECORDS UNAVAILABLE"
                } else {
                    "NO MATCHES IN THE LAST 7 DAYS"
                },
                GRAY,
            );
            return;
        }
        ui.text(
            x + 9. * k,
            y + 65. * k,
            1.54 * k,
            &format!(
                "#   OPERATOR           LEVEL    {:<11}XP",
                ["ELIMS", "ELIMS", "SCORE", "MATCHES", "BEST WAVE"][order]
            ),
            GRAY,
        );
        for (i, &id) in ranked.iter().enumerate().skip(self.offset()).take(15) {
            let p = &roster[id];
            let top = y + (90. + 27. * (i - self.offset()) as f32) * k;
            if i == self.selected {
                ui.rect(x, top, 536. * k, 25. * k, GOLD, 1.);
            }
            let label: String = p.label(id).chars().take(18).collect();
            let metric = if weekly {
                self.metric(&self.week.as_ref().unwrap()[id])
            } else {
                match order {
                    2 => p.career_score(),
                    3 => p.games as i64,
                    4 => self.waves.as_ref().unwrap()[id],
                    _ => p.kills as i64,
                }
            };
            let display = if metric > 9_999_999_999 {
                format!("{}M", metric / 1_000_000)
            } else {
                metric.to_string()
            };
            let line = format!(
                "{:<4}{label:<19}{:<9}{:<11}{}",
                i + 1,
                table.level(p.xp),
                display,
                p.xp
            );
            ui.text(
                x + 9. * k,
                top + 7. * k,
                1.54 * k,
                &line,
                if i == self.selected {
                    INK
                } else if id < self.people {
                    WHITE
                } else {
                    GRAY
                },
            );
        }
        let id = ranked[self.selected];
        let p = &roster[id];
        ui.rect(x + 552. * k, y + 64. * k, 360. * k, 430. * k, SLATE, 1.);
        ui.centered(
            x + 732. * k,
            y + 87. * k,
            320. * k,
            2.6 * k,
            &p.label(id),
            GOLD,
        );
        let totals = if weekly {
            self.week.as_ref().unwrap()[id]
        } else {
            history::Totals {
                kills: p.kills as i64,
                deaths: p.deaths as i64,
                games: p.games as i64,
                score: p.career_score(),
                ..Default::default()
            }
        };
        for (i, line) in [
            format!("MATCHES    {}", totals.games),
            format!("ELIMS      {}", totals.kills),
            format!("DEATHS     {}", totals.deaths),
            format!("SCORE      {}", totals.score),
            format!("AWARDS   {} / 8", p.awards.count_ones()),
        ]
        .iter()
        .enumerate()
        {
            ui.text(
                x + 575. * k,
                y + (132. + 28. * i as f32) * k,
                (1.75_f32).min(315. / (6. * line.len() as f32)) * k,
                line,
                if i == 4 { GOLD } else { WHITE },
            );
        }
        for (i, (_, title)) in records::AWARDS.iter().enumerate() {
            let earned = p.awards & (1 << i) != 0;
            ui.text(
                x + 575. * k,
                y + (282. + 25. * i as f32) * k,
                1.62 * k,
                &format!("{} {title}", if earned { "+" } else { "-" }),
                if earned { CYAN } else { GRAY },
            );
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn pointer_actions_follow_footer_and_ignore_table_gaps() {
        let roster = Roster::default();
        let mut board = Standings::new(roster.humans());
        let mut hit = |x,y| board.click([x,y], (0.,0.,1.), &roster);
        assert_eq!(hit(18.,113.), Some(KeyCode::Enter));
        assert_eq!(hit(18.,116.), None);
        assert_eq!(hit(330.,508.), Some(KeyCode::KeyX));
        assert_eq!(hit(474.,508.), Some(KeyCode::KeyY));
        assert_eq!(hit(730.,508.), Some(KeyCode::KeyF));
        assert_eq!(hit(730.,524.), None);
    }
    #[test]
    fn records_waves_and_kill_ties_use_score_and_name_best_match_only_breaks_total_ties() {
        let mut roster = Roster::default();
        let mut board = Standings::new(roster.humans());
        for (i, name) in ["Zulu", "alpha", "Beta"].into_iter().enumerate() {
            roster[i].name = name.into();
            roster[i].games = 2;
            roster[i].kills = 5;
            roster[i].score = if i == 2 { 100 } else { 200 };
            roster[i].best_score = if i == 0 { 175 } else { 100 };
        }
        board.nav(KeyCode::ArrowRight, &roster);
        assert_eq!(board.list(&roster), &[1, 0, 2, 3]);
        board.nav(KeyCode::ArrowRight, &roster);
        assert_eq!(board.list(&roster), &[0, 1, 2, 3]);
    }
    #[test]
    fn records_waves_sort_by_period_then_score_and_ignore_empty_weekly_slots() {
        let mut roster = Roster::default();
        let mut board = Standings::new(roster.humans());
        let bot = roster.humans();
        let mut week = vec![history::Totals::default(); roster.len()];
        roster[bot].games = 1;
        week[1].games = 1;
        week[1].wave = 8;
        week[bot].games = 1;
        week[bot].wave = 5;
        board.week = Some(week);
        let mut waves = vec![0; roster.len()];
        waves[1] = 8;
        waves[2] = 8;
        waves[bot] = 12;
        board.waves = Some(waves);
        roster[2].windows_score = 900;
        let root = Path::new(".");
        board.navigate(KeyCode::ArrowLeft, root, &roster);
        assert_eq!(&board.list(&roster)[..3], &[bot, 2, 1]);
        board.period(root, &roster);
        assert_eq!(board.list(&roster), &[1, bot]);
        board.navigate(KeyCode::KeyX, root, &roster);
        assert_eq!(board.list(&roster), &[1]);
        board.period(root, &roster);
        assert_eq!(board.profile(&roster), Some(2));
    }
    #[test]
    fn records_find_returns_to_the_same_weekly_row_and_preserves_human_filter() {
        let mut roster = Roster::new(1000);
        roster[92].name = "Blake North".into();
        roster[962].name = "blake east".into();
        let mut board = Standings::new(roster.humans());
        let mut stats = vec![history::Totals::default(); roster.len()];
        for (i, s) in stats[..20].iter_mut().enumerate() {
            s.games = 1;
            s.score = 20 - i as i64;
        }
        board.week = Some(stats);
        board.period(Path::new("."), &roster);
        board.nav(KeyCode::KeyX, &roster);
        board.nav(KeyCode::PageDown, &roster);
        assert_eq!(board.profile(&roster), Some(15));
        let cached = board.list(&roster).as_ptr();
        let layout = (5., 7., 2.);
        let find = board.click([1505., 1025.], layout, &roster).unwrap();
        assert_eq!(find, KeyCode::KeyF);
        assert!(board.find_key(find, &roster));
        for c in ["b", "l", "a", "k", "e"] {
            board.finder.as_mut().unwrap().typed(c);
        }
        let submit = board.click([1025., 827.], layout, &roster).unwrap();
        assert_eq!(submit, KeyCode::Space);
        assert!(board.find_key(submit, &roster));
        assert_eq!(board.list(&roster), &[962, 92]);
        assert_eq!(
            board.click([25., 207.], layout, &roster),
            Some(KeyCode::Enter)
        );
        assert_eq!(board.profile(&roster), Some(962));
        assert!(board.find_key(KeyCode::ArrowDown, &roster));
        assert!(!board.find_key(KeyCode::Enter, &roster));
        assert_eq!(board.profile(&roster), Some(92));
        assert!(board.find_key(KeyCode::Escape, &roster));
        assert_eq!(board.profile(&roster), Some(15));
        assert_eq!(board.list(&roster).as_ptr(), cached);
        assert!(board.weekly() && board.people_only);
        assert_eq!(roster[962].label(962), "blake east");
    }
    #[test]
    fn records_find_grid_handles_misses_cancel_and_bot_profiles() {
        let roster = Roster::default();
        let mut board = Standings::new(roster.humans());
        assert!(board.find_key(KeyCode::KeyF, &roster));
        for _ in 0..5 {
            board.find_key(KeyCode::Space, &roster);
        }
        assert!(board.find_key(KeyCode::Enter, &roster));
        assert!(board.finder.is_some());
        assert!(board.find_key(KeyCode::Escape, &roster));
        assert!(board.finder.is_none());
        // M (second row), O, then use the right-hand submit button.
        use KeyCode::*;
        for key in [
            KeyF, ArrowDown, ArrowRight, ArrowRight, Space, ArrowRight, ArrowRight, Space,
            ArrowRight, ArrowDown, ArrowDown, ArrowDown, Space,
        ] {
            assert!(board.find_key(key, &roster));
        }
        assert!(board.finder.is_none());
        assert!(board.list(&roster).contains(&roster.humans()));
        assert_eq!(board.found.as_ref().unwrap().query, "MO");
        assert_eq!(
            board.click([840., 20.], (0., 0., 1.), &roster),
            Some(Escape)
        );
        assert!(board.find_key(Escape, &roster));
        assert_eq!(board.profile(&roster), Some(0));
    }
    #[test]
    fn records_find_pages_through_all_matches_even_past_the_first_fifteen() {
        let mut roster = Roster::new(45);
        for id in 0..45 {
            roster[id].name = format!("Seat {id:02}");
        }
        let mut board = Standings::new(roster.humans());
        board.find_key(KeyCode::KeyF, &roster);
        for c in ["S", "e", "a", "t"] {
            board.finder.as_mut().unwrap().typed(c);
        }
        board.find_key(KeyCode::Enter, &roster);
        assert_eq!(board.list(&roster).len(), 45);
        for _ in 0..3 {
            board.find_key(KeyCode::PageDown, &roster);
        }
        assert_eq!(board.profile(&roster), Some(44));
        assert!(board.find_key(KeyCode::ArrowDown, &roster));
        assert_eq!(board.profile(&roster), Some(0));
    }
    #[test]
    fn redraw_and_selection_reuse_the_order_but_sort_filter_and_period_refresh_it() {
        let mut roster = Roster::new(1000);
        let mut board = Standings::new(roster.humans());
        roster[87].xp = 100;
        roster[1000].kills = 10;
        roster[850].kills = 5;
        assert_eq!(board.profile(&roster), Some(87));
        let first = board.list(&roster).as_ptr();
        board.nav(KeyCode::PageDown, &roster);
        assert!(board.ranking.get().is_some());
        assert_eq!(board.list(&roster).as_ptr(), first);
        board.nav(KeyCode::PageUp, &roster);
        board.nav(KeyCode::ArrowRight, &roster);
        assert!(board.ranking.get().is_none());
        assert_eq!(board.profile(&roster), Some(1000));
        board.nav(KeyCode::KeyX, &roster);
        assert_eq!(board.profile(&roster), Some(850));
        assert_eq!(board.list(&roster).len(), 1000);
        let mut stats = vec![history::Totals::default(); roster.len()];
        stats[83].games = 1;
        board.week = Some(stats);
        board.period(Path::new("."), &roster);
        assert_eq!(board.list(&roster), &[83]);
        board.period(Path::new("."), &roster);
        assert_eq!(board.profile(&roster), Some(850));
    }
    #[test]
    fn empty_week_has_no_phantom_winner_and_period_button_restores_history() {
        let roster = Roster::default();
        let mut board = Standings::new(roster.humans());
        let root = std::env::temp_dir().join("DHL-missing-weekly-fixture");
        assert_eq!(
            board.click([235., 20.], (0., 0., 1.), &roster),
            Some(KeyCode::KeyY)
        );
        board.period(&root, &roster);
        for k in [
            KeyCode::KeyX,
            KeyCode::PageDown,
            KeyCode::ArrowUp,
            KeyCode::ArrowRight,
        ] {
            board.nav(k, &roster);
        }
        assert_eq!(board.profile(&roster), None);
        assert_eq!(board.click([15., 94.], (0., 0., 1.), &roster), None);
        board.period(&root, &roster);
        assert_eq!(board.profile(&roster), Some(0));
    }
    #[test]
    fn sort_includes_imported_score_and_honors_human_filter() {
        let mut roster = Roster::default();
        let mut board = Standings::new(roster.humans());
        roster[1].score = 200;
        roster[2].windows_score = 170;
        roster[2].score = 40;
        let bot = roster.humans();
        roster[bot].windows_score = 300;
        board.nav(KeyCode::ArrowRight, &roster);
        board.nav(KeyCode::ArrowRight, &roster);
        assert_eq!(board.profile(&roster), Some(bot));
        board.nav(KeyCode::KeyX, &roster);
        assert_eq!(board.profile(&roster), Some(2));
        board.nav(KeyCode::ArrowDown, &roster);
        assert_eq!(board.profile(&roster), Some(1));
    }
}
