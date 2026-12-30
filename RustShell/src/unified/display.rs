//! Match the Windows display options without changing a desktop's video mode.
use super::*;
use windows_sys::Win32::Graphics::Gdi::{GetMonitorInfoW, MONITORINFO};
use winit::{
    dpi::PhysicalPosition, monitor::MonitorHandle, platform::windows::MonitorHandleExtWindows,
    window::Fullscreen,
};

const PRESETS: [[u32; 2]; 6] = [
    [960, 540],
    [1280, 720],
    [1600, 900],
    [1920, 1080],
    [2560, 1440],
    [3840, 2160],
];
const CAPS: [u32; 6] = [30, 60, 90, 120, 144, 0];
const SCALES: [u32; 5] = [100, 90, 75, 67, 50];

// A reused window may receive a click before any CursorMoved in the new scene.
// Read the queued mouse message, not a later sample of the moving cursor.
pub(super) fn click_position(window: &Window) -> Option<[f32; 2]> {
    let packed = unsafe { windows_sys::Win32::UI::WindowsAndMessaging::GetMessagePos() };
    client_position(packed, window.inner_position().ok()?, window.inner_size())
}

fn client_position(
    packed: u32,
    origin: PhysicalPosition<i32>,
    size: PhysicalSize<u32>,
) -> Option<[f32; 2]> {
    let x = packed as i16 as i32 - origin.x;
    let y = (packed >> 16) as i16 as i32 - origin.y;
    ((x as u32) < size.width && (y as u32) < size.height).then_some([x as f32, y as f32])
}

// Exercise the message conversion in hidden fixtures without moving the OS cursor.
pub(super) fn fixture_click(size: PhysicalSize<u32>, x: f32, y: f32) -> Result<[f32; 2], String> {
    let origin = PhysicalPosition::new(-1920, -480);
    let sx = (origin.x + x.round() as i32) as u16;
    let sy = (origin.y + y.round() as i32) as u16;
    client_position(u32::from(sx) | (u32::from(sy) << 16), origin, size)
        .ok_or_else(|| "Fixture click landed outside the client".into())
}

// Portable indices match MainActivity.SPLIT_QUALITY.
const SPLIT_QUALITY: [&str; 3] = ["BALANCED", "QUALITY", "PERFORMANCE"];

// Update text twice a second, from successful presents rather than simulation ticks.
#[derive(Default)]
pub(super) struct FrameStats {
    start: Option<Instant>,
    count: u32,
    size: [i32; 2],
    pub resolution: String,
    pub timing: String,
}
impl FrameStats {
    pub fn resize(&mut self, size: [i32; 2]) {
        if self.size != size {
            *self = Self {
                size,
                resolution: format!("{} X {}", size[0], size[1]),
                timing: "-- FPS   -- MS".into(),
                ..Self::default()
            };
        }
    }
    pub fn presented(&mut self, now: Instant) {
        let Some(start) = self.start else {
            self.start = Some(now);
            return;
        };
        self.count += 1;
        let elapsed = now.duration_since(start).as_secs_f64();
        if elapsed >= 0.5 {
            let hz = f64::from(self.count) / elapsed;
            self.timing = format!("{hz:.0} FPS  {:.1} MS", 1000. / hz);
            self.count = 0;
            self.start = Some(now);
        }
    }
}
fn native_scale() -> u32 {
    100
}
fn hints_enabled() -> bool {
    true
}
#[derive(Default, Clone, Copy, Debug, PartialEq, serde::Serialize, serde::Deserialize)]
#[serde(rename_all = "lowercase")]
enum Mode {
    #[default]
    Fullscreen,
    Windowed,
    Borderless,
}

#[derive(Clone, Debug, PartialEq, serde::Serialize, serde::Deserialize)]
pub(super) struct Settings {
    mode: Mode,
    size: [u32; 2],
    device: String,
    vsync: bool,
    fps: u32,
    // Keep older Rust preferences equivalent to the original renderer defaults.
    #[serde(default)]
    reduce_motion: bool,
    #[serde(default)]
    reduce_shake: bool,
    #[serde(default)]
    hide_corpses: bool,
    #[serde(default = "native_scale")]
    scale: u32,
    #[serde(default)]
    linear: bool,
    #[serde(default)]
    pub mobile_hud: bool,
    #[serde(default)]
    split_quality: u8,
    #[serde(default)]
    pub diagnostics: bool,
    #[serde(default = "native_scale")]
    text_percent: u32,
    #[serde(default = "hints_enabled")]
    pub controller_hints: bool,
}
impl Default for Settings {
    fn default() -> Self {
        Self {
            mode: Mode::Fullscreen,
            size: PRESETS[1],
            device: String::new(),
            vsync: true,
            fps: 60,
            reduce_motion: false,
            reduce_shake: false,
            hide_corpses: false,
            scale: native_scale(),
            linear: false,
            mobile_hud: false,
            split_quality: 0,
            diagnostics: false,
            text_percent: native_scale(),
            controller_hints: true,
        }
    }
}
fn valid_size([w, h]: [u32; 2]) -> bool {
    (640..=7680).contains(&w) && (360..=4320).contains(&h)
}
fn cycle<T: PartialEq + Copy>(current: T, choices: &[T], d: isize) -> T {
    let idx = choices
        .iter()
        .position(|x| *x == current)
        .map(|n| (n as isize + d).rem_euclid(choices.len() as isize) as usize)
        .unwrap_or(if d < 0 { choices.len() - 1 } else { 0 });
    choices[idx]
}
#[derive(Clone, Copy)]
pub(super) struct Area {
    origin: [i32; 2],
    size: [u32; 2],
}
impl Area {
    fn read(mon: &MonitorHandle) -> Self {
        let pos = mon.position();
        let size = mon.size();
        let mut info = MONITORINFO {
            cbSize: std::mem::size_of::<MONITORINFO>() as u32,
            ..unsafe { std::mem::zeroed() }
        };
        // winit exposes monitor bounds, not the taskbar-reserved work area.
        if unsafe { GetMonitorInfoW(mon.hmonitor() as isize, &mut info) } != 0 {
            let r = info.rcWork;
            if r.right > r.left && r.bottom > r.top {
                return Self {
                    origin: [r.left, r.top],
                    size: [(r.right - r.left) as u32, (r.bottom - r.top) as u32],
                };
            }
        }
        Self {
            origin: [pos.x, pos.y],
            size: [size.width, size.height],
        }
    }
    fn sizes(&self) -> Vec<[u32; 2]> {
        let mut values: Vec<_> = PRESETS
            .into_iter()
            .filter(|[w, h]| *w + 20 <= self.size[0] && *h + 60 <= self.size[1])
            .collect();
        if values.is_empty() {
            values.push([640, 360]);
        }
        values
    }
    fn fit(&self, size: [u32; 2], border: [u32; 2]) -> ([i32; 2], [u32; 2]) {
        let mut xy = self.origin;
        let mut wh = size;
        for i in 0..2 {
            let max = self.size[i].saturating_sub(border[i]);
            wh[i] = size[i].min(max).max(1);
            xy[i] += (max.saturating_sub(wh[i]) / 2) as i32;
        }
        (xy, wh)
    }
}
#[derive(Clone, Copy)]
pub(super) enum Setting {
    Mode,
    Screen,
    Size,
    Sync,
    Limit,
    Motion,
    Shake,
    Bodies,
    Scale,
    Filter,
    Hud,
    SplitQuality,
    Diagnostics,
}
#[derive(Default)]
pub(super) struct Screens {
    monitors: Vec<MonitorHandle>,
    primary: usize,
}
impl Screens {
    pub fn read(window: &Window) -> Self {
        let monitors: Vec<_> = window.available_monitors().collect();
        let primary = window
            .primary_monitor()
            .and_then(|p| monitors.iter().position(|m| m == &p))
            .unwrap_or(0);
        Self { monitors, primary }
    }
    fn index(&self, s: &Settings) -> usize {
        self.monitors
            .iter()
            .position(|m| m.native_id().eq_ignore_ascii_case(&s.device))
            .unwrap_or(self.primary)
    }
    pub fn label(&self, s: &Settings, which: Setting) -> String {
        let i = self.index(s);
        let m = self.monitors.get(i);
        match which {
            Setting::Mode => match s.mode {
                Mode::Fullscreen => "FULLSCREEN",
                Mode::Borderless => "BORDERLESS WINDOW",
                Mode::Windowed => "WINDOWED",
            }
            .into(),
            Setting::Screen => {
                if m.is_none() {
                    "DEFAULT".into()
                } else {
                    format!("{} / {}", i + 1, self.monitors.len())
                }
            }
            Setting::Size if s.mode == Mode::Fullscreen => m
                .map(|m| format!("{} X {}  DESKTOP", m.size().width, m.size().height))
                .unwrap_or("DESKTOP".into()),
            Setting::Size => format!("{} X {}", s.size[0], s.size[1]),
            Setting::Sync => if s.vsync { "ON" } else { "OFF" }.into(),
            Setting::Motion => if s.reduce_motion { "ON" } else { "OFF" }.into(),
            Setting::Shake => if s.reduce_shake { "ON" } else { "OFF" }.into(),
            Setting::Bodies => if s.hide_corpses { "OFF" } else { "ON" }.into(),
            Setting::Scale => format!("{}%", s.scale),
            Setting::Hud => if s.mobile_hud { "ANDROID" } else { "WINDOWS" }.into(),
            Setting::SplitQuality => SPLIT_QUALITY[s.split_quality as usize].into(),
            Setting::Diagnostics => if s.diagnostics { "ON" } else { "OFF" }.into(),
            Setting::Filter => if s.linear { "LINEAR" } else { "NEAREST" }.into(),
            Setting::Limit => {
                if s.fps == 0 {
                    "UNLIMITED".into()
                } else {
                    s.fps.to_string()
                }
            }
        }
    }
    pub fn change(&self, s: &mut Settings, which: Setting, d: isize) {
        let i = self.index(s);
        match which {
            Setting::Mode => {
                s.mode = cycle(
                    s.mode,
                    &[Mode::Fullscreen, Mode::Windowed, Mode::Borderless],
                    d,
                )
            }
            Setting::Screen if !self.monitors.is_empty() => {
                let target = (i as isize + d).rem_euclid(self.monitors.len() as isize);
                s.device = self.monitors[target as usize].native_id();
            }
            Setting::Size => {
                if let Some(m) = self.monitors.get(i) {
                    s.cycle_size(Area::read(m), d);
                }
            }
            Setting::Sync => s.vsync = !s.vsync,
            Setting::Motion => s.reduce_motion = !s.reduce_motion,
            Setting::Shake => s.reduce_shake = !s.reduce_shake,
            Setting::Bodies => s.hide_corpses = !s.hide_corpses,
            Setting::Scale => s.scale = cycle(s.scale, &SCALES, d),
            Setting::Filter => s.linear = !s.linear,
            Setting::Hud => s.mobile_hud = !s.mobile_hud,
            Setting::SplitQuality => s.split_quality = cycle(s.split_quality, &[0, 1, 2], d),
            Setting::Diagnostics => s.diagnostics = !s.diagnostics,
            Setting::Limit => s.fps = cycle(s.fps, &CAPS, d),
            _ => {}
        }
    }
    pub fn apply(&self, s: &Settings, screen: &mut Screen) {
        let w = &screen.window;
        let Some(m) = self.monitors.get(self.index(s)) else {
            return;
        };
        // Never recenter a moved window, cancel maximize or cycle fullscreen on
        // a scene change. Apply the physical placement only on a settings change.
        if screen.placement.as_ref().is_some_and(|old| {
            old.mode == s.mode && old.size == s.size && old.device == s.device
        }) {
            return;
        }
        screen.placement = Some(s.clone());
        if s.mode == Mode::Fullscreen {
            w.set_fullscreen(Some(Fullscreen::Borderless(Some(m.clone()))));
            return;
        }
        w.set_fullscreen(None);
        w.set_maximized(false);
        w.set_decorations(s.mode == Mode::Windowed);
        let area = Area::read(m);
        // Move onto the target DPI before measuring the current window frame.
        if w.current_monitor().as_ref() != Some(m) {
            w.set_outer_position(PhysicalPosition::new(area.origin[0], area.origin[1]));
        }
        let (outer, inner) = (w.outer_size(), w.inner_size());
        let chrome = [
            outer.width.saturating_sub(inner.width),
            outer.height.saturating_sub(inner.height),
        ];
        let ([x, y], [width, height]) = area.fit(s.size, chrome);
        let _ = w.request_inner_size(PhysicalSize::new(width, height));
        w.set_outer_position(PhysicalPosition::new(x, y));
    }
}
impl Settings {
    // The mobile owner ID has already been normalized to zero. Apply shared
    // comfort choices after restoring the opaque, desktop-only monitor data.
    pub fn apply_shared(&mut self, prefs: &serde_json::Map<String, serde_json::Value>) {
        let toggle =
            |key: &str, default| prefs.get(key).and_then(|v| v.as_bool()).unwrap_or(default);
        self.reduce_motion = toggle("reducedMotion.0", self.reduce_motion);
        self.reduce_shake = toggle("reducedShake.0", self.reduce_shake);
        self.hide_corpses = !toggle("persistentCorpses.0", !self.hide_corpses);
        self.diagnostics = toggle("diagnostics.0", self.diagnostics);
        if let Some(value) = prefs.get("splitQuality.0").and_then(|v| v.as_u64())
            && value < SPLIT_QUALITY.len() as u64
        {
            self.split_quality = value as u8;
        }
        if let Some(fps) = prefs
            .get("fps.0")
            .and_then(|v| v.as_u64())
            .and_then(|v| u32::try_from(v).ok())
            .filter(|v| CAPS.contains(v))
        {
            self.fps = fps;
        }
    }
    pub fn write_shared(&self, prefs: &mut serde_json::Map<String, serde_json::Value>, id: usize) {
        prefs.insert(format!("fps.{id}"), self.fps.into());
        prefs.insert(format!("diagnostics.{id}"), self.diagnostics.into());
        prefs.insert(format!("splitQuality.{id}"), self.split_quality.into());
        prefs.insert(format!("reducedMotion.{id}"), self.reduce_motion.into());
        prefs.insert(format!("reducedShake.{id}"), self.reduce_shake.into());
        prefs.insert(
            format!("persistentCorpses.{id}"),
            (!self.hide_corpses).into(),
        );
    }
    pub fn presentation(&self) -> (u32, bool) {
        (self.scale, self.linear)
    }
    pub fn text_scale(&self) -> f32 {
        self.text_percent as f32 / 100.
    }
    pub fn adjust_text(&mut self, delta: isize, activate: bool) {
        self.text_percent = if activate && self.text_percent == 135 {
            100
        } else {
            (self.text_percent as isize + 5 * delta.signum()).clamp(100, 135) as u32
        };
    }
    pub fn recover_missing(&mut self, saved: &serde_json::Value, original: &Self) {
        if saved.get("text_percent").is_none() {
            self.text_percent = original.text_percent;
        }
        if saved.get("controller_hints").is_none() {
            self.controller_hints = original.controller_hints;
        }
        if saved.get("split_quality").is_none() {
            self.split_quality = original.split_quality;
        }
        if saved.get("diagnostics").is_none() {
            self.diagnostics = original.diagnostics;
        }
    }
    pub fn match_presentation(&self, seats: usize) -> (u32, bool) {
        let (scale, filter) = self.presentation();
        let world = match (seats, self.split_quality) {
            (2, 1) => 100,
            (2, 2) => scale.min(67),
            _ => scale,
        };
        (world, filter)
    }
    // Keep the two preferences independent in the save, but honor Windows'
    // ReleaseShakeMultiplier when producing the shared renderer flags.
    pub fn comfort(&self) -> i32 {
        i32::from(self.reduce_motion)
            | (i32::from(self.reduce_shake || self.reduce_motion) << 1)
            | (i32::from(self.hide_corpses) << 2)
    }
    pub fn valid(&self) -> bool {
        valid_size(self.size)
            && self.device.len() <= 256
            && !self.device.chars().any(char::is_control)
            && CAPS.contains(&self.fps)
            && SCALES.contains(&self.scale)
            && (100..=135).contains(&self.text_percent) && self.text_percent % 5 == 0
            && (self.split_quality as usize) < SPLIT_QUALITY.len()
    }
    pub fn import(data: &str) -> Self {
        let mut s = Self::default();
        let mut old_assist = 0;
        let mut has_quality = false;
        for (key, val) in data.lines().filter_map(|l| l.split_once('=')) {
            match key {
                "DisplayMode" => {
                    s.mode = match val.trim().to_ascii_lowercase().as_str() {
                        "windowed" => Mode::Windowed,
                        "borderless" => Mode::Borderless,
                        _ => Mode::Fullscreen,
                    }
                }
                "DisplayResolution" => {
                    if let Some((w, h)) = val.split_once(['x', 'X'])
                        && let (Ok(w), Ok(h)) = (w.trim().parse(), h.trim().parse())
                        && valid_size([w, h])
                    {
                        s.size = [w, h];
                    }
                }
                "DisplayDevice" if val.len() <= 256 && !val.chars().any(char::is_control) => {
                    s.device = val.to_owned()
                }
                "VSync" => s.vsync = !val.eq_ignore_ascii_case("false") && val != "0",
                "MobileGameplayHud" => s.mobile_hud = val.trim() == "1",
                "ControllerHints" => {
                    s.controller_hints = !val.trim().eq_ignore_ascii_case("false") && val.trim() != "0";
                }
                "TextScale" => {
                    if let Ok(scale) = val.trim().parse::<f64>() && scale.is_finite() {
                        s.text_percent = (scale.clamp(1., 1.35) * 20.).round_ties_even() as u32 * 5;
                    }
                }
                "DiagnosticOverlay" => {
                    s.diagnostics = val.trim() == "1" || val.trim().eq_ignore_ascii_case("true")
                }
                "SplitScreenQuality" => {
                    has_quality = true;
                    s.split_quality = match val.trim().to_ascii_lowercase().as_str() {
                        "quality" | "high" | "best" => 1,
                        "performance" | "fast" | "max_fps" | "strong" => 2,
                        _ => 0,
                    };
                }
                "SplitScreenPerformanceAssist" => {
                    old_assist = match val.trim().to_ascii_lowercase().as_str() {
                        "off" => 1,
                        "strong" => 2,
                        _ => 0,
                    };
                }
                "RenderScale" => {
                    s.scale = match val.trim().trim_end_matches('%') {
                        "50" | "0.5" => 50,
                        "67" | "66" | "0.67" | "0.66" => 67,
                        "75" | "0.75" => 75,
                        "90" | "0.9" | "0.90" => 90,
                        _ => native_scale(),
                    }
                }
                "TextureFiltering" => {
                    s.linear = matches!(
                        val.trim().to_ascii_lowercase().as_str(),
                        "linear" | "bilinear" | "smooth"
                    )
                }
                "ReduceMotion" => {
                    s.reduce_motion = val.trim().eq_ignore_ascii_case("true") || val.trim() == "1"
                }
                "ReduceScreenShake" => {
                    s.reduce_shake = val.trim().eq_ignore_ascii_case("true") || val.trim() == "1"
                }
                "PersistentCorpses" => {
                    s.hide_corpses = val.trim().eq_ignore_ascii_case("false") || val.trim() == "0"
                }
                "FpsCap" if val == "unlimited" => s.fps = 0,
                "FpsCap" => s.fps = val.parse().ok().filter(|v| CAPS.contains(v)).unwrap_or(60),
                _ => {}
            }
        }
        if !has_quality {
            s.split_quality = old_assist;
        }
        s
    }
    fn cycle_size(&mut self, area: Area, d: isize) {
        self.size = cycle(self.size, &area.sizes(), d);
        if self.mode == Mode::Fullscreen {
            self.mode = Mode::Windowed;
        }
    }
    pub fn limit(&self) -> u32 {
        self.fps
    }
    pub fn sync(&self, screen: &Screen) {
        let interval = if self.vsync {
            SwapInterval::Wait(NonZeroU32::MIN)
        } else {
            SwapInterval::DontWait
        };
        if let Err(e) = screen.surface.set_swap_interval(&screen.context, interval) {
            eprintln!("VSync unavailable: {e}");
        }
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn first_click_after_handoff_uses_signed_monitor_coordinates() {
        let click = |x: i16, y: i16| {
            let packed = (x as u16 as u32) | ((y as u16 as u32) << 16);
            client_position(packed, PhysicalPosition::new(-1920, -300), PhysicalSize::new(1280, 720))
        };
        assert_eq!(click(-1900, -246), Some([20., 54.]));
        assert_eq!(click(-641, 419), Some([1279., 719.]));
        assert_eq!(click(-1921, -300), None);
        assert_eq!(click(-640, 419), None);
        assert_eq!(click(-641, 420), None);
    }

    #[test]
    fn menu_readability_uses_windows_bounds_and_does_not_scale_the_world() {
        for (value, expected) in [("1.13",115),("-1",100),("NaN",100),("Infinity",100),("4",135)] {
            let s = Settings::import(&format!("TextScale={value}\nControllerHints=false"));
            assert_eq!(s.text_percent, expected);
            assert!(!s.controller_hints);
            assert_eq!(s.presentation(), (100, false));
        }
        let mut s = Settings::default();
        s.adjust_text(-1, false);
        for expected in (100..=135).step_by(5) {
            assert_eq!(s.text_percent, expected);
            assert!(s.valid());
            s.adjust_text(1, false);
        }
        assert_eq!(s.text_percent, 135);
        s.adjust_text(1, true);
        assert_eq!(s, Settings::default());
        s.text_percent = 103;
        assert!(!s.valid());
    }
    #[test]
    fn display_uses_the_android_flags_and_defaults_old_data() {
        let old: Settings = serde_json::from_str(
            r#"{"mode":"fullscreen","size":[1280,720],"device":"","vsync":true,"fps":60}"#,
        )
        .unwrap();
        assert_eq!(old.comfort(), 0);
        assert_eq!(old.text_scale(), 1.);
        assert!(old.controller_hints);
        assert_eq!(old.match_presentation(2), (100, false));
        assert!(!old.diagnostics);
        let screens = Screens {
            monitors: vec![],
            primary: 0,
        };
        let effective = |raw: i32| if raw & 1 != 0 { raw | 2 } else { raw };
        for flags in 0..8 {
            let data = format!(
                "ReduceMotion={}\r\nReduceScreenShake={}\r\nPersistentCorpses={}",
                flags & 1 != 0,
                flags & 2 != 0,
                flags & 4 == 0
            );
            let mut value = Settings::import(&data);
            assert_eq!(value.comfort(), effective(flags));
            for (bit, field) in [
                (1, Setting::Motion),
                (2, Setting::Shake),
                (4, Setting::Bodies),
            ] {
                let before = screens.label(&value, field);
                screens.change(&mut value, field, 1);
                assert_ne!(screens.label(&value, field), before);
                assert_eq!(value.comfort(), effective(flags ^ bit));
                screens.change(&mut value, field, -1);
                assert_eq!(value.comfort(), effective(flags));
            }
        }
    }
    #[test]
    fn diagnostic_rate_measures_presents_and_resets_for_new_dimensions() {
        use std::time::Duration;
        let mut sample = FrameStats::default();
        let start = Instant::now();
        for frame in 0..=30 {
            sample.resize([322, 378]);
            sample.presented(start + Duration::from_secs_f64(frame as f64 / 60.));
        }
        assert_eq!(sample.timing, "60 FPS  16.7 MS");
        assert_eq!(sample.resolution, "322 X 378");
        sample.resize([960, 564]);
        assert_eq!(sample.timing, "-- FPS   -- MS");
        assert_eq!(sample.resolution, "960 X 564");
        for frame in 0..=15 {
            sample.presented(start + Duration::from_secs_f64(90. + frame as f64 / 30.));
        }
        assert_eq!(sample.timing, "30 FPS  33.3 MS");
    }
    #[test]
    fn split_quality_preserves_solo_scale_and_legacy_assist() {
        let screens = Screens::default();
        for (value, expected) in [
            ("SplitScreenQuality=best", 100),
            ("SplitScreenQuality=max_fps", 67),
            ("SplitScreenPerformanceAssist=strong", 67),
            ("SplitScreenPerformanceAssist=off", 100),
            (
                "SplitScreenQuality=balanced\nSplitScreenPerformanceAssist=strong",
                90,
            ),
        ] {
            let s = Settings::import(&format!("RenderScale=90%\nDiagnosticOverlay=true\n{value}"));
            assert!(s.diagnostics);
            assert_eq!(s.match_presentation(2), (expected, false));
            assert_eq!(s.match_presentation(1), (90, false));
        }
        for scale in SCALES {
            let mut s = Settings {
                scale,
                linear: true,
                ..Settings::default()
            };
            for expected in [100, scale.min(67), scale] {
                screens.change(&mut s, Setting::SplitQuality, 1);
                assert_eq!(s.match_presentation(2), (expected, true));
                assert_eq!(s.match_presentation(1), (scale, true));
            }
        }
        let mut s = Settings::default();
        screens.change(&mut s, Setting::SplitQuality, -1);
        assert_eq!(screens.label(&s, Setting::SplitQuality), "PERFORMANCE");
        s.split_quality = 3;
        assert!(!s.valid());
    }
    #[test]
    fn render_scale_and_presentation_filter_follow_windows() {
        let screens = Screens {
            monitors: vec![],
            primary: 0,
        };
        for (raw, n) in [
            ("50%", 50),
            ("0.66", 67),
            ("67", 67),
            ("0.75", 75),
            ("0.90", 90),
            ("110", 100),
        ] {
            let s = Settings::import(&format!("RenderScale={raw}\r\nTextureFiltering=Bilinear"));
            assert_eq!(s.presentation(), (n, true));
            assert!(s.valid());
        }
        let mut s = Settings::default();
        for n in [90, 75, 67, 50, 100] {
            screens.change(&mut s, Setting::Scale, 1);
            assert_eq!(s.presentation(), (n, false));
        }
        screens.change(&mut s, Setting::Filter, -1);
        assert_eq!(screens.label(&s, Setting::Filter), "LINEAR");
        s.scale = 0;
        assert!(!s.valid());
    }
    #[test]
    fn desktop_legacy_clamps_windows_and_excludes_taskbar() {
        let s = Settings::import(
            "DisplayResolution=1920X1080\r\nDisplayMode=borderless\nFpsCap=144\nVSync=false\nDisplayDevice=LEFT",
        );
        assert!(s.valid() && !s.vsync);
        assert_eq!(s.fps, 144);
        assert_eq!(s.mode, Mode::Borderless);
        assert_eq!(s.device, "LEFT");
        let a = Area {
            origin: [-1280, 32],
            size: [1280, 768],
        };
        assert_eq!(a.fit(s.size, [12, 32]), ([-1280, 32], [1268, 736]));
        assert_eq!(a.fit([960, 540], [0, 0]), ([-1120, 146], [960, 540]));
        let mut old = Settings::import("DisplayResolution=99999x-1\nFpsCap=5000");
        assert_eq!(old, Settings::default());
        old.cycle_size(a, 1);
        assert_eq!(old.size, [960, 540]);
        assert_eq!(old.mode, Mode::Windowed);
        assert_eq!(cycle(0, &CAPS, 1), 30);
        assert_eq!(cycle(30, &CAPS, -1), 0);
    }
}
