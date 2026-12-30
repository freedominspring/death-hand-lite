//! Explicit conversion path. Optional session logs never touch a live career.
mod audio;
mod bindings;
mod display;
#[cfg(test)]
mod endurance;
mod farm;
mod hud;
mod import;
mod input;
mod journal;
mod library;
mod lobby;
mod pin;
mod portable;
mod records;
mod target;
mod textures;
mod transfer;
mod wall_check;

use crate::{desktop_gl as gl, windows::open_surface_with_depth, world_renderer::Renderer};
use death_hand_lite_shell::{
    arena::{ADS, FIRE, Input, Match, Mode, RELOAD},
    content::Content,
    simulation::Simulation,
};
use glutin::{
    context::PossiblyCurrentContext,
    display::GetGlDisplay,
    prelude::*,
    surface::{Surface, SwapInterval, WindowSurface},
};
use lobby::pause::{Action as PauseAction, Menu as PauseMenu};
use std::{
    ffi::{CString, OsString},
    num::NonZeroU32,
    path::Path,
    time::Instant,
};
use winit::{
    application::ApplicationHandler,
    dpi::PhysicalSize,
    event::{DeviceEvent, DeviceId, MouseButton, WindowEvent},
    event_loop::{ActiveEventLoop, EventLoop},
    keyboard::{KeyCode, PhysicalKey},
    window::{CursorGrabMode, Window, WindowId},
};

struct Screen {
    // Drop graphics objects before the current GL context.
    target: target::Target,
    stats: Option<display::FrameStats>,
    renderer: Renderer,
    canvas: hud::Canvas,
    overlay: bool,
    menu: Option<PauseMenu>,
    disconnected: bool,
    board: [bool; 2],
    map: [bool; 2],
    wheel: [Option<input::WheelView>; 2],
    context: PossiblyCurrentContext,
    surface: Surface<WindowSurface>,
    window: Window,
    title: String,
    placement: Option<display::Settings>,
}

impl Screen {
    fn open(
        events: &ActiveEventLoop,
        verify: bool,
        root: &Path,
        textures: &[(usize, String)],
    ) -> Result<Self, String> {
        let attrs = Window::default_attributes()
            .with_title("Death Hand Lite | Rust match")
            .with_visible(!verify)
            .with_inner_size(PhysicalSize::new(960, 564));
        let (window, context, surface, info) = open_surface_with_depth(events, attrs, 24)?;
        let display = context.display();
        gl::load_with(|key| display.get_proc_address(&CString::new(key).unwrap()));
        println!("OpenGL: {}", unsafe {
            glow::HasContext::get_parameter_string(&info, glow::RENDERER)
        });
        let renderer = unsafe {
            let mut renderer = Renderer::new().ok_or("World shader failed to compile or link")?;
            textures::upload(&mut renderer, root, textures)?;
            renderer
        };
        let interval = if verify {
            SwapInterval::DontWait
        } else {
            SwapInterval::Wait(NonZeroU32::MIN)
        };
        let _ = surface.set_swap_interval(&context, interval);
        Ok(Self {
            target: target::Target::default(),
            stats: None,
            renderer,
            canvas: hud::Canvas::new(root)?,
            overlay: !verify,
            menu: None,
            disconnected: false,
            board: [false; 2],
            map: [false; 2],
            wheel: [None; 2],
            context,
            surface,
            window,
            title: String::new(),
            placement: None,
        })
    }
    fn transition(&mut self, verify: bool) {
        if !verify {
            self.capture_mouse(false);
        }
        self.renderer.reset_scene();
        self.canvas.reset_scene();
        self.stats = None;
        self.overlay = !verify;
        self.menu = None;
        self.disconnected = false;
        self.board = [false; 2];
        self.map = [false; 2];
        self.wheel = [None; 2];
        self.title.clear();
    }
    fn apply_render_settings(&mut self, settings: &display::Settings, seats: usize) {
        self.renderer.comfort = settings.comfort();
        self.canvas.mobile_hud = settings.mobile_hud;
        self.target.presentation = settings.match_presentation(seats);
        self.stats = settings.diagnostics.then(display::FrameStats::default);
    }
    fn capture_mouse(&self, capture: bool) {
        if capture {
            let _ = self
                .window
                .set_cursor_grab(CursorGrabMode::Locked)
                .or_else(|_| self.window.set_cursor_grab(CursorGrabMode::Confined));
        } else {
            let _ = self.window.set_cursor_grab(CursorGrabMode::None);
        }
        self.window.set_cursor_visible(!capture);
    }
    fn draw(&mut self, game: &Match<'_>, read: bool) -> Result<Vec<u8>, String> {
        let size = self.window.inner_size();
        let (w, h) = (size.width as i32, size.height as i32);
        let mut frame = vec![];
        if w <= 0 || h <= 0 {
            return Ok(frame);
        }
        // The pause menu is opaque. Do not run any world or split viewport passes behind it.
        if !self.overlay || self.menu.is_none() {
            let size = self.target.draw(&mut self.renderer, game, w, h);
            if let Some(stats) = &mut self.stats {
                stats.resize(size);
            }
        }
        unsafe {
            if self.overlay {
                self.draw_hud(game, self.disconnected, self.board, self.map, self.wheel);
            }
            if read {
                frame.resize((w * h * 4) as usize, 0);
                gl::ReadPixels(
                    0,
                    0,
                    w,
                    h,
                    gl::RGBA,
                    gl::UNSIGNED_BYTE,
                    frame.as_mut_ptr().cast(),
                );
                let err = gl::GetError();
                if err != gl::NO_ERROR {
                    return Err(format!("World draw failed: GL 0x{err:x}"));
                }
            }
        }
        self.surface
            .swap_buffers(&self.context)
            .map_err(|e| e.to_string())?;
        if !read
            && self.menu.is_none()
            && !self.disconnected
            && !game.finished
            && let Some(stats) = &mut self.stats
        {
            stats.presented(Instant::now());
        }
        Ok(frame)
    }
}

struct Session<'a> {
    operators: Vec<String>,
    prior_awards: [i32; 2],
    base_xp: [i32; 12],
    mixer: audio::Mixer,
    mix: audio::Mix,
    display: display::Settings,
    pacing_probe: Option<(Instant, u32)>,
    close: bool,
    root: &'a Path,
    content: &'a Content,
    game: Match<'a>,
    journal: journal::Journal,
    sim: Simulation,
    controls: input::Controls,
    pad_poll: input::PadPoll,
    screen: Option<Screen>,
    incoming: Option<Screen>,
    returning: bool,
    verify: bool,
    focused: bool,
    last: Instant,
    error: Option<String>,
}

// Verification only. Bottom-up BGRA scanlines match the BMP file convention.
fn capture(frame: &[u8], size: PhysicalSize<u32>, pose: Option<u8>) -> Result<(), String> {
    use std::io::Write;
    let Some(path) = std::env::var_os("DHLITE_CAPTURE_BMP") else {
        return Ok(());
    };
    let mut path = std::path::PathBuf::from(path);
    if let Some(percent) = pose {
        path.set_extension(format!("ads-{percent:03}.bmp"));
    }
    let mut bytes = Vec::with_capacity(54 + frame.len());
    bytes.extend_from_slice(b"BM");
    for value in [
        54 + frame.len() as u32,
        0,
        54,
        40,
        size.width,
        size.height,
        1 | (32 << 16),
        0,
        frame.len() as u32,
        0,
        0,
        0,
        0,
    ] {
        bytes.extend_from_slice(&value.to_le_bytes());
    }
    for p in frame.chunks_exact(4) {
        bytes.extend_from_slice(&[p[2], p[1], p[0], 255]);
    }
    std::fs::File::create_new(path)
        .and_then(|mut f| f.write_all(&bytes))
        .map_err(|e| e.to_string())
}

// Compare the actual GL frame to the same camera with the weapon pass hidden.
// A centered red pixel alone also passes with a blocked aperture. These
// probes do not certify the artist's viewpoint or the apparent barrel angle.
fn check_pump_view(
    frame: &[u8],
    world: &[u8],
    size: PhysicalSize<u32>,
    seat: usize,
    seats: usize,
) -> Result<(), String> {
    let (w, h) = (size.width as usize, size.height as usize);
    let left = w * seat / seats;
    let right = w * (seat + 1) / seats;
    if right - left < 200 || h < 200 || world.len() != frame.len() || w * h * 4 != frame.len() {
        return Err("Expected a complete shotgun verification viewport".into());
    }
    let x = (left + right) / 2;
    let y = h / 2;
    // GL rows are bottom up. Use the sight opening, not the size of the
    // source image or the entire desktop, as each seat's unit of measure.
    let pixels = 72. * (h as f64 / 540.).min((right - left) as f64 / 640.);
    let changed = |dx: f64, dy: f64| {
        let col = (x as f64 + dx * pixels).round() as usize;
        let row = (y as f64 - dy * pixels).round() as usize;
        let i = (row * w + col) * 4;
        frame[i..i + 3] != world[i..i + 3]
    };
    for i in 0..8 {
        let dy = 1.2 + i as f64 * 0.18;
        if !changed(-0.3, dy) || !changed(0.3, dy) {
            return Err(format!(
                "Missing shotgun receiver on seat {} row {i}",
                seat + 1
            ));
        }
        let v = (i as f64 - 3.5) * 0.075;
        if changed(-0.3, v) || changed(0.3, v) {
            return Err(format!("Blocked shotgun lens on seat {} row {i}", seat + 1));
        }
    }
    Ok(())
}

impl Session<'_> {
    fn verify_shotgun(&mut self) -> Result<(), String> {
        let screen = self.screen.as_mut().unwrap();
        let seats = self.game.players.len();
        let weapons = &self.game.rules.weapons;
        let gun = weapons
            .iter()
            .position(|w| w.id == "bunker_shotgun")
            .ok_or("No shotgun in these map rules")?;
        let side = weapons
            .iter()
            .position(|w| w.sidearm)
            .ok_or("Missing sidearm")?;
        let mut xp = vec![0; weapons.len()];
        xp[gun] = 300;
        for seat in 0..seats {
            self.game
                .deploy(seat, gun as i32, side as i32, [-1; 4], &xp, 1 << gun);
            let p = &self.game.players[seat];
            if p.weapon != gun || !p.dots[gun] {
                return Err("Shotgun optic failed to equip".into());
            }
        }
        for percent in [0, 30, 49, 50, 60, 75, 90, 100] {
            for p in &mut self.game.players {
                p.ads = f64::from(percent) / 100.;
            }
            let frame = screen.draw(&self.game, true)?;
            let expected = crate::hit_marker::reticle_alpha(false, f64::from(percent) / 100.);
            if screen.renderer.reticle_alpha[..seats]
                .iter()
                .any(|&a| a != expected)
            {
                return Err(format!("Wrong crosshair fade at {percent}% ADS"));
            }
            let size = screen.window.inner_size();
            let (w, h) = (size.width as usize, size.height as usize);
            if w < 8 || h < 4 || frame.len() != w * h * 4 {
                return Err("Shotgun verification surface is empty".into());
            }
            capture(&frame, size, Some(percent))?;
            if percent == 100 {
                screen.renderer.verify_world_only = true;
                let world = screen.draw(&self.game, true);
                screen.renderer.verify_world_only = false;
                let world = world?;
                for seat in 0..seats {
                    check_pump_view(&frame, &world, size, seat, seats)?;
                }
            }
            if percent >= 50 {
                for seat in 0..seats {
                    let x = (w * seat / seats + w * (seat + 1) / seats) / 2;
                    let y = h / 2;
                    let dot = (y - 1..=y + 1).any(|row| {
                        (x - 1..=x + 1).any(|col| {
                            let i = (row * w + col) * 4;
                            frame[i] > 210 && frame[i + 1] < 85 && frame[i + 2] < 75
                        })
                    });
                    if !dot {
                        return Err(format!(
                            "Missing centered dot on seat {} at {percent}%",
                            seat + 1
                        ));
                    }
                }
            }
        }
        for p in &mut self.game.players {
            p.ads = 0.;
        }
        // Drive the real 60 Hz input path separately from the sampled poses.
        // Keep this disposable round independent of map/turn fixtures.
        let mut probe = Match::new(
            &self.content.scene,
            &self.content.rules,
            self.game.mode,
            seats == 2,
            0,
            gun,
        );
        let mut sim = Simulation::new();
        for seat in 0..seats {
            probe.deploy(seat, gun as i32, side as i32, [-1; 4], &xp, 1 << gun);
        }
        for tick in 0..18 {
            for seat in 0..seats {
                let buttons = match tick {
                    0..=6 | 8..=9 => ADS,
                    7 => ADS | FIRE,
                    16 => RELOAD,
                    _ => 0,
                };
                sim.input(
                    seat,
                    Input {
                        buttons,
                        ..Input::default()
                    },
                );
            }
            sim.advance(&mut probe, 1. / 60., false);
            let pixels = screen.draw(&probe, true)?;
            let size = screen.window.inner_size();
            for (seat, p) in probe.players.iter().enumerate() {
                if (tick == 6 && p.ads != 1.)
                    || (tick >= 7 && p.ammunition().0 != 5)
                    || (tick >= 15 && p.ads > 0.001)
                    || (tick == 17 && p.reload <= 0.)
                {
                    return Err(format!(
                        "Shotgun input regression seat {} tick {tick}",
                        seat + 1
                    ));
                }
                if p.ads >= 0.5 {
                    let (w, h) = (size.width as usize, size.height as usize);
                    let x = (w * seat / seats + w * (seat + 1) / seats) / 2;
                    let i = (h / 2 * w + x) * 4;
                    if pixels[i] < 210 || pixels[i + 1] > 85 || pixels[i + 2] > 75 {
                        return Err(format!("Lost live reticle seat {} tick {tick}", seat + 1));
                    }
                }
            }
        }
        println!(
            "Shotgun: 8 poses, clear aperture, 18 live aim/fire/lower/reload ticks ({seats} seats). Artwork angle requires separate review."
        );
        Ok(())
    }

    fn verify(&mut self) -> Result<(), String> {
        if std::env::var_os("DHLITE_CHECK_WALLS").is_some() {
            wall_check::verify(self.screen.as_mut().unwrap(), &self.game)?;
        }
        if std::env::var_os("DHLITE_SHOTGUN").is_some() {
            self.verify_shotgun()?;
        }
        let screen = self.screen.as_mut().unwrap();
        if std::env::var_os("DHLITE_CHECK_ACTORS").is_some() {
            let size = screen.window.inner_size();
            screen.renderer.verify_actors(size.width as i32, size.height as i32,
                |id, frame| capture(frame, size, Some(id)))?;
        }
        if screen.renderer.comfort == 7 {
            println!("Primary profile comfort flags active in OpenGL");
            let size = screen.window.inner_size();
            let presentation = screen.target.presentation;
            if presentation != (67, true) || !screen.canvas.mobile_hud || screen.stats.is_none() {
                return Err("Display settings not applied in match".into());
            }
            screen
                .target
                .verify(size.width as i32, size.height as i32)?;
            screen.target.presentation = presentation;
            screen.verify_damage()?;
        }
        let seats = self.game.players.len();
        let mut last = screen.draw(&self.game, true)?;
        let size = screen.window.inner_size();
        if last.is_empty() {
            return Err("Empty surface".into());
        }
        capture(&last, size, None)?;
        if std::env::var_os("DHLITE_CHECK_PLANES").is_some() {
            if seats != 2 || size != PhysicalSize::new(960, 564) || self.game.mode != Mode::Survival
            {
                return Err("Expected Bunker survival --split at 960x564".into());
            }
            // OpenGL bottom-up. Compare horizontal detail inside floor and
            // ceiling, clear of the centered weapon, HUD, and walls.
            for seat in 0..2 {
                for row in [62, 400] {
                    let mut contrast = 0;
                    for y in row..row + 35 {
                        for x in 30..180 {
                            let i = (y * 960 + seat * 480 + x) * 4;
                            if last[i + 2].abs_diff(last[i + 26]) > 6 {
                                contrast += 1;
                            }
                        }
                    }
                    if contrast < 650 {
                        return Err(format!(
                            "Streaked surface seat {seat} row {row}: {contrast}"
                        ));
                    }
                    println!(
                        "Seat {} surface {row}: {contrast} detailed samples",
                        seat + 1
                    );
                }
            }
        }
        if std::env::var_os("DHLITE_VERIFY_HUD").is_some() {
            screen.overlay = true;
            let hud = screen.draw(&self.game, true)?;
            for seat in 0..seats {
                let pitch = size.width as usize * 4;
                let area = seat * pitch / seats..(seat + 1) * pitch / seats;
                let changed = hud
                    .chunks_exact(pitch)
                    .zip(last.chunks_exact(pitch))
                    .take(55)
                    .map(|(a, b)| {
                        a[area.clone()]
                            .chunks_exact(4)
                            .zip(b[area.clone()].chunks_exact(4))
                            .filter(|(x, y)| x != y && x[0] > 180)
                            .count()
                    })
                    .sum::<usize>();
                if changed < 100 {
                    return Err(format!("Invisible HUD in seat {seat}: {changed}"));
                }
                println!("Seat {}: {changed} bright HUD pixels", seat + 1);
            }
            capture(&hud, size, Some(201))?;
            if seats == 1 && self.game.mode == Mode::Survival {
                // Fire in a separate disposable game. No changes to the verified match.
                let mut low = Match::seeded(&self.content.scene, &self.content.rules,
                    Mode::Survival, false, 0, 0, 78, false);
                for tick in 0..600 {
                    let last = low.players[0].magazine_remaining() <= 1;
                    if last && low.message_time <= 0. { break; }
                    let buttons = if !last && tick % 2 == 0 { FIRE } else { 0 };
                    low.step(&[Input { buttons, ..Input::default() }],1./60.);
                }
                let (clip,reserve) = low.players[0].ammunition();
                if clip != 1 || reserve <= 0 || !death_hand_lite_shell::match_report::prompt(&low,0).is_empty() {
                    return Err(format!("Expected actionable low ammo: {clip}/{reserve}"));
                }
                let original = screen.canvas.gamepads;
                let layout = screen.canvas.layouts[0].clone();
                screen.canvas.gamepads[0] = false;
                let keys = screen.draw(&low,true)?;
                capture(&keys,size,Some(171))?;
                screen.canvas.gamepads[0] = true;
                let pad = screen.draw(&low,true)?;
                capture(&pad,size,Some(172))?;
                let slot = bindings::PAD.iter().position(|p| p.3 == death_hand_lite_shell::arena::SMART_USE).unwrap();
                if !screen.canvas.layouts[0].rebutton(slot,bindings::PAD[4].2) {
                    return Err("Could not bind the low-ammo test to LB".into());
                }
                let rebound = screen.draw(&low,true)?;
                capture(&rebound,size,Some(173))?;
                screen.canvas.gamepads = original;
                screen.canvas.layouts[0] = layout;
                for pair in [(&keys,&pad),(&pad,&rebound)] {
                    let changed = pair.0.chunks_exact(4).zip(pair.1.chunks_exact(4)).filter(|(a,b)| a != b).count();
                    if changed < 100 {return Err("Low-ammo glyph did not follow input binding".into());}
                }
                println!("Low ammo: keyboard, virtual Xbox, rebound Xbox GL at {clip}/{reserve}");
            }
            if let Some(stats) = screen.stats.take() {
                let without = screen.draw(&self.game, true)?;
                let (w, h) = (size.width as usize, size.height as usize);
                let expected = format!(
                    "{} X {}",
                    (w as f64 * 0.67 / seats as f64).round_ties_even() as usize,
                    (h as f64 * 0.67).round_ties_even() as usize
                );
                if stats.resolution != expected {
                    return Err(format!(
                        "Split world expected {expected}, got {}",
                        stats.resolution
                    ));
                }
                screen.stats = Some(stats);
                let u = (h as f32 / 540.).min(w as f32 / seats as f32 / 442.);
                let mut changed = [0; 2];
                for (n, (on, off)) in hud.chunks_exact(4).zip(without.chunks_exact(4)).enumerate() {
                    if on[..3] == off[..3] {
                        continue;
                    }
                    let seat = n % w * seats / w;
                    let from_right = ((seat + 1) * w / seats - n % w) as f32 / u;
                    let top = (h - 1 - n / w) as f32 / u;
                    if !(6.0..104.0).contains(&from_right) || !(30.0..55.0).contains(&top) {
                        return Err(format!("Diagnostics crossed the HUD at pixel {n}"));
                    }
                    if on[0] > 180 {
                        changed[seat] += 1;
                    }
                }
                if changed[..seats].iter().any(|&n| n < 30) {
                    return Err(format!("Diagnostics missing: {changed:?}"));
                }
                println!("Split diagnostics visible: {expected} per view {changed:?}");
            }
            screen.menu = Some(PauseMenu::new(
                seats == 2,
                display::Screens::read(&screen.window),
                self.controls.layout.clone(),
                self.display.clone(),
                self.mix,
            ));
            let paused = screen.draw(&self.game, true)?;
            if paused == hud {
                return Err("Missing pause overlay".into());
            }
            capture(&paused, size, Some(202))?;
            for (id, keys) in [
                (240, &[KeyCode::ArrowDown, KeyCode::Enter][..]),
                (
                    241,
                    &[KeyCode::Escape, KeyCode::ArrowDown, KeyCode::Enter][..],
                ),
            ] {
                let menu = screen.menu.as_mut().unwrap();
                if id == 240 && std::env::var_os("DHLITE_CHECK_ACTORS").is_some() {
                    menu.verify_first_click(size, self.root)?;
                } else {
                    for &key in keys {
                        if menu.key(key, self.root) != PauseAction::Stay {
                            return Err("Unexpected resume during menu navigation".into());
                        }
                    }
                }
                let view = screen.draw(&self.game, true)?;
                if view == paused || view.chunks_exact(4).filter(|v| v[0] > 180).count() < 600 {
                    return Err(format!("Invisible paused panel {id}"));
                }
                capture(&view, size, Some(id))?;
            }
            screen.menu = None;
            if screen.draw(&self.game, true)? != hud {
                return Err("Pause changed the frozen gameplay view".into());
            }
            if seats == 2 {
                // Compare against the identical frozen frame, without simulation ticks.
                let w = size.width as usize;
                if self.game.mode == Mode::Survival {
                    // Change only P2's balance in the disposable match, then
                    // put it back before any action or result can be recorded.
                    let previous = self.game.players[1].points;
                    self.game.players[1].points = if previous == 0 { 500 } else { 0 };
                    let reduced = screen.draw(&self.game, true);
                    self.game.players[1].points = previous;
                    let reduced = reduced?;
                    let unit = (size.height as f32 / 540.).min(w as f32 / 884.);
                    let mut changed = [[0usize; 2]; 2];
                    for (index, (a, b)) in
                        hud.chunks_exact(4).zip(reduced.chunks_exact(4)).enumerate()
                    {
                        let y = (size.height as usize - 1 - index / w) as f32 / unit;
                        let x = (index % w) as f32;
                        let seat = usize::from(x >= w as f32 * 0.5);
                        let right = (seat + 1) as f32 * w as f32 * 0.5;
                        if (55.0..88.0).contains(&y) && x > right - 323. * unit && a[..3] != b[..3]
                        {
                            changed[seat][usize::from(y >= 71.)] += 1;
                        }
                    }
                    if changed.iter().any(|p| p[0] != 0 || p[1] < 8) {
                        return Err(format!("Wrong split wallet row changed: {changed:?}"));
                    }
                    println!("P2 wallet updated on both HUDs: {changed:?}");
                    capture(&reduced, size, Some(250))?;
                }
                for seat in 0..2 {
                    for (name, first) in [("Standings", 237), ("Wheel", 242)] {
                        if first == 237 {
                            screen.board[seat] = true;
                        } else {
                            screen.wheel[seat] = Some(input::WheelView {
                                state: death_hand_lite_shell::wheel::Wheel {
                                    page: 0,
                                    choice: Some(0),
                                },
                                hints: ["LB", "RB", "B"],
                            });
                        }
                        let held = screen.draw(&self.game, true)?;
                        screen.board[seat] = false;
                        screen.wheel[seat] = None;
                        let mut changed = [0usize; 2];
                        for (index, (a, b)) in
                            hud.chunks_exact(4).zip(held.chunks_exact(4)).enumerate()
                        {
                            let x = index % w;
                            if (w % 2 == 0 || x != w / 2) && a[..3] != b[..3] {
                                changed[usize::from(x >= w / 2)] += 1;
                            }
                        }
                        if changed[seat] < hud.len() / 80 || changed[1 - seat] != 0 {
                            return Err(format!("Split {name} crossed viewports: {changed:?}"));
                        }
                        capture(&held, size, Some(first + seat as u8))?;
                        println!("{name} held by P{}: changed pixels {changed:?}", seat + 1);
                    }
                }
            }
            if seats == 2
                && self.game.mode == Mode::Deathmatch
                && screen.canvas.operators.len() >= 4
            {
                // Disposable combat: P1 and bot 2 are opponents in team modes.
                // Never append this fixture's actions to the live career.
                let mut probe = Match::seeded(
                    &self.content.scene,
                    &self.content.rules,
                    Mode::Deathmatch,
                    true,
                    2,
                    1,
                    73,
                    false,
                );
                let origin = probe.players[0].xy;
                let target = (0..16)
                    .find_map(|n| {
                        let angle = std::f64::consts::TAU * n as f64 / 16.;
                        let xy = [origin[0] + 1.7 * angle.cos(), origin[1] + 1.7 * angle.sin()];
                        probe
                            .actor_marker_visible(origin, xy)
                            .then_some((angle, xy))
                    })
                    .ok_or("No test firing lane")?;
                probe.players[0].yaw = target.0;
                probe.enemies[1].xy = target.1;
                if std::env::var_os("DHLITE_CHECK_ACTORS").is_some() {
                    // Use an actual map and the normal split render path. Both cameras
                    // look down the firing lane, then P2 turns to face P1.
                    let mut lane = Match::seeded(&self.content.scene, &self.content.rules,
                        Mode::Deathmatch, true, 1, 1, 73, false);
                    lane.players[0].xy = origin;
                    lane.players[1].xy = origin;
                    lane.enemies[0].xy = target.1;
                    lane.enemies[0].yaw = target.0 + std::f64::consts::PI;
                    for player in &mut lane.players {
                        player.yaw = target.0;
                    }
                    for (frame, seats) in [(168, &[0, 1][..]), (169, &[0][..])] {
                        if frame == 169 {
                            lane.enemies[0].hp = 0.;
                            lane.players[1].xy = target.1;
                            lane.players[1].character = 1;
                            lane.players[1].knife = 0.2;
                            lane.players[1].yaw = target.0 + std::f64::consts::PI;
                            lane.players[0].knife = 0.2;
                        }
                        screen.renderer.actor_draws = Some(Vec::new());
                        let pixels = screen.draw(&lane, true)?;
                        let draws = screen.renderer.actor_draws.take().unwrap();
                        capture(&pixels, size, Some(frame))?;
                        let visible = |seat, xy| draws.iter().filter(|(s, at, _, _)| *s == seat && *at == xy).count();
                        if draws.len() != 2 || seats.iter().any(|&s| visible(s, target.1) != 1)
                            || draws.iter().any(|(_, _, slot, dir)| *slot == 130 || dir.is_none())
                            || (frame == 169 && (visible(1, origin) != 1 || !draws.iter().any(|d| d.2 == 395)))
                        {
                            return Err(format!("Duplicate or missing operator: {draws:?}"));
                        }
                        println!("Split actor draw {frame}: {draws:?}");
                    }
                }
                probe.enemies[1].hp = 1.;
                probe.step(
                    &[
                        Input {
                            buttons: FIRE,
                            ..Input::default()
                        },
                        Input::default(),
                    ],
                    1. / 60.,
                );
                if probe.match_feed()[0..2] != [1, 4] {
                    return Err("Expected a P1 elimination of bot 2".into());
                }
                let frame = screen.draw(&probe, true)?;
                capture(&frame, size, Some(231))?;
                // Both test accounts start at zero. Compare only the opaque
                // progression tracks, not the moving world or combat effects.
                let width = size.width as usize;
                let unit = (size.height as f32 / 540.).min(width as f32 / 884.);
                let row = size.height as usize - 1 - (28.5 * unit) as usize;
                let mut delta = [0; 2];
                for (seat, tally) in delta.iter_mut().enumerate() {
                    let offset = 4 * (row * width + seat * width / 2);
                    let inset = (10. * unit) as usize;
                    for x in inset..width / 2 - inset {
                        let pos = offset + 4 * x;
                        *tally += usize::from(hud[pos..pos + 3] != frame[pos..pos + 3]);
                    }
                }
                if delta[0] < 5 || delta[1] != 0 {
                    return Err(format!("XP tracks not independent: {delta:?}"));
                }
                println!("Split XP track pixels changed: {delta:?}");
                let mut red = [0; 2];
                for (j, row) in frame.chunks_exact(size.width as usize * 4).enumerate() {
                    let y = 1. - (j as f32 / size.height as f32);
                    if !(0.65..0.71).contains(&y) {
                        continue;
                    }
                    for (x, px) in row.chunks_exact(4).enumerate() {
                        if px[0] > 210 && px[1] < 112 && px[2] < 110 {
                            red[usize::from(x >= size.width as usize / 2)] += 1
                        }
                    }
                }
                if red[0] < 100 || red[1] >= red[0] / 2 {
                    return Err(format!("Kill banner not isolated: {red:?}"));
                }
                println!("Split kill banner: P1 vs bot 2; red pixels {red:?}");
                // Diagnostic only. Change no counters on the real match or the results journal.
                probe.enemies[1].record = [7, 1, 700, 1200];
                let ahead = screen.draw(&probe, true)?;
                let bot: String = screen.canvas.operators[3].chars().take(16).collect();
                if !bot.starts_with("BOT ")
                    || !screen
                        .canvas
                        .match_line
                        .starts_with(&format!("LEADER {bot}  7 / 30   "))
                {
                    return Err(format!("Wrong leading bot: {}", screen.canvas.match_line));
                }
                capture(&ahead, size, Some(248))?;
                probe.players[1].kills = 7;
                probe.players[1].deaths = 1;
                probe.players[1].score = 700;
                let tied = screen.draw(&probe, true)?;
                if !screen.canvas.match_line.starts_with("TIED  7 / 30   ") {
                    return Err(format!(
                        "Tie still named a winner: {}",
                        screen.canvas.match_line
                    ));
                }
                capture(&tied, size, Some(249))?;
                for seat in 0..2 {
                    let top = (size.height as usize - (26. * unit) as usize)..size.height as usize;
                    let left = seat * width / 2 + (76. * unit) as usize;
                    let right = (seat + 1) * width / 2 - (76. * unit) as usize;
                    let changes: usize = top
                        .map(|y| {
                            let span = 4 * (y * width + left)..4 * (y * width + right);
                            ahead[span.clone()]
                                .chunks_exact(4)
                                .zip(tied[span].chunks_exact(4))
                                .filter(|(a, b)| a[..3] != b[..3])
                                .count()
                        })
                        .sum();
                    if changes < 30 {
                        return Err(format!("No live leader change in seat {seat}: {changes}"));
                    }
                    println!("Seat {} FFA leader to tie: {changes} pixels", seat + 1);
                }
                probe.players[0].hp = 17.;
                capture(&screen.draw(&probe, true)?, size, Some(234))?;
                screen.canvas.mobile_hud = false;
                let tiles = screen.draw(&probe, true)?;
                capture(&tiles, size, Some(235))?;
                screen.canvas.mobile_hud = true;
            }
            screen.overlay = false;
        }
        // At the deterministic Dry Dock team start, bot 9 is partly clipped by
        // P2's left viewport edge. A stray gun alone is not a visible teammate.
        if std::env::var_os("DHLITE_CHECK_DOCK").is_some() {
            if seats != 2
                || size != PhysicalSize::new(960, 564)
                || !self.game.team_deathmatch
                || self.game.enemies.len() != 10
                || self.game.players[1].xy != [43.5, 6.5]
            {
                return Err("Expected Dry Dock team --split, 960x564".into());
            }
            let hp = self.game.enemies[9].hp;
            self.game.enemies[9].hp = 0.;
            let without = screen.draw(&self.game, true)?;
            self.game.enemies[9].hp = hp;
            let coverage = |xs: std::ops::Range<usize>, ys: std::ops::Range<usize>| {
                ys.map(|y| {
                    xs.clone()
                        .filter(|&x| {
                            let i = ((563 - y) * 960 + x) * 4;
                            last[i..i + 3] != without[i..i + 3]
                        })
                        .count()
                })
                .sum::<usize>()
            };
            let torso = coverage(505..570, 305..400);
            let stray = coverage(700..718, 350..530);
            if torso < 4_000 || stray != 0 {
                return Err(format!(
                    "Clipped teammate: {torso} torso, {stray} stray pixels"
                ));
            }
            println!("Dry Dock teammate: {torso} torso, {stray} stray pixels");
        }
        for seat in 0..seats {
            let old = self.game.players[seat].ammunition();
            let yaw = self.game.players[seat].yaw;
            let other = self.game.players[seats - 1 - seat].ammunition();
            self.sim.input(
                seat,
                Input {
                    look: 0.18,
                    buttons: FIRE,
                    ..Input::default()
                },
            );
            self.sim.advance(&mut self.game, 1. / 60., false);
            self.sim.input(
                seat,
                Input {
                    buttons: ADS,
                    ..Input::default()
                },
            );
            self.sim.advance(&mut self.game, 0.05, false);
            self.sim.input(seat, Input::default());
            let player = &self.game.players[seat];
            if player.ammunition().0 >= old.0
                || player.yaw == yaw
                || (seats == 2 && self.game.players[1 - seat].ammunition() != other)
            {
                return Err(format!(
                    "Seat {} aim/ammo regression: {:?} -> {:?}",
                    seat + 1,
                    old,
                    player.ammunition()
                ));
            }
            let next = screen.draw(&self.game, true)?;
            let mut changed = 0;
            let mut light = 0;
            let row = size.width as usize * 4;
            for (a, b) in last.chunks_exact(row).zip(next.chunks_exact(row)) {
                let range = seat * row / seats..(seat + 1) * row / seats;
                for (before, after) in a[range.clone()]
                    .chunks_exact(4)
                    .zip(b[range].chunks_exact(4))
                {
                    changed += usize::from(before[..3] != after[..3]);
                    light += usize::from(after[..3].iter().any(|&c| c > 35));
                }
            }
            if changed < next.len() / 4 / seats / 30 || light < next.len() / 4 / seats / 30 {
                return Err(format!(
                    "Seat {} blank or frozen: {light} lit, {changed} changed",
                    seat + 1
                ));
            }
            println!(
                "Seat {}: {} ammo {} -> {}, {light} lit, {changed} changed",
                seat + 1,
                self.game.rules.weapons[player.weapon].name,
                old.0,
                player.ammunition().0
            );
            last = next;
        }
        if std::env::var_os("DHLITE_SAMPLE_TURNS").is_some() {
            let mut samples = Vec::with_capacity(120);
            for frame in 0..140 {
                let start = Instant::now();
                for seat in 0..seats {
                    let direction = if (frame / 16 + seat) % 2 == 0 {
                        1.
                    } else {
                        -1.
                    };
                    self.sim.input(
                        seat,
                        Input {
                            look: direction * 0.055,
                            ..Input::default()
                        },
                    );
                }
                self.sim.advance(&mut self.game, 1. / 60., false);
                screen.draw(&self.game, false)?;
                // Include GPU completion; normal play never waits on this fence.
                unsafe {
                    gl::Finish();
                }
                if frame >= 20 {
                    samples.push(start.elapsed().as_secs_f64() * 1000.);
                }
            }
            samples.sort_by(f64::total_cmp);
            if unsafe { gl::GetError() } != gl::NO_ERROR || self.game.finished {
                return Err("Invalid turn workload".into());
            }
            println!(
                "120 turns incl. GPU finish: median {:.2} ms p95 {:.2} ms max {:.2} ms",
                samples[59], samples[113], samples[119]
            );
        }
        Ok(())
    }

    fn open_pause(&mut self, missing: bool) {
        let Some(screen) = &mut self.screen else {
            return;
        };
        let mut menu = PauseMenu::new(
            self.game.players.len() > 1,
            display::Screens::read(&screen.window),
            self.controls.layout.clone(),
            self.display.clone(),
            self.mix,
        );
        menu.missing = missing;
        screen.menu = Some(menu);
        self.mixer.silence();
        screen.canvas.calls = Default::default();
        self.controls.release();
        self.sim.advance(&mut self.game, 0., true);
        self.last = Instant::now();
        screen.capture_mouse(false);
        screen.window.request_redraw();
    }
    fn pause_action(&mut self, action: PauseAction, events: &ActiveEventLoop) {
        let Some(screen) = &mut self.screen else {
            return;
        };
        if action == PauseAction::Stay {
            return;
        }
        let Some(menu) = screen.menu.take() else {
            return;
        };
        self.controls.layout = menu.layouts;
        screen.canvas.layouts = self.controls.layout.clone();
        self.mix = menu.mix;
        if action != PauseAction::Resume {
            self.display = menu.display;
            self.close = action == PauseAction::Exit;
            if self.close {
                events.exit();
            } else {
                self.returning = true;
            }
            return;
        }
        if self.display != menu.display {
            self.display = menu.display;
            display::Screens::read(&screen.window).apply(&self.display, screen);
            self.display.sync(screen);
        }
        // Start a new measurement after every pause, even when no setting changed.
        screen.apply_render_settings(&self.display, self.game.players.len());
        if !self.verify {
            self.mixer.set_mix(self.root, self.mix);
        }
        self.controls.release();
        self.sim = Simulation::new();
        self.last = Instant::now();
        screen.capture_mouse(self.focused && self.game.players.len() == 1);
        screen.window.request_redraw();
    }
    fn update(&mut self, events: &ActiveEventLoop) -> Result<(), String> {
        use windows_sys::Win32::UI::Input::XboxController::*;
        let now = Instant::now();
        let dt = (now - self.last).as_secs_f64().min(0.08);
        self.last = now;
        let split = self.game.players.len() > 1;
        let had_pad = !split && self.controls.using_pad(0);
        let samples = self.controls.sample(split, dt, &mut self.pad_poll, now);
        if had_pad && !self.controls.using_pad(0) {
            self.sim.disconnect_solo_pad(&mut self.game);
        }
        let edge = self.controls.pressed;
        if self.focused {
            if self.game.finished
                && edge & (XINPUT_GAMEPAD_A | XINPUT_GAMEPAD_B | XINPUT_GAMEPAD_START) != 0
            {
                self.returning = true;
                return Ok(());
            }
            if let Some(menu) = self.screen.as_mut().and_then(|s| s.menu.as_mut()) {
                menu.missing = samples.is_none();
                let nav = menu.reading_input(self.controls.reading_axes(), self.controls.navigation, now);
                let action = menu.pad(edge, nav, self.root);
                if action != PauseAction::Stay {
                    self.pause_action(action, events);
                    return Ok(());
                }
            } else if !self.game.finished && (edge & XINPUT_GAMEPAD_START != 0 || samples.is_none())
            {
                self.open_pause(samples.is_none());
                return Ok(());
            }
        }
        let screen = self.screen.as_mut().unwrap();
        let stopped =
            screen.menu.is_some() || !self.focused || samples.is_none() || self.game.finished;
        if let Some(mut inputs) = samples
            && !stopped
        {
            self.controls.weapon_select(&self.game, &mut inputs, dt);
            for (seat, v) in inputs.into_iter().take(self.game.players.len()).enumerate() {
                self.sim
                    .player_input(&self.game, seat, v, self.controls.look(seat, dt));
            }
        }
        if samples.is_none() || !self.focused {
            self.controls.release();
        }
        self.sim.advance(&mut self.game, dt, stopped);
        screen.renderer.view_origins = self.sim.view_origins(&self.game);
        if !stopped {
            self.mixer.update(&mut self.game, self.mix);
            screen.canvas.calls = self.mixer.calls;
            screen.canvas.observe_awards(&self.game, self.prior_awards);
        }
        if self.game.finished && !stopped {
            screen.capture_mouse(false);
        }
        screen.disconnected = samples.is_none();
        screen.map = self.controls.map;
        screen.board = self.controls.board;
        screen.wheel = std::array::from_fn(|i| self.controls.wheel_view(i));
        screen.canvas.gamepads = std::array::from_fn(|i| split || self.controls.using_pad(i));
        let flush = stopped || self.game.finished;
        self.journal
            .collect(&mut self.game, flush)
            .map_err(|e| format!("Match history: {e}"))?;
        let p = &self.game.players[0];
        let state = if samples.is_none() {
            "Connect two controllers"
        } else if self.game.finished {
            "Match finished"
        } else if stopped {
            "Paused"
        } else {
            "Local play"
        };
        let title = format!(
            "Death Hand Lite | Rust | {state} | {} HP | {} {}/{} | {} pts | +{} XP",
            p.hp as i32,
            self.game.rules.weapons[p.weapon].name,
            p.ammunition().0,
            p.ammunition().1,
            p.points,
            death_hand_lite_shell::career::earned_xp(
                p.score,
                p.healed.round() as i32,
                p.contact_xp
            )
        );
        if title != screen.title {
            screen.window.set_title(&title);
            screen.title = title;
        }
        screen.draw(&self.game, false)?;
        Ok(())
    }
}

impl ApplicationHandler for Session<'_> {
    fn new_events(&mut self, events: &ActiveEventLoop, _: winit::event::StartCause) {
        if self.incoming.is_some() {
            self.resumed(events);
        }
    }
    fn about_to_wait(&mut self, events: &ActiveEventLoop) {
        use winit::event_loop::ControlFlow;
        if self.returning {
            events.set_control_flow(ControlFlow::Poll);
            return;
        }
        events.set_control_flow(ControlFlow::Wait);
        if events.exiting() || self.screen.is_none() {
            return;
        }
        if let Some((start, _)) = self.pacing_probe {
            if start.elapsed().as_secs() >= 10 {
                self.error = Some("No progress on paced redraw".into());
                events.exit();
                return;
            }
        } else if !self.focused || self.verify {
            return;
        }
        // WM_PAINT can be coalesced or suppressed. Drive simulation and
        // presentation together from the event-loop deadline, not invalidations.
        let cap = match (
            self.display.limit(),
            self.screen
                .as_ref()
                .is_some_and(|s| s.menu.is_some() || self.game.finished),
        ) {
            (0 | 61.., true) => 60,
            (n, _) => n,
        };
        let period =
            std::time::Duration::from_secs_f64(if cap == 0 { 0. } else { 1. / cap as f64 });
        if Instant::now() >= self.last + period {
            if let Some((start, n)) = self.pacing_probe {
                let screen = self.screen.as_mut().unwrap();
                self.last = Instant::now();
                if let Err(e) = screen.draw(&self.game, false) {
                    self.error = Some(e);
                    events.exit();
                } else if n + 1 == 12 {
                    let elapsed = start.elapsed();
                    let size = screen.window.inner_size();
                    if elapsed.as_millis() < 390
                        || size.width > 960
                        || size.height > 540
                        || size.width == 0
                        || size.height == 0
                    {
                        self.error =
                            Some(format!("Incorrect pacing or resize: {elapsed:?} {size:?}"));
                    } else {
                        println!(
                            "Paced redraws: 12 at 30 cap, {elapsed:?}, {}x{}",
                            size.width, size.height
                        );
                    }
                    events.exit();
                } else {
                    self.pacing_probe = Some((start, n + 1));
                }
            } else if let Err(e) = self.update(events) {
                self.error = Some(e);
                events.exit();
            }
        }
        let deadline = self.last + period;
        events.set_control_flow(if self.returning || events.exiting() || deadline <= Instant::now() {
            ControlFlow::Poll
        } else {
            ControlFlow::WaitUntil(deadline)
        });
    }
    fn resumed(&mut self, events: &ActiveEventLoop) {
        if self.screen.is_some() {
            return;
        }
        let textures =
            death_hand_lite_shell::content::match_textures(&self.content.textures, &self.game);
        let inherited = self.incoming.is_some();
        let opened = match self.incoming.take() {
            Some(mut screen) => {
                screen.transition(self.verify);
                textures::upload(&mut screen.renderer, self.root, &textures).map(|_| screen)
            }
            None => Screen::open(events, self.verify, self.root, &textures),
        };
        match opened {
            Err(e) => {
                self.error = Some(e);
                events.exit();
            }
            Ok(mut screen) => {
                screen.canvas.operators = std::mem::take(&mut self.operators);
                screen.canvas.layouts = self.controls.layout.clone();
                screen.apply_render_settings(&self.display, self.game.players.len());
                match records::levels(self.root) {
                    Ok(levels) => screen.canvas.career = Some((levels, self.base_xp)),
                    Err(e) => {
                        self.error = Some(format!("Loading level thresholds: {e}"));
                        events.exit();
                        return;
                    }
                }
                if !self.verify {
                    display::Screens::read(&screen.window).apply(&self.display, &mut screen);
                    self.display.sync(&screen);
                    self.focused = screen.window.has_focus();
                    self.controls.reset_focus();
                    if self.focused {
                        screen.capture_mouse(self.game.players.len() == 1);
                    }
                    self.mixer.set_mix(self.root, self.mix);
                }
                self.last = Instant::now();
                screen.window.request_redraw();
                self.screen = Some(screen);
                if self.verify {
                    self.error = self.verify().err();
                    if self.error.is_none() && std::env::var_os("DHLITE_CHECK_PACING").is_some() {
                        let screen = self.screen.as_mut().unwrap();
                        self.display = display::Settings::import(
                            "DisplayMode=borderless\nDisplayResolution=960x540\nVSync=false\nFpsCap=30",
                        );
                        display::Screens::read(&screen.window).apply(&self.display, screen);
                        self.display.sync(screen);
                        self.last = Instant::now();
                        self.pacing_probe = Some((self.last, 0));
                        return;
                    }
                    if inherited && self.error.is_none() {
                        self.returning = true;
                    } else {
                        events.exit();
                    }
                }
            }
        }
    }
    fn device_event(&mut self, _: &ActiveEventLoop, _: DeviceId, event: DeviceEvent) {
        if !self.returning && !self.verify && self.focused
            && self.screen.as_ref().is_some_and(|s| s.menu.is_none())
            && !self.game.finished
            && self.game.players.len() == 1
            && let DeviceEvent::MouseMotion { delta: (x, y) } = event
        {
            let [dx, dy] = self.controls.layout[0].mouse(x, y, self.game.players[0].ads);
            self.controls.mouse[0] += dx;
            self.controls.mouse[1] += dy;
        }
    }
    fn window_event(&mut self, events: &ActiveEventLoop, id: WindowId, event: WindowEvent) {
        let Some(screen) = &mut self.screen else {
            return;
        };
        if screen.window.id() != id {
            return;
        }
        if (self.returning || self.verify) && !matches!(event, WindowEvent::CloseRequested | WindowEvent::Resized(_)) {
            return;
        }
        if matches!(&event, WindowEvent::KeyboardInput { event, is_synthetic: true, .. } if event.state.is_pressed())
            || !self.focused && matches!(&event, WindowEvent::KeyboardInput { .. }
                | WindowEvent::MouseInput { .. } | WindowEvent::MouseWheel { .. })
        {
            return;
        }
        if let Some(menu) = &mut screen.menu {
            use winit::event::MouseScrollDelta;
            let size = screen.window.inner_size();
            let action = match &event {
                WindowEvent::KeyboardInput { event, .. } => {
                    if self.focused
                        && event.state.is_pressed()
                        && !event.repeat
                        && let PhysicalKey::Code(key) = event.physical_key
                    {
                        Some(menu.keyboard(bindings::physical(key), self.root))
                    } else {
                        return;
                    }
                }
                WindowEvent::MouseInput { state, button, .. } => {
                    if !self.focused || !state.is_pressed() {
                        return;
                    }
                    match button {
                        MouseButton::Left => {
                            let Some(at) = display::click_position(&screen.window) else { return };
                            Some(menu.click_at(at, size, self.root))
                        }
                        MouseButton::Right => Some(menu.key(KeyCode::Escape, self.root)),
                        _ => return,
                    }
                }
                WindowEvent::CursorMoved { position, .. } => {
                    menu.pointer = [position.x as f32, position.y as f32];
                    menu.pointer(size, false, self.root);
                    return;
                }
                WindowEvent::MouseWheel { delta, .. } => {
                    let dy = match delta {
                        MouseScrollDelta::LineDelta(_, y) => *y,
                        MouseScrollDelta::PixelDelta(p) => p.y as f32,
                    };
                    if dy != 0. {
                        menu.wheel(dy > 0., self.root)
                    }
                    return;
                }
                _ => None,
            };
            if let Some(action) = action {
                self.pause_action(action, events);
                return;
            }
        }
        match event {
            WindowEvent::CloseRequested => {
                if screen.menu.is_some() {
                    self.pause_action(PauseAction::Exit, events);
                    return;
                }
                self.close = true;
                events.exit();
            }
            WindowEvent::Focused(focused) => {
                self.focused = focused;
                if !focused {
                    self.mixer.silence();
                    screen.canvas.calls = Default::default();
                }
                if let Some(menu) = &mut screen.menu {
                    menu.reset_reading_input();
                }
                if self.display.diagnostics {
                    screen.stats = Some(display::FrameStats::default());
                }
                self.controls.reset_focus();
                self.sim.advance(&mut self.game, 0., true);
                self.last = Instant::now();
                screen.capture_mouse(
                    focused
                        && screen.menu.is_none()
                        && !self.game.finished
                        && self.game.players.len() == 1,
                );
                screen.window.request_redraw();
            }
            WindowEvent::KeyboardInput { event, .. } => {
                let PhysicalKey::Code(code) = event.physical_key else {
                    return;
                };
                let code = bindings::physical(code);
                if matches!(code, KeyCode::Escape | KeyCode::Pause | KeyCode::Enter)
                    || self.game.players.len() == 1 && self.controls.layout[0].pause(code)
                {
                    if event.state.is_pressed() && !event.repeat {
                        if self.game.finished {
                            self.returning = true;
                        } else if code != KeyCode::Enter {
                            let missing = screen.disconnected;
                            self.open_pause(missing);
                        }
                    }
                    return;
                }
                if !event.repeat && self.game.players.len() == 1 {
                    self.controls.key_event(code, event.state.is_pressed());
                }
            }
            WindowEvent::MouseInput { state, button, .. } => {
                if self.game.finished {
                    if state.is_pressed() && button == MouseButton::Left {
                        self.returning = true;
                    }
                    return;
                }
                let bit = match button {
                    MouseButton::Left => FIRE,
                    MouseButton::Right => ADS,
                    _ => 0,
                };
                if self.game.players.len() == 1 {
                    self.controls.mouse_button(bit, state.is_pressed());
                }
            }
            WindowEvent::Resized(size) => {
                if let (Some(w), Some(h)) =
                    (NonZeroU32::new(size.width), NonZeroU32::new(size.height))
                {
                    screen.surface.resize(&screen.context, w, h);
                    screen.window.request_redraw();
                }
            }
            WindowEvent::RedrawRequested if !self.verify && !self.focused => {
                if let Err(e) = self.update(events) {
                    self.error = Some(e);
                    events.exit();
                }
            }
            _ => {}
        }
    }
}

pub fn run(args: &[OsString], installed_launch: bool) -> Result<(), String> {
    use death_hand_lite_shell::content::MAPS;
    use winit::platform::pump_events::{EventLoopExtPumpEvents, PumpStatus};
    use glutin::context::AsRawContext;
    let Some(root) = args.get(1).map(Path::new) else {
        return Err("Missing asset directory".into());
    };
    if args[0] == "--rust-export" || args[0] == "--rust-restore" {
        if args.len() != 3 {
            return Err("Expected --rust-export <career parent> <new file.dhlsave> or --rust-restore <file.dhlsave> <fresh parent>".into());
        }
        let dst = Path::new(&args[2]);
        return if args[0] == "--rust-export" {
            transfer::export(root, dst)
        } else {
            transfer::restore(root, dst)
        }
        .map_err(|e| e.to_string());
    }
    if args[0] == "--rust-import-profiles" {
        if args.len() < 4 {
            return Err(
                "Expected --rust-import-profiles <Windows.dhlsave> <fresh parent> <id> [id ...]"
                    .into(),
            );
        }
        let ids = args[3..]
            .iter()
            .map(|s| s.to_str().ok_or("Invalid profile ID"))
            .collect::<Result<Vec<_>, _>>()?;
        return import::select(root, Path::new(&args[2]), &ids).map_err(|e| e.to_string());
    }
    if args[0] == "--rust-import" {
        if args.len() != 3 {
            return Err("Expected --rust-import <Windows.dhlsave> <new directory>".into());
        }
        return import::migrate(root, Path::new(&args[2])).map_err(|e| e.to_string());
    }
    let mut events = EventLoop::new().map_err(|e| e.to_string())?;
    if args[0] == "--rust-play" || args[0] == "--verify-rust-lobby" {
        let check = args[0] == "--verify-rust-lobby";
        if args.len() != if check { 2 } else { 3 } {
            return Err("Expected --rust-play <assets> <separate Rust save directory>".into());
        }
        let table = records::levels(root).map_err(|e| e.to_string())?;
        let scratch = if check {
            let path = std::env::temp_dir().join(format!(
                "lite-roundtrip-{}-{}",
                std::process::id(),
                std::time::SystemTime::now()
                    .duration_since(std::time::UNIX_EPOCH)
                    .unwrap_or_default()
                    .as_nanos()
            ));
            std::fs::create_dir(&path).map_err(|e| e.to_string())?;
            Some(path)
        } else {
            None
        };
        let parent = scratch.unwrap_or_else(|| Path::new(&args[2]).to_owned());
        let library = library::Library::open(parent, check).map_err(|e| e.to_string())?;
        let mut switching = false;
        let mut career = library.initial().map_err(|e| e.to_string())?;
        let mut offer_import = installed_launch && library.offer_import(&career);
        let mut returning = false;
        let mut results = None;
        let mut window = None;
        let mut identity = None;
        let mut check_window = |screen: &Screen, phase: &str| -> Result<(), String> {
            if !check {
                return Ok(());
            }
            let current = (screen.window.id(), screen.context.raw_context());
            if *identity.get_or_insert(current) != current || !screen.context.is_current() {
                return Err(format!("Window or current OpenGL context changed at {phase}"));
            }
            println!("Continuous window {phase}: {current:?}");
            Ok(())
        };
        loop {
            let saves = career.path.clone();
            let mut opts = lobby::Options::load(&saves).map_err(|e| e.to_string())?;
            let mut roster = records::read(&saves).map_err(|e| e.to_string())?;
            if opts.owners.iter().any(|&id| id >= roster.humans()) {
                return Err("Missing profile in Rust roster; no changes made".into());
            }
            let mut shop = farm::Farm::load(&saves, &roster).map_err(|e| e.to_string())?;
            shop.trade(0, farm::Action::Settle)
                .map_err(|e| e.to_string())?;
            for (p, w) in roster.iter_mut().zip(&shop.state.wallets) {
                if w.earned {
                    p.awards |= 128;
                }
            }
            if check && returning {
                for (i, p) in roster.iter().enumerate() {
                    let played = matches!(i, 1 | 2 | 4..=13);
                    if p.games != u32::from(played) {
                        return Err(format!("Wrong history in slot {i}"));
                    }
                }
                println!("Restart read 2 human and 10 bot histories; unselected profiles clean");
            }
            let mut lobby = lobby::Lobby::new(
                root,
                &mut opts,
                &mut roster,
                &table,
                &mut shop,
                &library,
                &career,
                check,
            )?;
            if switching {
                switching = false;
                library.remember(&career).map_err(|e| e.to_string())?;
            }
            lobby.returning = returning;
            lobby.results = results.take();
            if std::mem::take(&mut offer_import) {
                lobby.offer_import();
            }
            // Keep the native event loop alive across phase changes. Only quit
            // and fatal errors exit winit; transitions swap the active handler.
            lobby.incoming = window.take();
            while !lobby.leaving() {
                if let PumpStatus::Exit(_) = events.pump_app_events(None, &mut lobby) {
                    break;
                }
            }
            if let Some(e) = lobby.error.take() {
                return Err(e);
            }
            let start = lobby.start;
            let switch = lobby.switch.take();
            let (content, screen) = lobby.take_scene()?;
            check_window(&screen, if returning { "results" } else { "lobby" })?;
            opts.store(&saves, &content)
                .map_err(|e| format!("Saving settings: {e}"))?;
            if let Some(target) = switch {
                window = Some(screen);
                switching = true;
                career = target;
                returning = false;
                continue;
            }
            if !start {
                return Ok(());
            }
            let (mode, rule) = lobby::mode(opts.rule);
            let seed = std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap_or_default()
                .subsec_nanos();
            let lineup = records::bot_lineup(mode, seed, opts.bots);
            let mut game = Match::seeded(
                &content.scene,
                &content.rules,
                mode,
                opts.split,
                opts.bots,
                if mode == Mode::Deathmatch { 1 } else { 0 },
                seed,
                !check && mode == Mode::Deathmatch && records::holiday_now(),
            );
            game.competitive_rules(rule);
            opts.apply(&mut game, &content, &roster, &table, &lineup);
            if check && (game.players[0].character != 1 || game.players[1].character != 0) {
                return Err("Character deployment lost the saved seat assignments".into());
            }
            for (player, owner) in game.players.iter_mut().zip(opts.owners) {
                player.skin = shop.state.skin(owner);
            }
            let pending = records::Pending::begin(&saves).map_err(|e| e.to_string())?;
            let journal = journal::Journal::open(
                Some(&pending.receipt()),
                MAPS[opts.map],
                lobby::RULES[opts.rule],
                game.players.len(),
                opts.bots,
            )
            .map_err(|e| e.to_string())?;
            let mut app = Session::create(root, &content, game, journal, check);
            for (slot, id) in opts.owners.iter().take(app.game.players.len()).copied()
                .chain(lineup.iter().map(|&id| roster.humans()+id)).enumerate() {
                app.base_xp[slot] = roster[id].xp;
            }
            app.prior_awards = opts.owners.map(|id| roster[id].awards);
            app.operators = opts
                .owners
                .iter()
                .take(app.game.players.len())
                .map(|&id| roster[id].label(id))
                .chain(lineup.iter().map(|&id| format!("BOT {}", records::BOT[id])))
                .collect();
            app.mix = opts.mix_for(opts.owners[0]);
            app.display = opts.display_for(opts.owners[0]);
            app.controls.layout = opts.owners.map(|id| opts.layout_for(id));
            app.incoming = Some(screen);
            while !app.returning {
                if let PumpStatus::Exit(_) = events.pump_app_events(None, &mut app) {
                    break;
                }
            }
            if let Some(e) = app.error {
                return Err(e);
            }
            let screen = app.screen.take().ok_or("Match lost its window")?;
            check_window(&screen, "match")?;
            if !check { screen.capture_mouse(false); }
            window = Some(screen);
            let settings_changed = opts.keep_match_settings(&app);
            let activity = app
                .journal
                .finish(&mut app.game)
                .map_err(|e| e.to_string())?;
            let recap = pending
                .commit(&app.game, opts.owners, &roster, &lineup, &activity)
                .map_err(|e| e.to_string())?;
            results = lobby::results::Results::new(recap);
            if settings_changed {
                opts.store(&saves, &content)
                    .map_err(|e| format!("Match saved; unable to save settings: {e}"))?;
            }
            returning = true;
            if app.close {
                return Ok(());
            }
        }
    }
    if !(4..=5).contains(&args.len()) || (args.len() == 5 && args[4] != "--split") {
        return Err(
            "Expected <apk-assets> <map> survival|competitive|dm|team|search|hardpoint [--split]"
                .into(),
        );
    }
    let map = args[2].to_str().ok_or("Invalid map")?;
    let (mode, rule) = match args[3].to_str() {
        Some("survival") => (Mode::Survival, 0),
        Some("competitive") => (Mode::Competitive, 0),
        Some("dm") => (Mode::Deathmatch, 0),
        Some("team") => (Mode::Deathmatch, 1),
        Some("search") => (Mode::Deathmatch, 2),
        Some("hardpoint") => (Mode::Deathmatch, 3),
        _ => return Err("Invalid rule".into()),
    };
    let content = Content::load(root, map, mode).map_err(|e| e.to_string())?;
    let split = args.len() == 5;
    let bots = if mode == Mode::Deathmatch {
        11 - usize::from(split)
    } else {
        2
    };
    let mut game = Match::new(
        &content.scene,
        &content.rules,
        mode,
        split,
        bots,
        if mode == Mode::Deathmatch { 1 } else { 0 },
    );
    game.competitive_rules(rule);
    let receipt = std::env::var_os("DHLITE_MATCH_RECEIPT");
    let journal = journal::Journal::open(
        receipt.as_deref().map(Path::new),
        map,
        args[3].to_str().unwrap(),
        game.players.len(),
        bots,
    )
    .map_err(|e| format!("Cannot create fresh match receipt: {e}"))?;
    let mut app = Session::create(
        root,
        &content,
        game,
        journal,
        args[0] == "--verify-rust-match",
    );
    // A direct match has no lobby to hand the window back to.
    while !app.returning {
        if let PumpStatus::Exit(_) = events.pump_app_events(None, &mut app) {
            break;
        }
    }
    if let Some(error) = app.error {
        return Err(error);
    }
    app.journal
        .finish(&mut app.game)
        .map(|_| ())
        .map_err(|e| format!("Match history: {e}"))
}
impl<'a> Session<'a> {
    fn create(
        root: &'a Path,
        content: &'a Content,
        game: Match<'a>,
        journal: journal::Journal,
        verify: bool,
    ) -> Self {
        Self {
            operators: vec![],
            prior_awards: [0; 2],
            base_xp: [0; 12],
            journal,
            root,
            content,
            game,
            verify,
            sim: Simulation::new(),
            screen: None,
            incoming: None,
            returning: false,
            focused: false,
            controls: Default::default(),
            pad_poll: Default::default(),
            last: Instant::now(),
            error: None,
            mixer: audio::Mixer::default(),
            mix: audio::Mix::from_percent(50),
            display: Default::default(),
            pacing_probe: None,
            close: false,
        }
    }
}
