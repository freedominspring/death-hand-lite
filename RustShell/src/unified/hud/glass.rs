//! Android Overlay.damageGlass geometry, with the same four Windows injury
//! thresholds. Store one deterministic pattern; lower HP reveals more cracks.
use super::{Canvas, RED, WHITE};

const PER_BAND: usize = 4 * 8;

#[derive(Default)]
pub(super) struct Glass {
    size: [f32; 2],
    segments: Vec<[[f32; 2]; 2]>,
}

impl Glass {
    fn resize(&mut self, w: f32, h: f32) {
        if self.size == [w, h] {
            return;
        }
        self.size = [w, h];
        self.segments.clear();
        // Reproduce Random(1763).nextFloat() without perturbing the match RNG.
        let mut state = 1763u64 ^ 0x5deece66d;
        let mut next = || {
            state = state.wrapping_mul(0x5deece66d).wrapping_add(11) & ((1u64 << 48) - 1);
            (state >> 24) as f32 / 16777216.
        };
        for n in 0..16 {
            let vertical = n & 1 == 0;
            let side = if n & 2 == 0 { 1. } else { -1. };
            let mut x = if vertical {
                next() * w
            } else if side > 0. {
                0.
            } else {
                w
            };
            let mut y = if !vertical {
                next() * h
            } else if side > 0. {
                0.
            } else {
                h
            };
            let step = w.min(h) * (0.02 + 0.018 * next());
            for k in 0..6 {
                let from = [x, y];
                let jitter = (next() - 0.5) * step * 1.7;
                x += if vertical { jitter } else { step * side };
                y += if vertical { step * side } else { jitter };
                self.segments.push([from, [x, y]]);
                if k == 2 || k == 4 {
                    self.segments.push([[x, y], [x - 2. * jitter, y + step]]);
                }
            }
        }
    }
}

impl Canvas {
    pub(super) fn glass(&mut self, left: f32, width: f32, hp: i32) {
        if !(1..72).contains(&hp) {
            return;
        }
        self.glass.resize(width, self.h);
        let count = (1 + (71 - hp) as usize / 18) * PER_BAND;
        let alpha = ((72 - hp) as f32 * 145. / 72.).max(28.) / 255.;
        for (color, thickness, opacity) in [
            (RED, (self.h / 260.).max(2.), alpha),
            (WHITE, (self.h / 600.).max(1.), alpha * 0.75),
        ] {
            for &[[x, y], [u, v]] in &self.glass.segments[..count] {
                let [dx, dy] = [u - x, v - y];
                let r = thickness * 0.5 / (dx * dx + dy * dy).sqrt().max(0.001);
                let point = |x: f32, y: f32| {
                    [
                        2. * (left + x.clamp(0., width)) / self.w - 1.,
                        1. - 2. * y.clamp(0., self.h) / self.h,
                        0.,
                        0.5 / 128.,
                        0.5 / 64.,
                        color as f32,
                        opacity,
                    ]
                };
                let a = point(x - dy * r, y + dx * r);
                let b = point(x + dy * r, y - dx * r);
                let c = point(u + dy * r, v - dx * r);
                let d = point(u - dy * r, v + dx * r);
                self.batch.extend([a, b, c, a, c, d]);
            }
        }
    }
}
