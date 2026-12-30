use death_hand_lite_shell::Scene;
use glow::HasContext;
use glutin::{
    config::{ConfigTemplateBuilder, GlConfig},
    context::{ContextApi, ContextAttributesBuilder, PossiblyCurrentContext, Version},
    display::{GetGlDisplay, GlDisplay},
    prelude::*,
    surface::{Surface, WindowSurface},
};
use glutin_winit::{DisplayBuilder, GlWindow};
use raw_window_handle::HasWindowHandle;
use std::{ffi::CString, num::NonZeroU32};
use winit::{
    application::ApplicationHandler,
    dpi::LogicalSize,
    event::{ElementState, WindowEvent},
    event_loop::{ActiveEventLoop, EventLoop},
    keyboard::{KeyCode, PhysicalKey},
    window::{Window, WindowId},
};

pub(super) fn open_surface(
    event_loop: &ActiveEventLoop,
    attributes: winit::window::WindowAttributes,
) -> Result<
    (
        Window,
        PossiblyCurrentContext,
        Surface<WindowSurface>,
        glow::Context,
    ),
    String,
> {
    open_surface_with_depth(event_loop, attributes, 0)
}

pub(super) fn open_surface_with_depth(
    event_loop: &ActiveEventLoop,
    attributes: winit::window::WindowAttributes,
    depth: u8,
) -> Result<(Window, PossiblyCurrentContext, Surface<WindowSurface>, glow::Context), String> {
    let config = ConfigTemplateBuilder::new().with_alpha_size(8).with_depth_size(depth);
    let (window, config) = DisplayBuilder::new()
        .with_window_attributes(Some(attributes))
        .build(event_loop, config, |configs| {
            configs
                .min_by_key(|config| config.num_samples())
                .expect("No OpenGL pixel formats")
        })
        .map_err(|error| error.to_string())?;
    let window = window.ok_or("Could not create a window")?;
    let handle = window
        .window_handle()
        .map_err(|error| error.to_string())?
        .as_raw();
    let attrs = ContextAttributesBuilder::new()
        .with_context_api(ContextApi::OpenGl(Some(Version::new(3, 3))))
        .build(Some(handle));
    let surface_attrs = window
        .build_surface_attributes(Default::default())
        .map_err(|error| error.to_string())?;
    let display = config.display();
    // All objects stay on this thread, and the native window remains live through surface teardown.
    let (context, surface, gl) = unsafe {
        let context = display
            .create_context(&config, &attrs)
            .map_err(|error| error.to_string())?;
        let surface = display
            .create_window_surface(&config, &surface_attrs)
            .map_err(|error| error.to_string())?;
        let context = context
            .make_current(&surface)
            .map_err(|error| error.to_string())?;
        let gl = glow::Context::from_loader_function(|symbol| {
            let symbol = CString::new(symbol).expect("internal GL symbol");
            display.get_proc_address(&symbol).cast()
        });
        (context, surface, gl)
    };
    Ok((window, context, surface, gl))
}

// Use the gameplay pixel format, without loading a map or opening a career.
pub(super) fn gpu_info() -> Result<String, String> {
    #[derive(Default)]
    struct Probe(Option<Result<String, String>>);
    impl ApplicationHandler for Probe {
        fn resumed(&mut self, events: &ActiveEventLoop) {
            let attrs = Window::default_attributes().with_visible(false);
            let depth = if cfg!(feature = "unified") { 24 } else { 0 };
            self.0 = Some(open_surface_with_depth(events, attrs, depth).map(|surface| {
                let (_window, _context, _surface, gl) = surface;
                // The context is current, and remains alive until after the lookup.
                unsafe {
                    format!(
                        "OpenGL vendor: {}\nOpenGL renderer: {}\nOpenGL version: {}",
                        gl.get_parameter_string(glow::VENDOR),
                        gl.get_parameter_string(glow::RENDERER),
                        gl.get_parameter_string(glow::VERSION),
                    )
                }
            }));
            events.exit();
        }

        fn window_event(&mut self, _: &ActiveEventLoop, _: WindowId, _: WindowEvent) {}
    }
    let events = EventLoop::new().map_err(|error| error.to_string())?;
    let mut probe = Probe::default();
    events.run_app(&mut probe).map_err(|error| error.to_string())?;
    probe.0.unwrap_or_else(|| Err("No OpenGL context was created".into()))
}

struct Preview {
    context: PossiblyCurrentContext,
    surface: Surface<WindowSurface>,
    gl: glow::Context,
    program: glow::Program,
    vao: glow::VertexArray,
    buffer: glow::Buffer,
    count: i32,
    window: Window,
}

impl Preview {
    fn open(event_loop: &ActiveEventLoop, scene: &Scene, smoke: bool) -> Result<Self, String> {
        let attributes = Window::default_attributes()
            .with_title("Death Hand Lite | Rust surface inspector")
            .with_inner_size(LogicalSize::new(960.0, 640.0))
            .with_min_inner_size(LogicalSize::new(360.0, 240.0))
            .with_visible(!smoke);
        let (window, context, surface, gl) = open_surface(event_loop, attributes)?;
        let (program, vao, buffer, count) = unsafe { upload(&gl, scene)? };
        Ok(Self {
            window,
            context,
            surface,
            gl,
            program,
            vao,
            buffer,
            count,
        })
    }

    fn draw(&self, verify: bool) -> Result<(), String> {
        let size = self.window.inner_size();
        if size.width == 0 || size.height == 0 {
            return Err("Empty surface".into());
        }
        let gl = &self.gl;
        unsafe {
            gl.viewport(0, 0, size.width as i32, size.height as i32);
            gl.clear_color(0.035, 0.050, 0.057, 1.0);
            gl.clear(glow::COLOR_BUFFER_BIT);
            gl.use_program(Some(self.program));
            gl.bind_vertex_array(Some(self.vao));
            gl.draw_arrays(glow::TRIANGLES, 0, self.count);
            if verify {
                let mut baseline = [0u8; 4];
                let mut center = [0u8; 4];
                gl.read_pixels(
                    0,
                    0,
                    1,
                    1,
                    glow::RGBA,
                    glow::UNSIGNED_BYTE,
                    glow::PixelPackData::Slice(Some(&mut baseline)),
                );
                gl.read_pixels(
                    size.width as i32 / 2,
                    size.height as i32 / 2,
                    1,
                    1,
                    glow::RGBA,
                    glow::UNSIGNED_BYTE,
                    glow::PixelPackData::Slice(Some(&mut center)),
                );
                let error = gl.get_error();
                if error != glow::NO_ERROR || center == baseline {
                    return Err(format!(
                        "OpenGL surface readback was blank or invalid (0x{error:x})"
                    ));
                }
                println!(
                    "Rust OpenGL surface rendered on {} ({})",
                    gl.get_parameter_string(glow::RENDERER),
                    gl.get_parameter_string(glow::VERSION)
                );
            }
        }
        self.surface
            .swap_buffers(&self.context)
            .map_err(|error| error.to_string())
    }
}

impl Drop for Preview {
    fn drop(&mut self) {
        unsafe {
            self.gl.delete_buffer(self.buffer);
            self.gl.delete_vertex_array(self.vao);
            self.gl.delete_program(self.program);
        }
    }
}

// Preview authored cells without inventing wall faces or heights.
fn vertices(scene: &Scene) -> Vec<f32> {
    let mut data = Vec::with_capacity(scene.cells.len() * 30);
    for (index, cell) in scene.cells.iter().enumerate() {
        let x0 = -0.94 + 1.88 * (index % scene.width) as f32 / scene.width as f32;
        let y0 = 0.90 - 1.8 * (index / scene.width) as f32 / scene.height as f32;
        let x1 = x0 + 1.88 / scene.width as f32;
        let y1 = y0 - 1.8 / scene.height as f32;
        let tint = (cell.room % 7) as f32 * 0.023;
        let [r, g, b] = if cell.tile > 0 {
            [0.065, 0.095, 0.11]
        } else if cell.exterior {
            [0.35 + tint, 0.47, 0.32]
        } else {
            [0.19, 0.30 + tint, 0.39]
        };
        for [x, y] in [[x0, y0], [x0, y1], [x1, y1], [x0, y0], [x1, y1], [x1, y0]] {
            data.extend_from_slice(&[x, y, r, g, b]);
        }
    }
    data
}

unsafe fn upload(
    gl: &glow::Context,
    scene: &Scene,
) -> Result<(glow::Program, glow::VertexArray, glow::Buffer, i32), String> {
    let program = unsafe { gl.create_program()? };
    for (kind, source) in [
        (
            glow::VERTEX_SHADER,
            "#version 330\nlayout(location=0) in vec2 pos; layout(location=1) in vec3 tint; out vec3 color; void main(){color=tint;gl_Position=vec4(pos,0.0,1.0);}",
        ),
        (
            glow::FRAGMENT_SHADER,
            "#version 330\nin vec3 color; out vec4 dest; void main(){dest=vec4(color,1.0);}",
        ),
    ] {
        unsafe {
            let shader = gl.create_shader(kind)?;
            gl.shader_source(shader, source);
            gl.compile_shader(shader);
            if !gl.get_shader_compile_status(shader) {
                let error = gl.get_shader_info_log(shader);
                gl.delete_shader(shader);
                gl.delete_program(program);
                return Err(error);
            }
            gl.attach_shader(program, shader);
            gl.delete_shader(shader);
        }
    }
    unsafe {
        gl.link_program(program);
        if !gl.get_program_link_status(program) {
            let error = gl.get_program_info_log(program);
            gl.delete_program(program);
            return Err(error);
        }
        let vao = gl.create_vertex_array()?;
        let buffer = gl.create_buffer()?;
        gl.bind_vertex_array(Some(vao));
        gl.bind_buffer(glow::ARRAY_BUFFER, Some(buffer));
        let data = vertices(scene);
        let bytes = std::slice::from_raw_parts(data.as_ptr().cast::<u8>(), data.len() * 4);
        gl.buffer_data_u8_slice(glow::ARRAY_BUFFER, bytes, glow::STATIC_DRAW);
        gl.enable_vertex_attrib_array(0);
        gl.enable_vertex_attrib_array(1);
        gl.vertex_attrib_pointer_f32(0, 2, glow::FLOAT, false, 20, 0);
        gl.vertex_attrib_pointer_f32(1, 3, glow::FLOAT, false, 20, 8);
        Ok((program, vao, buffer, (data.len() / 5) as i32))
    }
}

struct App {
    scene: Scene,
    screen: Option<Preview>,
    smoke: bool,
    failure: Option<String>,
}

impl App {
    fn fail(&mut self, event_loop: &ActiveEventLoop, error: String) {
        self.failure = Some(error);
        event_loop.exit();
    }
}

impl ApplicationHandler for App {
    fn resumed(&mut self, event_loop: &ActiveEventLoop) {
        if self.screen.is_some() {
            return;
        }
        match Preview::open(event_loop, &self.scene, self.smoke) {
            Ok(screen) => {
                if self.smoke {
                    if let Err(error) = screen.draw(true) {
                        self.fail(event_loop, error);
                    } else {
                        event_loop.exit();
                    }
                } else {
                    screen.window.request_redraw();
                }
                self.screen = Some(screen);
            }
            Err(error) => self.fail(event_loop, error),
        }
    }

    fn window_event(&mut self, event_loop: &ActiveEventLoop, id: WindowId, event: WindowEvent) {
        let Some(screen) = &self.screen else { return };
        if screen.window.id() != id {
            return;
        }
        match event {
            WindowEvent::CloseRequested => event_loop.exit(),
            WindowEvent::KeyboardInput { event, .. }
                if event.state == ElementState::Pressed
                    && event.physical_key == PhysicalKey::Code(KeyCode::Escape) =>
            {
                event_loop.exit()
            }
            WindowEvent::Resized(size) => {
                if let (Some(width), Some(height)) =
                    (NonZeroU32::new(size.width), NonZeroU32::new(size.height))
                {
                    screen.surface.resize(&screen.context, width, height);
                    screen.window.request_redraw();
                }
            }
            WindowEvent::RedrawRequested if !screen.window.is_minimized().unwrap_or(false) => {
                if let Err(error) = screen.draw(false) {
                    self.fail(event_loop, error);
                }
            }
            _ => {}
        }
    }
}

pub fn show(scene: Scene, smoke: bool) -> Result<(), String> {
    let event_loop = EventLoop::new().map_err(|error| error.to_string())?;
    let mut app = App {
        scene,
        screen: None,
        smoke,
        failure: None,
    };
    event_loop
        .run_app(&mut app)
        .map_err(|error| error.to_string())?;
    app.failure.map_or(Ok(()), Err)
}
