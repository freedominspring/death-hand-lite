//! Compare the rendered surface, not just the vertex math. A broken
//! interpolator can still produce a detailed, nonblack image.
use super::*;

pub(super) fn verify(screen: &mut Screen, game: &Match<'_>) -> Result<(), String> {
    let (texture, aw, ah) = screen.renderer.wall_atlas();
    if texture == 0 || aw < 64 || ah < 192 {
        return Err("Missing wall atlas".into());
    }
    let mut atlas = vec![0u8; (aw / 2) * (ah / 2) * 4];
    unsafe {
        gl::BindTexture(gl::TEXTURE_2D, texture);
        gl::GetTexImage(
            gl::TEXTURE_2D,
            1,
            gl::RGBA,
            gl::UNSIGNED_BYTE,
            atlas.as_mut_ptr().cast(),
        );
        if gl::GetError() != gl::NO_ERROR {
            return Err("Wall mip readback failed".into());
        }
    }
    let seats = game.players.len();
    let mut probe = Match::new(game.scene, game.rules, game.mode, seats == 2, 0, 0);
    let size = screen.window.inner_size();
    let (w, h) = (size.width as usize, size.height as usize);
    let vw = w / seats;
    screen.renderer.verify_world_only = true;
    for (n, (forward, angle)) in [(0., 0.), (0.57, 0.13), (1.25, -0.24)]
        .into_iter()
        .enumerate()
    {
        for (seat, p) in probe.players.iter_mut().enumerate() {
            let spawn = &game.players[seat];
            let (s, c) = spawn.yaw.sin_cos();
            p.xy = [spawn.xy[0] + c * forward, spawn.xy[1] + s * forward];
            p.yaw = spawn.yaw + angle;
            p.pitch = 0.;
        }
        let frame = screen.draw(&probe, true)?;
        capture(&frame, size, Some(184 + n as u8))?;
        for (i, p) in probe.players.iter().enumerate() {
            let (s, c) = p.yaw.sin_cos();
            let mut errors = Vec::new();
            for x in (vw / 10..vw * 9 / 10).step_by(4) {
                let side =
                    (2. * (x as f64 + 0.5) / vw as f64 - 1.) * std::f64::consts::FRAC_PI_6.tan();
                let Some(hit) = probe.grid.cast_wall(p.xy, [c - s * side, s + c * side]) else {
                    continue;
                };
                let [a, b] = hit.cell;
                if hit.distance > 18. || hit.offset < 0.06 || hit.offset > 0.94 {
                    continue;
                }
                let tile = if hit.tile == 4 {
                    3
                } else {
                    game.scene.cells[b as usize * game.scene.width + a as usize]
                        .wall
                        .max(0) as usize
                };
                let face = if hit.x_side { 213. / 255. } else { 1. };
                let light = face * (1. - ((hit.distance - 2.) * 6.5).clamp(0., 118.) / 255.);
                for y in (h / 3..h * 2 / 3).step_by(4) {
                    let v = 1. - p.eye() - ((y as f64 + 0.5) / h as f64 - 0.5) * hit.distance;
                    if !(0.08..0.92).contains(&v) {
                        continue;
                    }
                    let u_at = ((tile % 4) as f64 + hit.offset) * (aw / 4) as f64 / 2.;
                    let v_at = ((tile / 4) as f64 + v) * (ah / 12) as f64 / 2.;
                    let src = (v_at as usize * (aw / 2) + u_at as usize) * 4;
                    let pixel = (y * w + i * vw + x) * 4;
                    let error = (0..3)
                        .map(|k| (frame[pixel + k] as f64 - atlas[src + k] as f64 * light).abs())
                        .sum::<f64>()
                        / 3.;
                    errors.push(error);
                }
            }
            errors.sort_unstable_by(f64::total_cmp);
            let count = errors.len();
            if count < 150 {
                return Err("Insufficient wall rays".into());
            }
            let median = errors[count / 2];
            let p75 = errors[count * 3 / 4];
            println!(
                "P{} wall pose {n}: {count} rays, RGB error median {median:.1}, p75 {p75:.1}",
                i + 1
            );
            if median > 10. || p75 > 23. {
                return Err("Wall drift or lighting mismatch".into());
            }
        }
    }
    screen.renderer.verify_world_only = false;
    Ok(())
}
