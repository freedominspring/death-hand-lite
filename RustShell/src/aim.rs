//! Shared controller-to-camera math. Both platforms submit stick-up as positive.
//! Relative mouse deltas already include mouse gain; never scale them twice.
use crate::arena::{ADS, Input, RELOAD, SWITCH, WHEEL_SELECT};

// Match the original Windows ApplyAnalogCurve on each axis, not on the
// stick's radius. A nearly horizontal pan must not add vertical drift.
pub fn controller_axis(value: f64) -> f64 {
    if !value.is_finite() || value.abs() <= 0.24 {
        return 0.;
    }
    let n = ((value.abs() - 0.24) / 0.76).min(1.);
    value.signum() * n * (0.65 + 0.35 * n)
}

#[derive(Clone, Copy, Default)]
pub struct Aim {
    latched: bool,
    down: bool,
    release: bool,
}

#[derive(Clone, Copy)]
pub struct Look {
    pub stick: [f64; 2],
    pub seconds: f64,
    pub sensitivity: f64,
    pub vertical: f64,
    pub invert: bool,
    pub toggle: bool,
}

impl Aim {
    pub const NEW: Self = Self {
        latched: false,
        down: false,
        release: false,
    };

    pub fn cancel(&mut self) {
        self.latched = false;
        self.release = self.down;
    }

    pub fn update(&mut self, input: &mut Input, config: Look, ads: f64, alive: bool) {
        let rate =
            config.seconds.clamp(0., 0.08) * (1. - 0.32 * ads.clamp(0., 1.)) * config.sensitivity;
        input.look += config.stick[0] * rate * 3.6;
        input.pitch += config.stick[1]
            * rate
            * (460. / 540.)
            * config.vertical
            * if config.invert { -1. } else { 1. };
        let pressed = input.buttons & ADS != 0;
        if !pressed {
            self.release = false;
        }
        if !config.toggle {
            self.latched = false;
        } else if pressed && !self.down && !self.release {
            self.latched = !self.latched;
        }
        self.down = pressed;
        if !alive
            || input.buttons & (SWITCH | WHEEL_SELECT) != 0
            || config.toggle && input.buttons & RELOAD != 0
        {
            self.cancel();
        }
        let aim = if config.toggle { self.latched } else { pressed };
        if aim && !self.release {
            input.buttons |= ADS;
        } else {
            input.buttons &= !ADS;
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn both_sticks_match_legacy_windows_per_axis() {
        for (raw, want) in [
            (0.24, 0.),
            (0.43, 0.184375),
            (0.62, 0.4125),
            (0.81, 0.684375),
            (1., 1.),
            (1.1, 1.),
        ] {
            assert!((controller_axis(raw) - want).abs() < 1e-12);
            assert!((controller_axis(-raw) + want).abs() < 1e-12);
        }
        assert_eq!(controller_axis(f64::NAN), 0.);
        assert_eq!(controller_axis(f64::NEG_INFINITY), 0.);
    }
    const PAD: Look = Look {
        stick: [1., 1.],
        seconds: 1. / 60.,
        sensitivity: 1.,
        vertical: 1.,
        invert: false,
        toggle: true,
    };
    #[test]
    fn positive_stick_means_up_in_both_hosts() {
        let mut v = Input::default();
        Aim::NEW.clone().update(&mut v, PAD, 0., true);
        assert!((v.look - 0.06).abs() < 1e-7 && v.pitch > 0.);
        let mut ads = Input::default();
        Aim::NEW.clone().update(
            &mut ads,
            Look {
                invert: true,
                vertical: 1.5,
                ..PAD
            },
            1.,
            true,
        );
        assert!((ads.look / v.look - 0.68).abs() < 1e-6);
        assert!((ads.pitch / v.pitch + 1.02).abs() < 1e-6);
    }
    #[test]
    fn cancel_is_local_and_held_trigger_must_rearm() {
        let mut players = [Aim::NEW; 2];
        for toggle in [false, true] {
            players.fill(Aim::NEW);
            let press = |aim: &mut Aim, bits| {
                let mut v = Input {
                    buttons: bits,
                    ..Default::default()
                };
                aim.update(&mut v, Look { toggle, ..PAD }, 0., true);
                v.buttons & ADS != 0
            };
            assert!(press(&mut players[0], ADS) && press(&mut players[1], ADS));
            players[1].cancel();
            assert!(!press(&mut players[1], ADS));
            assert!(press(&mut players[0], ADS));
            assert!(!press(&mut players[1], 0));
            assert!(press(&mut players[1], ADS));
            assert_eq!(press(&mut players[1], 0), toggle);
            assert!(!press(&mut players[1], WHEEL_SELECT));
        }
    }
}
