//! Per-shooter hit feedback. Coordinates are relative to the aim point.
pub const WHITE: u32 = 0xffffffff;
pub const RED: u32 = 0xffff4838;
pub const GOLD: u32 = 0xffffde48;
pub const HIGHLIGHT: u32 = 0xfffff88c;
const OUTLINE: u32 = 0xb0201712;

/// Use the *rendered* camera. A short boom can collapse to first person
/// next to cover, even though the player still prefers shoulder view.
pub fn reticle_alpha(shoulder: bool, ads: f64) -> u8 {
    let alpha = if shoulder {
        0.78
    } else {
        (1. - ads * 1.55).clamp(0., 1.)
    };
    if alpha > 0.03 {
        (alpha * 240.) as u8
    } else {
        0
    }
}

pub struct Stroke {
    pub start: [i32; 2],
    pub end: [i32; 2],
    pub width: i32,
    pub color: u32,
}

pub fn strokes(kind: i32, mut emit: impl FnMut(Stroke)) {
    let (radius, thickness, body) = match kind {
        1 => (16, 3, WHITE),
        2 => (23, 4, RED),
        3 => (20, 4, GOLD),
        4 => (27, 5, RED),
        _ => return,
    };
    // Finish the entire underlay before drawing any of the colored strokes.
    for (width, color) in [(thickness + 3, OUTLINE), (thickness, body)] {
        for dx in [-1, 1] {
            for dy in [-1, 1] {
                emit(Stroke {
                    start: [dx * 5, dy * 5],
                    end: [dx * radius, dy * radius],
                    width,
                    color,
                });
            }
        }
        if kind >= 3 {
            let tick = if color == RED { HIGHLIGHT } else { color };
            for [dx, dy] in [[-1, 0], [0, -1], [1, 0], [0, 1]] {
                emit(Stroke {
                    start: [dx * (radius + 2), dy * (radius + 2)],
                    end: [dx * (radius + 7), dy * (radius + 7)],
                    width,
                    color: tick,
                });
            }
        }
    }
}

// Android caches one table for all viewports. Five absolute offsets delimit
// four lists of [ARGB, thickness, start x/y, end x/y] in canvas units.
#[cfg(any(test, target_os = "android"))]
pub fn packed() -> Vec<i32> {
    let mut words = Vec::with_capacity(5 + 48 * 6);
    words.resize(5, 0);
    for kind in 1..=4 {
        words[kind - 1] = words.len() as i32;
        strokes(kind as i32, |s| {
            let [x, y] = s.start;
            let [u, v] = s.end;
            words.extend([s.color as i32, s.width, x, y, u, v]);
        });
    }
    words[4] = words.len() as i32;
    words
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn reticle_fades_to_the_gun_sight_only_in_first_person() {
        assert_eq!(reticle_alpha(false, 0.), 240);
        assert!((53..=54).contains(&reticle_alpha(false, 0.5)));
        assert_eq!(reticle_alpha(false, 0.63), 0);
        assert_eq!(reticle_alpha(false, 1.), 0);
        assert_eq!(reticle_alpha(true, 0.), 187);
        assert_eq!(reticle_alpha(true, 1.), 187);
    }

    #[test]
    fn android_stroke_table_preserves_each_feedback_shape() {
        let words = packed();
        assert_eq!(&words[..5], &[5, 53, 101, 197, 293]);
        assert_eq!(words.len(), 293);
        for (kind, r, width, color) in [
            (1, 16, 3, WHITE),
            (2, 23, 4, RED),
            (3, 20, 4, GOLD),
            (4, 27, 5, RED),
        ] {
            let runs = &words[words[kind - 1] as usize..words[kind] as usize];
            let (outline, body) = runs.split_at(runs.len() / 2);
            for (a, b) in outline.chunks_exact(6).zip(body.chunks_exact(6)) {
                assert_eq!(a[0] as u32, OUTLINE);
                assert_eq!(a[1], width + 3);
                assert_eq!(&a[2..], &b[2..]);
                assert_eq!(b[1], width);
            }
            assert_eq!(&body[..6], &[color as i32, width, -5, -5, -r, -r]);
            if kind >= 3 {
                let tick = if kind == 3 { GOLD } else { HIGHLIGHT };
                assert_eq!(&body[42..], &[tick as i32, width, 0, r + 2, 0, r + 7]);
            }
        }
        for kind in [-1, 0, 5] {
            strokes(kind, |_| panic!("unexpected hit marker for {kind}"));
        }
    }
}
