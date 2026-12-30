//! One combined glyph and prompt atlas, one streamed GL draw for all seats.
use super::bindings::Layout;
use super::input::WheelView;
use super::{Screen, gl};
use crate::live_board;
use death_hand_lite_shell::wheel::{PAGE, origin};
mod glass;
mod prompts;
mod reticle;
mod typeface;
use death_hand_lite_shell::{
    Scene,
    arena::{CROUCH, HEAL, JUMP, Match, Mode, STANCE, SUPPORT, USE},
    career::{LevelTable, earned_xp},
    match_report::{self, Contest, Outcome},
};

pub(super) const WHITE: i32 = 0;
pub(super) const INK: i32 = 1;
pub(super) const RED: i32 = 2;
pub(super) const GOLD: i32 = 3;
pub(super) const CYAN: i32 = 4;
pub(super) const GRAY: i32 = 5;
pub(super) const BLUE: i32 = 6;
pub(super) const SLATE: i32 = 7;
pub(super) const GREEN: i32 = 8;

fn glyph(c: u8) -> [u8; 7] {
    match c {
        b'A' => [14, 17, 17, 31, 17, 17, 17],
        b'B' => [30, 17, 17, 30, 17, 17, 30],
        b'C' => [15, 16, 16, 16, 16, 16, 15],
        b'D' => [30, 17, 17, 17, 17, 17, 30],
        b'E' => [31, 16, 16, 30, 16, 16, 31],
        b'F' => [31, 16, 16, 30, 16, 16, 16],
        b'G' => [15, 16, 16, 19, 17, 17, 15],
        b'H' => [17, 17, 17, 31, 17, 17, 17],
        b'I' => [14, 4, 4, 4, 4, 4, 14],
        b'J' => [7, 2, 2, 2, 2, 18, 12],
        b'K' => [17, 18, 20, 24, 20, 18, 17],
        b'L' => [16, 16, 16, 16, 16, 16, 31],
        b'M' => [17, 27, 21, 21, 17, 17, 17],
        b'N' => [17, 25, 25, 21, 19, 19, 17],
        b'O' => [14, 17, 17, 17, 17, 17, 14],
        b'P' => [30, 17, 17, 30, 16, 16, 16],
        b'Q' => [14, 17, 17, 17, 21, 18, 13],
        b'R' => [30, 17, 17, 30, 20, 18, 17],
        b'S' => [15, 16, 16, 14, 1, 1, 30],
        b'T' => [31, 4, 4, 4, 4, 4, 4],
        b'U' => [17, 17, 17, 17, 17, 17, 14],
        b'V' => [17, 17, 17, 17, 17, 10, 4],
        b'W' => [17, 17, 17, 21, 21, 27, 17],
        b'X' => [17, 17, 10, 4, 10, 17, 17],
        b'Y' => [17, 17, 10, 4, 4, 4, 4],
        b'Z' => [31, 1, 2, 4, 8, 16, 31],
        b'0' => [14, 17, 19, 21, 25, 17, 14],
        b'1' => [4, 12, 4, 4, 4, 4, 14],
        b'2' => [14, 17, 1, 2, 4, 8, 31],
        b'3' => [30, 1, 1, 14, 1, 1, 30],
        b'4' => [2, 6, 10, 18, 31, 2, 2],
        b'5' => [31, 16, 16, 30, 1, 1, 30],
        b'6' => [14, 16, 16, 30, 17, 17, 14],
        b'7' => [31, 1, 2, 4, 8, 8, 8],
        b'8' => [14, 17, 17, 14, 17, 17, 14],
        b'9' => [14, 17, 17, 15, 1, 1, 14],
        b' ' => [0; 7],
        b'!' => [4, 4, 4, 4, 4, 0, 4],
        b'#' => [10, 10, 31, 10, 31, 10, 10],
        b'=' => [0, 0, 31, 0, 31, 0, 0],
        b'*' => [0, 4, 21, 14, 21, 4, 0],
        b'&' => [12, 18, 20, 8, 21, 18, 13],
        b'$' => [4, 15, 20, 14, 5, 30, 4],
        b'"' => [10, 10, 10, 0, 0, 0, 0],
        b';' => [0, 4, 4, 0, 4, 4, 8],
        b'[' => [14, 8, 8, 8, 8, 8, 14],
        b']' => [14, 2, 2, 2, 2, 2, 14],
        b'\\' => [16, 16, 8, 4, 2, 1, 1],
        b'@' => [14, 17, 23, 21, 23, 16, 15],
        b'+' => [0, 4, 4, 31, 4, 4, 0],
        b'%' => [25, 25, 2, 4, 8, 19, 19],
        b'-' => [0, 0, 0, 31, 0, 0, 0],
        b'_' => [0, 0, 0, 0, 0, 0, 31],
        b':' => [0, 4, 4, 0, 4, 4, 0],
        b'.' => [0, 0, 0, 0, 0, 6, 6],
        b'/' => [1, 1, 2, 4, 8, 16, 16],
        b'<' => [1, 2, 4, 8, 4, 2, 1],
        b'>' => [16, 8, 4, 2, 4, 8, 16],
        b'|' => [4; 7],
        b'\'' => [4, 4, 8, 0, 0, 0, 0],
        b'(' => [2, 4, 8, 8, 8, 4, 2],
        b')' => [8, 4, 2, 2, 2, 4, 8],
        b',' => [0, 0, 0, 0, 6, 4, 8],
        _ => [14, 17, 1, 2, 4, 0, 4],
    }
}
fn atlas() -> [u8; 128 * 64] {
    let mut pixels = [0; 128 * 64];
    pixels[0] = 255;
    for ch in 32..=95usize {
        let start = (ch / 16) * 8 * 128 + (ch % 16) * 8;
        for (y, row) in glyph(ch as u8).iter().enumerate() {
            for x in 0..5 {
                if row & (16 >> x) != 0 {
                    pixels[start + y * 128 + x] = 255;
                }
            }
        }
    }
    pixels
}
fn operator(names: &[String], seat: usize, humans: usize) -> String {
    match names.get(seat) {
        Some(name) => name.chars().take(16).collect(),
        None if seat < humans => format!("PLAYER {}", seat + 1),
        None => format!("BOT {}", seat - humans + 1),
    }
}

// One match clock and leader for both seats. Only Survival shows personal totals here.
fn match_header(g: &Match<'_>, names: &[String], line: &mut String) {
    use std::fmt::Write;
    line.clear();
    if g.mode != Mode::Deathmatch {
        return;
    }
    let search = g.search_hud();
    let seconds = if search[5] > 0 {
        search[5]
    } else if search[0] > 0 {
        search[4]
    } else {
        (600 - g.seconds as i32).max(0)
    };
    if let Contest::Teams([red, blue]) = match_report::contest(g) {
        let lead = match red.cmp(&blue) {
            std::cmp::Ordering::Equal => "TIED",
            std::cmp::Ordering::Greater => "RED LEADS",
            std::cmp::Ordering::Less => "BLUE LEADS",
        };
        write!(line, "RED {red} : {blue} BLUE   {lead}").unwrap();
    } else {
        let players = g
            .players
            .iter()
            .map(|p| [p.kills, p.deaths, p.score, p.points]);
        let Some(lead) = live_board::leader(players.chain(g.enemies.iter().map(|e| e.record)))
        else {
            return;
        };
        if lead.tied {
            line.push_str("TIED");
        } else {
            line.push_str("LEADER ");
            if let Some(name) = names.get(lead.slot) {
                line.extend(name.chars().take(16));
            } else {
                line.push_str(&operator(names, lead.slot, g.players.len()));
            }
        }
        write!(line, "  {} / 30", lead.kills).unwrap();
    }
    write!(line, "   {:02}:{:02}", seconds / 60, seconds % 60).unwrap();
}

fn compare_names(names: &[String], humans: usize, a: usize, b: usize) -> std::cmp::Ordering {
    let name = |i: usize| {
        let value = names.get(i).map_or("", String::as_str);
        if i < humans {
            value
        } else {
            value.strip_prefix("BOT ").unwrap_or(value)
        }
    };
    name(a)
        .chars()
        .flat_map(char::to_uppercase)
        .cmp(name(b).chars().flat_map(char::to_uppercase))
}

fn confirmation(feed: &[i32; 18], seat: usize) -> Option<usize> {
    feed.chunks_exact(3).find_map(|row| {
        (row[0] == seat as i32 + 1 && row[1] > 0 && (0..1650).contains(&row[2]))
            .then(|| row[1] as usize - 1)
    })
}

fn support_notice(
    [ready, needed, scan, threat]: [i32; 4],
    layout: &Layout,
    pad: bool,
) -> Option<(String, i32, Option<String>)> {
    let warning = match threat {
        1 => "ENEMY UAV",
        2 => "INCOMING AIRSTRIKE",
        3 => "ENEMY HELICOPTER",
        4 => "HELICOPTER LOCK / TAKE COVER",
        _ => "",
    };
    if !warning.is_empty() {
        return Some((warning.to_owned(), RED, None));
    }
    let mut text = match ready {
        1..=3 => ["UAV", "AIRSTRIKE", "HELICOPTER"][(ready - 1) as usize].into(),
        _ if needed == 1 => "SUPPORT IN 1 KILL".into(),
        _ if needed > 1 => format!("SUPPORT IN {needed} KILLS"),
        _ => String::new(),
    };
    if scan > 0 {
        let prefix = if text.is_empty() { "" } else { "  /  " };
        text = format!("UAV {scan}S{prefix}{text}");
    }
    let button = (1..=3).contains(&ready).then(|| layout.action_hint(SUPPORT, pad));
    (!text.is_empty()).then_some((text, GOLD, button))
}

fn task(search: [i32; 15], seat: usize) -> String {
    let attack = search[1] == seat as i32;
    if search[5] > 0 {
        return format!(
            "{} TAKES ROUND",
            if search[6] == 0 { "RED" } else { "BLUE" }
        );
    }
    if search[7] >= 0 {
        return format!(
            "{} {}",
            if attack { "GUARD" } else { "DEFUSE" },
            if search[7] == 0 { "A" } else { "B" }
        );
    }
    if !attack {
        return "DEFEND A / B".into();
    }
    if search[14] < 0 {
        "RECOVER BOMB"
    } else if search[14] == seat as i32 {
        "PLANT AT A OR B"
    } else {
        "ESCORT CARRIER"
    }
    .into()
}

#[derive(Default, Clone, Copy)]
struct AwardNotice {
    seen: i32,
    waiting: i32,
    current: Option<(usize, f64)>,
}
impl AwardNotice {
    fn update(&mut self, now: f64, eligible: i32) {
        self.waiting |= eligible & !self.seen;
        self.seen |= eligible;
        if self.current.is_some_and(|(_, until)| now < until) {
            return;
        }
        self.current = None;
        if self.waiting != 0 {
            let next = self.waiting.trailing_zeros() as usize;
            self.waiting &= !(1 << next);
            self.current = Some((next, now + 3.6));
        }
    }
}

pub(super) struct Canvas {
    pub(super) layouts: [Layout; 2],
    pub(super) gamepads: [bool; 2],
    pub(super) menu_pad: bool,
    awards: [AwardNotice; 2],
    comparison: [([i32; 3], String); 2],
    pub(super) match_line: String,
    pub(super) mobile_hud: bool,
    glass: glass::Glass,
    pub(super) calls: [super::audio::Callout; 2],
    pub(super) operators: Vec<String>,
    pub(super) career: Option<(LevelTable, [i32; 12])>,
    font: u32,
    glyphs: Option<[[f32; 4]; 128]>,
    menu_glyphs: Option<[[f32; 4]; 128]>,
    batch: Vec<[f32; 7]>,
    w: f32,
    h: f32,
}
impl Canvas {
    pub(super) fn new(root: &std::path::Path) -> Result<Self, String> {
        let mut font = 0;
        let buttons = prompts::read_sheet(root)?;
        let face = typeface::build();
        let (w,h) = (typeface::WIDTH, typeface::HEIGHT);
        let fallback;
        let (bitmap,filter) = match face.as_ref() {
            Some(f) => (f.pixels.as_ptr(), gl::LINEAR),
            None => {
                let small = atlas();
                fallback = (0..w*h).map(|i| small[(i/w*64/h)*128+i%w*128/w]).collect::<Vec<_>>();
                (fallback.as_ptr(), gl::NEAREST)
            }
        };
        unsafe {
            gl::GenTextures(1, &mut font);
            gl::BindTexture(gl::TEXTURE_2D, font);
            for p in [gl::TEXTURE_MIN_FILTER, gl::TEXTURE_MAG_FILTER] {
                gl::TexParameteri(gl::TEXTURE_2D, p, filter as i32);
            }
            gl::TexImage2D(gl::TEXTURE_2D, 0, gl::RGBA8 as i32, w as i32, (h*2) as i32,
                0, gl::RGBA, gl::UNSIGNED_BYTE, std::ptr::null());
            gl::TexSubImage2D(gl::TEXTURE_2D, 0, 0, 0, w as i32, h as i32,
                gl::RED, gl::UNSIGNED_BYTE, bitmap.cast());
            gl::TexSubImage2D(gl::TEXTURE_2D, 0, 0, h as i32, prompts::WIDTH as i32,
                prompts::HEIGHT as i32, gl::BGRA, gl::UNSIGNED_BYTE, buttons.as_ptr().cast());
            if face.is_some() {
                gl::TexParameteri(gl::TEXTURE_2D, gl::TEXTURE_MAX_LEVEL, 2);
                gl::GenerateMipmap(gl::TEXTURE_2D);
                gl::TexParameteri(gl::TEXTURE_2D, gl::TEXTURE_MIN_FILTER, gl::LINEAR_MIPMAP_LINEAR as i32);
            }
        }
        let mut ui = Self::with_font(font);
        if let Some(f) = face {
            ui.glyphs = Some(f.glyphs);
            ui.menu_glyphs = Some(f.menu);
        }
        Ok(ui)
    }
    pub(super) fn reset_scene(&mut self) {
        let mut clean = Self::with_font(self.font);
        clean.glyphs = self.glyphs.take();
        clean.menu_glyphs = self.menu_glyphs.take();
        *self = clean;
    }
    fn with_font(font: u32) -> Self {
        Self {
            layouts: Default::default(),
            gamepads: [false; 2],
            menu_pad: false,
            awards: Default::default(),
            comparison: Default::default(),
            match_line: String::new(),
            mobile_hud: false,
            glass: Default::default(),
            operators: vec![],
            calls: Default::default(),
            career: None,
            font,
            glyphs: None,
            menu_glyphs: None,
            batch: Vec::with_capacity(6144),
            w: 1.,
            h: 1.,
        }
    }
    pub(super) fn begin(&mut self, w: i32, h: i32) {
        self.w = w as f32;
        self.h = h as f32;
        self.batch.clear();
    }
    fn quad(&mut self, [x, y, w, h]: [f32; 4], uv: [f32; 4], c: i32, opacity: f32) {
        let v = |x: f32, y: f32, u: f32, t: f32| {
            [
                2. * x / self.w - 1.,
                1. - 2. * y / self.h,
                0.,
                u,
                t,
                c as f32,
                opacity,
            ]
        };
        let [l, t, r, b] = uv;
        let a = v(x, y, l, t);
        let br = v(x + w, y + h, r, b);
        self.batch
            .extend([a, v(x + w, y, r, t), br, a, br, v(x, y + h, l, b)]);
    }
    pub(super) fn rect(&mut self, x: f32, y: f32, w: f32, h: f32, c: i32, alpha: f32) {
        self.quad(
            [x, y, w, h],
            [0.5 / 128., 0.5 / 64., 0.5 / 128., 0.5 / 64.],
            c,
            alpha,
        );
    }
    pub(super) fn text(&mut self, x: f32, y: f32, k: f32, s: &str, c: i32) {
        for (i, ch) in s.chars().enumerate() {
            if ch == ' ' {
                continue;
            }
            let ch = match ch {
                '|' => 'I',
                chr if chr as u32 == 96 => '\'',
                _ => ch.to_ascii_uppercase(),
            };
            let ch = if (' '..='_').contains(&ch) {
                ch as u8
            } else {
                b'?'
            };
            let (u, v) = ((ch % 16) as f32 * 8., (ch / 16) as f32 * 8.);
            if let Some(glyphs) = &self.glyphs {
                self.quad([(x + i as f32*k*6.).round(), (y-k*0.9).round(), 5.9*k, 9.*k],
                    glyphs[ch as usize], c, 1.);
                continue;
            }
            self.quad(
                [(x + i as f32 * k * 6.).round(), y.round(), 5. * k, 7. * k],
                [u / 128., v / 64., (u + 5.) / 128., (v + 7.) / 64.],
                c,
                1.,
            );
        }
    }
    // Proportional menu copy, separate from the fixed columns of the HUD and records.
    pub(super) fn menu_text(&mut self, [x,mid,width,size]: [f32;4], centered: bool, s: &str, color: i32) {
        let Some(glyphs) = self.menu_glyphs.as_ref() else {
            let k = size.min(width / (6. * s.chars().count().max(1) as f32));
            let left = if centered { x - s.chars().count() as f32*3.*k } else { x };
            self.text(left, mid-3.5*k, k, s, color);
            return;
        };
        let index = |ch:char| if (' '..='~').contains(&ch) { ch as usize } else { b'?' as usize };
        let advance = |uv:[f32;4]| {
            if uv[2] == 0. { 2.9 } else { (uv[2]-uv[0])*typeface::WIDTH as f32*9./44. + 0.65 }
        };
        let units = s.chars().map(|ch| advance(glyphs[index(ch)])).sum::<f32>();
        let k = size.min(width / units.max(1.));
        let mut pen = if centered { x - units*k*0.5 } else { x };
        for ch in s.chars() {
            let uv = self.menu_glyphs.as_ref().unwrap()[index(ch)];
            let step = advance(uv);
            if ch != ' ' {
                self.quad([pen.round(), (mid-4.4*k).round(), (step-0.65)*k, 51.*9./44.*k], uv, color, 1.);
            }
            pen += step*k;
        }
    }
    pub(super) fn centered(&mut self, x: f32, y: f32, width: f32, k: f32, s: &str, c: i32) {
        let units = (s.chars().count() * 6).max(1) as f32;
        let size = k.min(width / units);
        self.text(x - size * units * 0.5, y, size, s, c);
    }
    pub(super) fn commands(&mut self,x:f32,y:f32,k:f32,pad:bool,back:&str) {
        self.command(x,y,k,pad,("A","ENTER","SELECT",GREEN));
        self.command(x+148.*k,y,k,pad,("B","ESC",back,RED));
    }
    pub(super) fn command(&mut self,a:f32,y:f32,k:f32,pad:bool,(letter,key,caption,color):(&str,&str,&str,i32)) {
        let width = if pad { 34. } else if key.len() < 3 { 38. } else { 65. };
        self.button(a+width*k*0.5, y, width*k, 34.*k, pad, if pad {letter} else {key});
        self.menu_text([a+(width+5.)*k,y,(141.-width)*k,1.86*k],false,caption,if pad {color} else {WHITE});
    }
    pub(super) fn menu_actions(&mut self,x:f32,y:f32,k:f32,select:&str,back:&str) {
        self.command(x,y,k,self.menu_pad,("A","ENTER",select,GREEN));
        self.command(x+172.*k,y,k,self.menu_pad,("B","ESC",back,RED));
    }
    pub(super) fn map(&mut self, scene: &Scene, x: f32, y: f32, scale: f32, c: i32) {
        self.floor_plan(scene.minimap(), x, y, scale, c);
    }
    pub(super) fn floor_plan(&mut self, plan: &death_hand_lite_shell::minimap::Layout, x: f32, y: f32, scale: f32, c: i32) {
        for &[left, top, width, height] in &plan.floors {
            self.rect(
                x + left as f32 * scale,
                y + top as f32 * scale,
                width as f32 * scale,
                height as f32 * scale,
                c,
                1.,
            );
        }
    }
    fn radar(&mut self, g: &Match<'_>, i: usize, x: f32, y: f32, side: f32) {
        let scale = side / g.scene.width.max(g.scene.height) as f32;
        let x = x + (side - g.scene.width as f32 * scale) * 0.5;
        let y = y + (side - g.scene.height as f32 * scale) * 0.5;
        self.map(g.scene, x, y, scale, GRAY);
        let unit = (side / 80.).clamp(1., 3.);
        let view = g.observer(i).unwrap_or(i);
        let phase = if view==i {g.scan_phase(i)} else {-1.};
        if phase >= 0. {
            let beam = phase as f32 * g.scene.width as f32 * scale;
            let trail = beam.min(2. * unit);
            self.rect(x + beam - trail, y, trail + 1., g.scene.height as f32 * scale, GREEN, 0.55);
        }
        let search = g.search_hud();
        let hill = g.hardpoint_hud();
        let mut objective = |at: &[i32], label: &str, tint| {
            let cx = x + at[0] as f32 * scale / 1000.;
            let cy = y + at[1] as f32 * scale / 1000.;
            let k = unit.min(2.);
            self.rect(cx - 4.5*k, cy - 5.*k, 9.*k, 10.*k, INK, 0.95);
            self.centered(cx, cy - 3.5*k, 8.*k, k, label, tint);
        };
        if search[0] > 0 {
            for (site, label) in ["A", "B"].into_iter().enumerate() {
                objective(&search[8+2*site..], label, if search[7] == site as i32 { RED } else { GOLD });
            }
        } else if hill[0] > 0 {
            objective(&hill[8..], &hill[0].to_string(), match (hill[5], hill[1]) {
                (1, _) => GOLD, (_, 0) => RED, (_, 1) => BLUE, _ => CYAN,
            });
        }
        // Offset the case so it survives the carrier marker. Only attackers see it.
        if search[0] > 0 && search[1] == i as i32 && search[5] == 0 && search[7] < 0 {
            let bx = x + search[12] as f32 * scale / 1000.;
            let by = y + search[13] as f32 * scale / 1000.;
            let k = unit.min(2.);
            let by = by + if by - y < 11.*k { 7.*k } else { -7.*k };
            self.rect(bx-5.*k, by-4.*k, 10.*k, 7.*k, INK, 0.95);
            self.rect(bx-4.*k, by-2.*k, 8.*k, 4.*k, GOLD, 1.);
            self.rect(bx-2.*k, by-3.*k, 4.*k, k, GOLD, 1.);
            self.rect(bx-k, by-k, 2.*k, 2.*k, INK, 1.);
        }
        let mut mark = |at: [f64; 2], color: i32, size: f32| {
            let r = unit * size;
            self.rect(
                x + at[0] as f32 * scale - r,
                y + at[1] as f32 * scale - r,
                2. * r,
                2. * r,
                color,
                1.,
            );
        };
        for (j, e) in g.enemies.iter().enumerate() {
            if e.hp <= 0. {
                continue;
            }
            if view==g.players.len()+j {
                mark(e.xy, WHITE, 2.);
                mark([e.xy[0]+e.yaw.cos()*3.,e.xy[1]+e.yaw.sin()*3.], WHITE, 0.8);
            } else if e.crew || (g.team_deathmatch && g.bot_team(j) == i) {
                mark(e.xy, CYAN, 1.6);
            } else if g.mode != Mode::Deathmatch || e.attack > 0. {
                mark(e.xy, RED, 1.5);
            }
        }
        for xy in g.scan_markers(i).filter(|_| view==i) {
            mark(xy, RED, 2.);
        }
        for (seat, p) in g.players.iter().enumerate() {
            if p.hp > 0. && (i == seat || g.mode != Mode::Deathmatch) {
                mark(p.xy, if seat == view { WHITE } else { CYAN }, 2.);
                if seat!=view {continue;}
                mark(
                    [p.xy[0] + p.yaw.cos() * 3., p.xy[1] + p.yaw.sin() * 3.],
                    WHITE,
                    0.8,
                );
            }
        }
        for (owner, xy, _, _) in g.aircraft() {
            let tint = if owner == i || g.team_deathmatch && owner % 2 == i { CYAN } else { RED };
            let ax = x + xy[0] as f32 * scale;
            let ay = y + xy[1] as f32 * scale;
            self.rect(ax-4.*unit, ay-3.*unit, 8.*unit, 1.5*unit, tint, 1.);
            self.rect(ax-unit, ay-2.*unit, 2.*unit, 5.*unit, tint, 1.);
            self.rect(ax-2.5*unit, ay+2.*unit, 5.*unit, unit, tint, 1.);
        }
        if let Some(xy) = g.support_cursor(i) {
            let ax = x + xy[0] as f32 * scale;
            let ay = y + xy[1] as f32 * scale;
            for (k,tint) in [(1.1, INK), (0.55, GOLD)] {
                self.rect(ax-4.*unit, ay-k*unit, 8.*unit, 2.*k*unit, tint, 1.);
                self.rect(ax-k*unit, ay-4.*unit, 2.*k*unit, 8.*unit, tint, 1.);
            }
        }
    }

    fn diagnostics(&mut self, right: f32, u: f32, stats: &super::display::FrameStats) {
        // Match objectives occupy the center; stay above the split comparison.
        let center = right - 55. * u;
        self.rect(right - 102. * u, 32. * u, 94. * u, 21. * u, INK, 0.87);
        self.centered(center, 33. * u, 90. * u, 1.15 * u, &stats.timing, GOLD);
        self.centered(center, 43. * u, 90. * u, 1.15 * u, &stats.resolution, WHITE);
    }

    fn compare_seats(&mut self, left: f32, w: f32, u: f32, seat: usize, stats: [[i32; 3]; 2]) {
        let width = (w - 116. * u).min(315. * u);
        let x = left + w - width - 8. * u;
        self.rect(x, 55. * u, width, 33. * u, INK, 0.83);
        for (i, values) in stats.into_iter().enumerate() {
            let (stored, label) = &mut self.comparison[i];
            if *stored != values || label.is_empty() {
                use std::fmt::Write;
                *stored = values;
                label.clear();
                let [kills, score, points] = values;
                write!(
                    label,
                    "P{}   {kills} KILLS   {score} SCORE   {points} PTS",
                    i + 1
                )
                .unwrap();
            }
            let line = std::mem::take(label);
            self.centered(
                x + width * 0.5,
                (58. + 15. * i as f32) * u,
                width - 8. * u,
                1.45 * u,
                &line,
                if i == seat { GOLD } else { WHITE },
            );
            self.comparison[i].1 = line;
        }
    }

    fn kill_feed(&mut self, feed: &[i32; 18], seat: usize, humans: usize) {
        if feed[0] == 0 {
            return;
        }
        let w = self.w / humans as f32;
        let u = (self.h / 540.).min(w / 442.);
        let left = w * seat as f32;
        let width = (w - 132. * u).min(361. * u);
        let right = left + w - 8. * u;
        let first_y = if humans == 2 { 91. } else { 60. };
        for (j, row) in feed.chunks_exact(3).take(4).enumerate() {
            if row[0] <= 0 || row[1] <= 0 {
                break;
            }
            let line = format!(
                "{} KILLED {}",
                operator(&self.operators, row[0] as usize - 1, humans),
                operator(&self.operators, row[1] as usize - 1, humans)
            );
            let y = (first_y + 17. * j as f32) * u;
            let size = (width - 12. * u).min(6. * 1.4 * u * line.chars().count() as f32);
            let tint = if row[0] == seat as i32 + 1 {
                GOLD
            } else if row[1] == seat as i32 + 1 {
                RED
            } else {
                WHITE
            };
            self.rect(
                right - size - 12. * u,
                y,
                size + 12. * u,
                16. * u,
                INK,
                0.75,
            );
            self.centered(
                right - size * 0.5 - 6. * u,
                y + 3. * u,
                size,
                1.4 * u,
                &line,
                tint,
            );
        }
        if let Some(victim) = confirmation(feed, seat) {
            let text = format!("YOU KILLED  {}", operator(&self.operators, victim, humans));
            let width = (text.chars().count() as f32 * 15.5 * u + 16. * u).min(w * 0.86);
            let y = self.h * 0.65;
            let cx = left + w * 0.5;
            self.rect(cx - width * 0.5, y, width, 30. * u, INK, 0.78);
            self.centered(cx, y + 6. * u, width - 14. * u, 2.55 * u, &text, RED);
        }
    }

    fn status_strip(
        &mut self,
        g: &Match<'_>,
        i: usize,
        s: &[i32; match_report::STATUS_LEN],
        gain: i64,
    ) {
        let width = self.w / g.players.len() as f32;
        let left = width * i as f32;
        let u = (self.h / 540.).min(width / 442.);
        let castle = g.mode != Mode::Deathmatch && !g.scene.facades.is_empty();
        let mut gun = g.rules.weapons[s[3] as usize].name.clone();
        if s[23] >= 100 {
            gun.push_str(&format!(" +{}", s[23] / 100));
        }
        let item = format!(
            "{} {}",
            match s[25] / 10 {
                0 => "FRAG",
                1 => "FIRE",
                _ => "DECOY",
            },
            s[25] % 10
        );
        let hp = s[0].max(0);
        let ammo = format!("{} / {}", s[1], s[2]);
        let top = self.h - 66. * u;
        let vital = if hp < 30 { RED } else { CYAN };
        self.rect(left, top, width, 66. * u, INK, 0.9);
        self.rect(
            left,
            top,
            width * (hp as f32 / 100.).min(1.),
            3. * u,
            vital,
            1.,
        );
        if self.mobile_hud {
            let title = format!("HP {hp}   ARMOR {}   {gun}   {ammo}", s[29]);
            let stats = format!("{} KILLS   {} SCORE   {} PTS   {item}", s[6], s[4], s[5]);
            self.centered(
                left + width / 2.,
                top + 13. * u,
                width - 16. * u,
                2.1 * u,
                &title,
                WHITE,
            );
            self.centered(
                left + width / 2.,
                top + 40. * u,
                width - 16. * u,
                1.7 * u,
                &stats,
                GOLD,
            );
        } else {
            let mp = g.mode == Mode::Deathmatch;
            let cells = [
                (
                    if mp { "KILLS" } else { "WAVE" },
                    if mp { s[6] } else { s[8] }.to_string(),
                    WHITE,
                ),
                ("SCORE", s[4].to_string(), GOLD),
                ("HEALTH", hp.to_string(), if hp < 30 { RED } else { WHITE }),
                ("ARMOR", s[29].to_string(), CYAN),
                ("AMMO", ammo, if s[1] == 0 { RED } else { WHITE }),
                ("POINTS", s[5].to_string(), GOLD),
                if castle {
                    ("AMULET", s[20].to_string(), CYAN)
                } else {
                    ("THROW", item, WHITE)
                },
                ("WEAPON", gun, WHITE),
            ];
            let cols = if width / u < 800. { 4 } else { 8 };
            let cw = width / cols as f32;
            let ch = 63. * u / (cells.len() / cols) as f32;
            for (index, (label, value, color)) in cells.iter().enumerate() {
                let x = left + (index % cols) as f32 * cw;
                let cy = top + 3. * u + (index / cols) as f32 * ch;
                if index % cols != 0 {
                    self.rect(x, cy + 2. * u, u, ch - 4. * u, SLATE, 1.);
                }
                self.centered(
                    x + cw / 2.,
                    cy + ch * 0.12,
                    cw - 6. * u,
                    (ch * 0.032).min(1.45 * u),
                    label,
                    GRAY,
                );
                self.centered(
                    x + cw / 2.,
                    cy + ch * 0.5,
                    cw - 6. * u,
                    (ch * 0.051).min(2.35 * u),
                    value,
                    *color,
                );
            }
        }
        // Cumulative match XP is distinct from spendable points.
        if gain > 0 {
            let y = if castle { 153. } else { 127. };
            self.rect(left + 8. * u, y * u, 88. * u, 19. * u, INK, 0.84);
            self.centered(
                left + 52. * u,
                (y + 4.) * u,
                84. * u,
                1.45 * u,
                &format!("+{gain} XP"),
                GOLD,
            );
        }
    }

    pub(super) fn observe_awards(&mut self, g: &Match<'_>, prior: [i32; 2]) {
        for (seat, &old) in prior.iter().enumerate().take(g.players.len()) {
            self.awards[seat].update(
                g.seconds,
                super::records::human_awards(g, seat, false) & !old,
            );
        }
    }
    fn weapon_wheel(&mut self, g: &Match<'_>, i: usize, view: WheelView) {
        let mut inv = [0; 2 + 3 * death_hand_lite_shell::arena::WEAPON_CAP];
        g.players[i].wheel_inventory(&mut inv);
        let count = inv[0] as usize;
        let first = view.state.page * PAGE;
        let visible = count.saturating_sub(first).min(PAGE);
        if visible == 0 {
            return;
        }
        let w = self.w / g.players.len() as f32;
        let (cx, cy) = (w * (i as f32 + 0.5), self.h * 0.5);
        let r = (w * 0.46).min(self.h * 0.395);
        self.rect(w * i as f32, 0., w, self.h, INK, 0.72);
        let span = std::f32::consts::TAU / visible as f32;
        let steps = 64usize.div_ceil(visible);
        let selected = view
            .state
            .choice
            .filter(|s| (first..first + visible).contains(s));
        for slot in first..first + visible {
            let index = 2 + 3 * slot;
            let focus = Some(slot) == selected;
            let active = inv[index] == inv[1];
            let color = if focus {
                GOLD
            } else if active {
                CYAN
            } else {
                SLATE
            };
            let angle = origin(visible) as f32 + span * (slot - first) as f32;
            let (sw, sh) = (self.w, self.h);
            let vertex = |step: usize, size: f32| {
                let a = angle + (step as f32 / steps as f32 - 0.5) * (span - 0.032);
                [
                    2. * (cx + r * size * a.cos()) / sw - 1.,
                    1. - 2. * (cy + r * size * a.sin()) / sh,
                    0.,
                    0.5 / 128.,
                    0.5 / 64.,
                    color as f32,
                    0.96,
                ]
            };
            for j in 0..steps {
                let a = vertex(j, 0.54);
                let b = vertex(j, 1.);
                let c = vertex(j + 1, 1.);
                self.batch.extend([a, b, c, a, c, vertex(j + 1, 0.54)]);
            }
            let (x, y) = (cx + 0.76 * r * angle.cos(), cy + 0.76 * r * angle.sin());
            let ink = if active || focus { INK } else { WHITE };
            self.centered(
                x,
                y - r * 0.09,
                r * 0.42,
                r * 0.012,
                &g.rules.weapons[inv[index] as usize].name,
                ink,
            );
            self.centered(
                x,
                y + r * 0.025,
                r * 0.395,
                r * 0.011,
                &format!("{} / {}", inv[index + 1], inv[index + 2]),
                ink,
            );
        }
        let slot = selected
            .or_else(|| (0..count).find(|s| inv[2 + 3 * s] == inv[1]))
            .unwrap_or(first);
        let at = 2 + slot * 3;
        let title = if selected.is_none() {
            "SELECT"
        } else if inv[at] == inv[1] {
            "EQUIPPED"
        } else {
            "RELEASE TO EQUIP"
        };
        self.centered(cx, cy - r * 0.215, r * 0.88, r * 0.012, title, CYAN);
        self.centered(
            cx,
            cy - r * 0.07,
            r * 0.95,
            r * 0.021,
            &g.rules.weapons[inv[at] as usize].name,
            WHITE,
        );
        self.centered(
            cx,
            cy + r * 0.13,
            r * 0.84,
            r * 0.015,
            &format!("{} / {}", inv[at + 1], inv[at + 2]),
            GOLD,
        );
        let [prev, next, cancel] = view.hints;
        let paged = count > PAGE;
        let k = r / 210.;
        let y = cy + 1.115*r;
        let half = if paged {140.} else {62.} * k;
        self.rect(cx-half,y-18.*k,2.*half,36.*k,INK,1.);
        if paged {
            let page = format!("{} / {}",view.state.page+1,count.div_ceil(PAGE));
            self.button(cx-112.*k,y,46.*k,33.*k,true,prev);
            self.centered(cx-62.*k,y-6.*k,55.*k,1.75*k,&page,WHITE);
            self.button(cx-12.*k,y,46.*k,33.*k,true,next);
        }
        self.button(cx+half-94.*k,y,40.*k,33.*k,true,cancel);
        self.menu_text([cx+half-70.*k,y,65.*k,1.7*k],false,"CANCEL",WHITE);
    }
    fn seat(
        &mut self,
        g: &Match<'_>,
        i: usize,
        expanded: bool,
        wheel: Option<WheelView>,
        reticle_alpha: u8,
        header: &str,
    ) {
        let s = match_report::display_status(g, i).unwrap();
        let view = g.observer(i).unwrap_or(i);
        let watching = view!=i;
        let w = self.w / g.players.len() as f32;
        let h = self.h;
        let left = w * i as f32;
        let cx = left + w * 0.5;
        let cy = h * 0.5;
        let u = (h / 540.).min(w / 442.);
        let p = g.players.get(view).unwrap_or(&g.players[i]);
        self.glass(left, w, s[0]);
        if i > 0 {
            self.rect(left - 1., 0., 2., h, INK, 1.);
        }
        let search = g.search_hud();
        let hill = g.hardpoint_hud();
        let personal;
        let line = if header.is_empty() {
            personal = format!("WAVE {}    {} KILLS    {} PTS", s[8], s[6], s[5]);
            personal.as_str()
        } else {
            header
        };
        self.rect(left, 0., w, 30. * u, INK, 0.83);
        let (tag, color) = if watching {
            if view>=g.players.len() { ("BOT", CYAN) } else if view==0 { ("P1", GOLD) } else { ("P2", GOLD) }
        } else if g.team_deathmatch {
            if i == 0 {
                ("P1 RED", RED)
            } else {
                ("P2 BLUE", CYAN)
            }
        } else if i == 0 {
            ("P1", GOLD)
        } else {
            ("P2", GOLD)
        };
        self.centered(left + 36. * u, 9. * u, 64. * u, 1.55 * u, tag, color);
        self.centered(cx, 9. * u, w - 152. * u, 1.8 * u, line, WHITE);
        let gain = earned_xp(s[4], s[21], s[32]);
        if let Some((levels, start)) = &self.career {
            let (level, progress) = levels.progress(start[view] as i64 + gain);
            self.centered(
                left + w - 36. * u,
                9. * u,
                64. * u,
                1.55 * u,
                &format!("LV {level}"),
                GOLD,
            );
            let track = w - 16. * u;
            self.rect(left + 8. * u, 27. * u, track, 3. * u, SLATE, 1.);
            self.rect(
                left + 8. * u,
                27. * u,
                track * (progress as f32 / 1_000_000.),
                3. * u,
                GOLD,
                1.,
            );
        }
        let mut hint = String::new();
        if search[0] > 0 {
            let mut viewed=search;
            if watching {
                // Search reserves actor IDs 0 and 1 for humans even in solo play.
                let actor=if view<g.players.len() {view} else {view-g.players.len()+2};
                if search[14]>=0 {viewed[14]=if search[14]==actor as i32 {i as i32} else {2};}
            }
            hint = format!("R{}  {}", search[0], task(viewed, i));
        } else if hill[0] > 0 {
            let team = if hill[5] != 0 {
                "CONTESTED"
            } else {
                match hill[1] {
                    0 => "RED",
                    1 => "BLUE",
                    _ => "OPEN",
                }
            };
            hint = format!("HILL {}  {team}  {}S", hill[0], hill[4]);
        } else if g.intermission > 0. {
            hint = format!("NEXT WAVE  {}", s[9]);
        }
        if !hint.is_empty() {
            self.centered(cx, 38. * u, w - 210. * u, 1.5 * u, &hint, GOLD);
        }
        let mini = 88. * u;
        self.rect(left + 8. * u, 38. * u, mini, mini, INK, 0.83);
        self.radar(g, i, left + 10. * u, 40. * u, mini - 4. * u);
        let unobstructed = !expanded && wheel.is_none() && g.support_cursor(i).is_none();
        if g.players.len() == 2 && unobstructed {
            self.compare_seats(
                left,
                w,
                u,
                i,
                std::array::from_fn(|j| {
                    let p = &g.players[j];
                    [p.kills, p.score, p.points]
                }),
            );
        }
        let mut notice_top = 131.;
        if g.mode == Mode::Deathmatch && unobstructed {
            let feed = g.match_feed();
            if g.players.len() == 2 && feed[6] != 0 {
                notice_top = 161.;
            }
            self.kill_feed(&feed, i, g.players.len());
        }
        if g.mode != Mode::Deathmatch && !g.scene.facades.is_empty() {
            self.rect(left + 8. * u, 126. * u, mini, 25. * u, INK, 0.84);
            self.centered(
                left + 52. * u,
                131. * u,
                mini - 4. * u,
                1.3 * u,
                &format!("AMULET {}", s[20]),
                CYAN,
            );
            let max = g.players.get(view).map_or(100., |actor| actor.energy_max.max(1.));
            let fill = (s[20] as f64 / max).clamp(0., 1.) as f32;
            self.rect(
                left + 10. * u,
                146. * u,
                (mini - 4. * u) * fill,
                3. * u,
                CYAN,
                1.,
            );
        }
        if !watching && s[0] > 0 && unobstructed {
            let pad = self.gamepads[i];
            let notice = if g.mode == Mode::Deathmatch {
                support_notice(g.support_hud(i), &self.layouts[i], pad)
            } else if !g.scene.facades.is_empty() && s[0] <= 20 {
                let (text,key) = if p.heal > 0. {
                    ("HEALING",None)
                } else if p.energy > 0. {
                    ("LOW HEALTH / HEAL",Some(self.hint_key(i,HEAL)))
                } else {
                    ("LOW HEALTH / AMULET EMPTY",None)
                };
                Some((text.into(), RED,key))
            } else {
                None
            };
            if let Some((text, ink, key)) = notice {
                let inset = key.as_ref().map_or(0., |s| if s.len() > 2 {57.} else {31.}) * u;
                let width = ((text.len() as f32 * 9. + 16.) * u + inset).min(w - 208.*u);
                self.rect(cx - width * 0.5, notice_top * u, width, 20. * u, INK, 0.84);
                if let Some(label) = key {
                    self.button(cx+(width-inset)*0.5,(notice_top+10.)*u,inset,24.*u,pad,&label);
                }
                self.centered(
                    cx-inset*0.5,
                    (notice_top + 5.) * u,
                    width - inset - 10. * u,
                    1.5 * u,
                    &text,
                    ink,
                );
            }
        }
        if unobstructed && !watching
            && let Some((id, until)) = self.awards[i].current
            && let Some((_, title)) = super::records::AWARDS.get(id)
        {
            let width = (w - 32. * u).min(342. * u);
            let x = cx - width * 0.5;
            let y = (notice_top + 26.) * u;
            self.rect(x, y, width, 32. * u, INK, 0.92);
            self.rect(
                x,
                y + 30. * u,
                width * ((until - g.seconds) / 3.6).clamp(0., 1.) as f32,
                2. * u,
                GOLD,
                1.,
            );
            self.centered(
                cx,
                y + 8. * u,
                width - 12. * u,
                1.95 * u,
                &format!("AWARD  /  {title}"),
                GOLD,
            );
        }
        if s[12] != 0 {
            for x in [left, left + w - 4. * u] {
                self.rect(x, 0., 4. * u, h, RED, 0.78);
            }
        }
        self.reticle([cx, cy], w, &s, reticle_alpha);
        if unobstructed && let Some(call) = self.calls[i].visible(g.seconds) {
            let width = (call.len() as f32 * 11. + 24.).min(w / u - 32.) * u;
            self.rect(cx - width * 0.5, h - 144. * u, width, 26. * u, INK, 0.88);
            self.centered(cx, h - 137. * u, width - 14. * u, 1.75 * u, call, WHITE);
        }
        let pos = [cx, h - 97.*u, w - 32.*u, u];
        if unobstructed && watching {
            let pad = self.gamepads[i];
            let prev = self.hint_key(i, if pad {JUMP} else {USE});
            let label = format!("WATCHING {}{}", operator(&self.operators,view,g.players.len()),
                if s[15]!=0 {"  /  RELOADING"} else {""});
            self.paired_strip(pos, pad, &prev, &label, if pad {"RT"} else {"LMB"});
        } else if unobstructed && s[0] <= 0 {
            let caption =
            if s[17] < 0 {
                format!("KILL CAM  {}  /  FIRE OR USE TO SKIP", -s[17])
            } else if search[0] > 0 {
                "ELIMINATED  /  NEXT ROUND".into()
            } else if s[17] > 0 {
                format!("RESPAWN  {}", s[17])
            } else {
                "DOWN".into()
            };
            self.action_strip(pos, i, &caption, None, false);
        } else if unobstructed && !g.finished {
            if s[15] != 0 {
                self.action_strip(pos, i, "RELOADING", None, false);
            } else {
                let (text, usable) = match_report::prompt_with_action(g, i);
                if !text.is_empty() {
                    let key = usable.then(|| self.hint_key(i, USE));
                    self.action_strip(pos, i, &text, key.as_deref(), false);
                } else {
                    self.ammo_strip(pos, i, g);
                }
            }
        }
        if let Some(view) = wheel {
            self.weapon_wheel(g, i, view);
        } else {
            self.status_strip(g, i, &s, gain);
        }
        if expanded || g.support_cursor(i).is_some() {
            let side = w.min(h) * 0.78;
            self.rect(left, 0., w, h, INK, 0.9);
            self.radar(g, i, cx - side * 0.5, cy - side * 0.5, side);
            if g.support_cursor(i).is_some() {
                let pad = self.gamepads[i];
                let confirm = self.hint_key(i, JUMP);
                let cancel = self.hint_key(i, if pad { STANCE } else { CROUCH });
                self.paired_strip([cx,h-25.*u,w*0.92,u], pad,
                    if pad {&confirm} else {"LMB"}, "STRIKE     /     CANCEL", if pad {&cancel} else {"RMB"});
            }
            self.centered(
                cx,
                18. * u,
                w,
                2. * u,
                if g.support_cursor(i).is_some() {
                    "AIRSTRIKE"
                } else {
                    "FIELD MAP"
                },
                GOLD,
            );
        }
    }
    fn scores(&mut self, g: &Match<'_>, paused: bool, seat: Option<usize>) {
        let width = if seat.is_some() {
            self.w / g.players.len() as f32
        } else {
            self.w
        };
        let left = width * seat.unwrap_or(0) as f32;
        let u = (width / 690.).min(self.h / 540.);
        let x = left + width * 0.5 - 320. * u;
        let y = self.h * 0.5 - 230. * u;
        self.rect(left, 0., width, self.h, INK, 0.91);
        self.text(
            x,
            y,
            3.4 * u,
            if g.finished {
                "AFTER ACTION"
            } else if paused {
                "PAUSED"
            } else {
                "STANDINGS"
            },
            GOLD,
        );
        // Fit each value in its own column. Large balances must not shift
        // the next player's XP, or shrink an entire row on a split screen.
        let widths = if g.finished {
            [184., 47., 47., 100., 94., 80., 88.]
        } else {
            [216., 54., 54., 112., 112., 92., 0.]
        };
        let table_row = |canvas: &mut Self, at: f32, ink: i32, cells: [&str; 7]| {
            let mut start = x;
            for (col, (label, width)) in cells.into_iter().zip(widths).enumerate() {
                if width == 0. {
                    continue;
                }
                let room = (width - 10.) * u;
                let k = (2.35 * u).min(room / (label.chars().count().max(1) * 6) as f32);
                let top = at + (2.35 * u - k) * 3.5;
                if col == 0 {
                    canvas.text(start, top, k, label, ink);
                } else {
                    canvas.centered(start + room * 0.5, top, room, k, label, ink);
                }
                start += width * u;
            }
        };
        table_row(
            self,
            y + 38. * u,
            GRAY,
            ["OPERATOR", "K", "D", "SCORE", "PTS", "XP", "RESULT"],
        );
        self.rect(x, y + 61. * u, 630. * u, u.max(1.), GRAY, 0.5);
        let rows = match_report::rows(g);
        let contest = match_report::contest(g);
        let mut order = [0; live_board::MAX];
        if live_board::order(
            contest,
            g.players.len(),
            &rows,
            |a, b| compare_names(&self.operators, g.players.len(), a, b),
            &mut order,
        )
        .is_none()
        {
            return;
        }
        let places = g
            .finished
            .then(|| match_report::standings(contest, g.players.len(), false, &rows));
        for (rank, &slot) in order[..rows.len()].iter().enumerate() {
            let i = slot as usize;
            let r = rows[i];
            let name = operator(&self.operators, i, g.players.len());
            let bonus = places.as_ref().map_or(0, |p| p[i].bonus);
            let score = r[2].saturating_add(bonus);
            let xp = g.players.get(i).map_or_else(
                || earned_xp(score, 0, 0),
                |p| earned_xp(score, p.healed.round() as i32, p.contact_xp),
            );
            let result = if let Some(places) = &places {
                match places[i].outcome {
                    Outcome::Won => "WON",
                    Outcome::Lost => "LOST",
                    Outcome::Draw => "DRAW",
                    _ => "END",
                }
            } else {
                ""
            };
            let tint = if g.team_deathmatch {
                if i % 2 == 0 { RED } else { CYAN }
            } else if i < g.players.len() {
                GOLD
            } else {
                WHITE
            };
            let row_y = y + (71. + 25. * rank as f32) * u;
            if seat == Some(i) {
                self.rect(x - 6. * u, row_y - 3. * u, 640. * u, 22. * u, WHITE, 0.13);
            }
            table_row(
                self,
                row_y,
                tint,
                [
                    &name,
                    &r[0].to_string(),
                    &r[1].to_string(),
                    &score.to_string(),
                    &r[3].saturating_add(bonus).to_string(),
                    &xp.to_string(),
                    result,
                ],
            );
        }
        if paused || g.finished {
            let pad = self.gamepads.iter().any(|&on| on);
            self.button(x+32.*u,y+414.*u,64.*u,32.*u,pad,if pad {"A"} else {"ENTER"});
            self.menu_text([x+72.*u,y+414.*u,300.*u,1.85*u],false,
                if g.finished {"MATCH RECAP"} else {"BACK TO PAUSE MENU"},WHITE);
        }
    }
}
impl Screen {
    fn read_combat_overlay(&mut self, w: i32, h: i32, pixels: &mut [u8]) -> Result<(), String> {
        assert_eq!(pixels.len(), w as usize * h as usize * 4);
        unsafe {
            gl::ClearColor(0., 0., 0., 1.);
            gl::Clear(gl::COLOR_BUFFER_BIT);
            self.present_ui();
            gl::ReadPixels(
                0,
                0,
                w,
                h,
                gl::RGBA,
                gl::UNSIGNED_BYTE,
                pixels.as_mut_ptr().cast(),
            );
            if gl::GetError() != gl::NO_ERROR {
                return Err("Combat HUD readback failed".into());
            }
        }
        Ok(())
    }

    // A deterministic background isolates fracture pixels from the other
    // seat's legitimate updates (e.g. the opponent health bar).
    pub(super) fn verify_damage(&mut self) -> Result<(), String> {
        let size = self.window.inner_size();
        let (w, h) = (size.width as i32, size.height as i32);
        let mut pixels = vec![0u8; (w * h * 4) as usize];
        for seat in 0..2 {
            let mut counts = Vec::new();
            for hp in [100, 71, 53, 35, 17, 72, 0] {
                self.canvas.begin(w, h);
                self.canvas.glass((seat * w / 2) as f32, (w / 2) as f32, hp);
                self.read_combat_overlay(w, h, &mut pixels)?;
                let mut n = 0;
                for (j, px) in pixels.chunks_exact(4).enumerate() {
                    if px[0] == 0 {
                        continue;
                    }
                    if ((j as i32 % w) * 2 / w) != seat {
                        return Err("Glass crossed viewports".into());
                    }
                    n += 1;
                }
                counts.push(n);
            }
            if counts[0] != 0
                || !counts[..5].windows(2).all(|p| p[1] > p[0])
                || counts[5..] != [0, 0]
            {
                return Err(format!("Wrong injury bands: {counts:?}"));
            }
            println!("Seat {} damage glass coverage: {counts:?}", seat + 1);
            let mut s = [0; match_report::STATUS_LEN];
            s[0] = 100;
            s[16] = 1;
            let cx = w as f32 * (0.25 + seat as f32 * 0.5);
            for (kind, expected) in [
                (1, [true, false, false]),
                (2, [false, true, false]),
                (3, [false, false, true]),
                (4, [false, true, true]),
            ] {
                s[13] = kind;
                self.canvas.begin(w, h);
                self.canvas
                    .reticle([cx, h as f32 * 0.5], w as f32 * 0.5, &s, 0);
                self.read_combat_overlay(w, h, &mut pixels)?;
                let mut found = [false; 3];
                for (j, px) in pixels.chunks_exact(4).enumerate() {
                    if px[0] == 0 {
                        continue;
                    }
                    let (x, y) = (j as i32 % w, j as i32 / w);
                    if x * 2 / w != seat || ((x as f32 - cx).abs() < 2. && (y - h / 2).abs() < 2) {
                        return Err(format!(
                            "Marker {kind} leaked into the sight center or another seat"
                        ));
                    }
                    if px[0] > 215 {
                        let ink = if px[2] > 190 {
                            0
                        } else if px[1] < 120 {
                            1
                        } else {
                            2
                        };
                        found[ink] = true;
                    }
                }
                if found != expected {
                    return Err(format!(
                        "Marker {kind} white/red/gold: {found:?}, wanted {expected:?}"
                    ));
                }
            }
            println!(
                "Seat {} ADS hit, kill, headshot and lethal headshot isolated",
                seat + 1
            );
        }
        Ok(())
    }
    pub(super) fn draw_hud(
        &mut self,
        g: &Match<'_>,
        missing: bool,
        board: [bool; 2],
        map: [bool; 2],
        wheel: [Option<WheelView>; 2],
    ) {
        let size = self.window.inner_size();
        let (w, h) = (size.width as i32, size.height as i32);
        let ui = &mut self.canvas;
        ui.begin(w, h);
        if let Some(menu) = &self.menu {
            if menu.scores() {
                ui.rect(0., 0., w as f32, h as f32, INK, 1.);
                ui.scores(g, true, None);
            } else {
                menu.paint(ui, size);
            }
            self.present_ui();
            return;
        }
        let mut line = std::mem::take(&mut ui.match_line);
        match_header(g, &ui.operators, &mut line);
        for i in 0..g.players.len() {
            ui.seat(
                g,
                i,
                map[i],
                wheel[i],
                self.renderer.reticle_alpha[i],
                &line,
            );
            if let Some(stats) = &self.stats
                && !missing
                && !g.finished
                && !board[i]
                && !map[i]
                && wheel[i].is_none()
                && g.support_cursor(i).is_none()
            {
                let width = ui.w / g.players.len() as f32;
                ui.diagnostics(
                    (i + 1) as f32 * width,
                    (ui.h / 540.).min(width / 442.),
                    stats,
                );
            }
        }
        ui.match_line = line;
        if g.finished {
            ui.scores(g, false, None);
        } else if !missing {
            for (seat, open) in board.into_iter().enumerate().take(g.players.len()) {
                if open && g.support_cursor(seat).is_none() {
                    ui.scores(g, false, Some(seat));
                }
            }
        }
        if missing && !g.finished {
            ui.rect(0., 0., w as f32, h as f32, INK, 0.88);
            ui.centered(
                w as f32 / 2.,
                h as f32 / 2.,
                w as f32,
                2.5,
                "CONNECT TWO CONTROLLERS",
                GOLD,
            );
        }
        unsafe {
            self.renderer.overlay(ui.font, w, h, &ui.batch);
        }
    }
    pub(super) fn present_ui(&mut self) {
        let ui = &self.canvas;
        unsafe {
            self.renderer
                .overlay(ui.font, ui.w as i32, ui.h as i32, &ui.batch);
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn board_ties_use_callsigns_not_bot_badges() {
        let names = vec![
            "Chris".into(),
            "Amy".into(),
            "BOT zelda".into(),
            "BOT Alex".into(),
        ];
        let mut slots = [0; 4];
        let tied = live_board::order(
            Contest::Solo,
            2,
            &[[0; 4]; 4],
            |a, b| compare_names(&names, 2, a, b),
            &mut slots,
        );
        assert_eq!(slots, [3, 1, 0, 2]);
        assert_eq!(tied, Some(true));
    }
    #[test]
    fn support_notice_follows_remaps_and_prioritizes_incoming_fire() {
        use super::super::bindings::{KEYS, PAD};
        use winit::keyboard::KeyCode::KeyI;
        let mut second = Layout::default();
        assert!(support_notice([0; 4], &second, false).is_none());
        assert_eq!(
            support_notice([0, 1, 0, 0], &second, true).unwrap().0,
            "SUPPORT IN 1 KILL"
        );
        assert_eq!(
            support_notice([3, 0, 0, 0], &second, true),
            Some(("HELICOPTER".into(), GOLD, Some("Up".into())))
        );
        assert!(second.rebutton(PAD.iter().position(|p| p.3 == SUPPORT).unwrap(), PAD[4].2));
        assert!(second.rekey(KEYS.iter().position(|k| k.3 == SUPPORT).unwrap(), KeyI));
        assert_eq!(second.action_hint(HEAL, true), "Up");
        for (pad, label) in [(true, "LB"), (false, "I")] {
            assert_eq!(
                support_notice([2, 0, 6, 0], &second, pad),
                Some(("UAV 6S  /  AIRSTRIKE".into(), GOLD, Some(label.into())))
            );
            assert_eq!(
                support_notice([2, 0, 6, 4], &second, pad),
                Some(("HELICOPTER LOCK / TAKE COVER".into(), RED, None))
            );
        }
        for threat in 1..=3 {
            assert_eq!(
                support_notice([1, 3, 0, threat], &second, true).unwrap().1,
                RED
            );
        }
    }
    #[test]
    fn simultaneous_awards_queue_once_and_stay_with_their_seat() {
        let mut notices = [AwardNotice::default(); 2];
        let first = 2 | 4;
        notices[1].update(1., first);
        assert_eq!(notices[1].current.unwrap().0, 1);
        notices[1].update(4., first);
        assert_eq!(notices[1].current.unwrap().0, 1);
        notices[1].update(4.61, first);
        assert_eq!(notices[1].current.unwrap().0, 2);
        notices[1].update(9., first);
        assert!(notices.iter().all(|n| n.current.is_none()));
        notices[0].update(10., 4);
        assert_eq!(notices[0].current.unwrap().0, 2);
        assert!(notices[1].current.is_none());
    }
    #[test]
    fn objective_follows_each_seat_and_round() {
        for attacker in 0..2 {
            let mut search = [0; 15];
            search[1] = attacker as i32;
            search[7] = -1;
            search[14] = -1;
            assert_eq!(task(search, attacker), "RECOVER BOMB");
            assert_eq!(task(search, 1 - attacker), "DEFEND A / B");
            search[14] = 3;
            assert_eq!(task(search, attacker), "ESCORT CARRIER");
            search[14] = attacker as i32;
            assert_eq!(task(search, attacker), "PLANT AT A OR B");
            for site in 0..2 {
                search[7] = site;
                let label = if site == 0 { "A" } else { "B" };
                assert_eq!(task(search, attacker), format!("GUARD {label}"));
                assert_eq!(task(search, 1 - attacker), format!("DEFUSE {label}"));
            }
            search[5] = 2;
            search[6] = 1;
            assert_eq!(task(search, attacker), "BLUE TAKES ROUND");
        }
    }
    #[test]
    #[ignore = "requires both game banks"]
    fn standings_are_confined_to_the_requesting_viewport() {
        use death_hand_lite_shell::content::Content;
        let path = std::path::PathBuf::from(std::env::var_os("DHLITE_MOBILE_DATA").unwrap());
        for (name, mode, bots) in [
            ("bunker", Mode::Survival, 2),
            ("colditz", Mode::Deathmatch, 10),
        ] {
            let bank = Content::load(&path, name, mode).unwrap();
            let mut game = Match::seeded(&bank.scene, &bank.rules, mode, true, bots, 0, 71, false);
            game.players[0].points = 12_345_678;
            game.players[1].score = 123_456_789;
            let mut canvas = Canvas::with_font(0);
            canvas.operators = vec!["A lengthy operator callsign".into(); 2 + bots];
            for (w, h) in [(960, 540), (1281, 721), (2560, 1080)] {
                use super::super::{KeyCode, PauseAction, PauseMenu, PhysicalSize, audio::Mix};
                let mut menu = PauseMenu::new(
                    true,
                    Default::default(),
                    Default::default(),
                    Default::default(),
                    Mix::from_percent(50),
                );
                let size = PhysicalSize::new(w as u32, h as u32);
                for key in [
                    KeyCode::Home,
                    KeyCode::ArrowDown,
                    KeyCode::ArrowDown,
                    KeyCode::Enter,
                    KeyCode::PageDown,
                    KeyCode::Escape,
                    KeyCode::ArrowDown,
                    KeyCode::Enter,
                    KeyCode::Escape,
                    KeyCode::ArrowDown,
                    KeyCode::Enter,
                    KeyCode::Escape,
                    KeyCode::ArrowDown,
                    KeyCode::Enter,
                    KeyCode::Escape,
                    KeyCode::ArrowDown,
                    KeyCode::Enter,
                    KeyCode::Escape,
                    KeyCode::ArrowDown,
                    KeyCode::Enter,
                    KeyCode::Escape,
                    KeyCode::ArrowDown,
                    KeyCode::Enter,
                    KeyCode::Escape,
                    KeyCode::ArrowDown,
                    KeyCode::Enter,
                    KeyCode::Escape,
                ] {
                    assert_eq!(menu.key(key, &path), PauseAction::Stay);
                    canvas.begin(w, h);
                    menu.paint(&mut canvas, size);
                    assert!(canvas.batch.len() > 180);
                    assert!(
                        canvas
                            .batch
                            .iter()
                            .all(|v| (-1. ..=1.).contains(&v[0]) && (-1. ..=1.).contains(&v[1])),
                        "pause {w}x{h} after {key:?}"
                    );
                }
                for seat in 0..2 {
                    canvas.begin(w, h);
                    canvas.weapon_wheel(
                        &game,
                        seat,
                        WheelView {
                            state: death_hand_lite_shell::wheel::Wheel {
                                page: 0,
                                choice: Some(0),
                            },
                            hints: ["LB", "RB", "B"],
                        },
                    );
                    assert!(canvas.batch.len() > 384);
                    assert!(
                        canvas
                            .batch
                            .iter()
                            .all(|v| (seat as f32 - 1. ..=seat as f32).contains(&v[0])
                                && (-1. ..=1.).contains(&v[1]))
                    );
                    for finished in [false, true] {
                        game.finished = finished;
                        canvas.begin(w, h);
                        canvas.scores(&game, false, Some(seat));
                        assert!(canvas.batch.len() > 300);
                        assert!(
                            canvas
                                .batch
                                .iter()
                                .all(|v| (seat as f32 - 1. ..=seat as f32).contains(&v[0])
                                    && (-1. ..=1.).contains(&v[1])),
                            "{name} {w}x{h}, seat {seat}, finished {finished}"
                        );
                    }
                    game.finished = false;
                }
                canvas.begin(w, h);
                canvas.scores(&game, true, None);
                assert_eq!((canvas.batch[0][0], canvas.batch[1][0]), (-1., 1.));
            }
        }
    }
    #[test]
    fn split_comparison_updates_when_a_purchase_changes_only_the_balance() {
        let mut canvas = Canvas::with_font(0);
        for seat in 0..2 {
            let left = seat as f32 * 480.;
            let mut rows = [[2, 450, 700], [1, 300, 600]];
            canvas.begin(960, 564);
            canvas.compare_seats(left, 480., 1., seat, rows);
            assert_eq!(canvas.comparison[0].1, "P1   2 KILLS   450 SCORE   700 PTS");
            assert_eq!(canvas.comparison[1].1, "P2   1 KILLS   300 SCORE   600 PTS");
            rows[1][2] -= 500;
            canvas.compare_seats(left, 480., 1., seat, rows);
            assert_eq!(canvas.comparison[1].1, "P2   1 KILLS   300 SCORE   100 PTS");
            canvas.compare_seats(left, 480., 1., seat, [[i32::MAX; 3]; 2]);
            assert!(
                canvas
                    .batch
                    .iter()
                    .all(|v| (seat as f32 - 1. ..=seat as f32).contains(&v[0]))
            );
        }
    }
    #[test]
    fn named_feed_and_confirmation_are_per_viewport() {
        let names = vec!["ALPHA".into(), "BRAVO".into(), "BOT Jamie Vale".into()];
        let mut feed = [0; 18];
        feed[..6].copy_from_slice(&[3, 2, 0, 1, 3, 1649]);
        assert_eq!(confirmation(&feed, 0), Some(2));
        assert_eq!(confirmation(&feed, 1), None);
        assert_eq!(operator(&names, 2, 2), "BOT Jamie Vale");
        feed[5] = 1650;
        assert_eq!(confirmation(&feed, 0), None);
        feed[12..].copy_from_slice(&[3, 1, 600, 2, 1, 700]);
        assert_eq!(confirmation(&feed, 1), Some(0));
        assert_eq!(operator(&[], 0, 1), "PLAYER 1");
        for seat in 0..2 {
            let mut canvas = Canvas::with_font(0);
            canvas.operators = names.clone();
            canvas.begin(960, 564);
            canvas.kill_feed(&feed, seat, 2);
            assert!(
                canvas
                    .batch
                    .iter()
                    .all(|v| (seat as f32 - 1. ..=seat as f32).contains(&v[0]))
            );
            assert_eq!(
                canvas.batch.iter().any(|v| v[1] < 0. && v[5] == RED as f32),
                seat == 1
            );
        }
    }
}
