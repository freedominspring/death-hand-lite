//! Render the shared hit feedback from this seat's match_report snapshot.
use super::{CYAN, Canvas, GOLD, INK, RED, WHITE, match_report};
use crate::hit_marker;
use std::sync::OnceLock;

fn ring() -> &'static [[f32; 2]; 41] {
    static CIRCLE: OnceLock<[[f32; 2]; 41]> = OnceLock::new();
    CIRCLE.get_or_init(|| {
        std::array::from_fn(|i| {
            let (s, c) = (std::f32::consts::TAU * (i % 40) as f32 / 40.).sin_cos();
            [s, c]
        })
    })
}

impl Canvas {
    fn solid_quad(&mut self, corners: [[f32; 2]; 4], color: i32, alpha: f32) {
        let [a, b, c, d] = corners.map(|[x, y]| {
            [
                2. * x / self.w - 1.,
                1. - 2. * y / self.h,
                0.,
                0.5 / 128.,
                0.5 / 64.,
                color as f32,
                alpha,
            ]
        });
        self.batch.extend([a, b, c, a, c, d]);
    }

    fn arms(
        &mut self,
        [x, y]: [f32; 2],
        span: [f32; 2],
        width: f32,
        color: i32,
        alpha: f32,
        top: bool,
    ) {
        let [start, end] = span;
        for dir in [-1., 1.] {
            let offset = if dir < 0. { -end } else { start };
            self.rect(
                x + offset,
                y - width * 0.5,
                end - start,
                width,
                color,
                alpha,
            );
            if dir > 0. || top {
                self.rect(
                    x - width * 0.5,
                    y + offset,
                    width,
                    end - start,
                    color,
                    alpha,
                );
            }
        }
    }

    fn hit_marker(&mut self, [x, y]: [f32; 2], unit: f32, kind: i32) {
        hit_marker::strokes(kind, |s| {
            let color = match s.color {
                hit_marker::WHITE => WHITE,
                hit_marker::RED => RED,
                hit_marker::GOLD | hit_marker::HIGHLIGHT => GOLD,
                _ => INK,
            };
            // All strokes are axial or at 45 degrees. Extrude perpendicular
            // to the stroke by half its width, with flat ends like Canvas.
            let [dx, dy] = s.end.map(i32::signum);
            let mut pad = 0.5 * s.width as f32;
            if dx != 0 && dy != 0 {
                pad *= std::f32::consts::FRAC_1_SQRT_2;
            }
            let vertex = |[u, v]: [i32; 2], d: f32| {
                [
                    x + (u as f32 - dy as f32 * d) * unit,
                    y + (v as f32 + dx as f32 * d) * unit,
                ]
            };
            self.solid_quad(
                [
                    vertex(s.start, pad),
                    vertex(s.start, -pad),
                    vertex(s.end, -pad),
                    vertex(s.end, pad),
                ],
                color,
                (s.color >> 24) as f32 / 255.,
            );
        });
    }

    pub(super) fn reticle(
        &mut self,
        center: [f32; 2],
        w: f32,
        s: &[i32; match_report::STATUS_LEN],
        reticle_alpha: u8,
    ) {
        if s[0] <= 0 {
            return;
        }
        let [x, y] = center;
        let side = self.h.min(w);
        if reticle_alpha != 0 {
            let alpha = f32::from(reticle_alpha) / 255.;
            let u = (side / 540.).clamp(0.65, 1.6);
            let gap = s[31] as f32 * 0.01 * u;
            if s[30] == 2 {
                // Solid annulus, rather than isolated dots when spread grows.
                let point = |[a, b]: [f32; 2], r: f32| [x + a * r, y + b * r];
                let (inner, outer) = (gap + 5. * u, gap + 7. * u);
                for pair in ring().windows(2) {
                    self.solid_quad(
                        [
                            point(pair[0], inner),
                            point(pair[0], outer),
                            point(pair[1], outer),
                            point(pair[1], inner),
                        ],
                        CYAN,
                        alpha,
                    );
                }
                self.arms(center, [outer, outer + 3. * u], 2. * u, CYAN, alpha, true);
            } else {
                self.arms(
                    center,
                    [gap, gap + 6. * u],
                    2. * u,
                    WHITE,
                    alpha,
                    s[30] != 1,
                );
            }
        }
        let marker = (side / 480.).max(0.55);
        self.hit_marker(center, marker, s[13]);
        if s[34] > 0 && s[33] > 0 {
            let u = (self.h / 540.).min(w / 442.);
            let remaining = (s[34] as f32 / 850.).min(1.);
            let label = format!("+{} XP", s[33]);
            let origin = x + 38. * marker;
            let size = (2. * u).min((x + 0.48 * w - origin) / (label.len() * 6) as f32);
            if size > 0. {
                let start = self.batch.len();
                self.text(
                    origin,
                    y - (12. + 15. * (1. - remaining)) * u,
                    size,
                    &label,
                    GOLD,
                );
                for vertex in &mut self.batch[start..] {
                    vertex[6] = (remaining * 3.).min(1.);
                }
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn reticle_uses_seat_specific_hit_kind_and_leaves_the_center_clear() {
        let mut canvas = Canvas::with_font(0);
        let mut s = [0; match_report::STATUS_LEN];
        s[0] = 100;
        s[16] = 1;
        for (w, h) in [(800, 450), (1281, 721), (2560, 1080)] {
            let width = w as f32 / 2.;
            for seat in 0..2 {
                let center = [width * (seat as f32 + 0.5), h as f32 * 0.5];
                for (kind, color, tips) in [
                    (1, WHITE, false),
                    (2, RED, false),
                    (3, GOLD, true),
                    (4, RED, true),
                ] {
                    canvas.begin(w, h);
                    s[13] = kind;
                    canvas.reticle(center, width, &s, 0);
                    let marked = &canvas.batch;
                    assert_eq!(marked.len(), if tips { 96 } else { 48 });
                    let mid = marked.len() / 2;
                    assert!(
                        marked[..mid]
                            .iter()
                            .all(|v| v[5] == INK as f32 && v[6] < 1.)
                    );
                    assert!(marked[mid..mid + 24].iter().all(|v| v[5] == color as f32));
                    assert!(marked[mid + 24..].iter().all(|v| v[5] == GOLD as f32));
                    assert!(marked.iter().all(|v| {
                        let x = (v[0] + 1.) * width;
                        let y = (1. - v[1]) * center[1];
                        (x - center[0]).abs() < width * 0.5
                            && (x - center[0]).hypot(y - center[1]) > 4.
                    }));
                }
            }
        }
        canvas.begin(960, 540);
        s[0] = 0;
        s[34] = 850;
        canvas.reticle([240., 270.], 480., &s, 240);
        assert!(canvas.batch.is_empty());
    }

    #[test]
    fn reticle_respects_weapon_and_ads() {
        let mut canvas = Canvas::with_font(0);
        let mut s = [0; match_report::STATUS_LEN];
        s[0] = 100;
        s[31] = 2400;
        for (kind, bars) in [(0, 4), (1, 3), (2, 44)] {
            canvas.begin(960, 540);
            s[30] = kind;
            canvas.reticle([480., 270.], 960., &s, 240);
            assert_eq!(canvas.batch.len(), bars * 6);
            if kind == 2 {
                assert!(canvas.batch.iter().all(|v| v[5] == CYAN as f32));
                for pair in canvas.batch[..240]
                    .chunks_exact(6)
                    .collect::<Vec<_>>()
                    .windows(2)
                {
                    assert_eq!(pair[0][2], pair[1][1]);
                    assert_eq!(pair[0][5], pair[1][0]);
                }
            }
        }
        canvas.begin(960, 540);
        s[16] = 1;
        canvas.reticle([480., 270.], 960., &s, 0);
        assert!(canvas.batch.is_empty());
        canvas.reticle([480., 270.], 960., &s, 187);
        assert_eq!(canvas.batch.len(), 44 * 6);
        assert!(canvas.batch.iter().all(|v| v[6] == 187. / 255.));
        canvas.begin(960, 540);
        s[15] = 1;
        s[16] = 0;
        s[30] = 1;
        canvas.reticle([480., 270.], 960., &s, 240);
        assert_eq!(canvas.batch.len(), 18);
    }

    #[test]
    fn reticle_gain_fades_inside_the_shooters_view_without_dimming_the_hit() {
        let mut canvas = Canvas::with_font(0);
        let mut status = [0; match_report::STATUS_LEN];
        status[0] = 100;
        status[13] = 2;
        status[33] = 99999;
        let mut previous = -1.;
        for ms in [850, 90, 0] {
            canvas.begin(640, 360);
            status[34] = ms;
            canvas.reticle([160., 180.], 320., &status, 0);
            assert!(canvas.batch[24..48].iter().all(|v| v[6] == 1.));
            let label = &canvas.batch[48..];
            if ms == 0 {
                assert!(label.is_empty());
                continue;
            }
            assert!(label[0][1] > previous);
            previous = label[0][1];
            assert!(
                label
                    .iter()
                    .all(|v| v[0] < 0. && v[5] == GOLD as f32 && ((ms == 850) == (v[6] == 1.)))
            );
        }
    }
}
