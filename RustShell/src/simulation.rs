//! Fixed-step input bridge. Both hosts submit analog levels and relative look
//! deltas; a press between ticks survives until the first tick, not the whole frame.
use crate::aim::{Aim, Look};
use crate::arena::{Input, Match};

const STEP: f64 = 1. / 60.;
const SLOTS: usize = 2;
const IDLE: Input = Input {
    forward: 0.,
    strafe: 0.,
    look: 0.,
    pitch: 0.,
    buttons: 0,
};

pub struct Simulation {
    aim: [Aim; SLOTS],
    held: [Input; SLOTS],
    pending: [u32; SLOTS],
    elapsed: f64,
    #[cfg(windows)]
    previous: [Option<[f64; 2]>; SLOTS],
}

impl Default for Simulation {
    fn default() -> Self {
        Self::new()
    }
}

fn unit(value: f64) -> f64 {
    if value.is_finite() {
        value.clamp(-1., 1.)
    } else {
        0.
    }
}

impl Simulation {
    pub const fn new() -> Self {
        Self {
            aim: [Aim::NEW; SLOTS],
            held: [IDLE; SLOTS],
            pending: [0; SLOTS],
            elapsed: 0.,
            #[cfg(windows)]
            previous: [None; SLOTS],
        }
    }

    pub fn reset_input(&mut self, game: &mut Match<'_>) {
        // Android may suspend its GL thread without ever drawing a paused frame.
        game.cancel_wall_holds();
        *self = Self::new();
    }

    pub fn player_input(&mut self, game: &Match<'_>, seat: usize, mut event: Input, config: Look) {
        let (Some(p), Some(aim)) = (game.players.get(seat), self.aim.get_mut(seat)) else {
            return;
        };
        aim.update(&mut event, config, p.ads, p.hp > 0.);
        self.input(seat, event);
    }

    pub fn input(&mut self, seat: usize, event: Input) {
        let Some(current) = self.held.get_mut(seat) else {
            return;
        };
        self.pending[seat] |= event.buttons;
        current.buttons = event.buttons;
        current.forward = unit(event.forward);
        current.strafe = unit(event.strafe);
        current.look += unit(event.look);
        current.pitch += unit(event.pitch);
    }

    #[cfg(windows)]
    pub fn disconnect_solo_pad(&mut self, game: &mut Match<'_>) {
        // A pending X from a frame shorter than one tick is not a tap.
        self.pending[0] &= !crate::arena::SMART_USE;
        self.held[0].buttons &= !crate::arena::SMART_USE;
        game.cancel_pad_hold();
    }

    pub fn advance(&mut self, game: &mut Match<'_>, dt: f64, paused: bool) -> u32 {
        if paused {
            game.cancel_wall_holds();
        }
        let mut sprints = 0;
        #[cfg(windows)]
        let mut previous = if paused { [None; SLOTS] } else { self.previous };
        self.ticks(dt, paused, |inputs| {
            #[cfg(windows)]
            for (seat, p) in game.players.iter().enumerate() {
                previous[seat] = (p.hp > 0. && !p.third_person).then_some(p.xy);
            }
            game.step(inputs, STEP);
            for (seat, player) in game.players.iter().enumerate() {
                if player.sprinting {
                    sprints |= 1 << seat;
                }
            }
        });
        #[cfg(windows)]
        { self.previous = previous; }
        for (seat, aim) in self.aim.iter_mut().enumerate() {
            if sprints & (1 << seat) != 0 {
                aim.cancel();
                self.held[seat].buttons &= !crate::arena::ADS;
            }
        }
        sprints
    }

    // Interpolate only the display origin between the last two resolved
    // movement ticks. Never predict through walls or delay aim and fire.
    #[cfg(windows)]
    pub fn view_origins(&self, game: &Match<'_>) -> [Option<[f64; 2]>; SLOTS] {
        std::array::from_fn(|seat| {
            let p = game.players.get(seat)?;
            let from = self.previous[seat]?;
            if p.hp <= 0. || p.third_person || p.fire_flash > 0. || p.ads > 0.
                || game.camera_xy(p) != p.xy || game.finished
            { return None; }
            let xy = between(from, p.xy, self.elapsed / STEP)?;
            (!game.grid.blocks_radius(xy, 0.12)).then_some(xy)
        })
    }

    fn ticks(&mut self, dt: f64, paused: bool, mut step: impl FnMut(&[Input; SLOTS])) {
        if paused {
            *self = Self::new();
            return;
        }
        if !dt.is_finite() || dt <= 0. {
            return;
        }
        self.elapsed += dt.min(0.08);
        let count = (self.elapsed / STEP).floor() as usize;
        if count == 0 {
            return;
        }
        self.elapsed -= count as f64 * STEP;
        let mut inputs = self.held;
        for (i, sample) in inputs.iter_mut().enumerate() {
            sample.look /= count as f64;
            sample.pitch /= count as f64;
            sample.buttons |= self.pending[i];
            self.held[i].look = 0.;
            self.held[i].pitch = 0.;
        }
        self.pending = [0; SLOTS];
        for _ in 0..count {
            step(&inputs);
            for (item, held) in inputs.iter_mut().zip(&self.held) {
                item.buttons = held.buttons;
            }
        }
    }
}

#[cfg(windows)]
fn between(from: [f64;2], to: [f64;2], t: f64) -> Option<[f64;2]> {
    let distance = (from[0]-to[0]).hypot(from[1]-to[1]);
    (distance > 0. && distance <= 0.15).then(|| {
        std::array::from_fn(|i| from[i] + (to[i]-from[i])*t.clamp(0.,1.))
    })
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::arena::{FIRE, USE};

    #[cfg(windows)]
    #[test]
    fn smooth_camera_at_fractional_refresh_does_not_blend_respawns() {
        for hz in [60., 90., 120., 144., 165.] {
            let mut sim = Simulation::new();
            let mut x = 0.;
            for frame in 1..200 {
                sim.ticks(1./hz, false, |_| x+=0.05);
                if x>0. {
                    let pos=between([x-0.05,2.], [x,2.],sim.elapsed/STEP).unwrap();
                    assert!((pos[0] - (frame as f64/hz-STEP)*3.).abs() < 1e-9);
                }
            }
        }
        assert_eq!(between([1.,2.],[3.,2.],0.25),None);
    }

    #[test]
    fn tap_only_fires_for_one_tick_and_keeps_held_peer_separate() {
        let mut sim = Simulation::new();
        sim.input(
            0,
            Input {
                buttons: FIRE,
                ..IDLE
            },
        );
        sim.ticks(STEP * 0.25, false, |_| panic!("early tick"));
        sim.input(0, IDLE);
        sim.input(
            1,
            Input {
                buttons: USE,
                look: 0.6,
                ..IDLE
            },
        );
        let mut seen = vec![];
        sim.ticks(3. * STEP, false, |v| {
            assert_eq!(v[1].buttons, USE);
            assert!((v[1].look - 0.2).abs() < 1e-9);
            seen.push(v[0].buttons);
        });
        assert_eq!(seen, [FIRE, 0, 0]);
        sim.ticks(STEP, false, |v| assert_eq!(v[1].look, 0.));
    }

    #[test]
    fn pause_and_invalid_clock_do_not_leave_stale_actions_or_freeze() {
        let mut sim = Simulation::new();
        sim.input(
            1,
            Input {
                forward: 1.,
                buttons: FIRE,
                ..IDLE
            },
        );
        sim.ticks(1., true, |_| panic!("paused tick"));
        sim.ticks(f64::NAN, false, |_| panic!("invalid tick"));
        sim.input(
            0,
            Input {
                forward: 4.,
                pitch: f64::INFINITY,
                ..IDLE
            },
        );
        let mut count = 0;
        sim.ticks(5., false, |v| {
            assert_eq!((v[1].buttons, v[1].forward), (0, 0.));
            assert_eq!((v[0].forward, v[0].pitch), (1., 0.));
            count += 1;
        });
        assert_eq!(count, 4);
    }
}
