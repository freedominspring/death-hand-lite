//! Windows-only world downsampling. One color/depth target is reused across
//! frames and seats. Each blit samples just one seat, even with linear filtering.
use super::{Match, Renderer, gl};

#[derive(Default)]
pub(super) struct Target {
    pub presentation: (u32, bool),
    size: [i32; 2],
    fbo: u32,
    color: u32,
    depth: u32,
    disabled: bool,
}

fn extent(w: i32, h: i32, seats: i32, percent: u32) -> [i32; 2] {
    let scaled = |n: i32, divisor: i32| {
        ((n as f64 * percent as f64 / (100. * divisor as f64)).round_ties_even() as i32).max(1)
    };
    [scaled(w, seats), scaled(h, 1)]
}

impl Target {
    fn bind(&mut self, size: [i32; 2]) -> bool {
        unsafe {
            if self.fbo == 0 {
                let mut samples = 0;
                gl::GetIntegerv(gl::SAMPLES, &mut samples);
                // A single-sample blit can't scale into a multisampled default buffer.
                if samples != 0 {
                    return false;
                }
                gl::GenFramebuffers(1, &mut self.fbo);
                gl::GenRenderbuffers(1, &mut self.color);
                gl::GenRenderbuffers(1, &mut self.depth);
            }
            gl::BindFramebuffer(gl::FRAMEBUFFER, self.fbo);
            if self.size != size {
                for (id, kind, slot) in [
                    (self.color, gl::RGBA8, gl::COLOR_ATTACHMENT0),
                    (self.depth, gl::DEPTH_COMPONENT24, gl::DEPTH_ATTACHMENT),
                ] {
                    gl::BindRenderbuffer(gl::RENDERBUFFER, id);
                    gl::RenderbufferStorage(gl::RENDERBUFFER, kind, size[0], size[1]);
                    gl::FramebufferRenderbuffer(gl::FRAMEBUFFER, slot, gl::RENDERBUFFER, id);
                }
                gl::BindRenderbuffer(gl::RENDERBUFFER, 0);
                if gl::GetError() != gl::NO_ERROR
                    || gl::CheckFramebufferStatus(gl::FRAMEBUFFER) != gl::FRAMEBUFFER_COMPLETE
                {
                    gl::BindFramebuffer(gl::FRAMEBUFFER, 0);
                    return false;
                }
                self.size = size;
            }
        }
        true
    }

    fn present(&self, x: i32, right: i32, height: i32) {
        unsafe {
            gl::BindFramebuffer(gl::DRAW_FRAMEBUFFER, 0);
            gl::BlitFramebuffer(
                0,
                0,
                self.size[0],
                self.size[1],
                x,
                0,
                right,
                height,
                gl::COLOR_BUFFER_BIT,
                if self.presentation.1 {
                    gl::LINEAR
                } else {
                    gl::NEAREST
                },
            );
            gl::BindFramebuffer(gl::READ_FRAMEBUFFER, 0);
        }
    }

    // Report what was actually drawn, including the native fallback.
    pub fn draw(&mut self, world: &mut Renderer, game: &Match, w: i32, h: i32) -> [i32; 2] {
        let seats = game.players.len() as i32;
        let scale = self.presentation.0;
        if !self.disabled && (1..100).contains(&scale) {
            let size = extent(w, h, seats, scale);
            if self.bind(size) {
                for i in 0..seats {
                    unsafe {
                        if i != 0 {
                            gl::BindFramebuffer(gl::FRAMEBUFFER, self.fbo);
                        }
                        world.draw_single_view(game, i as usize, size[0], size[1]);
                    }
                    self.present(w * i / seats, w * (i + 1) / seats, h);
                }
                return size;
            }
            eprintln!("Render target unavailable; returning to native resolution.");
            self.disabled = true;
        }
        unsafe {
            world.draw(game, w, h);
        }
        [w / seats, h]
    }

    pub fn verify(&mut self, w: i32, h: i32) -> Result<(), String> {
        for scale in [50, 67, 75, 90] {
            for linear in [false, true] {
                self.presentation = (scale, linear);
                let size = extent(w, h, 2, scale);
                for i in 0..2 {
                    if !self.bind(size) {
                        return Err("Cannot create test render target".into());
                    }
                    unsafe {
                        gl::ClearColor((1 - i) as f32, 0., i as f32, 1.);
                        gl::Clear(gl::COLOR_BUFFER_BIT);
                    }
                    self.present(i * w / 2, (i + 1) * w / 2, h);
                }
                let mut pixels = [0u8; 8];
                unsafe {
                    gl::ReadPixels(
                        w / 2 - 1,
                        h / 2,
                        2,
                        1,
                        gl::RGBA,
                        gl::UNSIGNED_BYTE,
                        pixels.as_mut_ptr().cast(),
                    );
                    if gl::GetError() != gl::NO_ERROR || pixels != [255, 0, 0, 255, 0, 0, 255, 255]
                    {
                        return Err(format!(
                            "Split render scale {scale} linear={linear} crossed boundary: {pixels:?}"
                        ));
                    }
                }
            }
        }
        println!("Isolated viewports at four scales with both filters");
        Ok(())
    }
}

impl Drop for Target {
    fn drop(&mut self) {
        if self.fbo != 0 {
            unsafe {
                gl::DeleteFramebuffers(1, &self.fbo);
                gl::DeleteRenderbuffers(1, &self.color);
                gl::DeleteRenderbuffers(1, &self.depth);
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn same_target_serves_odd_width_split_and_minimized_sizes() {
        assert_eq!(extent(961, 564, 2, 90), [432, 508]);
        assert_eq!(extent(960, 564, 1, 50), [480, 282]);
        assert_eq!(extent(1, 1, 2, 50), [1, 1]);
    }
}
