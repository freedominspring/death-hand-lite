use super::*;

const ROWS: usize = 18;
#[derive(Default)]
pub(super) struct ReaderStick {
    armed: u8,
    repeat: Option<(u16, Instant)>,
}
impl ReaderStick {
    pub(super) fn sample(&mut self, axes: &[Option<f64>], now: Instant) -> u16 {
        let mut held = 0;
        for (i, axis) in axes.iter().enumerate() {
            let bit = 1u8 << i;
            match axis {
                None => self.armed &= !bit,
                Some(y) if y.abs() <= 0.55 => self.armed |= bit,
                Some(y) if self.armed & bit != 0 => {
                    held |= if *y > 0. { XINPUT_GAMEPAD_DPAD_UP } else { XINPUT_GAMEPAD_DPAD_DOWN };
                }
                _ => {}
            }
        }
        if !matches!(held, XINPUT_GAMEPAD_DPAD_UP | XINPUT_GAMEPAD_DPAD_DOWN) {
            self.repeat = None;
            return 0;
        }
        let continuing = self.repeat.is_some_and(|(dir, _)| dir == held);
        if continuing && self.repeat.is_some_and(|(_, next)| now < next) {
            return 0;
        }
        let delay = if continuing { 90 } else { 240 };
        self.repeat = Some((held, now + std::time::Duration::from_millis(delay)));
        held
    }
}

pub(super) struct Page {
    heading: &'static str,
    lines: Vec<String>,
    top: usize,
    more: Option<history::History>,
    zoom: f32,
}
impl Page {
    // Reflow once on opening a page, not on every redraw. Keep whitespace
    // and long IDs intact, including when a later page of matches arrives.
    pub(super) fn scaled(mut self, zoom: f32) -> Self {
        self.zoom = zoom;
        self.wrap_from(0);
        self
    }
    fn wrap_from(&mut self, first: usize) {
        let columns = (76. / self.zoom) as usize;
        let source = self.lines.split_off(first);
        for line in source {
            let mut rest = line.as_str();
            while let Some((limit, _)) = rest.char_indices().nth(columns) {
                let cut = rest[..limit].rfind(' ').filter(|&i| i > limit / 2)
                    .map_or(limit, |i| i + 1);
                self.lines.push(rest[..cut].to_owned());
                rest = &rest[cut..];
            }
            if rest.len() == line.len() {
                self.lines.push(line);
            } else {
                self.lines.push(rest.to_owned());
            }
        }
    }
    fn rows(&self) -> usize {
        (ROWS as f32 / self.zoom) as usize
    }
    pub(super) fn status(lobby: &Lobby<'_>) -> Self {
        let o = &lobby.options;
        let lines = vec![
            "# OFFLINE".into(),
            format!("Windows Lite    {}", include_str!("../../../../Client/buildnumber.txt").trim()),
            format!("{}    /    {}", lobby.name(Row::Rule), lobby.name(Row::Map)),
            format!("{}    /    {} bots", lobby.name(Row::Seats), o.bots),
            String::new(),
            "# INPUT".into(),
            format!("{} controllers connected", lobby.connected()),
            format!("P{}    {}", lobby.seat + 1, lobby.name(Row::Controller)),
            String::new(),
            "# PROFILE".into(),
            lobby.name(Row::Profile),
            format!("Achievements    {}", lobby.name(Row::Awards)),
        ];
        Self { heading: "STATUS", lines, top: 0, more: None, zoom: 1. }
            .scaled(o.display_for(o.owners[0]).text_scale())
    }
    pub(super) fn is_status(&self) -> bool { self.heading == "STATUS" }
    pub(super) fn controllers_required() -> Self {
        Self {
            heading: "TWO CONTROLLERS REQUIRED",
            lines: vec![
                "# SPLIT SCREEN".into(),
                "Connect one controller per player, then try again.".into(),
                "The match has not started.".into(),
            ],
            top: 0,
            more: None,
            zoom: 1.,
        }
    }
    pub(super) fn is_notice(&self) -> bool {
        self.is_status() || matches!(self.heading,
            "TWO CONTROLLERS REQUIRED" | "REPORT A BUG" | "SUGGEST AN IMPROVEMENT")
    }
    pub(super) fn closes(&self, key: KeyCode) -> bool {
        use KeyCode::*;
        key == Escape || self.is_notice() && matches!(key, Enter | NumpadEnter | Space)
            || self.is_status() && matches!(key, KeyX | F1)
    }
    pub(super) fn awards(name: &str, mask: i32) -> Self {
        let mut lines = vec![format!("{name}    /    {} OF 8 EARNED", (mask & 255).count_ones()), String::new()];
        for (i, ((_,title), detail)) in records::AWARDS.iter().zip([
            "Get your first Zombies elimination.",
            "Land your first headshot elimination.",
            "Get your first Deathmatch elimination.",
            "Buy a weapon off the wall.",
            "Get 25 eliminations in one Zombies match.",
            "Complete wave 10.",
            "Win Competitive Zombies on points left over.",
            "Earn gold from your farm.",
        ]).enumerate() {
            let state = if mask & (1<<i) != 0 {"# EARNED"} else {"  LOCKED"};
            lines.push(format!("{state}    {title}"));
            lines.push(format!("            {detail}"));
        }
        Self { heading: "ACHIEVEMENTS", lines, top:0, more:None, zoom:1. }
    }
    pub(super) fn help(layouts: &[bindings::Layout; 2], split: bool) -> Self {
        use death_hand_lite_shell::arena::{
            HEAL, RELOAD, SIGHT, SMART_USE, SUPPORT, SWITCH, USE, VIEW,
        };
        let mut lines = vec![
            "# QUICK START".into(),
            "Play: select Game Mode and Map, then Create a Class.".into(),
            "Map: A or Enter opens floor plans. Back keeps the active map.".into(),
            "Sections: LB / RB, LT / RT, Q / E or Page Up / Page Down.".into(),
            "Split screen needs two controllers and two different profiles.".into(),
            "Start pauses both views. Reconnect both controllers to resume.".into(),
            "Changed pads? Press Start on a new pad to claim a missing seat.".into(),
            String::new(),
            "# MOVEMENT AND VIEW".into(),
            "Left stick moves. Right stick looks. LT aims and RT fires.".into(),
            "Tap View for the map or hold it to see the standings.".into(),
        ];
        for (i, layout) in layouts.iter().take(if split { 2 } else { 1 }).enumerate() {
            let key = |action| layout.action_hint(action, true);
            lines.push(format!(
                "P{}    Use / reload: {}     Swap: {}     Camera: {}     Aim: {}",
                i + 1,
                key(SMART_USE),
                key(SWITCH),
                key(VIEW),
                if layout.toggle { "Toggle" } else { "Hold" }
            ));
            lines.push(format!(
                "      Wall sight: {}     Heal: {}     Support: {}",
                key(SIGHT),
                key(HEAL),
                key(SUPPORT)
            ));
        }
        if !split {
            let layout = &layouts[0];
            let key = |action| layout.action_hint(action, false);
            let labels = |index: usize| bindings::label(layout.keys[index]);
            lines.push("Mouse: left fires, right aims.".into());
            lines.push("Number pad 1-6: weapon slots.".into());
            lines.push(format!("Tap {}: map. Hold it or {}: standings.", labels(8), labels(29)));
            lines.push(format!(
                "Use: {}   Reload: {}   Swap: {}",
                key(USE),
                key(RELOAD),
                key(SWITCH)
            ));
            lines.push(format!(
                "Wall sight: {}   Heal: {}   Support: {}",
                key(SIGHT),
                key(HEAL),
                key(SUPPORT)
            ));
        }
        lines.extend(
            [
                "Tap Swap to switch. On a pad, hold Swap and point a stick to select.",
                "",
                "# FIGHT AND SURVIVE",
                "At an owned wall gun, tap Use for ammo or hold it for two seconds",
                "to upgrade. Buy a red dot with Wall sight on eligible guns.",
                "In Colditz, healing draws power from the amulet.",
                "Competitive Zombies rewards the most points left, not lifetime score.",
                "",
                "# MULTIPLAYER",
                "Free for All: 30 kills. Team Deathmatch: 100. Both last up to ten minutes.",
                "Search: recover the bomb, plant at A or B, then protect it.",
                "Defenders guard both sites and defuse the bomb before it detonates.",
                "Hardpoint: stay in the active circle and keep opponents out.",
                "",
                "# LOCAL PROGRESS",
                "Each profile has its own XP, awards, classes and Farm wallet.",
                "Use Profiles > Saves to export before switching devices.",
                "A PIN is optional. There is no online password recovery.",
                "",
                "# COMFORT AND SUPPORT",
                "Change bindings in Controls. Display includes motion, shake and FPS.",
                "If split play is slow, try Split Quality: Performance.",
                "Report the version, map, mode and steps. Never send a PIN or save.",
            ]
            .map(str::to_owned),
        );
        Self {
            heading: "HOW TO PLAY",
            zoom: 1.,
            lines,
            top: 0,
            more: None,
        }
    }

    pub(super) fn receipt(text: &str) -> Self {
        let mut lines = vec![];
        let mut line = String::new();
        for ch in text.chars() {
            if line.len() == 76 {
                lines.push(std::mem::take(&mut line));
            }
            line.push(if ch.is_ascii() { ch } else { '?' });
        }
        lines.push(line);
        Self {
            heading: "TRANSACTION",
            zoom: 1.,
            lines,
            top: 0,
            more: None,
        }
    }
    pub(super) fn matches(
        root: &Path,
        id: usize,
        roster: &Roster,
        wallet: Option<&farm::Wallet>,
    ) -> Self {
        let (mut lines, more) = history::history(root, id, roster).unwrap_or_else(|_| {
            (
                vec!["Match history unavailable. Records were not changed.".into()],
                None,
            )
        });
        if let Some(wallet) = wallet {
            lines.insert(
                1,
                format!(
                    "  {} SCORE POINTS    {} GOLD",
                    wallet.points,
                    farm::gold(wallet.gold)
                ),
            );
        }
        Self {
            heading: "MATCH HISTORY",
            zoom: 1.,
            lines,
            top: 0,
            more,
        }
    }
    pub(super) fn verifies_history(&self, owner: &str, shots: usize) -> bool {
        let expected = format!("SHOTS {shots} ");
        self.heading == "MATCH HISTORY"
            && self.lines.first().is_some_and(|line| line == owner)
            && self
                .lines
                .iter()
                .any(|line| line.trim_start().starts_with(&expected))
    }
    pub(super) fn feedback(bug: bool) -> Self {
        Self {
            heading: if bug { "REPORT A BUG" } else { "SUGGEST AN IMPROVEMENT" },
            lines: vec![
                "Could not open your email app. No message was sent.".into(),
                String::new(),
                format!("TO: {}", feedback::ADDRESS),
                feedback::subject(bug),
                String::new(),
                "Please do not include a PIN or save file.".into(),
            ],
            top: 0,
            more: None,
            zoom: 1.,
        }
    }
    pub(super) fn load(root: &Path, notes: bool) -> Result<Self, String> {
        let mut lines = Vec::new();
        let heading = if notes { "WHAT'S NEW" } else { "CREDITS" };
        if !notes {
            lines.extend(
                [
                    "DEATH HAND LITE",
                    "Developed by Joseph Leo Hickey III (JLH3)",
                    "Published by Melodium House",
                    "MelodiumHouse.com",
                    "",
                ]
                .map(str::to_owned),
            );
        }
        let files: &[&str] = if notes {
            &["PATCH_NOTES.md"]
        } else {
            &["LICENSE.txt", "THIRD_PARTY_NOTICES.txt"]
        };
        for file in files {
            let text =
                std::fs::read_to_string(root.join(file)).map_err(|e| format!("{file}: {e}"))?;
            let mut paragraph = String::new();
            for line in text.trim_start_matches('\u{feff}').lines() {
                if notes && line.starts_with("  ") && !line.trim().is_empty() {
                    paragraph.push(' ');
                    paragraph.push_str(line.trim());
                } else {
                    if !paragraph.is_empty() {
                        paragraph.push('\n');
                    }
                    paragraph.push_str(line);
                }
            }
            for raw in paragraph.lines() {
                let mut current = String::new();
                for word in raw.split_whitespace() {
                    if !current.is_empty() && current.len() + 1 + word.len() > 76 {
                        lines.push(std::mem::take(&mut current));
                    }
                    if !current.is_empty() {
                        current.push(' ');
                    }
                    for ch in word.chars() {
                        if current.len() >= 76 {
                            lines.push(std::mem::take(&mut current));
                        }
                        current.push(match ch {
                            '\u{2019}' | '\u{2018}' => '\'',
                            '\u{201c}' | '\u{201d}' => '"',
                            c if c.is_ascii() => c,
                            _ => '-',
                        });
                    }
                }
                lines.push(current);
            }
            lines.push(String::new());
        }
        Ok(Page {
            heading,
            zoom: 1.,
            lines,
            top: 0,
            more: None,
        })
    }
    pub(super) fn nav(&mut self, key: KeyCode) {
        let rows = self.rows();
        let end = self.lines.len().saturating_sub(rows);
        let target = match key {
            KeyCode::ArrowDown | KeyCode::KeyS => self.top + 1,
            KeyCode::ArrowUp | KeyCode::KeyW => self.top.saturating_sub(1),
            KeyCode::ArrowRight
            | KeyCode::KeyD
            | KeyCode::PageDown
            | KeyCode::Space
            | KeyCode::Enter => self.top + rows - 1,
            KeyCode::ArrowLeft | KeyCode::KeyA | KeyCode::PageUp => {
                self.top.saturating_sub(rows - 1)
            }
            KeyCode::Home => 0,
            KeyCode::End => end,
            _ => self.top,
        };
        if (target > end || (key == KeyCode::End && self.top == end))
            && let Some(mut reader) = self.more.take()
        {
            let before = self.lines.len();
            match reader.append(&mut self.lines) {
                Ok(true) => self.more = Some(reader),
                Ok(false) => (),
                Err(_) => {
                    self.lines.truncate(before);
                    self.lines
                        .push("Older records unavailable. Saved matches were not changed.".into());
                }
            }
            self.wrap_from(before);
        }
        self.top = if key == KeyCode::End {
            usize::MAX
        } else {
            target
        }
        .min(self.lines.len().saturating_sub(rows));
    }
    pub(super) fn paint(&self, ui: &mut Canvas, (x, y, k): (f32, f32, f32)) {
        ui.text(x, y + 6. * k, 3.1 * k * self.zoom, self.heading, GOLD);
        ui.rect(x, y + 51. * k, 912. * k, 423. * k, SLATE, 1.);
        for (i, line) in self.lines.iter().skip(self.top).take(self.rows()).enumerate() {
            ui.text(
                x + 18. * k,
                y + (63. + 23. * self.zoom * i as f32) * k,
                1.86 * k * self.zoom,
                line,
                if line.starts_with('#') { CYAN } else { WHITE },
            );
        }
        if self.is_notice() {
            ui.command(x+777.*k,y+499.*k,k,ui.menu_pad,("B","ESC","CLOSE",RED));
            return;
        }
        ui.text(
            x,
            y + 492. * k,
            1.7 * k,
            if ui.menu_pad { "<   PREVIOUS       NEXT   >    RS SCROLL" }
            else { "<   PREVIOUS       NEXT   >    WHEEL SCROLL" },
            CYAN,
        );
        ui.text(
            x + 527. * k,
            y + 492. * k,
            1.7 * k,
            &format!(
                "{} / {}{}",
                (self.top + self.rows()).min(self.lines.len()),
                self.lines.len(),
                if self.more.is_some() { "+" } else { "" }
            ),
            GRAY,
        );
        ui.command(x+777.*k,y+499.*k,k,ui.menu_pad,("B","ESC","BACK",RED));
    }
    pub(super) fn hit(&mut self, at: [f32; 2], (x, y, k): (f32, f32, f32)) -> bool {
        if k <= 0. || !(475. ..521.).contains(&((at[1] - y) / k)) {
            return false;
        }
        let col = (at[0] - x) / k;
        if (770.0..912.).contains(&col) {
            return true;
        }
        if !self.is_notice() && (0.0..310.).contains(&col) {
            self.nav(if col < 170. {
                KeyCode::PageUp
            } else {
                KeyCode::PageDown
            });
        }
        false
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use serde_json::json;
    use std::fs;

    #[test]
    fn split_and_email_notices_fit_and_close_without_paging() {
        for page in [Page::controllers_required(), Page::feedback(true), Page::feedback(false)] {
            let mut page = page.scaled(1.35);
            assert!(page.is_notice() && page.lines.len() <= page.rows());
            for key in [KeyCode::Enter, KeyCode::Space, KeyCode::Escape, KeyCode::NumpadEnter] {
                assert!(page.closes(key));
            }
            assert!(!page.hit([200., 499.], (0., 0., 1.)));
            assert!(page.hit([830., 499.], (0., 0., 1.)));
        }
        assert!(!Page::receipt("PAID").closes(KeyCode::Enter));
    }

    #[test]
    fn right_stick_arms_on_neutral_and_never_confirms_or_moves_on_connect() {
        let mut stick = ReaderStick::default();
        let t = Instant::now();
        let mut sample = |ms, axes: [Option<f64>; 2]| {
            stick.sample(&axes, t + std::time::Duration::from_millis(ms))
        };
        assert_eq!(sample(0, [Some(-1.), None]), 0);
        assert_eq!(sample(10, [Some(0.2), None]), 0);
        assert_eq!(sample(20, [Some(-0.8), Some(1.)]), XINPUT_GAMEPAD_DPAD_DOWN);
        assert_eq!(sample(250, [Some(-1.), Some(0.)]), 0);
        assert_eq!(sample(260, [Some(-1.), Some(0.)]), XINPUT_GAMEPAD_DPAD_DOWN);
        assert_eq!(sample(350, [Some(-1.), Some(0.)]), XINPUT_GAMEPAD_DPAD_DOWN);
        assert_eq!(sample(440, [Some(-1.), Some(1.)]), 0);
        assert_eq!(sample(450, [None, Some(0.8)]), XINPUT_GAMEPAD_DPAD_UP);
        assert_eq!(sample(550, [Some(-1.), Some(0.)]), 0);
    }

    #[test]
    fn large_text_wraps_without_losing_data_or_skipping_the_last_page() {
        let message = "ABC 1234 ".repeat(240);
        for percent in (100..=135).step_by(5) {
            let zoom = percent as f32 / 100.;
            let mut page = Page::receipt(&message).scaled(zoom);
            assert_eq!(page.lines.concat(), message);
            assert!(page.lines.iter().all(|line| line.chars().count() as f32 * 6. * 1.86 * zoom <= 876.));
            assert!(63. + ((page.rows() - 1) as f32 * 23. + 1.86 * 8.1) * zoom < 474.);
            let mut last = 0;
            while page.top + page.rows() < page.lines.len() {
                page.nav(KeyCode::PageDown);
                assert!(page.top > last && page.top < last + page.rows());
                last = page.top;
            }
            assert_eq!(page.top + page.rows(), page.lines.len());
        }
    }

    #[test]
    fn field_guide_uses_each_layout_and_scrolls_without_leaking_keyboard_prompts() {
        let mut layouts: [bindings::Layout; 2] = Default::default();
        assert!(layouts[0].rekey(15, KeyCode::BracketLeft));
        assert!(layouts[1].rebutton(2, XINPUT_GAMEPAD_LEFT_SHOULDER));
        for split in [true, false] {
            let mut page = Page::help(&layouts, split);
            assert!(page.lines.iter().all(|s| s.len() <= 76));
            let body = page.lines.join("\n");
            assert!(body.contains("P1    Use / reload: X"));
            assert_eq!(body.contains("P2    Use / reload: LB"), split);
            assert_eq!(body.contains("Use: ["), !split);
            assert_eq!(body.contains("Swap: Backtick"), !split);
            assert_eq!(body.contains("Mouse:"), !split);
            page.nav(KeyCode::PageDown);
            assert!(page.top > 0);
            page.nav(KeyCode::End);
            assert_eq!(page.top + ROWS, page.lines.len());
            assert!(page.hit([800., 500.], (0., 0., 1.)));
        }
    }
    #[test]
    fn ledger_details_wrap_and_scroll_to_the_last_character() {
        let label = format!("{}  -0.00000001 GOLD", "A".repeat(1600));
        let mut p = Page::receipt(&label);
        assert!(p.lines.iter().all(|s| s.len() <= 76));
        assert_eq!(p.lines.concat(), label);
        p.nav(KeyCode::PageDown);
        assert_eq!(p.top + ROWS, p.lines.len());
        p.nav(KeyCode::PageUp);
        assert_eq!(p.top, 0);
    }
    #[test]
    fn history_pages_cross_from_native_to_imported_without_replaying_either() {
        let root = std::env::temp_dir().join(format!(
            "history-pages-{}-{}",
            std::process::id(),
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap()
                .as_nanos()
        ));
        let native = root.join("run-1800000000000000000-3");
        fs::create_dir_all(&native).unwrap();
        fs::write(
            native.join("results.tsv"),
            "DeathHandLite.Rust.1\t2\n1\t0\t0\t0\t0\t0\n0\t80\t5\t1\t630\t0\nend\n",
        )
        .unwrap();
        fs::write(native.join("actions.tsv"),"#DeathHandLite.Match.1\tbunker\tdm\t2\t0\n#player\t1\t30\t5\t1\t630\t10\t80\n#end\t1\tfinished\t120\n").unwrap();
        let mut runs = vec![];
        for n in 1..=101 {
            runs.push(
                json!({"profileId":"a","status":"finished","mapId":format!("MAP{n:03}"),
                "score":n,"shotEvents":[1,2,3],"portable":[]}),
            );
            runs.push(json!({"profileId":"b","status":"finished","mapId":"OTHER"}));
        }
        let doc = json!({"Profiles":[{"Name":"Ada","Id":"a"},{"Name":"Ben","Id":"b"}],"World":{"runs":runs}});
        fs::write(root.join("base.dhlsave"), doc.to_string()).unwrap();
        let mut roster = Roster::default();
        roster[0].name = "Ada".into();
        roster[1].name = "Ben".into();
        let wallet = farm::Wallet {
            points: 123,
            gold: 150000000,
            ..Default::default()
        };
        let mut page = Page::matches(&root, 0, &roster, Some(&wallet));
        let count = |page: &Page| page.lines.iter().filter(|s| s.starts_with("# ")).count();
        assert!(page.lines[1].contains("123 SCORE POINTS    1.5 GOLD"));
        assert!(page.lines[2].contains("bunker") && page.lines[4].contains("SHOTS 30 "));
        assert_eq!(count(&page), 50);
        page.nav(KeyCode::End);
        page.nav(KeyCode::ArrowDown);
        assert_eq!(count(&page), 100);
        page.nav(KeyCode::End);
        assert!(!page.hit([260., 493.], (0., 0., 1.)));
        assert_eq!(count(&page), 102);
        assert!(page.more.is_none());
        assert!(page.lines.iter().all(|s| !s.contains("OTHER")));
        assert_eq!(
            page.lines.iter().filter(|s| s.contains("SHOTS 3 ")).count(),
            101
        );
        for n in 1..=101 {
            let key = format!("MAP{n:03}");
            assert_eq!(page.lines.iter().filter(|s| s.contains(&key)).count(), 1);
        }
        page.nav(KeyCode::Home);
        page.nav(KeyCode::Enter);
        assert_eq!(page.top, ROWS - 1);
        assert_eq!(count(&page), 102);
        assert!(page.hit([812., 493.], (0., 0., 1.)));
    }
}
