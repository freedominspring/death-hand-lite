//! Hidden Windows fixture. Compare the production billboard draw with a CPU
//! sample of just one cell of the actual resident sheet, independently per seat.
use super::{Renderer, gl};

impl Renderer {
    pub(crate) fn verify_actors(
        &mut self,
        w: i32,
        h: i32,
        mut capture: impl FnMut(u8, &[u8]) -> Result<(), String>,
    ) -> Result<(), String> {
        if w < 640 || h < 320 || w % 2 != 0 {
            return Err("Unexpected split fixture size".into());
        }
        let width = w / 2;
        if self.operator_strip(2, 0, Some(3)) != 403 || self.operator_strip(2, 0, Some(4)) != 316 {
            return Err("Bot melee or same-avatar fallback not available".into());
        }
        self.peer_view = (
            [0.; 2],
            std::f64::consts::FRAC_PI_2,
            width as f64 / h as f64,
        );
        let mut sheet = vec![0u8; 2048 * 320 * 4];
        let mut frame = vec![0u8; (w * h * 4) as usize];
        // The fallback must be exactly the first standing operator, not a
        // section of a contact sheet. The export trims at alpha > 35.
        let fallback = self.textures[130];
        if fallback.id == 0 || (fallback.w, fallback.h) != (130, 275) {
            return Err(format!("Wrong fallback: {}x{}", fallback.w, fallback.h));
        }
        let mut pixels = vec![0u8; 130 * 275 * 4];
        let distances = [1.437, 3.791];
        unsafe {
            gl::BindFramebuffer(gl::FRAMEBUFFER, 0);
            gl::UseProgram(self.program);
            gl::Uniform1i(self.screen, 0);
            gl::Uniform4f(self.camera, 0., 0., 1., 0.);
            gl::Uniform2f(self.optic, 1., 0.);
            gl::Uniform1f(self.eye, 0.39375);
            gl::Uniform1f(self.magnification, 1.);
            gl::Uniform1f(self.muzzle_light, 0.);
            gl::ActiveTexture(gl::TEXTURE0);
            gl::BindTexture(gl::TEXTURE_2D, fallback.id);
            gl::GetTexImage(
                gl::TEXTURE_2D,
                0,
                gl::RGBA,
                gl::UNSIGNED_BYTE,
                pixels.as_mut_ptr().cast(),
            );
            gl::Disable(gl::DEPTH_TEST);
            gl::Disable(gl::BLEND);
            gl::Disable(gl::SCISSOR_TEST);
            gl::ClearColor(0., 1., 1., 1.);
        }
        // Both equipped humans and a bot-only avatar; idle, reload, melee and throw.
        for (dir, slot) in [300, 308, 316, 386, 402, 403, 395, 396]
            .into_iter()
            .enumerate()
        {
            let tex = self.textures[slot];
            if tex.id == 0 || (tex.w, tex.h) != (2048, 320) {
                return Err(format!("Missing actor strip in slot {slot}"));
            }
            unsafe {
                gl::BindTexture(gl::TEXTURE_2D, tex.id);
                gl::GetTexImage(
                    gl::TEXTURE_2D,
                    0,
                    gl::RGBA,
                    gl::UNSIGNED_BYTE,
                    sheet.as_mut_ptr().cast(),
                );
                gl::Clear(gl::COLOR_BUFFER_BIT);
                for (seat, distance) in distances.into_iter().enumerate() {
                    gl::Viewport(seat as i32 * width, 0, width, h);
                    self.actor_frame([distance, 0.], 0., 0.96, slot, 1., Some(dir), 0., 1., 0.);
                }
                gl::ReadPixels(
                    0,
                    0,
                    w,
                    h,
                    gl::RGBA,
                    gl::UNSIGNED_BYTE,
                    frame.as_mut_ptr().cast(),
                );
                let error = gl::GetError();
                if error != gl::NO_ERROR {
                    return Err(format!("Actor probe GL error {error:x}"));
                }
            }
            capture(160 + dir as u8, &frame)?;
            if slot == 300 {
                for y in 0..275 {
                    let src = ((y + 25) * 2048 + 63) * 4;
                    let row = &sheet[src..src + 130 * 4];
                    if row != &pixels[y * 520..(y + 1) * 520] {
                        return Err(format!("Operator fallback differs at row {y}"));
                    }
                }
                println!("Fallback matches one full frame: 130x275 RGBA");
            }
            for (seat, distance) in distances.into_iter().enumerate() {
                let height = 0.9 * h as f64 / distance;
                let light = (1.07 - distance / 43.).min(1.);
                let mut visible = 0;
                let mut errors = 0;
                for y in 0..h {
                    let v = 0.5 - (y as f64 + 0.5 - h as f64 / 2.) / height;
                    for x in 0..width {
                        let u = 0.5 + (x as f64 + 0.5 - width as f64 / 2.) / (height * 0.8);
                        let offset = 4 * ((y * w + x) as usize + seat * width as usize);
                        let pixel = &frame[offset..offset + 3];
                        let mut expected = [0, 255, 255];
                        if (0. ..1.).contains(&u) && (0. ..1.).contains(&v) {
                            let sx = dir * 256 + (0.5 + 255. * u) as usize;
                            let sy = (320. * v) as usize;
                            let src = 4 * (sy * 2048 + sx);
                            if sheet[src + 3] >= 51 {
                                visible += 1;
                                for k in 0..3 {
                                    expected[k] = (sheet[src + k] as f64 * light).round() as u8;
                                }
                            }
                        }
                        if pixel.iter().zip(expected).any(|(&a, b)| a.abs_diff(b) > 2) {
                            errors += 1;
                        }
                    }
                }
                println!(
                    "Actor slot {slot} dir {dir} P{} at {distance}: {visible} pixels, {errors} differences",
                    seat + 1
                );
                // Allow rare floating point ties on texel boundaries, not extra silhouettes.
                if visible < 200 || errors > 8 + visible / 200 {
                    return Err(format!(
                        "Wrong sprite in slot {slot} dir {dir}, seat {seat}"
                    ));
                }
            }
        }
        println!("Actor cells verified: 16");
        Ok(())
    }
}
