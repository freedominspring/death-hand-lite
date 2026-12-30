use crate::windows::open_surface;
use glow::HasContext;
use glutin::{
    context::PossiblyCurrentContext,
    prelude::*,
    surface::{Surface, SwapInterval, WindowSurface},
};
use std::{
    io::{BufReader, Read, Write},
    num::NonZeroU32,
    os::windows::process::CommandExt,
    path::{Path, PathBuf},
    process::{Child, ChildStdin, ChildStdout, Command, Stdio},
    sync::mpsc::{Receiver, Sender, channel},
    thread,
    time::{Duration, Instant},
};
use winit::{
    application::ApplicationHandler,
    dpi::{PhysicalPosition, PhysicalSize},
    event::{DeviceEvent, ElementState, MouseButton, MouseScrollDelta, WindowEvent},
    event_loop::{ActiveEventLoop, ControlFlow, EventLoop, EventLoopProxy},
    keyboard::{KeyCode, ModifiersState, PhysicalKey},
    window::{CursorGrabMode, Fullscreen, Window, WindowId},
};

const WIDTH: usize = 960;
const HEIGHT: usize = 564;
const CREATE_NO_WINDOW: u32 = 0x0800_0000;
type Wire = [i32; 4];

#[repr(C)]
#[derive(Default)]
struct XInputState {
    packet: u32,
    buttons: u16,
    left_trigger: u8,
    right_trigger: u8,
    left: [i16; 2],
    right: [i16; 2],
}

#[link(name = "xinput")]
unsafe extern "system" {
    fn XInputGetState(slot: u32, state: *mut XInputState) -> u32;
}

fn pad_command(slot: i32, state: Option<&XInputState>) -> Wire {
    let Some(pad) = state else {
        return [10 + slot, 0, 0, 0];
    };
    let pack = |[x, y]: [i16; 2]| i32::from(x as u16) | (i32::from(y) << 16);
    let buttons = u32::from(pad.buttons)
        | (u32::from(pad.left_trigger) << 16)
        | (u32::from(pad.right_trigger >> 1) << 24)
        | 0x8000_0000;
    [10 + slot, buttons as i32, pack(pad.left), pack(pad.right)]
}

fn read_pads(engine: &mut Engine) -> std::io::Result<()> {
    for slot in 0..4 {
        let mut state = XInputState::default();
        let ready = unsafe { XInputGetState(slot, &mut state) } == 0;
        engine.send(pad_command(slot as i32, ready.then_some(&state)))?;
    }
    Ok(())
}
#[derive(Default)]
struct Frame {
    closed: bool,
    pixels: Vec<u8>,
    flags: u32,
    interval: Duration,
    requested: (u32, u32),
}

struct Engine {
    child: Child,
    output: BufReader<ChildStdout>,
    input: ChildStdin,
}

impl Engine {
    fn spawn(path: &Path, fixture: Option<&Path>) -> Result<Self, String> {
        let mut process = Command::new(path);
        process
            .arg("--lite-rust-engine")
            .creation_flags(CREATE_NO_WINDOW)
            .stdin(Stdio::piped())
            .stdout(Stdio::piped());
        if let Some(directory) = fixture {
            process.arg(directory);
        }
        let mut child = process
            .spawn()
            .map_err(|error| format!("Cannot start {}: {error}", path.display()))?;
        let input = child.stdin.take().expect("piped input");
        let output = BufReader::new(child.stdout.take().expect("piped output"));
        Ok(Self {
            child,
            input,
            output,
        })
    }

    fn send(&mut self, cmd: Wire) -> std::io::Result<()> {
        let mut bytes = [0; 16];
        for (target, value) in bytes.as_chunks_mut::<4>().0.iter_mut().zip(cmd) {
            target.copy_from_slice(&value.to_le_bytes());
        }
        self.input.write_all(&bytes)
    }

    fn frame(&mut self, mut frame: Frame) -> Result<Frame, String> {
        self.send([1, 0, 0, 0]).map_err(|error| error.to_string())?;
        let mut header = [0u8; 32];
        self.output
            .read_exact(&mut header)
            .map_err(|error| format!("Engine frame: {error}"))?;
        if &header[..4] == b"DHE1" && header[4..].iter().all(|&byte| byte == 0) {
            self.await_shutdown()?;
            frame.closed = true;
            return Ok(frame);
        }
        let field =
            |index: usize| u32::from_le_bytes(header[index * 4..index * 4 + 4].try_into().unwrap());
        if &header[..4] != b"DHF1"
            || field(1) != WIDTH as u32
            || field(2) != HEIGHT as u32
            || field(3) as usize != WIDTH * HEIGHT * 4
        {
            return Err("The game engine sent an incompatible frame.".into());
        }
        frame.flags = field(4);
        frame.interval = Duration::from_micros(u64::from(field(5).clamp(4_166, 80_000)));
        frame.requested = (field(6).clamp(640, 3840), field(7).clamp(360, 2160));
        frame.pixels.resize(WIDTH * HEIGHT * 4, 0);
        self.output
            .read_exact(&mut frame.pixels)
            .map_err(|error| format!("Engine pixels: {error}"))?;
        Ok(frame)
    }

    fn quit(&mut self) -> Result<(), String> {
        self.send([0; 4]).map_err(|error| error.to_string())?;
        self.await_shutdown()
    }

    fn await_shutdown(&mut self) -> Result<(), String> {
        for _ in 0..500 {
            match self.child.try_wait().map_err(|error| error.to_string())? {
                Some(status) if status.success() => return Ok(()),
                Some(status) => return Err(format!("Game engine shutdown failed: {status}")),
                None => thread::sleep(Duration::from_millis(10)),
            }
        }
        Err("Game engine did not close after the shutdown request".into())
    }

    fn fixture(&mut self, action: i32, map: i32) -> Result<[u8; 32], String> {
        self.send([90, action, map, 0])
            .map_err(|error| error.to_string())?;
        let mut result = [0u8; 32];
        self.output
            .read_exact(&mut result)
            .map_err(|error| error.to_string())?;
        if &result[..4] != b"DHT1" {
            return Err("Missing gameplay fixture response".into());
        }
        Ok(result)
    }
}

impl Drop for Engine {
    fn drop(&mut self) {
        if matches!(self.child.try_wait(), Ok(Some(_))) {
            return;
        }
        let _ = self.send([0; 4]);
        for _ in 0..150 {
            if matches!(self.child.try_wait(), Ok(Some(_))) {
                return;
            }
            thread::sleep(Duration::from_millis(10));
        }
        let _ = self.child.kill();
        let _ = self.child.wait();
    }
}

enum Request {
    Input(Wire),
    Frame(Frame),
    Stop,
}
enum Notice {
    Frame(Frame),
    Failed(String),
}

fn worker(
    path: PathBuf,
    fixture: Option<PathBuf>,
    requests: Receiver<Request>,
    events: EventLoopProxy<Notice>,
) -> Result<(), String> {
    let result = (|| {
        let first = match requests.recv() {
            Ok(Request::Stop) | Err(_) => return Ok(()),
            Ok(request) => request,
        };
        // The window thread sends nothing until the OpenGL surface is ready.
        let mut engine = Engine::spawn(&path, fixture.as_deref())?;
        for request in std::iter::once(first).chain(requests) {
            match request {
                Request::Input(cmd) => engine.send(cmd).map_err(|error| error.to_string())?,
                Request::Frame(frame) => {
                    read_pads(&mut engine).map_err(|error| error.to_string())?;
                    let frame = engine.frame(frame)?;
                    let closed = frame.closed;
                    if events.send_event(Notice::Frame(frame)).is_err() || closed {
                        break;
                    }
                }
                Request::Stop => {
                    engine.quit()?;
                    break;
                }
            }
        }
        Ok::<_, String>(())
    })();
    if let Err(error) = &result {
        let _ = events.send_event(Notice::Failed(error.clone()));
    }
    result
}

fn window_title(loading: bool) -> String {
    let state = if loading { " | Loading" } else { "" };
    format!(
        "Death Hand Lite {} by Melodium House{state}",
        env!("CARGO_PKG_VERSION")
    )
}

struct Screen {
    context: PossiblyCurrentContext,
    surface: Surface<WindowSurface>,
    gl: glow::Context,
    program: glow::Program,
    vao: glow::VertexArray,
    texture: glow::Texture,
    window: Window,
}

impl Screen {
    fn graphics_info(&self) -> String {
        // The context belongs to this thread and is current for this window.
        unsafe {
            format!(
                "OpenGL vendor: {}\nOpenGL renderer: {}\nOpenGL version: {}",
                self.gl.get_parameter_string(glow::VENDOR),
                self.gl.get_parameter_string(glow::RENDERER),
                self.gl.get_parameter_string(glow::VERSION),
            )
        }
    }

    fn open(events: &ActiveEventLoop, visible: bool) -> Result<Self, String> {
        let attributes = Window::default_attributes()
            .with_title(window_title(true))
            .with_inner_size(PhysicalSize::new(1280, 752))
            .with_min_inner_size(PhysicalSize::new(640, 385))
            .with_visible(visible);
        let (window, context, surface, gl) = open_surface(events, attributes)?;
        unsafe {
            let program = gl.create_program()?;
            for (kind, source) in [
                (
                    glow::VERTEX_SHADER,
                    "#version 330\nout vec2 uv; void main(){vec2 p=vec2((gl_VertexID<<1)&2,gl_VertexID&2);uv=vec2(p.x,1.0-p.y);gl_Position=vec4(p*2.0-1.0,0.0,1.0);}",
                ),
                (
                    glow::FRAGMENT_SHADER,
                    "#version 330\nin vec2 uv;uniform sampler2D image;out vec4 dest;void main(){dest=vec4(texture(image,uv).rgb,1.0);}",
                ),
            ] {
                let shader = gl.create_shader(kind)?;
                gl.shader_source(shader, source);
                gl.compile_shader(shader);
                if !gl.get_shader_compile_status(shader) {
                    return Err(gl.get_shader_info_log(shader));
                }
                gl.attach_shader(program, shader);
                gl.delete_shader(shader);
            }
            gl.link_program(program);
            if !gl.get_program_link_status(program) {
                return Err(gl.get_program_info_log(program));
            }
            let texture = gl.create_texture()?;
            gl.bind_texture(glow::TEXTURE_2D, Some(texture));
            for name in [glow::TEXTURE_WRAP_S, glow::TEXTURE_WRAP_T] {
                gl.tex_parameter_i32(glow::TEXTURE_2D, name, glow::CLAMP_TO_EDGE as i32);
            }
            gl.tex_image_2d(
                glow::TEXTURE_2D,
                0,
                glow::RGBA8 as i32,
                WIDTH as i32,
                HEIGHT as i32,
                0,
                glow::BGRA,
                glow::UNSIGNED_BYTE,
                glow::PixelUnpackData::Slice(None),
            );
            let vao = gl.create_vertex_array()?;
            Ok(Self {
                context,
                surface,
                gl,
                program,
                vao,
                texture,
                window,
            })
        }
    }

    fn viewport(&self) -> (i32, i32, i32, i32) {
        let size = self.window.inner_size();
        let scale =
            (f64::from(size.width) / WIDTH as f64).min(f64::from(size.height) / HEIGHT as f64);
        let w = (WIDTH as f64 * scale) as i32;
        let h = (HEIGHT as f64 * scale) as i32;
        (
            (size.width as i32 - w) / 2,
            (size.height as i32 - h) / 2,
            w,
            h,
        )
    }

    fn mouse_point(&self, point: PhysicalPosition<f64>) -> (i32, i32) {
        let (x, y, w, h) = self.viewport();
        (
            ((point.x - f64::from(x)) * WIDTH as f64 / f64::from(w.max(1))) as i32,
            ((point.y - f64::from(y)) * HEIGHT as f64 / f64::from(h.max(1))) as i32,
        )
    }

    fn draw(&self, frame: &Frame, verify: bool) -> Result<(), String> {
        let gl = &self.gl;
        let (x, y, w, h) = self.viewport();
        if w == 0 || h == 0 {
            return Ok(());
        }
        unsafe {
            gl.clear_color(0.0, 0.0, 0.0, 1.0);
            gl.clear(glow::COLOR_BUFFER_BIT);
            gl.viewport(x, y, w, h);
            gl.use_program(Some(self.program));
            gl.bind_vertex_array(Some(self.vao));
            gl.bind_texture(glow::TEXTURE_2D, Some(self.texture));
            let filter = if frame.flags & 32 == 0 {
                glow::NEAREST
            } else {
                glow::LINEAR
            };
            for name in [glow::TEXTURE_MIN_FILTER, glow::TEXTURE_MAG_FILTER] {
                gl.tex_parameter_i32(glow::TEXTURE_2D, name, filter as i32);
            }
            gl.tex_sub_image_2d(
                glow::TEXTURE_2D,
                0,
                0,
                0,
                WIDTH as i32,
                HEIGHT as i32,
                glow::BGRA,
                glow::UNSIGNED_BYTE,
                glow::PixelUnpackData::Slice(Some(&frame.pixels)),
            );
            gl.draw_arrays(glow::TRIANGLES, 0, 3);
            if verify {
                let mut sample = [0u8; 32 * 32 * 4];
                gl.read_pixels(
                    x + w / 2 - 16,
                    y + h / 2 - 16,
                    32,
                    32,
                    glow::RGBA,
                    glow::UNSIGNED_BYTE,
                    glow::PixelPackData::Slice(Some(&mut sample)),
                );
                if gl.get_error() != glow::NO_ERROR
                    || !sample
                        .as_chunks::<4>()
                        .0
                        .iter()
                        .any(|pixel| pixel[..3] != [0, 0, 0])
                {
                    return Err("OpenGL presented a blank gameplay frame".into());
                }
            }
        }
        self.surface
            .swap_buffers(&self.context)
            .map_err(|error| error.to_string())
    }
}

impl Drop for Screen {
    fn drop(&mut self) {
        unsafe {
            self.gl.delete_texture(self.texture);
            self.gl.delete_vertex_array(self.vao);
            self.gl.delete_program(self.program);
        }
    }
}

struct App {
    test_window: bool,
    engine: Sender<Request>,
    screen: Option<Screen>,
    recycled: Option<Frame>,
    next: Instant,
    pointer: PhysicalPosition<f64>,
    motion: (f64, f64),
    modifiers: ModifiersState,
    flags: u32,
    display: Option<(u32, u32, u32)>,
    focused: bool,
    failure: Option<String>,
}

impl App {
    fn send(&self, cmd: Wire) {
        let _ = self.engine.send(Request::Input(cmd));
    }

    fn fail(&mut self, events: &ActiveEventLoop, error: String) {
        self.failure = Some(error);
        events.exit();
    }

    fn mouse_grab(&self) {
        let Some(screen) = &self.screen else { return };
        let grab = self.focused && self.flags & 1 != 0;
        screen.window.set_cursor_visible(!grab);
        let _ = screen.window.set_cursor_grab(if grab {
            CursorGrabMode::Confined
        } else {
            CursorGrabMode::None
        });
    }
}

impl ApplicationHandler<Notice> for App {
    fn resumed(&mut self, events: &ActiveEventLoop) {
        if self.screen.is_none() {
            match Screen::open(events, !self.test_window) {
                Ok(screen) => self.screen = Some(screen),
                Err(error) => self.fail(events, error),
            }
        }
    }

    fn user_event(&mut self, events: &ActiveEventLoop, notice: Notice) {
        let frame = match notice {
            Notice::Failed(error) => {
                self.fail(events, error);
                return;
            }
            Notice::Frame(frame) => frame,
        };
        if frame.closed {
            events.exit();
            return;
        }
        if let Some(screen) = &self.screen {
            if self.display.is_none() {
                screen.window.set_title(&window_title(false));
            }
            let changed_cursor = (self.flags ^ frame.flags) & 1 != 0;
            let changed_vsync = (self.flags ^ frame.flags) & 2 != 0;
            self.flags = frame.flags;
            let display = (frame.flags & 12, frame.requested.0, frame.requested.1);
            if self.display != Some(display) {
                self.display = Some(display);
                screen.window.set_fullscreen(
                    (display.0 == 4 && !self.test_window)
                        .then(|| Fullscreen::Borderless(screen.window.current_monitor())),
                );
                screen.window.set_decorations(display.0 == 0);
                if display.0 != 4 {
                    let _ = screen
                        .window
                        .request_inner_size(PhysicalSize::new(display.1, display.2));
                }
            }
            if changed_vsync {
                let mode = if self.flags & 2 == 0 {
                    SwapInterval::DontWait
                } else {
                    SwapInterval::Wait(NonZeroU32::MIN)
                };
                let _ = screen.surface.set_swap_interval(&screen.context, mode);
            }
            if changed_cursor {
                self.mouse_grab();
            }
            if !screen.window.is_minimized().unwrap_or(false)
                && let Err(error) = screen.draw(&frame, false)
            {
                self.fail(events, error);
                return;
            }
        }
        let now = Instant::now();
        let interval = if self
            .screen
            .as_ref()
            .is_some_and(|s| s.window.is_minimized().unwrap_or(false))
        {
            Duration::from_millis(50)
        } else {
            frame.interval
        };
        self.next = self.next.checked_add(interval).unwrap_or(now).max(now);
        self.recycled = Some(frame);
        events.set_control_flow(ControlFlow::WaitUntil(self.next));
    }

    fn about_to_wait(&mut self, events: &ActiveEventLoop) {
        if self.screen.is_none() || self.recycled.is_none() {
            return;
        }
        if Instant::now() < self.next {
            events.set_control_flow(ControlFlow::WaitUntil(self.next));
            return;
        }
        if self.motion != (0.0, 0.0) {
            self.send([
                6,
                (self.motion.0 * 100.0) as i32,
                (self.motion.1 * 100.0) as i32,
                0,
            ]);
            self.motion = (0.0, 0.0);
        }
        if self
            .engine
            .send(Request::Frame(self.recycled.take().unwrap()))
            .is_err()
        {
            self.fail(events, "The game engine stopped responding.".into());
        }
        events.set_control_flow(ControlFlow::Wait);
    }

    fn device_event(&mut self, _: &ActiveEventLoop, _: winit::event::DeviceId, event: DeviceEvent) {
        if self.focused
            && self.flags & 1 != 0
            && let DeviceEvent::MouseMotion { delta } = event
        {
            self.motion.0 += delta.0;
            self.motion.1 += delta.1;
        }
    }

    fn window_event(&mut self, events: &ActiveEventLoop, id: WindowId, event: WindowEvent) {
        let Some(screen) = &self.screen else { return };
        if screen.window.id() != id {
            return;
        }
        match event {
            WindowEvent::CloseRequested => events.exit(),
            WindowEvent::Focused(focused) => {
                self.focused = focused;
                self.motion = (0.0, 0.0);
                self.send([7, i32::from(focused), 0, 0]);
                self.mouse_grab();
            }
            WindowEvent::ModifiersChanged(modifiers) => self.modifiers = modifiers.state(),
            WindowEvent::KeyboardInput { event, .. } => {
                if let PhysicalKey::Code(code) = event.physical_key
                    && let Some(key) = virtual_key(code)
                {
                    let mask = i32::from(self.modifiers.shift_key())
                        | (i32::from(self.modifiers.control_key()) << 1)
                        | (i32::from(self.modifiers.alt_key()) << 2);
                    self.send([
                        2,
                        key,
                        i32::from(event.state == ElementState::Pressed),
                        mask,
                    ]);
                }
            }
            WindowEvent::CursorMoved { position, .. } => {
                self.pointer = position;
                if self.flags & 1 == 0 {
                    let (x, y) = screen.mouse_point(position);
                    self.send([3, x, y, 0]);
                }
            }
            WindowEvent::MouseInput { state, button, .. } => {
                let button = match button {
                    MouseButton::Left => 1,
                    MouseButton::Right => 2,
                    MouseButton::Middle => 3,
                    _ => return,
                };
                let (x, y) = screen.mouse_point(self.pointer);
                self.send([
                    4,
                    x,
                    y,
                    if state == ElementState::Pressed {
                        button
                    } else {
                        -button
                    },
                ]);
            }
            WindowEvent::MouseWheel { delta, .. } => {
                let (x, y) = screen.mouse_point(self.pointer);
                let d = match delta {
                    MouseScrollDelta::LineDelta(_, y) => f64::from(y) * 120.0,
                    MouseScrollDelta::PixelDelta(p) => p.y * 3.0,
                };
                self.send([5, x, y, d as i32]);
            }
            WindowEvent::Resized(size) => {
                if let (Some(w), Some(h)) =
                    (NonZeroU32::new(size.width), NonZeroU32::new(size.height))
                {
                    screen.surface.resize(&screen.context, w, h);
                }
            }
            _ => {}
        }
    }
}

pub fn play(path: &Path, fixture: Option<&Path>) -> Result<(), String> {
    if fixture.is_some_and(Path::exists) {
        return Err("Use an unused isolated fixture path.".into());
    }
    let events = EventLoop::<Notice>::with_user_event()
        .build()
        .map_err(|error| error.to_string())?;
    let (send, receive) = channel();
    let proxy = events.create_proxy();
    let path = path.to_owned();
    let test_window = fixture.is_some();
    let fixture = fixture.map(Path::to_owned);
    let engine_worker = thread::Builder::new()
        .name("lite-engine".into())
        .spawn(move || worker(path, fixture, receive, proxy))
        .map_err(|error| error.to_string())?;
    let mut app = App {
        test_window,
        engine: send,
        screen: None,
        recycled: Some(Frame::default()),
        next: Instant::now(),
        pointer: PhysicalPosition::new(0.0, 0.0),
        motion: (0.0, 0.0),
        modifiers: ModifiersState::empty(),
        flags: 0,
        display: None,
        focused: true,
        failure: None,
    };
    let result = events.run_app(&mut app).map_err(|error| error.to_string());
    let _ = app.engine.send(Request::Stop);
    let deadline = Instant::now() + Duration::from_secs(8);
    while !engine_worker.is_finished() && Instant::now() < deadline {
        thread::sleep(Duration::from_millis(10));
    }
    let stopped = if engine_worker.is_finished() {
        engine_worker
            .join()
            .unwrap_or_else(|_| Err("Game engine worker panicked.".into()))
    } else {
        Err("Game engine worker did not close within eight seconds.".into())
    };
    result.and_then(|()| app.failure.map_or(stopped, Err))
}

struct Smoke {
    path: PathBuf,
    directory: PathBuf,
    result: Option<Result<(), String>>,
}

impl ApplicationHandler for Smoke {
    fn resumed(&mut self, events: &ActiveEventLoop) {
        self.result = Some((|| {
            let screen = Screen::open(events, false)?;
            println!("{}", screen.graphics_info());
            let mut by_mode = [0usize; 2];
            let mut engine = Engine::spawn(&self.path, Some(&self.directory))?;
            let mut frame = engine.frame(Frame::default())?;
            screen.draw(&frame, true)?;
            engine.fixture(6, 0)?;
            for action in [1, 2] {
                for map in [0, 1] {
                    engine.fixture(action, map)?;
                    let start = Instant::now();
                    let before = loop {
                        frame = engine.frame(frame)?;
                        let state = engine.fixture(0, map)?;
                        if state[4] == 1
                            && state[8] == (action == 2) as u8
                            && state[12] == map as u8
                        {
                            break state;
                        }
                        if start.elapsed() > Duration::from_secs(15) {
                            return Err("The fixture failed to load the requested map/mode".into());
                        }
                        thread::sleep(Duration::from_millis(15));
                    };
                    screen.draw(&frame, true)?;
                    engine.fixture(6, (action - 1) * 2 + map + 1)?;
                    engine
                        .send([6, 1000, 0, 0])
                        .map_err(|error| error.to_string())?;
                    engine
                        .send([4, 480, 270, 1])
                        .map_err(|error| error.to_string())?;
                    engine
                        .send([4, 480, 270, -1])
                        .map_err(|error| error.to_string())?;
                    let after = engine.fixture(0, map)?;
                    if after[16..20] == before[16..20] || after[20..28] == before[20..28] {
                        return Err("Gameplay did not respond to fire and look events".into());
                    }
                    engine.fixture(4, map)?;
                    if engine.fixture(0, map)?[28] & 1 == 0 {
                        return Err("After Action did not open".into());
                    }
                    frame = engine.frame(frame)?;
                    screen.draw(&frame, true)?;
                    engine.fixture(3, map)?;
                    by_mode[(action - 1) as usize] += 1;
                    println!(
                        "  {} {} rendered and handled input",
                        if map == 0 { "Bunker" } else { "Colditz" },
                        if action == 1 { "Zombies" } else { "Deathmatch" }
                    );
                }
            }
            let pad = XInputState::default();
            for mode in [0, 1] {
                engine
                    .send(pad_command(0, Some(&pad)))
                    .map_err(|error| error.to_string())?;
                engine
                    .send(pad_command(1, Some(&pad)))
                    .map_err(|error| error.to_string())?;
                let state = engine.fixture(5, mode)?;
                if state[4] != 1 || state[8] != mode as u8 || state[28] & 2 == 0 {
                    return Err("Split-screen fixture did not start".into());
                }
                if mode == 0 && state[12] == 1 && state[28] & 8 == 0 {
                    return Err("Colditz Zombies reused Deathmatch's starting arsenal".into());
                }
                frame = engine.frame(frame)?;
                screen.draw(&frame, true)?;
                engine.fixture(6, 5 + mode)?;
                engine
                    .send(pad_command(1, None))
                    .map_err(|error| error.to_string())?;
                for _ in 0..30 {
                    thread::sleep(Duration::from_millis(16));
                    frame = engine.frame(frame)?;
                    if frame.flags & 16 != 0 {
                        break;
                    }
                }
                if engine.fixture(0, mode)?[28] & 4 == 0 {
                    return Err("Controller loss did not pause split-screen".into());
                }
                engine.fixture(4, mode)?;
                frame = engine.frame(frame)?;
                screen.draw(&frame, true)?;
                engine.fixture(3, mode)?;
                println!(
                    "  split-screen {} and controller-loss pause (simulated)",
                    if mode == 0 { "Zombies" } else { "Deathmatch" }
                );
            }
            println!(
                "Rust OpenGL gameplay PASS: profiles menu, {} Zombies matches, {} Deathmatch matches, look/fire, After Action",
                by_mode[0], by_mode[1]
            );
            engine.send([2, 35, 1, 0]).map_err(|e| e.to_string())?;
            engine.send([2, 35, 0, 0]).map_err(|e| e.to_string())?;
            engine.send([2, 13, 1, 0]).map_err(|e| e.to_string())?;
            if !engine.frame(frame)?.closed {
                return Err("Exit Game did not acknowledge a clean shutdown".into());
            }
            println!("Exit Game returned a clean engine acknowledgement and status.");
            Ok(())
        })());
        events.exit();
    }
    fn window_event(&mut self, _: &ActiveEventLoop, _: WindowId, _: WindowEvent) {}
}

pub fn smoke(path: &Path, directory: &Path) -> Result<(), String> {
    let events = EventLoop::new().map_err(|error| error.to_string())?;
    let mut check = Smoke {
        path: path.to_owned(),
        directory: directory.to_owned(),
        result: None,
    };
    events
        .run_app(&mut check)
        .map_err(|error| error.to_string())?;
    check
        .result
        .unwrap_or_else(|| Err("No gameplay smoke result".into()))
}

fn virtual_key(code: KeyCode) -> Option<i32> {
    use KeyCode::*;
    Some(match code {
        KeyA => 65,
        KeyB => 66,
        KeyC => 67,
        KeyD => 68,
        KeyE => 69,
        KeyF => 70,
        KeyG => 71,
        KeyH => 72,
        KeyI => 73,
        KeyJ => 74,
        KeyK => 75,
        KeyL => 76,
        KeyM => 77,
        KeyN => 78,
        KeyO => 79,
        KeyP => 80,
        KeyQ => 81,
        KeyR => 82,
        KeyS => 83,
        KeyT => 84,
        KeyU => 85,
        KeyV => 86,
        KeyW => 87,
        KeyX => 88,
        KeyY => 89,
        KeyZ => 90,
        Digit0 => 48,
        Digit1 => 49,
        Digit2 => 50,
        Digit3 => 51,
        Digit4 => 52,
        Digit5 => 53,
        Digit6 => 54,
        Digit7 => 55,
        Digit8 => 56,
        Digit9 => 57,
        Numpad0 => 96,
        Numpad1 => 97,
        Numpad2 => 98,
        Numpad3 => 99,
        Numpad4 => 100,
        Numpad5 => 101,
        Numpad6 => 102,
        Numpad7 => 103,
        Numpad8 => 104,
        Numpad9 => 105,
        F1 => 112,
        F2 => 113,
        F3 => 114,
        F4 => 115,
        F5 => 116,
        F6 => 117,
        F7 => 118,
        F8 => 119,
        F9 => 120,
        F10 => 121,
        F11 => 122,
        F12 => 123,
        ArrowLeft => 37,
        ArrowUp => 38,
        ArrowRight => 39,
        ArrowDown => 40,
        ShiftLeft | ShiftRight => 16,
        ControlLeft | ControlRight => 17,
        AltLeft | AltRight => 18,
        Backspace => 8,
        Tab => 9,
        Enter | NumpadEnter => 13,
        Escape => 27,
        Space => 32,
        PageUp => 33,
        PageDown => 34,
        End => 35,
        Home => 36,
        Insert => 45,
        Delete => 46,
        Semicolon => 186,
        Equal => 187,
        Comma => 188,
        Minus => 189,
        Period => 190,
        Slash => 191,
        Backquote => 192,
        BracketLeft => 219,
        Backslash => 220,
        BracketRight => 221,
        Quote => 222,
        _ => return None,
    })
}
