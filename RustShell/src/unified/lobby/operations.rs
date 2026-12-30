//! The six Windows Lite sections. Changing tabs never buys, deploys, or
//! switches a seat; only a deliberate action commits those choices.
use super::*;

pub(super) const SECTIONS: [(&str, &[Row]); 6] = [
    ("Play", &PLAY),
    (
        "Split Screen",
        &[
            Row::Seats,
            Row::PlayerOne,
            Row::PlayerTwo,
            Row::Rule,
            Row::Map,
            Row::Bots,
            Row::Skill,
            Row::Start,
            Row::Back,
        ],
    ),
    ("Farm", &[Row::Farm, Row::Back]),
    ("Records", &[Row::Records, Row::Awards, Row::Back]),
    (
        "Profiles",
        &[
            Row::Profile,
            Row::Edit,
            Row::Character,
            Row::CallSign,
            Row::Pin,
            Row::Awards,
            Row::Saves,
            Row::Back,
        ],
    ),
    (
        "Settings",
        &[
            Row::Display,
            Row::Audio,
            Row::Controls,
            Row::Controller,
            Row::Sensitivity,
            Row::Aim,
            Row::TextSize,
            Row::ControllerHints,
            Row::Help,
            Row::Credits,
            Row::History,
            Row::ReportBug,
            Row::Suggest,
            Row::Back,
        ],
    ),
];
const TOP: f32 = 113.;
const WIDTH: f32 = 433.;
const BAR: i32 = 9;
const SELECTED: i32 = 10;
const LINE: i32 = 11;
const TAB: f32 = 137.;
pub(super) const MAP_NAMES: [&str; MAPS.len()] = [
    "Facility Bunker",
    "Colditz Castle",
    "Dry Dock",
    "Lantern Row",
    "Alpine Switch",
    "Ochre Court",
    "Midway",
    "Painted Steps",
    "Brass Arcade",
];
const BRIEF: [&str; 6] = [
    "Fight through the waves. Keep your squad alive.",
    "Finish with the most unspent points.",
    "First to 30 kills or the leader after 10 minutes.",
    "First team to 100 kills or the lead at 10 minutes.",
    "Recover the bomb. Plant at A or B, or defend.",
    "Hold the rotating hill to score for your team.",
];

// A direction must have an actual rising edge. Never repeat an action,
// a newly connected stick that was already held, or a diagonal.
pub(super) fn repeat_scroll(
    state: &mut Option<(u16, Instant)>, now: Instant, held: u16, press: u16
) -> u16 {
    use std::time::Duration;
    if !matches!(held, XINPUT_GAMEPAD_DPAD_UP | XINPUT_GAMEPAD_DPAD_DOWN) {
        *state=None;
    } else if press == held {
        *state=Some((held,now+Duration::from_millis(385)));
    } else if let Some((direction,next)) = *state {
        if direction != held {
            *state=None;
        } else if now >= next {
            *state=Some((held,now+Duration::from_millis(110)));
            return held;
        }
    }
    0
}

fn step(count: usize) -> f32 {
    (356. / count.max(1) as f32).min(42.)
}
fn context(row: Row) -> &'static str {
    match row {
        Row::Aim => "Toggle keeps sights raised. Hold aims only while pressed.",
        Row::Controls => "Bindings, vertical sensitivity and stick inversion",
        Row::SplitQuality => "Split-screen resolution only. Solo stays unchanged.",
        Row::RenderScale => "3D detail only. Menus and HUD stay at native size.",
        Row::GameplayHud => "In-match layout for health, points and ammo",
        Row::Filtering => "Linear softens textures. Nearest keeps hard edges.",
        Row::ControllerHints => "Xbox prompts when navigating with a controller",
        Row::FrameRate => "Maximum frames per second",
        Row::Saves => "Export, import or switch careers",
        Row::Records => "Rankings, individual records and match history",
        Row::Farm => "Miners, gold, trading and card collection",
        Row::Pin => "Optional protection for this profile",
        Row::Credits => "Joseph Leo Hickey III  /  Melodium House",
        Row::History => "Windows and Android release history",
        Row::ReportBug | Row::Suggest => "Email draft to joseph@melodiumhouse.com",
        Row::TextSize => "Menu labels and reading panels",
        Row::Volume => "Overall game volume",
        _ => "",
    }
}
fn row_at(x: f32, y: f32, count: usize) -> Option<usize> {
    if !(0. ..WIDTH).contains(&x) || y < TOP {
        return None;
    }
    let offset = y - TOP;
    let row = (offset / step(count)) as usize;
    (row < count && offset % step(count) < step(count) - 3.).then_some(row)
}
fn tab_at(x: f32, y: f32) -> Option<usize> {
    if !(35. ..68.).contains(&y) || x < 45. {
        return None;
    }
    let i = ((x - 45.) / TAB) as usize;
    (i < SECTIONS.len() && (x - 45.) % TAB < TAB - 4.).then_some(i)
}

impl Lobby<'_> {
    pub(super) fn connected(&self) -> usize {
        self.buttons.iter().flatten().count()
    }
    pub(super) fn modal(&self) -> bool {
        self.map_picker.is_some()
            || self.transfers.is_some()
            || self.controls.is_some()
            || self.picker.is_some()
            || self.market.is_some()
            || self.gate.is_some()
            || self.rename.is_some()
            || self.page.is_some()
            || self.board.is_some()
            || self.results.is_some()
    }
    pub(super) fn submenu(&self) -> bool {
        self.bot_setup || self.class || self.displays.is_some() || self.audio_setup || self.quitting
    }
    pub(super) fn section(&mut self, index: usize) {
        self.section = index;
        self.class = false;
        self.bot_setup = false;
        self.displays = None;
        self.audio_setup = false;
        self.quitting = false;
        self.row = 0;
        self.parent_row = 0;
        self.unlocked = None;
        self.seat = 0;
    }
    pub(super) fn back(&mut self) {
        if self.submenu() {
            let parent = self.parent_row;
            let editor_seat = self.seat;
            self.section(self.section);
            if self.options.split && self.section < 2 {
                self.seat = editor_seat;
            }
            self.row = parent;
        } else if self.section != 0 {
            self.section(0);
        } else {
            self.parent_row = self.row;
            self.quitting = true;
            self.row = 0;
        }
    }
    pub(super) fn hit(&self) -> Option<usize> {
        let (x, y, k) = self.layout();
        row_at(
            (self.pointer[0] - x) / k,
            (self.pointer[1] - y) / k,
            self.rows().len(),
        )
    }
    pub(super) fn click_chrome(&mut self, events: &ActiveEventLoop) -> bool {
        let (x, y, k) = self.layout();
        let (u, v) = ((self.pointer[0] - x) / k, (self.pointer[1] - y) / k);
        if !self.submenu() && self.section < 2 && (
            (462. ..912.).contains(&u) && (184. ..364.).contains(&v)
            || self.current() == Row::Map && (788. ..912.).contains(&u) && (147. ..173.).contains(&v)
        )
        {
            self.open_maps();
        } else if !self.quitting
            && let Some(i) = tab_at(u, v)
        {
            self.section(i);
        } else if !self.quitting && (40. ..62.).contains(&v)
            && ((1. ..39.).contains(&u) || (872. ..910.).contains(&u))
        {
            self.nav(if u < 39. { KeyCode::PageUp } else { KeyCode::PageDown }, events);
        } else if (0. ..912.).contains(&u) && (479. ..521.).contains(&v) {
            if u < 144. {
                self.nav(KeyCode::Enter, events);
            } else if u < 292. {
                self.nav(KeyCode::Escape, events);
            } else if !self.quitting && (296. ..444.).contains(&u) {
                self.nav(KeyCode::KeyY, events);
            } else if !self.quitting && (444. ..592.).contains(&u) {
                self.nav(KeyCode::F1, events);
            } else {
                return false;
            }
        } else {
            return false;
        }
        true
    }

    pub(super) fn operator_preview(&self) -> Option<usize> {
        if self.modal() || self.current() == Row::Controller
            || !(self.class || (self.section == 4 && !self.submenu())) {
            return None;
        }
        let o = &self.options;
        let side = usize::from(self.class && self.current() == Row::Side);
        let weapon = o.kits[self.seat].guns(o.rule >= 2)[side].unwrap_or(0);
        let group = self.content.rules.weapons.get(weapon)?.art_group;
        let avatar = o.character(o.owners[self.seat]);
        (avatar < 3 && group < 8).then_some(avatar * 8 + group)
    }
    pub(super) fn paint_operations(
        &self,
        ui: &mut Canvas,
        (x, y, k): (f32, f32, f32),
        entries: &[(Row, String)],
    ) {
        let o = &self.options;
        let id = o.owners[self.seat];
        let profile = &self.roster[id];
        let (level, xp) = self.table.progress(profile.xp as i64);
        let player = profile.label(id);
        let pads = self.connected();
        let display = o.display_for(o.owners[0]);
        let pad = ui.menu_pad;
        let zoom = display.text_scale();
        let heading = if self.quitting {
            "EXIT GAME?"
        } else if self.class {
            "Create a class"
        } else if self.bot_setup {
            "Bot setup"
        } else if self.displays.is_some() {
            "Display and comfort"
        } else if self.audio_setup {
            "Audio"
        } else if self.section == 0 {
            "Operations"
        } else {
            SECTIONS[self.section].0
        };
        let rect = |ui: &mut Canvas, a: f32, b: f32, w: f32, h: f32, c| {
            ui.rect(x + a * k, y + b * k, w * k, h * k, c, 1.)
        };
        let label = |ui: &mut Canvas, a: f32, b: f32, w: f32, h: f32, s: &str, c| {
            ui.menu_text([x+a*k,y+b*k,w*k,h*zoom*k],false,s,c);
        };
        let center = |ui: &mut Canvas, a: f32, b: f32, w: f32, h: f32, s: &str, c| {
            ui.menu_text([x+a*k,y+b*k,w*k,h*zoom*k],true,s,c);
        };
        rect(ui, 0., 0., 5., 23., CYAN);
        label(ui, 16., 11., 320., 2.9, "DEATH HAND LITE", WHITE);
        label(
            ui,
            566.,
            10.,
            255.,
            1.9,
            &format!("P{}   {}", self.seat + 1, player),
            WHITE,
        );
        center(ui, 865., 10., 90., 1.9, &format!("LV {level}"), GOLD);
        rect(ui, 566., 24., 346., 3., LINE);
        rect(ui, 566., 24., 346. * xp as f32 / 1_000_000., 3., CYAN);
        rect(ui, 0., 35., 912., 33., BAR);
        for (i, (tab, _)) in SECTIONS.iter().enumerate() {
            let a = 45. + i as f32 * TAB;
            let focused = self.section == i;
            if focused {
                rect(ui, a, 35., TAB - 4., 33., SELECTED);
                rect(ui, a, 65., TAB - 4., 3., CYAN);
            }
            center(
                ui,
                a + 66.,
                51.,
                126.,
                1.83,
                tab,
                if focused { CYAN } else { GRAY },
            );
        }
        if !self.quitting {
            for (a, t) in [
                (1., if pad { "LB" } else { "PGUP" }),
                (872., if pad { "RB" } else { "PGDN" }),
            ] {
                ui.button(x+(a+19.)*k, y+51.*k, 44.*k, 30.*k, pad, t);
            }
        }
        label(ui, 0., 90., 420., 3.1_f32.min(3.6/zoom), heading, WHITE);
        let status = format!(
            "OFFLINE   /   {pads} CONTROLLER{}",
            if pads == 1 { "" } else { "S" }
        );
        label(
            ui,
            462.,
            91.,
            445.,
            1.7,
            &status,
            if o.split && pads < 2 { GOLD } else { CYAN },
        );
        let stride = step(entries.len());
        for (i, (r, value)) in entries.iter().enumerate() {
            let chosen = i == self.row;
            let top = TOP + i as f32 * stride;
            let b = top + (stride - 3.) * 0.5;
            // Dense loadouts still need padding even at the largest text size.
            let max_size = (stride - 4.) / (10.5 * zoom);
            let fg = if chosen { INK } else { WHITE };
            let accent = if chosen { INK } else { CYAN };
            let name = match r {
                Row::Records => "Leaderboard",
                Row::Edit if self.class => "Player",
                Row::Farm => "Mining farm",
                Row::Aim => "Aim mode",
                Row::Rule => "Game mode",
                Row::Profile if !self.class => "Switch profile",
                Row::Back if self.quitting => "Stay in game",
                Row::Seats if self.section == 1 => "Split screen",
                _ => LABELS[*r as usize],
            };
            let value = match r {
                Row::Seats if self.section == 1 => {
                    if o.split {
                        "ON"
                    } else {
                        "OFF"
                    }
                }
                Row::Map => MAP_NAMES[o.map],
                _ => value.as_str(),
            };
            let action = matches!(
                r,
                Row::Controls
                    | Row::PlayerOne
                    | Row::PlayerTwo
                    | Row::Display
                    | Row::Saves
                    | Row::Audio
                    | Row::Pin
                    | Row::CallSign
                    | Row::DefaultKit
                    | Row::Awards
            ) || value.is_empty()
                || (*r == Row::Seats && o.rule == 1)
                || (*r == Row::Edit && !o.split)
                || (*r == Row::Edit && !self.class)
                || (*r == Row::Farm && !o.split);
            rect(
                ui,
                0.,
                top,
                WIDTH,
                stride - 3.,
                if chosen {
                    if *r == Row::ConfirmQuit { RED } else { CYAN }
                } else {
                    SLATE
                },
            );
            label(
                ui,
                12.,
                b,
                if value.is_empty() { 375. } else { 138. },
                2.07_f32.min(max_size),
                name,
                fg,
            );
            if !action {
                center(ui, 165., b, 22., 2.2_f32.min(max_size), "<", fg);
                center(ui, 415., b, 22., 2.2_f32.min(max_size), ">", fg);
            }
            if !value.is_empty() {
                center(
                    ui,
                    290.,
                    b,
                    if action { 250. } else { 215. },
                    1.85_f32.min(max_size),
                    value,
                    accent,
                );
            } else if *r != Row::Back {
                center(ui, 415., b, 22., 2_f32.min(max_size), ">", accent);
            }
        }
        rect(ui, 446., TOP, 1., 352., LINE);
        let row = self.current();
        if !self.submenu() && self.section < 2 {
            label(ui, 462., 130., 443., 3.1_f32.min(3.5 / zoom), MAP_NAMES[o.map], WHITE);
            label(ui, 462., 160., 313., 1.95, NAMES[o.rule], GOLD);
            rect(ui, 462., 184., 450., 180., SLATE);
            maps::draw(ui, self.content.scene.minimap(), (x,y,k), [472.,194.,430.,160.]);
            if row == Row::Map {
                ui.command(x+788.*k, y+160.*k, k, pad, ("A","ENTER","MAPS", GREEN));
            }
            let brief = match row {
                Row::Bots => "Bot count, skill, revives and loot",
                Row::PlayerOne | Row::PlayerTwo => "Profile, loadout, operator and controls",
                Row::Seats if o.rule == 1 => "Competitive Zombies requires two players.",
                _ => BRIEF[o.rule],
            };
            label(ui, 462., 385., 448., 1.73, brief, WHITE);
            label(
                ui,
                462.,
                415.,
                448.,
                1.76,
                &format!(
                    "{}    /    {} BOTS    /    {}",
                    self.name(Row::Seats),
                    o.bots,
                    self.name(Row::Skill)
                ),
                GRAY,
            );
            if o.split {
                let text = if pads < 2 {
                    "Connect two controllers for split screen.".into()
                } else {
                    format!("P2   {}", self.roster[o.owners[1]].label(o.owners[1]))
                };
                label(
                    ui,
                    462.,
                    446.,
                    448.,
                    1.75,
                    &text,
                    if pads < 2 { GOLD } else { CYAN },
                );
            } else if row == Row::Rule {
                label(
                    ui,
                    462.,
                    446.,
                    448.,
                    1.75,
                    "Zombies and multiplayer modes",
                    CYAN,
                );
            } else {
                label(
                    ui,
                    462.,
                    446.,
                    448.,
                    1.75,
                    &format!(
                        "{} XP    /    {} KILLS    /    {} MATCHES",
                        profile.xp, profile.kills, profile.games
                    ),
                    CYAN,
                );
            }
        } else {
            label(
                ui,
                462.,
                138.,
                448.,
                2.9,
                if self.quitting {
                    "EXIT TO DESKTOP?"
                } else if self.class {
                    if row == Row::Controller { "CONTROLLER" } else { "OPERATOR" }
                } else {
                    LABELS[row as usize]
                },
                WHITE,
            );
            let subtitle = if self.quitting {
                "Close Death Hand Lite.".into()
            } else if self.class && row != Row::Controller {
                self.name(Row::Character)
            } else {
                self.name(row)
            };
            label(ui, 462., 177., 447., 2.12, &subtitle, GOLD);
            rect(ui, 462., 205., 450., 1., LINE);
            let detail = if self.quitting {
                vec![]
            } else if row == Row::Controller {
                vec![
                    format!("P{}    {}", self.seat + 1, self.name(row)),
                    "Solo    Keyboard and mouse stay active".into(),
                    "Split    Two separate pads required".into(),
                    "Missing or shared pad: auto assign in split".into(),
                ]
            } else if self.class {
                vec![
                    format!("CLASS    {}", self.name(Row::Slot)),
                    self.name(Row::Primary),
                    self.name(Row::Side),
                    format!("RED DOT    {}", self.name(Row::Optic)),
                    format!("PERK 1    {}",self.name(Row::Perk1)),
                    format!("PERK 2    {}",self.name(Row::Perk2)),
                ]
            } else if self.bot_setup {
                vec![
                    format!("ZOMBIES     {} ALLIES", self.name(Row::Squad)),
                    format!("MULTIPLAYER     {} BOTS", self.name(Row::Opponents)),
                    format!("SKILL     {}", self.name(Row::Skill)),
                ]
            } else if self.section == 2 {
                let account = o.owners[if o.split { self.wallet_seat } else { 0 }];
                let wallet = &self.shop.state.wallets[account];
                vec![
                    self.roster[account].label(account),
                    format!("{} SCORE POINTS", wallet.points),
                    format!("{} GOLD", farm::gold(wallet.gold)),
                    "Miners / Cards / Market / Ledger".into(),
                ]
            } else if self.displays.is_some() {
                vec![
                    format!("{}   /   {}", self.name(Row::WindowMode), self.name(Row::Resolution)),
                    format!("MONITOR    {}", self.name(Row::Monitor)),
                    format!("V-SYNC    {}    /    CAP    {}", self.name(Row::Sync),self.name(Row::FrameRate)),
                    format!("RENDER SCALE    {}", self.name(Row::RenderScale)),
                    format!("SPLIT SCREEN    {}",self.name(Row::SplitQuality)),
                    format!("HUD    {}",self.name(Row::GameplayHud)),
                ]
            } else if self.audio_setup {
                [Row::Volume, Row::Effects, Row::Voice, Row::Subtitles, Row::Mute]
                    .iter().map(|&r| format!("{}    {}",LABELS[r as usize], self.name(r))).collect()
            } else if self.section == 5 {
                vec![
                    format!("AUDIO    {}", self.name(Row::Audio)),
                    format!("LOOK SPEED    {}", self.name(Row::Sensitivity)),
                    format!("AIM    {}", self.name(Row::Aim)),
                    format!("TEXT SIZE    {}", self.name(Row::TextSize)),
                    format!("CONTROLLER HINTS    {}", self.name(Row::ControllerHints)),
                    format!("WINDOWS    {}", include_str!("../../../../Client/buildnumber.txt").trim()),
                ]
            } else {
                vec![
                    player,
                    format!("{} XP    /    {} MATCHES", profile.xp, profile.games),
                    format!("{} KILLS    /    {} DEATHS", profile.kills, profile.deaths),
                    format!("{} AWARDS", profile.awards.count_ones()),
                    format!("BEST SCORE    {}", profile.best_score),
                ]
            };
            for (i, line) in detail.iter().enumerate() {
                label(
                    ui,
                    462.,
                    234. + i as f32 * 36.,
                    if self.operator_preview().is_some() { 275. } else { 445. },
                    1.93,
                    line,
                    if i == 0 { CYAN } else { WHITE },
                );
            }
            let tip = context(row);
            if !tip.is_empty() {
                label(ui,462.,450.,448.,1.75,tip,CYAN);
            }
        }
        rect(ui, 0., 478., 912., 1., LINE);
        ui.commands(
            x,
            y + 500. * k,
            k,
            pad,
            if self.quitting { "CANCEL" } else { "BACK" },
        );
        if !self.quitting {
            ui.command(x+296.*k, y+500.*k, k, pad, ("Y", "Y", "CONTROLS", GOLD));
            ui.command(x+444.*k, y+500.*k, k, pad, ("X", "F1", "STATUS", BLUE));
        }
        if !self.quitting {
            ui.button(x+628.*k,y+500.*k,47.*k,38.*k,pad,if pad {"D-PAD"} else {"ARROWS"});
            label(ui,654.,500.,64.,1.65,"MOVE",GRAY);
            ui.button(x+753.*k,y+500.*k,38.*k,34.*k,pad,if pad {"LT"} else {"Q"});
            ui.button(x+795.*k,y+500.*k,38.*k,34.*k,pad,if pad {"RT"} else {"E"});
            label(ui,823.,500.,82.,1.65,"TABS",GRAY);
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn hold_scroll_requires_fresh_direction_and_never_repeats_confirm() {
        let base=Instant::now();
        let mut state=None;
        let mut key=|ms,held,press| repeat_scroll(&mut state,base+std::time::Duration::from_millis(ms),held,press);
        let d=XINPUT_GAMEPAD_DPAD_DOWN;
        assert_eq!(key(0,d,0),0);
        assert_eq!(key(500,d,0),0);
        assert_eq!(key(510,d,d),0);
        assert_eq!(key(850,d,0),0);
        assert_eq!(key(900,d,0),d);
        assert_eq!(key(950,d,0),0);
        assert_eq!(key(1010,d,0),d);
        assert_eq!(key(1120,d|XINPUT_GAMEPAD_A,XINPUT_GAMEPAD_A),0);
        assert_eq!(key(1600,d,0),0);
        assert_eq!(key(1700,XINPUT_GAMEPAD_A,XINPUT_GAMEPAD_A),0);
        assert_eq!(key(2800,XINPUT_GAMEPAD_A,0),0);
    }
    #[test]
    fn six_sections_and_all_accessible_rows_match_pointer_targets() {
        for (i, (_, rows)) in SECTIONS.iter().enumerate() {
            assert_eq!(tab_at(110. + i as f32 * TAB, 51.), Some(i));
            for row in 0..rows.len() {
                let y = TOP + step(rows.len()) * (row as f32 + 0.5);
                assert_eq!(row_at(408., y, rows.len()), Some(row));
            }
        }
        for r in [
            Row::Credits,
            Row::History,
            Row::ReportBug,
            Row::Suggest,
            Row::Awards,
            Row::Saves,
            Row::Display,
            Row::Controls,
            Row::Controller,
            Row::TextSize,
            Row::ControllerHints,
            Row::Farm,
            Row::Records,
            Row::PlayerTwo,
        ] {
            assert!(SECTIONS.iter().any(|(_, rows)| rows.contains(&r)));
        }
        assert!(row_at(0., 480., 14).is_none());
        assert!(tab_at(0., 8.).is_none());
    }
}
