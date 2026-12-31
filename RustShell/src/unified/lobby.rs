//! Keyboard, mouse and XInput all dispatch the same lobby commands.
use super::{
    hud::*,
    records::{MAX_PROFILES, Roster},
    *,
};
use death_hand_lite_shell::{
    arena::{WEAPON_CAP, can_mount_red_dot},
    classes::DOT_XP,
    content::MAPS,
    windows_profile::LevelTable,
};
use windows_sys::Win32::UI::Input::XboxController::*;

pub const NAMES: [&str; 6] = [
    "SURVIVAL",
    "COMPETITIVE ZOMBIES",
    "FREE FOR ALL",
    "TEAM DEATHMATCH",
    "SEARCH AND DESTROY",
    "HARDPOINT",
];
pub const RULES: [&str; 6] = [
    "survival",
    "competitive",
    "dm",
    "team",
    "search",
    "hardpoint",
];
const PERKS: [&str; 5] = [
    "OFF",
    "QUICK HANDS",
    "STEADY AIM",
    "ENDURANCE",
    "BLAST SHIELD",
];
const OPERATORS: [&str; 3] = ["BUNKER GUARD", "FIELD MEDIC", "SCAVENGER"];
use death_hand_lite_shell::classes::{self, GATES, SECOND_PERK};
mod album;
mod callsign;
mod controls;
mod gate;
mod history;
mod maps;
mod market;
mod operations;
mod feedback;
mod page;
pub(super) mod pause;
mod preferences;
mod profiles;
pub(super) mod results;
mod saves;
mod standings;
pub(super) fn mode(id: usize) -> (Mode, i32) {
    match id {
        0 => (Mode::Survival, 0),
        1 => (Mode::Competitive, 0),
        _ => (Mode::Deathmatch, (id - 2) as i32),
    }
}
#[derive(Default, Copy, Clone, Debug, PartialEq)]
pub struct Kit {
    main: Option<usize>,
    side: Option<usize>,
    perks: [usize; 2],
    // Primary, sidearm, or both. The old preview's bool true remains "all owned".
    optic: u8,
}
pub struct Options {
    pub owners: [usize; 2],
    pub split: bool,
    // Competitive Zombies needs two seats, even when passing through it on the way to MP.
    forced_split: bool,
    pub map: usize,
    pub rule: usize,
    pub bots: usize,
    saved_counts: [usize; 2],
    saved_maps: [usize; 2],
    last_mp_rule: usize,
    revives: bool,
    loot: bool,
    pub skill: usize,
    pub volume: u32,
    mixes: std::collections::BTreeMap<usize, audio::Mix>,
    pub kits: [Kit; 2],
    pub sensitivity: u32,
    pub toggle: bool,
    layouts: std::collections::BTreeMap<usize, bindings::Layout>,
    characters: std::collections::BTreeMap<usize, usize>,
    displays: std::collections::BTreeMap<usize, display::Settings>,
    pub(super) saved: std::collections::BTreeMap<String, serde_json::Value>,
    pub(super) selected: std::collections::BTreeMap<String, usize>,
    recalled: [Option<Kit>; 2],
}
impl Default for Options {
    fn default() -> Self {
        Self {
            owners: [0, 1],
            split: false,
            forced_split: false,
            map: 0,
            rule: 0,
            bots: 2,
            saved_counts: [2, 11],
            saved_maps: [0, 0],
            last_mp_rule: 0,
            revives: true,
            loot: true,
            skill: 0,
            volume: 50,
            mixes: Default::default(),
            kits: [Kit::default(); 2],
            sensitivity: 100,
            toggle: bindings::Layout::default().toggle,
            layouts: Default::default(),
            characters: Default::default(),
            displays: Default::default(),
            saved: Default::default(),
            selected: Default::default(),
            recalled: [None; 2],
        }
    }
}
fn cycle(n: usize, delta: isize, count: usize) -> usize {
    (n as isize + delta).rem_euclid(count as isize) as usize
}
fn required(g: &Content, i: usize) -> usize {
    let weapons = &g.rules.weapons;
    let w = &weapons[i];
    // MultiplayerArmory entries use their authored level, never the legacy curve.
    let n = weapons
        .iter()
        .filter(|w| w.unlock == 0 && w.id != "bunker_beacon70")
        .count();
    classes::unlock(i, w.unlock, w.id == "bunker_beacon70", n, 100)
}
impl Options {
    fn active_count(&self) -> usize {
        usize::from(self.rule >= 2)
    }
    fn maps(&self) -> [usize; 2] {
        let mut maps = self.saved_maps;
        maps[self.active_count()] = self.map;
        maps
    }
    fn mp_rule(&self) -> usize {
        self.rule.checked_sub(2).unwrap_or(self.last_mp_rule)
    }
    fn change_rule(&mut self, delta: isize) {
        self.saved_maps = self.maps();
        self.last_mp_rule = self.mp_rule();
        self.rule = cycle(self.rule, delta, RULES.len());
        self.map = self.saved_maps[self.active_count()];
        self.select_count();
    }
    fn select_count(&mut self) {
        self.bots = self.saved_counts[self.active_count()];
        self.constrain();
    }
    fn change_count(&mut self, group: usize, delta: isize) {
        let (min, max) = if group == 0 {
            (0, 3)
        } else {
            (usize::from(!self.split), 11 - usize::from(self.split))
        };
        let before = self.saved_counts[group].clamp(min, max);
        self.saved_counts[group] = min + cycle(before - min, delta, max + 1 - min);
        self.select_count();
    }
    fn max_bots(&self) -> usize {
        if self.rule < 2 {
            3
        } else {
            11 - usize::from(self.split)
        }
    }
    fn constrain(&mut self) {
        if self.rule == 1 && !self.split {
            self.split = true;
            self.forced_split = true;
        } else if self.rule != 1 && self.forced_split {
            self.split = false;
            self.forced_split = false;
        }
        if self.rule < 2 && self.map >= 2 {
            self.map = 0;
        }
        self.bots = self.bots.min(self.max_bots());
        if self.rule >= 2 && !self.split {
            self.bots = self.bots.max(1);
        }
    }
    pub fn apply(
        &self,
        g: &mut Match<'_>,
        content: &Content,
        roster: &Roster,
        levels: &LevelTable,
        lineup: &[usize],
    ) {
        g.skill = self.skill as i32;
        g.revives = self.revives;
        g.bot_loot = self.loot;
        let dm = self.rule >= 2;
        for seat in 0..g.players.len() {
            let profile = &roster[self.owners[seat]];
            let kit = self.kits[seat];
            let primary = kit.main.map_or(-1, |v| v as i32);
            let side = kit.side.unwrap_or(0);
            let perks = profile.perks(std::array::from_fn(|i| kit.perks.contains(&(i + 1))));
            let mastery = profile.kit(g);
            let mask = kit.dot_mask(dm);
            g.deploy(seat, primary, side as i32, perks, &mastery, mask);
            g.players[seat].character = self.character(self.owners[seat]);
        }
        let gates: Vec<_> = content
            .rules
            .weapons
            .iter()
            .enumerate()
            .map(|(i, w)| classes::bot_gate(dm, w.sidearm, i, w.unlock, required(content, i)))
            .collect();
        for (slot, &id) in lineup.iter().enumerate() {
            let profile = &roster[roster.humans() + id];
            let lv = levels.level(profile.xp);
            let rotation = if dm {
                profile.kills as usize % WEAPON_CAP
            } else {
                0
            };
            let choice = classes::select(&gates, lv, id, rotation);
            if let (Some(main), Some(side)) = (choice.primary, choice.side) {
                g.deploy_bot(
                    slot,
                    main,
                    side,
                    profile.perks(choice.perks),
                    profile.kit(g),
                );
            }
        }
    }
}
impl Kit {
    // A default multiplayer kit has a primary, but survival keeps the authored inventory and equips the pistol first.
    fn guns(self, dm: bool) -> [Option<usize>; 2] {
        [self.main.or(dm.then_some(1)), Some(self.side.unwrap_or(0))]
    }
    fn change_weapon(&mut self, dm: bool, side: bool, choice: Option<usize>) {
        let before = self.guns(dm);
        if side {
            self.side = choice;
            if choice.is_some() {
                self.main.get_or_insert(1);
            }
        } else {
            self.main = choice;
            if choice.is_none() {
                self.side = None;
            }
        }
        // The legacy "all unlocked" option is a policy, not a slot selection.
        if self.optic != 4 {
            for (pos, gun) in self.guns(dm).into_iter().enumerate() {
                if gun != before[pos] {
                    self.optic &= !(1 << pos);
                }
            }
        }
    }
    fn eligible(self, dm: bool, bank: &Content, profile: &records::Profile) -> u8 {
        let mut slots = 0;
        for (pos, gun) in self.guns(dm).into_iter().enumerate() {
            if let Some(w) = gun.and_then(|i| bank.rules.weapons.get(i))
                && can_mount_red_dot(&w.id)
                && profile.mastery.get(&w.id).copied().unwrap_or(0) >= DOT_XP
            {
                slots |= 1 << pos;
            }
        }
        slots
    }
    fn cycle_optic(&mut self, delta: isize, slots: u8) {
        if slots == 0 {
            return;
        }
        let mut next = self.optic;
        for _ in 0..5 {
            next = cycle(next as usize, delta, 5) as u8;
            if next == 4 || next & !slots == 0 {
                self.optic = next;
                break;
            }
        }
    }
    fn dot_mask(self, dm: bool) -> i32 {
        let [main, side] = self.guns(dm);
        let bit = |index: usize| 1i32.checked_shl(index as u32).unwrap_or(0);
        match self.optic {
            1 => main.map_or(0, bit),
            2 => side.map_or(0, bit),
            3 => main.map_or(0, bit) | side.map_or(0, bit),
            4 => -1,
            _ => 0,
        }
    }
}
#[derive(Copy, Clone, PartialEq)]
enum Row {
    Start,
    Rule,
    Map,
    Seats,
    Bots,
    Skill,
    Edit,
    Profile,
    Primary,
    Side,
    Perk1,
    Perk2,
    Optic,
    Volume,
    Sensitivity,
    Aim,
    Back,
    Quit,
    Records,
    Credits,
    History,
    Farm,
    Slot,
    Saves,
    CallSign,
    Pin,
    Squad,
    Opponents,
    Revives,
    Loot,
    Controls,
    Display,
    WindowMode,
    Resolution,
    Monitor,
    Sync,
    FrameRate,
    Character,
    Audio,
    Effects,
    Voice,
    Subtitles,
    ReduceMotion,
    ReduceShake,
    Corpses,
    RenderScale,
    Filtering,
    GameplayHud,
    DefaultKit,
    Mute,
    SplitQuality,
    Diagnostics,
    Help,
    Awards,
    PlayerOne,
    PlayerTwo,
    ConfirmQuit,
    Controller,
    TextSize,
    ControllerHints,
    ReportBug,
    Suggest,
}
fn layout(s: PhysicalSize<u32>) -> (f32, f32, f32) {
    let k = (s.width as f32 / 960.).min(s.height as f32 / 564.);
    (
        (s.width as f32 - 912. * k) * 0.5,
        (s.height as f32 - 520. * k) * 0.5,
        k,
    )
}
fn navigation(press: u16) -> Option<KeyCode> {
    [
        (XINPUT_GAMEPAD_B, KeyCode::Escape),
        (XINPUT_GAMEPAD_A, KeyCode::Enter),
        (XINPUT_GAMEPAD_X, KeyCode::KeyX),
        (XINPUT_GAMEPAD_Y, KeyCode::KeyY),
        (XINPUT_GAMEPAD_DPAD_UP, KeyCode::ArrowUp),
        (XINPUT_GAMEPAD_DPAD_DOWN, KeyCode::ArrowDown),
        (XINPUT_GAMEPAD_DPAD_LEFT, KeyCode::ArrowLeft),
        (XINPUT_GAMEPAD_DPAD_RIGHT, KeyCode::ArrowRight),
    ]
    .into_iter()
    .find_map(|(bit, key)| (press & bit != 0).then_some(key))
}
impl Row {
    fn audio_label(self, mix: audio::Mix) -> String {
        match self {
            Self::Volume => format!("{}%", mix.master / 10),
            Self::Effects => format!("{}%", mix.effects / 10),
            Self::Voice => format!("{}%", mix.voice / 10),
            Self::Mute => if mix.muted { "ON" } else { "OFF" }.into(),
            Self::Subtitles => if mix.subtitles { "ON" } else { "OFF" }.into(),
            _ => String::new(),
        }
    }
    fn adjust_audio(self, mix: &mut audio::Mix, delta: isize) {
        let step = |v: u32| (v as isize + delta * 100).clamp(0, 1000) as u32;
        match self {
            Self::Volume => mix.master = step(mix.master),
            Self::Effects => mix.effects = step(mix.effects),
            Self::Voice => mix.voice = step(mix.voice),
            Self::Mute => mix.muted = !mix.muted,
            Self::Subtitles => mix.subtitles = !mix.subtitles,
            _ => {}
        }
    }
    fn setting(self) -> Option<display::Setting> {
        use display::Setting::*;
        Some(match self {
            Self::WindowMode => Mode,
            Self::Resolution => Size,
            Self::Monitor => Screen,
            Self::Sync => Sync,
            Self::FrameRate => Limit,
            Self::ReduceMotion => Motion,
            Self::ReduceShake => Shake,
            Self::Corpses => Bodies,
            Self::RenderScale => Scale,
            Self::Filtering => Filter,
            Self::GameplayHud => Hud,
            Self::SplitQuality => SplitQuality,
            Self::Diagnostics => Diagnostics,
            _ => return None,
        })
    }
}
const AUDIO: [Row; 6] = [
    Row::Volume,
    Row::Effects,
    Row::Voice,
    Row::Subtitles,
    Row::Mute,
    Row::Back,
];
const DISPLAY: [Row; 14] = [
    Row::WindowMode,
    Row::Resolution,
    Row::Monitor,
    Row::Sync,
    Row::FrameRate,
    Row::ReduceMotion,
    Row::ReduceShake,
    Row::Corpses,
    Row::RenderScale,
    Row::Filtering,
    Row::SplitQuality,
    Row::Diagnostics,
    Row::GameplayHud,
    Row::Back,
];
const PLAY: [Row; 10] = [
    Row::Start,
    Row::Rule,
    Row::Map,
    Row::Seats,
    Row::Bots,
    Row::Skill,
    Row::Edit,
    Row::Profile,
    Row::Help,
    Row::Quit,
];
const CLASS: [Row; 15] = [
    Row::Edit,
    Row::Profile,
    Row::Slot,
    Row::Primary,
    Row::Side,
    Row::Perk1,
    Row::Perk2,
    Row::Optic,
    Row::CallSign,
    Row::Pin,
    Row::Controls,
    Row::Character,
    Row::DefaultKit,
    Row::Controller,
    Row::Back,
];
const BOT_SETUP: [Row; 6] = [
    Row::Squad,
    Row::Opponents,
    Row::Skill,
    Row::Revives,
    Row::Loot,
    Row::Back,
];
const LABELS: [&str; 62] = [
    "Start match",
    "Mode",
    "Map",
    "Players",
    "Bot setup",
    "Bot skill",
    "Create a class",
    "Profile",
    "Primary",
    "Sidearm",
    "Perk 1",
    "Perk 2",
    "Red dot",
    "Master",
    "Look speed",
    "ADS",
    "Return",
    "Quit",
    "Records",
    "Credits",
    "What's New",
    "Farm / market",
    "Class",
    "Saves",
    "Callsign",
    "Access PIN",
    "Zombie bots",
    "MP bots",
    "Bot revives",
    "Bot loot",
    "Controls",
    "Display",
    "Window mode",
    "Resolution",
    "Monitor",
    "V-Sync",
    "FPS cap",
    "Character",
    "Audio",
    "Effects",
    "Voice",
    "Subtitles",
    "Less motion",
    "Less shake",
    "Corpses",
    "Render scale",
    "Filtering",
    "Gameplay HUD",
    "Default kit",
    "Mute",
    "Split quality",
    "Diagnostics",
    "How to play",
    "Achievements",
    "Player one",
    "Player two",
    "Exit game",
    "Controller",
    "Text size",
    "Controller hints",
    "Report a bug",
    "Suggest an improvement",
];
// A newly connected pad may already be holding Confirm. Seed its state
// without activating a menu row, including on the first poll after Alt-Tab.
fn menu_edges(previous: &mut Option<u16>, current: Option<u16>) -> u16 {
    let edges = match (*previous, current) {
        (Some(old), Some(now)) => now & !old,
        _ => 0,
    };
    *previous = current;
    edges
}

pub struct Lobby<'a> {
    library: &'a library::Library,
    career: &'a library::Career,
    transfers: Option<saves::Panel>,
    pub switch: Option<library::Career>,
    gate: Option<gate::Gate>,
    rename: Option<callsign::Editor>,
    picker: Option<profiles::Picker>,
    controls: Option<controls::Editor>,
    unlocked: Option<usize>,
    market: Option<market::Panel>,
    cards_loaded: [Option<bool>; 2],
    shop: &'a mut farm::Farm,
    wallet_seat: usize,
    board: Option<standings::Standings>,
    pub(super) results: Option<results::Results>,
    page: Option<page::Page>,
    pub root: &'a Path,
    pub options: &'a mut Options,
    pub roster: &'a mut Roster,
    pub table: &'a LevelTable,
    screen: Option<Screen>,
    pub(super) incoming: Option<Screen>,
    pub content: Content,
    pub start: bool,
    pub returning: bool,
    pub error: Option<String>,
    row: usize,
    section: usize,
    parent_row: usize,
    quitting: bool,
    map_picker: Option<maps::Picker>,
    plans: [Option<death_hand_lite_shell::minimap::Layout>; MAPS.len()],
    operators: [bool; 24],
    pad_hints: bool,
    class: bool,
    bot_setup: bool,
    audio_setup: bool,
    displays: Option<display::Screens>,
    seat: usize,
    focused: bool,
    next_pad_poll: Instant,
    pad_poll: input::PadPoll,
    scroll: Option<(u16, Instant)>,
    reader_stick: page::ReaderStick,
    buttons: [Option<u16>; 4],
    raw_buttons: [Option<u16>; 4],
    triggers: [Option<u16>; 4],
    pointer: [f32; 2],
    check: bool,
}
impl<'a> Lobby<'a> {
    // These secondary panels share the same two actions below the list.
    fn footer_key(&self) -> Option<KeyCode> {
        if self.gate.is_some() || self.rename.is_some() || self.page.is_some()
            || self.controls.is_some() || self.map_picker.is_some()
            || self.board.as_ref().is_some_and(|b| b.finder.is_some())
            || self.market.as_ref().is_some_and(market::Panel::viewing_receipt)
        {
            return None;
        }
        let (x,y,k) = self.layout();
        let col = (self.pointer[0] - x) / k;
        let v = (self.pointer[1] - y) / k;
        let top = if self.picker.is_some() || self.board.is_some() { 508. } else { 500. };
        if !self.modal() || !(top-12. ..top+12.).contains(&v) { return None; }
        if (0. ..158.).contains(&col) { Some(KeyCode::Enter) }
        else if (172. ..312.).contains(&col) { Some(KeyCode::Escape) }
        else if self.picker.is_some() && (350. ..406.).contains(&col) { Some(KeyCode::PageUp) }
        else if self.picker.is_some() && (408. ..464.).contains(&col) { Some(KeyCode::PageDown) }
        else { None }
    }
    pub(super) fn offer_import(&mut self) {
        self.transfers = Some(saves::Panel::welcome());
    }

    pub(super) fn take_scene(self) -> Result<(Content, Screen), String> {
        let mut screen = self.screen.ok_or("Lobby lost its window")?;
        let size = screen.window.inner_size();
        if self.start && size.width > 0 && size.height > 0 {
            // Keep one map briefing on the front buffer during texture uploads.
            // It disappears with the first match frame; no timed interstitial.
            let (w, h) = (size.width as i32, size.height as i32);
            let (x, y, k) = layout(size);
            let ui = &mut screen.canvas;
            ui.begin(w, h);
            ui.rect(0., 0., w as f32, h as f32, INK, 1.);
            ui.rect(x, y + 186.*k, 5.*k, 22.*k, CYAN, 1.);
            ui.text(x + 14.*k, y + 189.*k, 2.1*k, "DEPLOYING", CYAN);
            ui.menu_text([x, y+251.*k, 360.*k, 4.4*k], false, operations::MAP_NAMES[self.options.map], WHITE);
            ui.menu_text([x, y+300.*k, 360.*k, 2.5*k], false, NAMES[self.options.rule], GOLD);
            maps::draw(ui, self.content.scene.minimap(), (x,y,k), [400.,94.,498.,358.]);
            screen.present_ui();
            if self.check {
                let mut frame = vec![0u8; (w * h * 4) as usize];
                unsafe {
                    gl::ReadPixels(0, 0, w, h, gl::RGBA, gl::UNSIGNED_BYTE, frame.as_mut_ptr().cast());
                }
                maps::verify_pixels(self.root, self.options.map, &frame, size)?;
                capture(&frame, size, Some(170))?;
            }
            screen.surface.swap_buffers(&screen.context).map_err(|e| e.to_string())?;
        }
        Ok((self.content, screen))
    }
    pub(super) fn leaving(&self) -> bool {
        self.start || self.switch.is_some()
    }
    pub fn new(
        root: &'a Path,
        options: &'a mut Options,
        roster: &'a mut Roster,
        table: &'a LevelTable,
        shop: &'a mut farm::Farm,
        library: &'a library::Library,
        career: &'a library::Career,
        check: bool,
    ) -> Result<Self, String> {
        let content = Content::load(root, MAPS[options.map], mode(options.rule).0)
            .map_err(|e| e.to_string())?;
        options.recall(&content, roster, table);
        Ok(Self {
            library,
            career,
            transfers: None,
            switch: None,
            gate: None,
            rename: None,
            picker: None,
            controls: None,
            unlocked: None,
            market: None,
            cards_loaded: [None; 2],
            shop,
            wallet_seat: 0,
            board: None,
            results: None,
            page: None,
            root,
            options,
            roster,
            table,
            content,
            screen: None,
            incoming: None,
            start: false,
            returning: false,
            error: None,
            row: 0,
            section: 0,
            parent_row: 0,
            quitting: false,
            map_picker: None,
            plans: Default::default(),
            operators: [false; 24],
            pad_hints: false,
            class: false,
            bot_setup: false,
            audio_setup: false,
            displays: None,
            seat: 0,
            focused: false,
            next_pad_poll: Instant::now(),
            pad_poll: Default::default(),
            scroll: None,
            reader_stick: Default::default(),
            buttons: [None; 4],
            raw_buttons: [None; 4],
            triggers: [None; 4],
            pointer: [0.; 2],
            check,
        })
    }
    fn rows(&self) -> &'static [Row] {
        if self.quitting {
            &[Row::Back, Row::ConfirmQuit]
        } else if self.audio_setup {
            &AUDIO
        } else if self.displays.is_some() {
            &DISPLAY
        } else if self.bot_setup {
            &BOT_SETUP
        } else if self.class {
            &CLASS
        } else {
            operations::SECTIONS[self.section].1
        }
    }
    fn current(&self) -> Row {
        self.rows()[self.row]
    }
    fn name(&self, r: Row) -> String {
        let o = &self.options;
        if let Some(screens) = &self.displays
            && let Some(field) = r.setting()
        {
            return screens.label(&o.display_for(o.owners[0]), field);
        }
        let kit = o.kits[self.seat];
        let profile = &self.roster[o.owners[self.seat]];
        match r {
            Row::PlayerOne | Row::PlayerTwo => {
                let owner = o.owners[usize::from(r == Row::PlayerTwo)];
                self.roster[owner].label(owner)
            }
            Row::Awards => format!("{} / 8",profile.awards.count_ones()),
            Row::Map => MAPS[o.map].replace('_', " "),
            Row::Saves => library::label(&self.career.id),
            Row::Pin => if profile.pin.is_some() {
                "Remove PIN"
            } else {
                "Set PIN"
            }
            .into(),
            Row::CallSign => profile.label(o.owners[self.seat]),
            Row::Character => OPERATORS[o.character(o.owners[self.seat])].into(),
            Row::Farm => {
                let seat = if o.split { self.wallet_seat } else { 0 };
                let id = o.owners[seat];
                format!("P{}  {}", seat + 1, self.roster[id].label(id))
            }
            Row::Rule => NAMES[o.rule].into(),
            Row::Seats => {
                if o.split {
                    "SPLIT SCREEN".into()
                } else {
                    "SOLO".into()
                }
            }
            Row::Bots => o.bots.to_string(),
            Row::Squad => o.saved_counts[0].to_string(),
            Row::Opponents => o.saved_counts[1]
                .clamp(usize::from(!o.split), 11 - usize::from(o.split))
                .to_string(),
            Row::Revives => if o.revives { "On" } else { "Off" }.into(),
            Row::Loot => if o.loot { "On" } else { "Off" }.into(),
            Row::Skill => ["MIXED", "ROOKIE", "VETERAN", "ELITE"][o.skill].into(),
            Row::Edit => {
                if self.class {
                    format!("P{}", self.seat + 1)
                } else {
                    "EDIT  >".into()
                }
            }
            Row::Profile => format!(
                "{}  LV {}",
                profile.label(o.owners[self.seat]),
                self.table.level(profile.xp)
            ),
            Row::Primary if o.rule < 2 && kit.main.is_none() => "MAP STARTERS".into(),
            Row::Primary | Row::Side => {
                let slot = usize::from(r == Row::Side);
                let idx = kit.guns(o.rule >= 2)[slot];
                idx.and_then(|i| self.content.rules.weapons.get(i))
                    .map_or("NONE".into(), |w| {
                        let xp = profile.mastery.get(&w.id).copied().unwrap_or(0);
                        let default = if [kit.main, kit.side][slot].is_none() {
                            "AUTO: "
                        } else {
                            ""
                        };
                        let label = format!("{default}{}", w.name);
                        if !can_mount_red_dot(&w.id) {
                            format!("{label} / FIXED")
                        } else if xp < DOT_XP {
                            format!("{label} / {xp}/{DOT_XP} XP")
                        } else {
                            label
                        }
                    })
            }
            Row::Slot => o.class_label(self.seat),
            Row::DefaultKit => if o.quick_kit(self.seat) {
                "EQUIPPED"
            } else {
                "EQUIP  >"
            }
            .into(),
            Row::Optic if o.quick_kit(self.seat) && o.rule >= 2 => "CUSTOM CLASS ONLY".into(),
            Row::Optic => {
                let slots = kit.eligible(o.rule >= 2, &self.content, profile);
                if slots == 0 {
                    "LOCKED / WEAPON LV 3".into()
                } else if kit.optic == 4 {
                    "ALL UNLOCKED".into()
                } else {
                    ["OFF", "PRIMARY", "SIDEARM", "BOTH"][(kit.optic & slots) as usize].into()
                }
            }
            Row::Perk1 | Row::Perk2 if o.quick_kit(self.seat) => "CUSTOM CLASS ONLY".into(),
            Row::Perk1 | Row::Perk2 => PERKS[kit.perks[usize::from(r == Row::Perk2)]].into(),
            Row::Audio if o.mix_for(o.owners[0]).muted => "P1  MUTED  >".into(),
            Row::Audio => format!("P1  {}%  >", o.mix_for(o.owners[0]).master / 10),
            Row::Volume | Row::Effects | Row::Voice | Row::Subtitles | Row::Mute => {
                r.audio_label(o.mix_for(o.owners[0]))
            }
            Row::Controls | Row::Display => "EDIT  >".into(),
            Row::TextSize => format!("{:.0}%", o.display_for(o.owners[0]).text_scale() * 100.),
            Row::ControllerHints => if o.display_for(o.owners[0]).controller_hints { "ON" } else { "OFF" }.into(),
            Row::Controller => {
                let device = o.layout_for(o.owners[self.seat]).device;
                match device {
                    bindings::Device::Auto => "AUTO".into(),
                    bindings::Device::Keyboard => "KEYBOARD / SOLO".into(),
                    _ => {
                        let s = device.slot().unwrap();
                        format!("PAD {}{}", s+1, if self.buttons[s].is_some() { "" } else { " / OFFLINE" })
                    }
                }
            }
            Row::Sensitivity => format!(
                "P{}  {}%",
                self.seat + 1,
                o.layout_for(o.owners[self.seat]).sensitivity
            ),
            Row::Aim => {
                format!(
                    "P{}  {}",
                    self.seat + 1,
                    if o.layout_for(o.owners[self.seat]).toggle {
                        "TOGGLE"
                    } else {
                        "HOLD"
                    }
                )
            }
            _ => String::new(),
        }
    }
    fn choose_profile(&mut self, id: usize) {
        let o = &mut self.options;
        let k = self.seat;
        if id >= self.roster.humans() || (o.split && id == o.owners[1 - k]) {
            return;
        }
        o.remember(&self.content);
        if id == o.owners[1 - k] {
            o.owners[1 - k] = o.owners[k];
        }
        o.owners[k] = id;
        o.recall(&self.content, self.roster, self.table);
        self.unlocked = None;
        self.picker = None;
        if k == 0
            && !self.check
            && let Some(screen) = &mut self.screen
        {
            display::Screens::read(&screen.window).apply(&o.display_for(id), screen);
        }
    }
    fn close_display(&mut self) {
        self.displays = None;
        self.unlocked = None;
        self.row = self.parent_row;
    }
    fn close_audio(&mut self) {
        self.audio_setup = false;
        self.unlocked = None;
        self.row = self.parent_row;
    }
    fn act(&mut self, delta: isize, activate: bool, events: &ActiveEventLoop) {
        let r = self.current();
        if r == Row::Map && activate {
            self.open_maps();
            return;
        }
        if activate && !self.submenu() {
            self.parent_row=self.row;
        }
        let o = &mut self.options;
        let k = self.seat;
        let profile = &self.roster[o.owners[k]];
        let lv = self.table.level(profile.xp);
        let quick = self.class && o.quick_kit(k);
        if quick
            && (matches!(r, Row::Perk1 | Row::Perk2)
                || (o.rule < 2 && matches!(r, Row::Primary | Row::Side))
                || (o.rule >= 2 && r == Row::Optic))
        {
            return;
        }
        let kit = &mut o.kits[k];
        if (r.setting().is_some()
            || matches!(
                r,
                Row::Primary
                    | Row::Side
                    | Row::Perk1
                    | Row::Perk2
                    | Row::Optic
                    | Row::Slot
                    | Row::DefaultKit
                    | Row::Controls
                    | Row::Controller
                    | Row::TextSize
                    | Row::ControllerHints
                    | Row::Character
                    | Row::Volume
                    | Row::Effects
                    | Row::Voice
                    | Row::Subtitles
                    | Row::Mute
                    | Row::Sensitivity
                    | Row::Aim
            ))
            && profile.pin.is_some()
            && self.unlocked != Some(o.owners[k])
        {
            self.gate = Some(gate::Gate::new(k, gate::Purpose::Kit(delta, activate)));
            return;
        }
        if matches!(r, Row::Profile | Row::Edit | Row::Back) {
            self.unlocked = None;
        }
        if let Some(field) = r.setting()
            && let Some(screen) = &mut self.screen
        {
            let monitors = display::Screens::read(&screen.window);
            let settings = o.displays.entry(o.owners[0]).or_default();
            monitors.change(settings, field, delta);
            if !self.check && matches!(r, Row::WindowMode | Row::Resolution | Row::Monitor) {
                monitors.apply(settings, screen);
            }
            self.displays = Some(monitors);
            return;
        }
        match r {
            Row::Audio if activate => {
                self.unlocked = None;
                self.seat = 0;
                self.row = 0;
                self.audio_setup = true;
            }
            Row::Back if self.audio_setup && activate => self.close_audio(),
            Row::Display if activate => {
                self.unlocked = None;
                self.seat = 0;
                self.row = 0;
                self.displays = Some(display::Screens::read(
                    &self.screen.as_ref().unwrap().window,
                ));
            }
            Row::Back if self.displays.is_some() && activate => self.close_display(),
            Row::Controls if activate => {
                self.controls = Some(controls::Editor::new(o.layout_for(o.owners[k])));
            }
            Row::Pin if activate => {
                self.gate = Some(gate::Gate::new(
                    k,
                    if profile.pin.is_some() {
                        gate::Purpose::Remove
                    } else {
                        gate::Purpose::Set
                    },
                ));
            }
            Row::CallSign if activate => {
                if profile.pin.is_some() {
                    self.gate = Some(gate::Gate::new(k, gate::Purpose::Rename));
                } else {
                    self.rename = Some(callsign::Editor::new());
                }
            }
            Row::Records if activate => {
                self.board = Some(standings::Standings::new(self.roster.humans()))
            }
            Row::Saves if activate => {
                self.transfers = Some(saves::Panel::new());
            }
            Row::Farm => {
                let seats = 1 + usize::from(o.split);
                self.wallet_seat %= seats;
                if activate {
                    let id = o.owners[self.wallet_seat];
                    if self.roster[id].pin.is_some() {
                        self.gate = Some(gate::Gate::new(self.wallet_seat, gate::Purpose::Wallet));
                    } else {
                        self.open_market(id);
                    }
                } else {
                    self.wallet_seat = cycle(self.wallet_seat, delta, seats);
                }
            }
            Row::Help if activate => {
                let layouts = o.owners.map(|owner| o.layout_for(owner));
                self.page = Some(page::Page::help(&layouts, o.split)
                    .scaled(o.display_for(o.owners[0]).text_scale()));
            }
            Row::ReportBug | Row::Suggest if activate => {
                if self.check || !feedback::compose(r == Row::ReportBug) {
                    self.page = Some(page::Page::feedback(r == Row::ReportBug)
                        .scaled(o.display_for(o.owners[0]).text_scale()));
                }
            }
            Row::Credits | Row::History if activate => {
                match page::Page::load(self.root, r == Row::History) {
                    Ok(page) => self.page = Some(page.scaled(o.display_for(o.owners[0]).text_scale())),
                    Err(e) => {
                        self.error = Some(e);
                        events.exit();
                    }
                }
            }
            Row::Quit if activate => {
                self.quitting = true;
                self.row = 0;
            }
            Row::ConfirmQuit if activate => events.exit(),
            Row::Awards if activate => {
                self.page = Some(page::Page::awards(&profile.label(o.owners[k]),profile.awards)
                    .scaled(o.display_for(o.owners[0]).text_scale()));
            }
            Row::PlayerOne | Row::PlayerTwo if activate => {
                self.seat = usize::from(r == Row::PlayerTwo);
                o.forced_split = false;
                if !o.split {
                    o.split = true;
                    o.select_count();
                }
                self.unlocked = None;
                self.class = true;
                self.row = 1;
            }
            Row::Start if activate => self.request_start(0, events),
            Row::Rule | Row::Map => {
                o.remember(&self.content);
                if r == Row::Rule {
                    o.change_rule(delta);
                } else {
                    o.map = cycle(o.map, delta, o.map_count());
                }
                o.constrain();
                if !o.split {
                    self.seat = 0;
                }
                match Content::load(self.root, MAPS[o.map], mode(o.rule).0) {
                    Ok(c) => {
                        o.recall(&c, self.roster, self.table);
                        self.content = c
                    }
                    Err(e) => {
                        self.error = Some(e.to_string());
                        events.exit();
                    }
                }
            }
            Row::Seats => {
                if o.rule == 1 {
                    self.row = self.rows().iter().position(|r| *r == Row::Rule).unwrap_or(self.row);
                    return;
                }
                o.split = !o.split;
                o.select_count();
                self.seat = 0;
            }
            Row::Bots if activate => {
                self.bot_setup = true;
                self.row = o.active_count();
            }
            Row::Bots => o.change_count(o.active_count(), delta),
            Row::Squad => o.change_count(0, delta),
            Row::Opponents => o.change_count(1, delta),
            Row::Revives => o.revives = !o.revives,
            Row::Loot => o.loot = !o.loot,
            Row::Back if self.bot_setup && activate => {
                self.bot_setup = false;
                self.row = self.parent_row;
            }
            Row::Skill => o.skill = cycle(o.skill, delta, 4),
            Row::Edit if self.class => {
                if o.split {
                    self.seat = 1 - self.seat;
                }
            }
            Row::Edit if activate => {
                self.class = true;
                self.row = 1;
            }
            Row::Profile if activate => {
                self.picker = Some(profiles::Picker::new(
                    o.owners[k],
                    self.roster.humans(),
                    o.split.then_some(o.owners[1 - k]),
                ));
            }
            Row::Profile => {
                let mut id = cycle(o.owners[k], delta, self.roster.humans());
                if o.split && id == o.owners[1 - k] {
                    id = cycle(id, delta, self.roster.humans());
                }
                self.choose_profile(id);
            }
            Row::Primary | Row::Side => {
                let side = r == Row::Side;
                let mut choices: Vec<_> = std::iter::once(None)
                    .chain(
                        self.content
                            .rules
                            .weapons
                            .iter()
                            .enumerate()
                            .filter(|(i, w)| {
                                (o.rule >= 2 || w.unlock == 0)
                                    && w.sidearm == side
                                    && lv >= required(&self.content, *i)
                            })
                            .map(|(i, _)| Some(i)),
                    )
                    .collect();
                choices[1..].sort_by_key(|i| required(&self.content, i.unwrap()));
                let field = if side { kit.side } else { kit.main };
                let n = choices.iter().position(|v| *v == field).unwrap_or(0);
                kit.change_weapon(o.rule >= 2, side, choices[cycle(n, delta, choices.len())]);
            }
            Row::Perk1 | Row::Perk2 => {
                let p = usize::from(r == Row::Perk2);
                if p == 1 && lv < SECOND_PERK {
                    return;
                }
                let mut v = kit.perks[p];
                loop {
                    v = cycle(v, delta, 5);
                    if v == 0 || lv >= GATES[v - 1] && kit.perks[1 - p] != v {
                        break;
                    }
                }
                kit.perks[p] = v;
            }
            Row::DefaultKit if activate => {
                o.remember(&self.content);
                o.select_default(k);
                o.recall(&self.content, self.roster, self.table);
            }
            Row::Slot => {
                o.remember(&self.content);
                o.change_class(k, delta);
                o.recall(&self.content, self.roster, self.table);
            }
            Row::Optic => {
                let slots = kit.eligible(o.rule >= 2, &self.content, profile);
                kit.cycle_optic(delta, slots);
                if quick && kit.optic == 4 {
                    kit.cycle_optic(delta, slots);
                }
            }
            Row::Character => {
                let owner = o.owners[k];
                o.characters
                    .insert(owner, cycle(o.character(owner), delta, OPERATORS.len()));
            }
            Row::Volume | Row::Effects | Row::Voice | Row::Subtitles | Row::Mute => {
                let id = o.owners[0];
                let mut mix = o.mix_for(id);
                r.adjust_audio(&mut mix, delta);
                o.mixes.insert(id, mix);
            }
            Row::TextSize | Row::ControllerHints => {
                let settings = o.displays.entry(o.owners[0]).or_default();
                if r == Row::TextSize {
                    settings.adjust_text(delta, activate);
                } else {
                    settings.controller_hints = !settings.controller_hints;
                }
                self.unlocked = None;
            }
            Row::Sensitivity | Row::Aim | Row::Controller => {
                let id = o.owners[k];
                let mut layout = o.layout_for(id);
                if r == Row::Controller {
                    layout.device = layout.device.step(delta);
                } else if r == Row::Aim {
                    layout.toggle = !layout.toggle;
                } else {
                    controls::speed(&mut layout, delta);
                }
                o.layouts.insert(id, layout);
                if !self.class {
                    self.unlocked = None;
                }
            }
            Row::Back if activate => {
                self.back();
            }
            _ => {}
        }
    }

    fn layout(&self) -> (f32, f32, f32) {
        layout(self.screen.as_ref().unwrap().window.inner_size())
    }
    fn paint(&mut self) -> Result<(), String> {
        let (x, y, k) = self.layout();
        if k <= 0. {
            return Ok(());
        }
        let mut screen = self.screen.take().unwrap();
        let result = self.paint_frame(&mut screen,(x,y,k));
        self.screen = Some(screen);
        result
    }
    fn paint_frame(&mut self,screen:&mut Screen,(x,y,k):(f32,f32,f32))->Result<(),String>{
        let entries: Vec<_> = self
            .rows()
            .iter()
            .copied()
            .map(|r| (r, self.name(r)))
            .collect();
        let size = screen.window.inner_size();
        let (w, h) = (size.width as i32, size.height as i32);
        let ui = &mut screen.canvas;
        ui.begin(w, h);
        // Incidental mouse/keyboard traffic must not hide an attached controller.
        let pad = (self.connected() > 0 || (self.check && self.pad_hints))
            && self.options.display_for(self.options.owners[0]).controller_hints;
        ui.menu_pad = pad;
        ui.rect(0., 0., w as f32, h as f32, INK, 1.);
        if let Some(panel) = &self.map_picker {
            let id = panel.preview(self.options.map);
            let plan = if id == self.options.map {
                self.content.scene.minimap()
            } else {
                // Decode only the scene on first focus. Browsing never equips a kit or loads textures.
                if self.plans[id].is_none() {
                    let bytes = std::fs::read(self.root.join(MAPS[id]).join("scene.dhs"))
                        .map_err(|e| e.to_string())?;
                    let scene = death_hand_lite_shell::Scene::decode(&bytes).map_err(|e| e.to_string())?;
                    self.plans[id] = Some(scene.minimap().clone());
                }
                self.plans[id].as_ref().unwrap()
            };
            panel.paint(ui, (x,y,k), self.options, plan);
        } else if let Some(panel) = &self.controls {
            let id = self.options.owners[self.seat];
            panel.paint(ui, (x, y, k), &self.roster[id].label(id), self.seat, pad);
        } else if let Some(panel) = &self.picker {
            panel.paint(ui, self.roster, self.table, self.seat, (x, y, k));
        } else if let Some(panel) = &self.transfers {
            panel.paint(ui, self.career, (x, y, k));
        } else if let Some(panel) = &self.market {
            panel.paint(ui, self.shop, self.roster, (x, y, k));
        } else if let Some(page) = &self.page {
            page.paint(ui, (x, y, k));
        } else if let Some(board) = &self.board {
            board.paint(ui, self.roster, self.table, (x, y, k));
        } else if let Some(panel) = &self.results {
            panel.paint(ui, self.roster, self.table, (x, y, k));
        } else {
            self.paint_operations(ui,(x,y,k),&entries);
        }
        if let Some(editor) = &self.rename {
            ui.rect(0., 0., w as f32, h as f32, INK, 0.94);
            let id = self.options.owners[self.seat];
            let name = self.roster[id].label(id);
            editor.paint(
                ui,
                (x, y, k),
                if self.picker.is_some() {
                    "NEW PROFILE"
                } else {
                    &name
                },
            );
        } else if let Some(gate) = &self.gate {
            ui.rect(0., 0., w as f32, h as f32, INK, 0.94);
            let id = gate.profile(self.options);
            gate.paint(ui, x, y, k, &self.roster[id].label(id));
        }
        screen.present_ui();
        if let Some(art) = self.operator_preview() {
            let slot = 300 + art;
            if !self.operators[art] {
                textures::upload(&mut screen.renderer, self.root, &[(slot, format!("actor-{art}.png"))])?;
                self.operators[art] = true;
            }
            unsafe {
                screen.renderer.preview_frame(slot, w, h, [x+752.*k, y+224.*k, 156.*k, 205.*k], 7, 8);
            }
        }
        let card = self
            .market
            .as_ref()
            .and_then(|panel| panel.card(&self.shop.state));
        if let Some((slot, _)) = card {
            let loaded = self.cards_loaded[slot].get_or_insert_with(|| {
                let name = ["pink-card.png", "red-card.png"][slot];
                textures::upload(&mut screen.renderer, self.root, &[(slot, name.to_string())])
                    .is_ok()
            });
            if *loaded {
                unsafe {
                    screen.renderer.card(
                        slot,
                        w,
                        h,
                        [x + 620. * k, y + 52. * k, 276. * k, 265. * k],
                    );
                }
            } else if self.check {
                return Err("Missing card artwork".into());
            }
        }
        if self.check {
            let mut frame = vec![0u8; (w * h * 4) as usize];
            unsafe {
                gl::ReadPixels(
                    0,
                    0,
                    w,
                    h,
                    gl::RGBA,
                    gl::UNSIGNED_BYTE,
                    frame.as_mut_ptr().cast(),
                );
            }
            if unsafe { gl::GetError() } != gl::NO_ERROR
                || frame.chunks_exact(4).filter(|p| p[0] > 220).count() < 1200
            {
                return Err("Empty lobby".into());
            }
            capture(
                &frame,
                size,
                Some(if let Some(panel) = &self.map_picker {
                    let id = panel.preview(self.options.map);
                    maps::verify_pixels(self.root, id, &frame, size)?;
                    180 + id as u8
                } else if let Some(panel) = &self.controls {
                    panel.capture_id()
                } else if self.audio_setup {
                    232
                } else if self.displays.is_some() {
                    229
                } else if self.bot_setup {
                    215
                } else if self.section == 5 && self.current() == Row::ControllerHints && !self.modal() {
                    255
                } else if self.picker.is_some() {
                    if self.rename.is_some() { 228 } else { 227 }
                } else if self.rename.is_some() {
                    213
                } else if self.gate.is_some() {
                    214
                } else if let Some(panel) = &self.transfers {
                    panel.capture_id()
                } else if self
                    .market
                    .as_ref()
                    .is_some_and(market::Panel::viewing_receipt)
                {
                    247
                } else if self.market.as_ref().is_some_and(market::Panel::browsing) {
                    233
                } else if let Some((slot, _)) = card {
                    225 + slot as u8
                } else if self.market.is_some() {
                    209
                } else if self.page.is_some() {
                    if let Some(board) = self.board.as_ref() {
                        if board.capture_id() == 245 { 252 } else { 216 }
                    } else if entries
                        .get(self.row)
                        .is_some_and(|(row, _)| *row == Row::Help)
                    {
                        251
                    } else {
                        match self.current() {
                            Row::Credits => 207,
                            Row::History => 208,
                            Row::ReportBug => 189,
                            Row::Suggest => 190,
                            Row::Start => 191,
                            _ => 253,
                        }
                    }
                } else if let Some(board) = self.board.as_ref() {
                    board.capture_id()
                } else if self.results.is_some() {
                    239
                } else if self.returning {
                    205
                } else if self.class && CLASS[self.row] == Row::Character {
                    230
                } else if self.class {
                    204
                } else if self.pad_hints && self.section < 2 && self.options.map >= 2 {
                    254
                } else if self.shop.state.wallets[1].crew {
                    if self.career.id == "original" {
                        218
                    } else {
                        217
                    }
                } else {
                    203
                }),
            )?;
        }
        screen
            .surface
            .swap_buffers(&screen.context)
            .map_err(|e| e.to_string())
    }
    fn open_market(&mut self, id: usize) {
        let zoom = self.options.display_for(self.options.owners[0]).text_scale();
        self.market = Some(market::Panel::new(id, self.shop, zoom));
        self.shop.state.apply_mining_awards(self.roster);
    }
    fn shortcut_controls(&mut self) {
        let id = self.options.owners[self.seat];
        if self.roster[id].pin.is_some() && self.unlocked != Some(id) {
            self.gate = Some(gate::Gate::new(self.seat, gate::Purpose::Controls));
        } else {
            self.controls = Some(controls::Editor::new(self.options.layout_for(id)));
        }
    }
    fn nav(&mut self, key: KeyCode, events: &ActiveEventLoop) {
        let key = if key == KeyCode::NumpadEnter
            && !self.controls.as_ref().is_some_and(controls::Editor::capturing)
        { KeyCode::Enter } else { key };
        if let Some(panel) = &mut self.map_picker {
            match panel.nav(key) {
                maps::Action::Stay => (),
                maps::Action::Cancel => self.map_picker = None,
                maps::Action::Select(id) => {
                    self.map_picker = None;
                    if id != self.options.map {
                        self.act(id as isize - self.options.map as isize, false, events);
                    }
                }
            }
            return;
        }
        if let Some(panel) = &mut self.controls {
            match panel.nav(key) {
                controls::Action::Save => {
                    self.options
                        .layouts
                        .insert(self.options.owners[self.seat], panel.draft.clone());
                    self.controls = None;
                }
                controls::Action::Cancel => self.controls = None,
                controls::Action::Stay => {}
            }
            return;
        }
        if let Some(editor) = self.rename.as_mut() {
            let creating = self.picker.is_some();
            let id = self.options.owners[self.seat];
            match editor.nav(key, |name| {
                if creating {
                    return self.shop.new_profile(self.roster, name);
                }
                self.roster.edit(
                    &self.career.path,
                    id,
                    Some(name),
                    self.roster[id].pin.clone(),
                )?;
                Ok(id)
            }) {
                callsign::Action::Stay => {}
                callsign::Action::Cancel => self.rename = None,
                callsign::Action::Saved(id) => {
                    self.rename = None;
                    if creating {
                        self.choose_profile(id);
                    }
                }
            }
            return;
        }
        if let Some(picker) = self.picker.as_mut() {
            match picker.nav(key) {
                profiles::Action::Close => self.picker = None,
                profiles::Action::Select(id) => self.choose_profile(id),
                profiles::Action::Create => self.rename = Some(callsign::Editor::new()),
                profiles::Action::Stay => {}
            }
            return;
        }
        if let Some(panel) = self.transfers.as_mut() {
            match panel.nav(key, self.library, self.career, || {
                self.options.store(&self.career.path, &self.content)
            }) {
                saves::Action::Close => self.transfers = None,
                saves::Action::Switch(target) => {
                    self.switch = Some(target);
                    events.set_control_flow(winit::event_loop::ControlFlow::Poll);
                }
                saves::Action::Stay => {}
            }
            return;
        }
        if let Some(panel) = self.market.as_mut() {
            let height = self.shop.state.height;
            if panel.nav(key, self.shop) {
                self.market = None;
            }
            if self.shop.state.height != height {
                self.shop.state.apply_mining_awards(self.roster);
            }
            return;
        }
        if let Some(page) = self.page.as_mut() {
            if page.closes(key) {
                self.reader_stick = Default::default();
                self.page = None;
            } else {
                page.nav(key);
            }
            return;
        }
        if let Some(board) = self.board.as_mut() {
            if board.find_key(key, self.roster) {
                return;
            }
            if key == KeyCode::Escape {
                self.board = None;
            } else if key == KeyCode::KeyY {
                board.period(&self.career.path, self.roster);
            } else if matches!(key, KeyCode::Enter | KeyCode::NumpadEnter | KeyCode::Space) {
                if let Some(id) = board.profile(self.roster) {
                    self.page = Some(page::Page::matches(
                        &self.career.path,
                        id,
                        self.roster,
                        self.shop.state.wallets.get(id),
                    ).scaled(self.options.display_for(self.options.owners[0]).text_scale()));
                }
            } else {
                board.navigate(key, &self.career.path, self.roster);
            }
            return;
        }
        if self.gate.is_some() {
            self.gate_key(key, events);
            return;
        }
        if let Some(panel) = self.results.as_mut() {
            match panel.input(key) {
                results::Action::Stay => {}
                results::Action::Close => self.results = None,
                results::Action::Records => {
                    self.board = Some(standings::Standings::new(self.roster.humans()))
                }
                results::Action::Again => self.request_start(0, events),
            }
            return;
        }
        match key {
            KeyCode::KeyY if !self.quitting => self.shortcut_controls(),
            KeyCode::KeyX | KeyCode::F1 if !self.quitting => {
                self.page = Some(page::Page::status(self));
            }
            KeyCode::PageUp | KeyCode::PageDown | KeyCode::Tab | KeyCode::KeyQ | KeyCode::KeyE if !self.quitting => {
                let d = if matches!(key, KeyCode::PageUp | KeyCode::KeyQ) { -1 } else { 1 };
                self.section(cycle(self.section, d, operations::SECTIONS.len()));
            }
            KeyCode::Home => self.row = 0,
            KeyCode::End => self.row = self.rows().len() - 1,
            KeyCode::ArrowUp | KeyCode::KeyW => self.row = cycle(self.row, -1, self.rows().len()),
            KeyCode::ArrowDown | KeyCode::KeyS => self.row = cycle(self.row, 1, self.rows().len()),
            KeyCode::ArrowLeft | KeyCode::KeyA => self.act(-1, false, events),
            KeyCode::ArrowRight | KeyCode::KeyD => self.act(1, false, events),
            KeyCode::Enter | KeyCode::NumpadEnter | KeyCode::Space => self.act(1, true, events),
            KeyCode::Escape => {
                self.back();
            }
            _ => {}
        }
    }
    fn pads(&mut self, events: &ActiveEventLoop) {
        let before = self.connected();
        let mut press = 0;
        let mut tabs = 0;
        let mut axes = [None; 4];
        let mut physical = 0;
        let mut disconnected = false;
        let now = Instant::now();
        for (slot, old) in self.buttons.iter_mut().enumerate() {
            let pad = self.pad_poll.read(slot as u32, now);
            axes[slot] = pad.as_ref().map(|p| p.sThumbRY as f64 / 32768.);
            disconnected |= self.raw_buttons[slot].is_some() && pad.is_none();
            physical |= menu_edges(
                &mut self.raw_buttons[slot],
                pad.as_ref().map(|p| p.wButtons),
            );
            press |= menu_edges(old, pad.as_ref().map(input::menu_buttons));
            tabs |= menu_edges(&mut self.triggers[slot], pad.as_ref().map(input::lobby_tabs));
        }
        if !self.modal() && press == 0 && tabs.count_ones() == 1 {
            press = tabs;
        }
        let held = self.buttons.iter().flatten().fold(0u16, |a,&b| a | b);
        let reading = self.page.as_ref().is_some_and(|p| !p.is_notice())
            || self.market.as_ref().is_some_and(market::Panel::viewing_receipt);
        if reading && held == 0 && press == 0 {
            press = self.reader_stick.sample(&axes, Instant::now());
        } else {
            self.reader_stick = Default::default();
        }
        let allow_scroll = self.gate.is_none()
            && self.rename.is_none()
            && !self.quitting
            && !self.controls.as_ref().is_some_and(|c| c.capturing())
            && !self.board.as_ref().is_some_and(|b| b.finder.is_some());
        press |= operations::repeat_scroll(&mut self.scroll, Instant::now(),
            if allow_scroll { held } else { 0 }, press);
        if self.connected() != before || press != 0 {
            self.pad_hints=self.connected()!=0;
            self.screen.as_ref().unwrap().window.request_redraw();
        }
        if press == 0 && physical == 0 && !disconnected {
            return;
        }
        self.screen.as_ref().unwrap().window.request_redraw();
        if let Some(editor) = self.controls.as_mut() {
            if editor.pad(physical, disconnected) {
                return;
            }
            if press & (XINPUT_GAMEPAD_LEFT_SHOULDER | XINPUT_GAMEPAD_RIGHT_SHOULDER) != 0 {
                self.nav(
                    if press & XINPUT_GAMEPAD_LEFT_SHOULDER != 0 {
                        KeyCode::PageUp
                    } else {
                        KeyCode::PageDown
                    },
                    events,
                );
                return;
            }
        }
        if self.board.is_some() && self.page.is_none() && press & XINPUT_GAMEPAD_LEFT_THUMB != 0 {
            self.nav(KeyCode::KeyF, events);
            return;
        }
        self.dispatch_menu(press,events);
    }

    fn dispatch_menu(&mut self, press: u16, events: &ActiveEventLoop) {
        if (!self.modal() || self.page.is_some()
            || self.picker.is_some() && self.rename.is_none()
            || self.market.as_ref().is_some_and(market::Panel::browsing)
            || self.board.is_some()
            || self.results.is_some() && self.gate.is_none())
            && press & (XINPUT_GAMEPAD_LEFT_SHOULDER | XINPUT_GAMEPAD_RIGHT_SHOULDER) != 0
        {
            self.nav(
                if press & XINPUT_GAMEPAD_LEFT_SHOULDER != 0 {
                    KeyCode::PageUp
                } else {
                    KeyCode::PageDown
                },
                events,
            );
            return;
        }
        if let Some(key) = navigation(press) {
            let text_entry = self.gate.is_some()
                || self.rename.is_some()
                || self.board.as_ref().is_some_and(|b| b.finder.is_some());
            self.nav(
                if text_entry && key == KeyCode::Enter {
                    KeyCode::Space
                } else {
                    key
                },
                events,
            );
        }
    }
    fn verify_p2_result(&mut self, events: &ActiveEventLoop, alias: &str) -> Result<(), String> {
        if self.roster[1].label(1) != alias
            || !self
                .board
                .as_ref()
                .is_some_and(|b| b.capture_id() == 245 && b.profile(self.roster) == Some(1))
        {
            return Err(format!("Find Player did not select P2 for {alias}"));
        }
        self.nav(KeyCode::Enter, events);
        if !self
            .page
            .as_ref()
            .is_some_and(|p| p.verifies_history(alias, 1))
        {
            return Err(format!("Missing P2 match or shot count for {alias}"));
        }
        Ok(())
    }
    fn verify(&mut self, events: &ActiveEventLoop) -> Result<(), String> {
        self.paint()?;
        if !self.returning && self.shop.state.wallets[1].crew {
            if self.roster[1].label(1) != "AB"
                || !self.roster[1]
                    .pin
                    .as_ref()
                    .is_some_and(|pin| pin.verify(b"0231"))
                || self.roster[2].pin.is_some()
            {
                return Err("Player two identity failed to survive transfer".into());
            }
            if self.options.owners != [2, 1]
                || self.options.map != 8
                || self.shop.history.len() != 1
                || self.roster[1].games != 1
                || self.roster[2].games != 1
                || self.roster[0].games != 0
            {
                return Err("Incorrect restored owners, progress or farm".into());
            }
            let p2 = self.options.layout_for(1);
            if !p2.invert
                || p2.pad[0] != XINPUT_GAMEPAD_Y
                || p2.keys[0] != KeyCode::KeyI
                || self.options.layout_for(2) != bindings::Layout::default()
            {
                return Err("Control settings did not follow their owners".into());
            }
            println!("P2 mappings survived restore and P1 stayed independent");
            if self.options.mix_for(2)
                != (audio::Mix {
                    muted: false,
                    master: 600,
                    effects: 900,
                    voice: 800,
                    subtitles: false,
                })
                || self.options.mix_for(1) != audio::Mix::from_percent(50)
            {
                return Err("Audio settings did not follow the primary profile".into());
            }
            if self.options.character(2) != 1 || self.options.character(1) != 0 {
                return Err("Operator changed owners".into());
            }
            if self.options.display_for(2).limit() != 90
                || self.options.display_for(2).comfort() != 7
                || self.options.display_for(2).presentation() != (90, true)
                || self.options.display_for(2).match_presentation(2) != (67, true)
                || !self.options.display_for(2).diagnostics
                || !self.options.display_for(2).mobile_hud
                || self.options.display_for(1) != display::Settings::default()
            {
                return Err("Display options restored under the wrong owner".into());
            }
            if self.roster.humans() != 5
                || self.roster[4].label(4) != "CD"
                || self.roster[4].games != 0
                || self.roster[5].games != 1
                || self.shop.state.wallets.len() != 5
            {
                return Err(
                    "New identity or previously earned bot history lost during transfer".into(),
                );
            }
            println!("Fifth profile restored independently of the first bot");
            if self.career.id == "original" {
                println!("Original career reopened, owner settings, records and farm intact");
                return Ok(());
            }
            // Only after the post-match rename and restore is P2 called AB.
            // Navigate the actual controller grid and its FIND button.
            self.section(3);
            for key in [
                KeyCode::Enter,
                KeyCode::KeyF,
                KeyCode::Space,
                KeyCode::ArrowRight,
                KeyCode::Space,
            ] {
                self.nav(key, events);
            }
            self.paint()?;
            for key in [KeyCode::ArrowUp, KeyCode::ArrowRight, KeyCode::Space] {
                self.nav(key, events);
            }
            self.paint()?;
            self.verify_p2_result(events, "AB")?;
            self.paint()?;
            for _ in 0..3 {
                self.nav(KeyCode::Escape, events);
            }
            if self.page.is_some() || self.board.is_some() || self.current() != Row::Records {
                return Err("Search did not return to Records after restore".into());
            }
            println!("Grid search found renamed P2 and the original shot after restore");
            self.section(4);
            self.row=self.rows().iter().position(|&r|r==Row::Saves).unwrap();
            for key in [
                KeyCode::Enter,
                KeyCode::ArrowDown,
                KeyCode::ArrowDown,
                KeyCode::Enter,
            ] {
                self.nav(key, events);
            }
            self.paint()?;
            for key in [KeyCode::Enter, KeyCode::ArrowDown, KeyCode::Enter] {
                self.nav(key, events);
            }
            if self.switch.as_ref().is_none_or(|c| c.id != "original") {
                return Err("Cannot switch back to original".into());
            }
            println!("Restored roster and farm loaded, switching back to original");
            return Ok(());
        }
        if self.returning {
            if self.options.rule != 5
                || self.options.map != 8
                || self.options.revives
                || self.options.loot
                || self.options.saved_counts != [3, 11]
                || self.options.owners != [2, 1]
                || self.options.kits[0].main.is_none()
            {
                return Err("Lost match settings on return".into());
            }
            println!("Returned to lobby after live rendering, settings retained");
            self.section(3);
            self.nav(KeyCode::Enter, events);
            if self.board.is_none() {
                return Err("Records not reachable".into());
            }
            self.nav(KeyCode::KeyY, events);
            if !self
                .board
                .as_ref()
                .is_some_and(|b| b.weekly() && b.profile(self.roster).is_some())
            {
                return Err("Weekly standings missing current split match".into());
            }
            self.paint()?;
            let before = self.board.as_ref().unwrap().profile(self.roster);
            // The disposable roster still has its default names at match end.
            self.nav(KeyCode::KeyF, events);
            let editor = self
                .board
                .as_mut()
                .and_then(|b| b.finder.as_mut())
                .ok_or("Find Player did not open")?;
            for c in "PROFILE 2".chars() {
                editor.typed(&c.to_string());
            }
            self.nav(KeyCode::Enter, events);
            self.verify_p2_result(events, "PROFILE 2")?;
            self.nav(KeyCode::Escape, events);
            self.nav(KeyCode::Escape, events);
            if !self
                .board
                .as_ref()
                .is_some_and(|b| b.weekly() && b.profile(self.roster) == before)
            {
                return Err("Search lost the previous weekly selection".into());
            }
            self.nav(KeyCode::ArrowRight, events);
            self.nav(KeyCode::ArrowRight, events);
            if !self
                .board
                .as_ref()
                .is_some_and(|b| b.capture_id() == 246 && b.profile(self.roster).is_some())
            {
                return Err("Best wave ranking not reachable".into());
            }
            self.paint()?;
            self.nav(KeyCode::ArrowLeft, events);
            self.nav(KeyCode::ArrowLeft, events);
            println!(
                "Find Player opened P2 history and returned to weekly records; best wave reachable"
            );
            self.nav(KeyCode::KeyY, events);
            self.nav(KeyCode::ArrowRight, events);
            self.paint()?;
            self.nav(KeyCode::KeyX, events);
            self.nav(KeyCode::ArrowDown, events);
            self.nav(KeyCode::Enter, events);
            for id in [1, 2] {
                let (lines, _) = history::history(&self.career.path, id, self.roster)
                    .map_err(|e| e.to_string())?;
                if !lines.iter().any(|s| s.contains("SHOTS 1 ")) {
                    return Err(format!("Wrong shot count for slot {id}"));
                }
            }
            if self.page.is_none() {
                return Err("History did not open".into());
            }
            println!("Both profile histories retain their own shots");
            self.paint()?;
            self.nav(KeyCode::Escape, events);
            if self.board.is_none() {
                return Err("History lost its leaderboard".into());
            }
            self.nav(KeyCode::Escape, events);
            if self.board.is_some() {
                return Err("Records did not close".into());
            }
            println!("Records reached, sorted, filtered and closed");
            self.section(5);
            for target in [Row::Credits,Row::History] {
                self.row = self.rows().iter().position(|&r|r==target).unwrap();
                self.nav(KeyCode::Enter, events);
                if self.page.is_none() {
                    return Err("Credits or notes inaccessible".into());
                }
                self.paint()?;
                self.nav(KeyCode::End, events);
                self.nav(KeyCode::Escape, events);
            }
            println!("Credits and history opened, scrolled and returned");
            for target in [Row::ReportBug, Row::Suggest] {
                self.row = self.rows().iter().position(|&r| r == target).unwrap();
                self.dispatch_menu(XINPUT_GAMEPAD_A, events);
                if self.page.is_none() { return Err("Missing email fallback".into()); }
                self.paint()?;
                let close = if target == Row::ReportBug { XINPUT_GAMEPAD_A } else { XINPUT_GAMEPAD_B };
                self.dispatch_menu(close, events);
                if self.current() != target || self.page.is_some() {
                    return Err("Lost feedback row on return".into());
                }
            }
            println!("Both feedback fallbacks opened and returned; external mail disabled");
            self.row = self.rows().iter().position(|&r|r==Row::Help).unwrap();
            self.nav(KeyCode::Enter, events);
            if self.page.is_none() {
                return Err("Guide did not open".into());
            }
            self.paint()?;
            self.nav(KeyCode::PageDown, events);
            self.nav(KeyCode::Escape, events);
            if self.current() != Row::Help || self.page.is_some() {
                return Err("Lost guide focus".into());
            }
            println!("Field guide opened and returned");
            self.section(2);
            self.nav(KeyCode::ArrowRight, events);
            self.nav(KeyCode::Enter, events);
            if self.market.is_none() {
                return Err("Market unreachable".into());
            }
            for key in [
                KeyCode::Enter,
                KeyCode::Escape,
                KeyCode::Enter,
                KeyCode::Enter,
                KeyCode::ArrowDown,
            ] {
                self.nav(key, events);
            }
            if !self.shop.state.wallets[1].crew
                || self.shop.state.wallets[2].crew
                || self.shop.history.len() != 1
            {
                return Err("Wrong farm crew after cancel and confirm".into());
            }
            self.paint()?;
            for slot in [1, 0] {
                self.nav(KeyCode::ArrowLeft, events);
                self.paint()?;
                if self.cards_loaded[slot] != Some(true) || self.shop.history.len() != 1 {
                    return Err("Card preview failed or altered the wallet".into());
                }
            }
            println!("Both store cards previewed without spending");
            let before = self.shop.state.clone();
            for _ in 0..7 {
                self.nav(KeyCode::ArrowDown, events);
            }
            self.nav(KeyCode::Enter, events);
            if !self
                .market
                .as_ref()
                .is_some_and(market::Panel::viewing_receipt)
            {
                return Err("Farm ledger did not open the receipt".into());
            }
            self.paint()?;
            self.nav(KeyCode::Escape, events);
            for _ in 0..7 {
                self.nav(KeyCode::ArrowUp, events);
            }
            if self.market.as_ref().and_then(|p| p.card(&self.shop.state)) != Some((0, None))
                || self.shop.state != before
                || self.shop.history.len() != 1
            {
                return Err("Farm receipt changed the store selection or balance".into());
            }
            println!("Farm receipt viewed and closed without spending");
            // The verifier only runs against an isolated, fresh career. Inject
            // display copies in memory; never issue them or write a trade.
            if !self.shop.state.items.is_empty() {
                return Err("Album fixture requires an empty disposable inventory".into());
            }
            for (owner, serial) in [(1, 81), (2, 61), (1, 60), (1, 75)] {
                self.shop.state.items.push(farm::Item {
                    miner_id: None,
                    owner,
                    serial,
                    kind: farm::RIGS + 1,
                    price: if serial == 60 { 500000000 } else { 0 },
                    equipped: serial == 81,
                });
            }
            for key in [KeyCode::KeyX, KeyCode::ArrowUp] {
                self.nav(key, events);
            }
            self.paint()?;
            self.nav(KeyCode::Enter, events);
            let choice = self.market.as_ref().and_then(|p| p.card(&self.shop.state));
            self.shop.state.items.clear();
            if choice != Some((1, Some(75))) || self.shop.history.len() != 1 {
                return Err("Album selected the wrong serial or changed the ledger".into());
            }
            println!("Selected #75 from #60/#75/#81, other owner's #61 excluded");
            self.nav(KeyCode::Escape, events);
            if self.market.is_some() {
                return Err("Market did not close".into());
            }
            println!("P2 farm opened, cancelled, activated and closed independently");
            self.section(0);
            self.row = 6;
            self.nav(KeyCode::Enter, events);
            self.row = 0;
            self.nav(KeyCode::ArrowRight, events);
            self.row = 10;
            self.nav(KeyCode::Enter, events);
            if self.controls.is_none() {
                return Err("No P2 control editor".into());
            }
            for key in [
                KeyCode::ArrowDown,
                KeyCode::ArrowDown,
                KeyCode::ArrowDown,
                KeyCode::Enter,
            ] {
                self.nav(key, events);
            }
            self.paint()?;
            for key in [KeyCode::PageDown, KeyCode::ArrowDown, KeyCode::Enter] {
                self.nav(key, events);
            }
            if !self.controls.as_mut().unwrap().pad(XINPUT_GAMEPAD_Y, false) {
                return Err("No button capture".into());
            }
            self.paint()?;
            for key in [
                KeyCode::PageDown,
                KeyCode::ArrowDown,
                KeyCode::Enter,
                KeyCode::KeyI,
            ] {
                self.nav(key, events);
            }
            self.paint()?;
            for _ in 0..2 {
                self.nav(KeyCode::PageDown, events);
                self.paint()?;
            }
            for key in [KeyCode::ArrowUp, KeyCode::ArrowUp, KeyCode::Enter] {
                self.nav(key, events);
            }
            if self.controls.is_some() || self.options.layout_for(1).keys[0] != KeyCode::KeyI {
                return Err("Could not apply P2 bindings".into());
            }
            self.row = 8;
            self.nav(KeyCode::Enter, events);
            for key in [KeyCode::Space, KeyCode::ArrowRight, KeyCode::Space] {
                self.nav(key, events);
            }
            self.paint()?;
            self.nav(KeyCode::Enter, events);
            self.nav(KeyCode::ArrowDown, events);
            self.nav(KeyCode::Enter, events);
            self.paint()?;
            for _ in 0..2 {
                for key in [
                    KeyCode::Digit0,
                    KeyCode::Digit2,
                    KeyCode::Digit3,
                    KeyCode::Digit1,
                    KeyCode::Enter,
                ] {
                    self.nav(key, events);
                }
            }
            if self.gate.is_some()
                || self.roster[1].label(1) != "AB"
                || self.roster[1].pin.is_none()
            {
                return Err("P2 identity did not commit".into());
            }
            let old = self.options.kits[1].optic;
            self.row = 10;
            self.nav(KeyCode::Enter, events);
            if self.controls.is_some() || self.gate.is_none() {
                return Err("Settings missing profile gate".into());
            }
            self.nav(KeyCode::Escape, events);
            self.row = 7;
            self.nav(KeyCode::ArrowRight, events);
            if self.gate.is_none() || self.options.kits[1].optic != old {
                return Err("Protected class edited without confirmation".into());
            }
            self.nav(KeyCode::Escape, events);
            self.nav(KeyCode::Escape, events);
            println!("P2 callsign, PIN and protected class verified");
            if self.seat != 1 || self.current() != Row::Edit || self.unlocked.is_some() {
                return Err("Class return lost P2 or retained PIN authorization".into());
            }
            self.dispatch_menu(XINPUT_GAMEPAD_Y, events);
            if self.gate.is_none() || self.controls.is_some() {
                return Err("P2 controls shortcut bypassed the PIN".into());
            }
            self.dispatch_menu(XINPUT_GAMEPAD_B, events);
            if self.gate.is_some() || self.current() != Row::Edit {
                return Err("Lost P2 focus after cancelling shortcut".into());
            }
            let previous = self.roster[1].clone();
            let balance = self.shop.state.wallets[1].clone();
            for key in [KeyCode::Enter, KeyCode::Enter] {
                self.nav(key, events);
            }
            self.paint()?;
            for key in [
                KeyCode::ArrowUp,
                KeyCode::ArrowUp,
                KeyCode::Enter,
                KeyCode::ArrowRight,
                KeyCode::ArrowRight,
                KeyCode::Space,
                KeyCode::ArrowRight,
                KeyCode::Space,
            ] {
                self.nav(key, events);
            }
            self.paint()?;
            for key in [KeyCode::ArrowUp, KeyCode::ArrowRight, KeyCode::Space] {
                self.nav(key, events);
            }
            if self.options.owners != [2, 4]
                || self.roster[4].label(4) != "CD"
                || self.shop.state.wallets[4] != farm::Wallet::default()
                || self.roster[1] != previous
                || self.shop.state.wallets[1] != balance
            {
                return Err("New profile creation changed existing accounts".into());
            }
            for key in [
                KeyCode::Enter,
                KeyCode::ArrowUp,
                KeyCode::ArrowUp,
                KeyCode::Enter,
            ] {
                self.nav(key, events);
            }
            if self.picker.is_none() || self.options.owners != [2, 4] {
                return Err("Picker allowed both seats to use one profile".into());
            }
            for key in [KeyCode::ArrowUp, KeyCode::Enter, KeyCode::Escape] {
                self.nav(key, events);
            }
            if self.class || self.options.owners != [2, 1] {
                return Err("Cannot reselect protected P2".into());
            }
            println!("P2 profile creation, occupied seat and reselection verified");
            self.section(0);
            // Exercise the real Play Again route without adding a fake win to the journal.
            self.results = results::Results::new(vec![records::Debrief {
                owner: 2, team: None, outcome: death_hand_lite_shell::match_report::Outcome::Draw,
                kills: 0, deaths: 0, score: 0, points: 0, bonus: 0, xp: 0, before: 0,
                fresh: 0, headshots: 0, shots: 0, revives: 0,
            }]);
            self.buttons = [None, Some(0), None, None];
            for press in [XINPUT_GAMEPAD_DPAD_DOWN, XINPUT_GAMEPAD_DPAD_DOWN, XINPUT_GAMEPAD_A] {
                self.dispatch_menu(press, events);
            }
            if self.results.is_none() || self.gate.is_some() || self.start
                || !self.page.as_ref().is_some_and(page::Page::is_notice)
            {
                return Err("Play Again with one pad did not preserve results".into());
            }
            self.dispatch_menu(XINPUT_GAMEPAD_A, events);
            self.buttons[3] = Some(0);
            self.dispatch_menu(XINPUT_GAMEPAD_A, events);
            if self.gate.is_none() || self.start {
                return Err("Protected split start skipped the P2 PIN".into());
            }
            self.buttons[3] = None;
            for key in [KeyCode::Digit0, KeyCode::Digit2, KeyCode::Digit3, KeyCode::Digit1, KeyCode::Enter] {
                self.nav(key, events);
            }
            if self.gate.is_some() || self.start || !self.page.as_ref().is_some_and(page::Page::is_notice) {
                return Err("Pad loss during PIN entry did not cancel deployment".into());
            }
            self.dispatch_menu(XINPUT_GAMEPAD_B, events);
            self.buttons[3] = Some(0);
            self.dispatch_menu(XINPUT_GAMEPAD_A, events);
            if self.gate.is_none() || self.start {
                return Err("Cancelled deployment retained PIN authorization".into());
            }
            self.dispatch_menu(XINPUT_GAMEPAD_B, events);
            if self.gate.is_some() || self.results.is_none() {
                return Err("Cancelled Play Again lost results".into());
            }
            self.dispatch_menu(XINPUT_GAMEPAD_B, events);
            self.buttons = [None; 4];
            if self.modal() { return Err("Could not exit results".into()); }
            println!("Play Again, split PIN disconnect and fresh authorization verified");
            self.section(4);
            self.row=self.rows().iter().position(|&r|r==Row::Saves).unwrap()-1;
            for key in [KeyCode::ArrowDown, KeyCode::Enter, KeyCode::Enter] {
                self.nav(key, events);
            }
            self.paint()?;
            if self.library.files().map_err(|e| e.to_string())?.len() != 1 {
                return Err("Expected one menu export".into());
            }
            for key in [KeyCode::ArrowDown, KeyCode::Enter, KeyCode::Enter] {
                self.nav(key, events);
            }
            self.paint()?;
            self.nav(KeyCode::Enter, events);
            self.paint()?;
            self.nav(KeyCode::Enter, events);
            if self.switch.is_some() || self.library.list().map_err(|e| e.to_string())?.len() != 1 {
                return Err("Default confirmation imported a save".into());
            }
            for key in [KeyCode::Enter, KeyCode::ArrowDown, KeyCode::Enter] {
                self.nav(key, events);
            }
            if self.switch.is_none() {
                return Err("Menu import failed".into());
            }
            println!("Menu save exported, restore cancelled then confirmed");
            return Ok(());
        }
        for i in 1..=6 {
            self.dispatch_menu(XINPUT_GAMEPAD_RIGHT_SHOULDER, events);
            if self.section!=i%6 || self.row!=0 {return Err("Lost tab navigation".into());}
            if i==3 {
                self.nav(KeyCode::ArrowDown,events);
                self.nav(KeyCode::Enter,events);
                self.paint()?;
                self.nav(KeyCode::Escape,events);
                if self.current()!=Row::Awards || self.page.is_some(){return Err("Lost Achievements".into());}
            }
        }
        self.dispatch_menu(XINPUT_GAMEPAD_X,events);
        if !self.page.as_ref().is_some_and(page::Page::is_status) {return Err("No lobby status".into());}
        self.dispatch_menu(XINPUT_GAMEPAD_A,events);
        self.dispatch_menu(XINPUT_GAMEPAD_Y,events);
        if self.controls.is_none() {return Err("Missing controls shortcut".into());}
        self.dispatch_menu(XINPUT_GAMEPAD_B,events);
        self.nav(KeyCode::KeyQ, events);
        if self.section != 5 {return Err("Q did not reach Settings".into());}
        self.nav(KeyCode::KeyE, events);
        if self.section != 0 {return Err("E did not return to Play".into());}
        self.dispatch_menu(XINPUT_GAMEPAD_LEFT_SHOULDER,events);
        if self.section != 5 {return Err("LB did not reach Settings".into());}
        self.row = self.rows().iter().position(|&r| r == Row::Controller).unwrap();
        self.dispatch_menu(XINPUT_GAMEPAD_DPAD_LEFT, events);
        if self.options.layout_for(0).device != bindings::Device::Pad4 {
            return Err("Controller selection did not wrap to Pad 4".into());
        }
        self.dispatch_menu(XINPUT_GAMEPAD_DPAD_RIGHT, events);
        if self.options.layout_for(0).device != bindings::Device::Auto {
            return Err("Controller selection did not return to Auto".into());
        }
        self.dispatch_menu(XINPUT_GAMEPAD_B,events);
        self.dispatch_menu(XINPUT_GAMEPAD_DPAD_DOWN,events);
        self.dispatch_menu(XINPUT_GAMEPAD_DPAD_DOWN,events);
        if self.current()!=Row::Map {return Err("D-pad did not reach Map".into());}
        self.dispatch_menu(XINPUT_GAMEPAD_DPAD_RIGHT,events);
        if self.options.map!=1 {return Err("Could not select Colditz".into());}
        self.dispatch_menu(XINPUT_GAMEPAD_DPAD_LEFT,events);
        if self.options.map!=0 {return Err("Could not return to Bunker".into());}
        self.dispatch_menu(XINPUT_GAMEPAD_A,events);
        self.nav(KeyCode::End,events);
        self.dispatch_menu(XINPUT_GAMEPAD_A,events);
        if self.options.map != 1 || self.modal() {return Err("Zombies picker did not end at Colditz".into());}
        self.dispatch_menu(XINPUT_GAMEPAD_DPAD_LEFT,events);
        self.section(0);
        self.dispatch_menu(XINPUT_GAMEPAD_B,events);
        if !self.quitting || self.current()!=Row::Back {return Err("Unsafe quit default".into());}
        self.dispatch_menu(XINPUT_GAMEPAD_A,events);
        if self.current()!=Row::Start || self.quitting {return Err("Lost lobby on cancel".into());}
        let solo_bots = self.options.bots;
        self.section(1);
        self.row = self.rows().iter().position(|&r| r == Row::Start).unwrap();
        self.nav(KeyCode::Enter, events);
        if self.start || self.options.split || self.options.bots != solo_bots
            || !self.page.as_ref().is_some_and(page::Page::is_notice)
        {
            return Err("Split tab started without controllers or changed solo settings".into());
        }
        self.nav(KeyCode::Enter, events);
        if self.modal() || self.current() != Row::Start {
            return Err("Missing controller notice lost split tab focus".into());
        }
        self.section(0);
        println!("Six Windows sections, achievements and safe exit verified");
        println!("Controller route: LB/RB, B, D-pad Colditz to Bunker, A verified");
        for key in [
            KeyCode::ArrowDown,
            KeyCode::ArrowLeft,
            KeyCode::ArrowDown,
            KeyCode::ArrowLeft,
            KeyCode::ArrowDown,
            KeyCode::Enter,
        ] {
            self.nav(key, events);
        }
        if self.options.rule != 5
            || self.options.map != 8
            || !self.options.split
            || self.options.bots != 10
        {
            return Err("Mode/map/seat selection failed".into());
        }
        self.verify_maps(events)?;
        self.row = 4;
        for key in [
            KeyCode::Enter,
            KeyCode::ArrowUp,
            KeyCode::ArrowRight,
            KeyCode::ArrowDown,
            KeyCode::ArrowDown,
            KeyCode::ArrowDown,
            KeyCode::Enter,
            KeyCode::ArrowDown,
            KeyCode::Enter,
        ] {
            self.nav(key, events);
        }
        self.paint()?;
        if !self.bot_setup
            || self.options.revives
            || self.options.loot
            || self.options.bots != 10
            || self.options.saved_counts != [3, 11]
        {
            return Err("Bot controls changed the wrong game mode".into());
        }
        self.nav(KeyCode::Escape, events);
        self.row = 6;
        self.nav(KeyCode::Enter, events);
        self.nav(KeyCode::ArrowRight, events);
        self.nav(KeyCode::ArrowDown, events);
        self.nav(KeyCode::ArrowRight, events);
        self.nav(KeyCode::ArrowDown, events);
        self.nav(KeyCode::Enter, events);
        self.paint()?;
        self.nav(KeyCode::Escape, events);
        if self.class || self.options.owners != [2, 1] || self.options.kits[0].main.is_none() {
            return Err("Loadout lost".into());
        }
        self.nav(KeyCode::Enter, events);
        self.row = 11;
        self.nav(KeyCode::ArrowRight, events);
        if self.name(Row::Character) != "FIELD MEDIC" {
            return Err("Character not selectable".into());
        }
        self.paint()?;
        self.nav(KeyCode::Escape, events);
        println!("Lobby navigation: Hardpoint / Brass Arcade / P3 + P2 / 10 bots / loadout OK");
        self.pad_hints=true;
        self.paint()?;
        self.section(5);
        self.row = self.rows().iter().position(|&r| r == Row::TextSize).unwrap();
        for _ in 0..7 {
            self.dispatch_menu(XINPUT_GAMEPAD_DPAD_RIGHT, events);
        }
        self.dispatch_menu(XINPUT_GAMEPAD_DPAD_DOWN, events);
        self.dispatch_menu(XINPUT_GAMEPAD_A, events);
        if self.current() != Row::ControllerHints || self.name(Row::TextSize) != "135%"
            || self.name(Row::ControllerHints) != "OFF" || self.options.display_for(1) != display::Settings::default()
        {
            return Err("Menu readability settings did not follow the primary profile".into());
        }
        self.paint()?;
        self.dispatch_menu(XINPUT_GAMEPAD_A, events);
        self.dispatch_menu(XINPUT_GAMEPAD_DPAD_UP, events);
        self.dispatch_menu(XINPUT_GAMEPAD_A, events);
        if self.name(Row::TextSize) != "100%" || self.name(Row::ControllerHints) != "ON" {
            return Err("Could not restore normal menu presentation".into());
        }
        println!("P1 text size and controller hints verified at 135% and 100%");
        self.section(5);
        for key in [
            KeyCode::Enter,
            KeyCode::ArrowRight,
            KeyCode::ArrowDown,
            KeyCode::ArrowLeft,
            KeyCode::ArrowDown,
            KeyCode::ArrowRight,
            KeyCode::ArrowDown,
            KeyCode::Enter,
            KeyCode::ArrowDown,
            KeyCode::ArrowRight,
        ] {
            self.nav(key, events);
        }
        for _ in 0..8 {
            self.nav(KeyCode::ArrowDown, events);
            self.nav(KeyCode::Enter, events);
            if self.current() == Row::SplitQuality {
                self.nav(KeyCode::ArrowRight, events);
            }
        }
        if self.displays.is_none()
            || self.name(Row::SplitQuality) != "PERFORMANCE"
            || self.name(Row::Diagnostics) != "ON"
            || self.name(Row::GameplayHud) != "ANDROID"
            || self.name(Row::RenderScale) != "90%"
            || self.name(Row::Filtering) != "LINEAR"
            || self.options.display_for(2).comfort() != 7
            || self.name(Row::Corpses) != "OFF"
            || self.name(Row::ReduceMotion) != "ON"
            || self.name(Row::ReduceShake) != "ON"
            || self.name(Row::Sync) != "OFF"
            || self.name(Row::FrameRate) != "90"
            || self.name(Row::WindowMode) != "WINDOWED"
            || self.options.display_for(1) != display::Settings::default()
        {
            return Err("Display settings not independently editable".into());
        }
        self.paint()?;
        self.nav(KeyCode::Escape, events);
        if self.current() != Row::Display || self.displays.is_some() {
            return Err("Display menu lost its parent".into());
        }
        println!("Display menu, monitor, size, sync and FPS verified for P1 only");
        self.row = self.rows().iter().position(|&r| r == Row::Audio).unwrap();
        for key in [
            KeyCode::Enter,
            KeyCode::ArrowRight,
            KeyCode::ArrowDown,
            KeyCode::ArrowLeft,
            KeyCode::ArrowDown,
            KeyCode::ArrowLeft,
            KeyCode::ArrowLeft,
            KeyCode::ArrowDown,
            KeyCode::Enter,
        ] {
            self.nav(key, events);
        }
        if !self.audio_setup
            || self.name(Row::Volume) != "60%"
            || self.name(Row::Effects) != "90%"
            || self.name(Row::Voice) != "80%"
            || self.name(Row::Subtitles) != "OFF"
        {
            return Err("Audio edit changed the wrong slider".into());
        }
        self.nav(KeyCode::ArrowDown, events);
        self.nav(KeyCode::Enter, events);
        if self.name(Row::Mute) != "ON" || self.name(Row::Volume) != "60%" {
            return Err("Mute changed master volume or failed to engage".into());
        }
        self.nav(KeyCode::Enter, events);
        self.nav(KeyCode::ArrowUp, events);
        self.paint()?;
        self.nav(KeyCode::Escape, events);
        if self.current() != Row::Audio || self.audio_setup {
            return Err("Audio menu lost its parent".into());
        }
        println!("P1 audio master, effects, voice and subtitles verified");
        self.section(0);
        for slot in [1, 3] {
            self.dispatch_menu(XINPUT_GAMEPAD_A, events);
            if self.start || self.gate.is_some() || !self.page.as_ref().is_some_and(page::Page::is_notice) {
                return Err("Split deployment allowed fewer than two controllers".into());
            }
            if slot == 3 {
                self.paint()?;
            }
            self.dispatch_menu(XINPUT_GAMEPAD_A, events);
            if self.modal() || self.current() != Row::Start {
                return Err("Missing controller notice did not close on A".into());
            }
            self.buttons[slot] = Some(0);
        }
        self.dispatch_menu(XINPUT_GAMEPAD_A, events);
        if !self.start { return Err("Two connected controllers could not deploy".into()); }
        println!("Split launch blocked at zero and one controller, ready on slots 2 and 4");
        Ok(())
    }
}
impl ApplicationHandler for Lobby<'_> {
    fn new_events(&mut self, events: &ActiveEventLoop, _: winit::event::StartCause) {
        if self.incoming.is_some() {
            self.resumed(events);
        }
    }
    fn about_to_wait(&mut self, events: &ActiveEventLoop) {
        use winit::event_loop::ControlFlow;
        if self.leaving() {
            events.set_control_flow(ControlFlow::Poll);
            return;
        }
        events.set_control_flow(ControlFlow::Wait);
        if self.check || !self.focused || self.screen.is_none() || events.exiting() {
            return;
        }
        // Keep XInput responsive without submitting idle GL frames.
        if Instant::now() >= self.next_pad_poll {
            self.pads(events);
            self.next_pad_poll = Instant::now() + std::time::Duration::from_millis(16);
        }
        events.set_control_flow(if self.leaving() { ControlFlow::Poll } else {
            ControlFlow::WaitUntil(self.next_pad_poll)
        });
    }

    fn resumed(&mut self, events: &ActiveEventLoop) {
        if self.screen.is_some() {
            return;
        }
        let opened = match self.incoming.take() {
            Some(mut screen) => {
                screen.transition(self.check);
                Ok(screen)
            }
            None => Screen::open(events, self.check, self.root, &[]),
        };
        match opened {
            Err(e) => {
                self.error = Some(e);
                events.exit();
            }
            Ok(mut screen) => {
                screen.window.set_title("Death Hand Lite | Local play");
                if !self.check {
                    display::Screens::read(&screen.window)
                        .apply(&self.options.display_for(self.options.owners[0]), &mut screen);
                    self.focused = screen.window.has_focus();
                }
                screen.window.request_redraw();
                self.screen = Some(screen);
                if self.check {
                    self.error = self.verify(events).err();
                    if self.error.is_some() || !self.leaving() { events.exit(); }
                }
            }
        }
    }
    fn window_event(&mut self, events: &ActiveEventLoop, id: WindowId, event: WindowEvent) {
        if self.screen.as_ref().is_none_or(|s| s.window.id() != id) {
            return;
        }
        if (self.leaving() || self.check) && !matches!(event, WindowEvent::Resized(_)) {
            if matches!(event, WindowEvent::CloseRequested) {
                self.start = false;
                self.switch = None;
                events.exit();
            }
            return;
        }
        match event {
            WindowEvent::CloseRequested => events.exit(),
            WindowEvent::Focused(active) => {
                self.focused = active;
                self.next_pad_poll = Instant::now();
                self.pad_poll = Default::default();
                self.scroll = None;
                self.buttons = [None; 4];
                self.raw_buttons = [None; 4];
                self.triggers = [None; 4];
                self.reader_stick = Default::default();
                if !active {
                    self.controls = None;
                    self.picker = None;
                    self.rename = None;
                    if let Some(board) = self.board.as_mut() {
                        board.finder = None;
                    }
                    self.unlocked = None;
                    self.gate = None;
                    self.market = None;
                }
            }
            WindowEvent::KeyboardInput { event, is_synthetic: false, .. }
                if self.focused && event.state.is_pressed() && (!event.repeat || (
                    matches!(event.physical_key, PhysicalKey::Code(KeyCode::ArrowUp | KeyCode::ArrowDown))
                    && (!self.modal() || self.map_picker.is_some()) && !self.quitting
                )) =>
            {
                self.scroll = None;
                self.pad_hints = false;
                if let PhysicalKey::Code(key) = event.physical_key {
                    if let Some(editor) = self
                        .rename
                        .as_mut()
                        .or_else(|| self.board.as_mut()?.finder.as_mut())
                        && let Some(s) = &event.text
                        && s.chars().all(|c| !c.is_control())
                    {
                        editor.typed(s);
                        self.screen.as_ref().unwrap().window.request_redraw();
                        return;
                    }
                    self.nav(key, events);
                }
            }
            WindowEvent::CursorMoved { position, .. } => {
                if self.pad_hints && (position.x as f32 - self.pointer[0]).abs()
                    + (position.y as f32 - self.pointer[1]).abs() < 3. { return; }
                self.scroll = None;
                self.pad_hints = false;
                self.pointer = [position.x as f32, position.y as f32];
                if self.page.is_some()
                    || self
                        .market
                        .as_ref()
                        .is_some_and(market::Panel::viewing_receipt)
                {
                    return;
                }
                let layout = self.layout();
                if let Some(panel) = self.map_picker.as_mut() {
                    panel.hit(self.pointer, layout, false);
                } else if let Some(panel) = self.controls.as_mut() {
                    panel.hit(self.pointer, layout, false);
                } else if let Some(editor) = self.rename.as_mut() {
                    editor.hit(self.pointer, layout);
                } else if let Some(panel) = self.picker.as_mut() {
                    panel.hit(self.pointer, layout);
                } else if let Some(panel) = self.transfers.as_mut() {
                    panel.hit(self.pointer, layout);
                } else if let Some(panel) = self.market.as_mut() {
                    panel.hit(self.pointer, layout);
                } else if let Some(board) = self.board.as_mut() {
                    board.hit(self.pointer, layout, self.roster);
                } else if let Some(gate) = self.gate.as_mut() {
                    gate.hit(self.pointer, layout);
                } else if let Some(panel) = self.results.as_mut() {
                    panel.hit(self.pointer, layout);
                } else if let Some(row) = self.hit() {
                    self.row = row;
                }
            }
            WindowEvent::MouseWheel { delta, .. }
                if self.focused && (!self.modal() || self.page.is_some() || self.map_picker.is_some()
                    || (self.picker.is_some() && self.rename.is_none())
                    || self.controls.as_ref().is_some_and(|p| !p.capturing())
                    || self.market.is_some()
                    || self.board.is_some()
                    || (self.results.is_some() && self.gate.is_none())
                    || self.transfers.is_some()) =>
            {
                let dy = match delta {
                    winit::event::MouseScrollDelta::LineDelta(_, v) => v,
                    winit::event::MouseScrollDelta::PixelDelta(p) => p.y as f32,
                };
                if dy != 0. {
                    self.nav(
                        if dy > 0. {
                            KeyCode::ArrowUp
                        } else {
                            KeyCode::ArrowDown
                        },
                        events,
                    );
                }
            }
            WindowEvent::MouseInput { state, button, .. } if self.focused && state.is_pressed() => {
                if button == MouseButton::Left {
                    let Some(at) = display::click_position(&self.screen.as_ref().unwrap().window) else { return };
                    self.pointer = at;
                }
                self.pad_hints = false;
                if button == MouseButton::Right {
                    self.nav(KeyCode::Escape, events);
                } else if button == MouseButton::Left && let Some(key) = self.footer_key() {
                    self.nav(key, events);
                } else if self.map_picker.is_some() && button == MouseButton::Left {
                    let layout = self.layout();
                    if let Some(key) = self.map_picker.as_mut().unwrap().hit(self.pointer, layout, true) {
                        self.nav(key, events);
                    }
                } else if self.controls.is_some() && button == MouseButton::Left {
                    let layout = self.layout();
                    if let Some(key) =
                        self.controls
                            .as_mut()
                            .unwrap()
                            .hit(self.pointer, layout, true)
                    {
                        self.nav(key, events);
                    }
                    self.screen.as_ref().unwrap().window.request_redraw();
                } else if self.rename.is_some() && button == MouseButton::Left {
                    let layout = self.layout();
                    if self.rename.as_mut().unwrap().hit(self.pointer, layout) {
                        self.nav(KeyCode::Space, events);
                    }
                } else if self.picker.is_some() && button == MouseButton::Left {
                    let layout = self.layout();
                    if let Some(key) = self.picker.as_mut().unwrap().hit(self.pointer, layout) {
                        self.nav(key, events);
                    }
                } else if self.transfers.is_some() && button == MouseButton::Left {
                    let layout = self.layout();
                    if let Some(key) = self.transfers.as_mut().unwrap().hit(self.pointer, layout) {
                        self.nav(key, events);
                    }
                } else if self.market.is_some() && button == MouseButton::Left {
                    let layout = self.layout();
                    if let Some(key) = self.market.as_mut().unwrap().hit(self.pointer, layout) {
                        self.nav(key, events);
                    }
                } else if self.page.is_some() && button == MouseButton::Left {
                    let layout = self.layout();
                    if self.page.as_mut().unwrap().hit(self.pointer, layout) {
                        self.page = None;
                    }
                } else if self.board.is_some() && button == MouseButton::Left {
                    let layout = self.layout();
                    if let Some(key) =
                        self.board
                            .as_mut()
                            .unwrap()
                            .click(self.pointer, layout, self.roster)
                    {
                        self.nav(key, events);
                    }
                } else if self.gate.is_some() && button == MouseButton::Left {
                    let layout = self.layout();
                    if self.gate.as_mut().unwrap().hit(self.pointer, layout) {
                        self.nav(KeyCode::Space, events);
                    }
                } else if self.results.is_some() && button == MouseButton::Left {
                    let layout = self.layout();
                    if self.results.as_mut().unwrap().hit(self.pointer, layout) {
                        self.nav(KeyCode::Enter, events);
                    }
                } else if button == MouseButton::Left && self.click_chrome(events) {
                    self.screen.as_ref().unwrap().window.request_redraw();
                } else if button == MouseButton::Left
                    && let Some(row) = self.hit()
                {
                    self.row = row;
                    let (x, _, k) = self.layout();
                    let at = (self.pointer[0] - x) / k;
                    self.act(
                        if (145.0..189.0).contains(&at) { -1 } else { 1 },
                        !matches!(self.current(), Row::Farm | Row::Bots | Row::Profile | Row::Map)
                            || !((145.0..189.0).contains(&at) || at >= 395.),
                        events,
                    );
                }
            }
            WindowEvent::Resized(size) => {
                let s = self.screen.as_ref().unwrap();
                if let (Some(w), Some(h)) =
                    (NonZeroU32::new(size.width), NonZeroU32::new(size.height))
                {
                    s.surface.resize(&s.context, w, h);
                }
            }
            WindowEvent::RedrawRequested if !self.check => {
                if let Err(e) = self.paint() {
                    self.error = Some(e);
                    events.exit();
                }
                return;
            }
            _ => return,
        }
        self.screen.as_ref().unwrap().window.request_redraw();
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn trigger_tabs_arm_only_after_release_and_do_not_rebind() {
        let mut previous = None;
        let mut press = |left, right| {
            let mut pad: XINPUT_GAMEPAD = unsafe { std::mem::zeroed() };
            pad.bLeftTrigger = left;
            pad.bRightTrigger = right;
            assert_eq!(input::menu_buttons(&pad), 0);
            menu_edges(&mut previous, Some(input::lobby_tabs(&pad)))
        };
        assert_eq!(press(255, 0), 0);
        assert_eq!(press(71, 0), 0);
        assert_eq!(press(72, 0), XINPUT_GAMEPAD_LEFT_SHOULDER);
        assert_eq!(press(255, 0), 0);
        assert_eq!(press(0, 255), XINPUT_GAMEPAD_RIGHT_SHOULDER);
    }
    #[test]
    fn lobby_ignores_held_buttons_on_focus_and_reconnect() {
        let mut state = None;
        let a = XINPUT_GAMEPAD_A;
        let b = XINPUT_GAMEPAD_B;
        for (sample, expected) in [
            (Some(a), 0),
            (Some(a), 0),
            (Some(a | b), b),
            (Some(0), 0),
            (Some(a), a),
            (None, 0),
            (Some(a), 0),
            (Some(0), 0),
            (Some(a), a),
        ] {
            assert_eq!(menu_edges(&mut state, sample), expected);
        }
    }

    #[test]
    #[ignore = "requires exported arsenals"]
    fn weapon_sights_follow_the_actual_gun_and_owner() {
        let data = std::env::var_os("DHLITE_MOBILE_DATA").unwrap();
        let table = records::levels(Path::new(&data)).unwrap();
        for map in ["bunker", "colditz"] {
            for dm in [false, true] {
                let mode = if dm { Mode::Deathmatch } else { Mode::Survival };
                let bank = Content::load(Path::new(&data), map, mode).unwrap();
                let mut roster = Roster::default();
                let mut opts = Options {
                    split: true,
                    rule: if dm { 2 } else { 0 },
                    ..Options::default()
                };
                let kit = &mut opts.kits[0];
                for w in &bank.rules.weapons {
                    roster[0].mastery.insert(w.id.clone(), DOT_XP - 1);
                    roster[1].mastery.insert(w.id.clone(), DOT_XP);
                }
                let slots = kit.eligible(dm, &bank, &roster[0]);
                assert_eq!(slots, 0);
                kit.cycle_optic(1, slots);
                assert_eq!(kit.optic, 0);
                for xp in roster[0].mastery.values_mut() {
                    *xp += 1;
                }
                let slots = kit.eligible(dm, &bank, &roster[0]);
                assert_eq!(slots, if dm { 3 } else { 2 });
                kit.cycle_optic(1, slots);
                assert_eq!(kit.optic, if dm { 1 } else { 2 });
                if dm {
                    kit.cycle_optic(1, slots);
                    kit.cycle_optic(1, slots);
                    assert_eq!(kit.optic, 3);
                }
                opts.remember(&bank);
                opts.recall(&bank, &roster, &table);
                let mut game = Match::seeded(
                    &bank.scene,
                    &bank.rules,
                    mode,
                    true,
                    0,
                    usize::from(dm),
                    73,
                    false,
                );
                opts.apply(&mut game, &bank, &roster, &table, &[]);
                assert!(game.players[0].dots[0]);
                assert_eq!(game.players[0].dots[1], dm);
                assert!(game.players[1].dots.iter().all(|v| !v));
                if !dm {
                    continue;
                }
                let kit = &mut opts.kits[0];
                kit.change_weapon(dm, false, Some(1));
                assert_eq!(kit.optic, 3);
                let fixed = bank
                    .rules
                    .weapons
                    .iter()
                    .position(|w| !w.sidearm && !can_mount_red_dot(&w.id))
                    .unwrap();
                kit.change_weapon(dm, false, Some(fixed));
                assert_eq!(kit.optic, 2);
                assert_eq!(kit.eligible(dm, &bank, &roster[0]), 2);
                kit.change_weapon(dm, false, Some(1));
                opts.apply(&mut game, &bank, &roster, &table, &[]);
                assert!(game.players[0].dots[0]);
                assert!(!game.players[0].dots[1]);
                opts.kits[0].optic = 4;
                opts.kits[0].change_weapon(dm, false, Some(fixed));
                opts.apply(&mut game, &bank, &roster, &table, &[]);
                assert_eq!(opts.kits[0].optic, 4);
                assert!(!game.players[0].dots[fixed]);
            }
        }
    }
    #[test]
    #[ignore = "requires exported arsenals"]
    fn original_pacing_is_not_diluted_by_mystery_box_weapons() {
        let data = std::env::var_os("DHLITE_MOBILE_DATA").unwrap();
        for (map, curve) in [
            ("bunker", [1, 1, 34, 67, 100, 45]),
            ("colditz", [1, 1, 26, 51, 75, 100]),
        ] {
            let bank = Content::load(Path::new(&data), map, Mode::Survival).unwrap();
            assert_eq!(std::array::from_fn(|i| required(&bank, i)), curve);
            assert_eq!(
                bank.rules.weapons.iter().filter(|w| w.unlock > 0).count(),
                17
            );
        }
    }
    #[test]
    fn mp_audit_cycling_rules_preserves_seats_maps_and_counts() {
        for split in [false, true] {
            let mut o = Options { split, map: 1, ..Options::default() };
            o.change_rule(1);
            assert!(o.split);
            o.constrain();
            o.change_rule(1);
            assert_eq!((o.rule, o.split, o.bots), (2, split, if split { 10 } else { 11 }));
            o.map = 8;
            o.change_rule(-1);
            assert_eq!((o.rule, o.map, o.split), (1, 1, true));
            o.change_rule(-1);
            assert_eq!((o.rule, o.map, o.split, o.bots), (0, 1, split, 2));
            o.change_rule(-1);
            assert_eq!((o.rule, o.map, o.split), (5, 8, split));
        }
    }
    #[test]
    fn survival_and_mp_counts_remain_independent() {
        let mut opts = Options::default();
        opts.change_count(0, 1);
        assert_eq!(opts.bots, 3);
        opts.rule = 4;
        opts.split = true;
        opts.select_count();
        assert_eq!(opts.bots, 10);
        opts.split = false;
        opts.select_count();
        assert_eq!(opts.bots, 11);
        opts.change_count(1, 1);
        assert_eq!(opts.bots, 1);
        opts.rule = 0;
        opts.select_count();
        assert_eq!(opts.bots, 3);
    }
    #[test]
    fn mode_constraints_fit_actual_roster_and_content() {
        for rule in 0..6 {
            for split in [false, true] {
                let mut o = Options {
                    rule,
                    split,
                    map: 8,
                    bots: 11,
                    ..Default::default()
                };
                o.constrain();
                assert_eq!(o.split, split || rule == 1);
                assert_eq!(o.map, if rule < 2 { 0 } else { 8 });
                assert_eq!(
                    o.bots,
                    if rule < 2 {
                        3
                    } else if split {
                        10
                    } else {
                        11
                    }
                );
            }
        }
    }
}
