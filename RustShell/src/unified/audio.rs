//! Windows media decoder. Keep file opens, playback and channel recycling off
//! the simulation thread. Discard old cues instead of replaying a stalled burst.
use death_hand_lite_shell::{
    arena::Match,
    match_report,
    soundscape::{Cue, Soundscape},
};
use std::{
    collections::HashMap,
    path::{Path, PathBuf},
    sync::Arc,
    thread,
    time::Instant,
};
mod playback;
use playback::Inbox;

#[link(name = "winmm")]
unsafe extern "system" {
    fn mciSendStringW(cmd: *const u16, out: *mut u16, len: u32, window: isize) -> u32;
}
fn send(cmd: &str) -> u32 {
    let wide: Vec<_> = cmd.encode_utf16().chain([0]).collect();
    unsafe { mciSendStringW(wide.as_ptr(), std::ptr::null_mut(), 0, 0) }
}
type Bank = HashMap<String, Vec<PathBuf>>;
fn index(root: &Path) -> Bank {
    let mut bank = Bank::new();
    for folder in ["sound", "sound/_generated"] {
        let Ok(entries) = std::fs::read_dir(root.join(folder)) else {
            continue;
        };
        for entry in entries.flatten() {
            let path = entry.path();
            if !matches!(
                path.extension().and_then(|v| v.to_str()),
                Some("mp3" | "wav")
            ) {
                continue;
            }
            let Some(id) = path.file_stem().and_then(|s| s.to_str()) else {
                continue;
            };
            let key = id
                .rsplit_once('_')
                .filter(|(_, n)| n.len() == 2 && n.bytes().all(|b| b.is_ascii_digit()))
                .map_or(id, |(k, _)| k);
            if folder != "sound" && bank.contains_key(key) {
                continue;
            }
            bank.entry(key.into()).or_default().push(path.clone());
            if key != id {
                bank.entry(id.into()).or_default().push(path);
            }
        }
    }
    bank
}
#[derive(Clone, Copy, Debug, PartialEq, serde::Serialize, serde::Deserialize)]
pub(super) struct Mix {
    #[serde(default)]
    pub muted: bool,
    pub master: u32,
    pub effects: u32,
    pub voice: u32,
    pub subtitles: bool,
}
impl Mix {
    pub fn from_percent(master: u32) -> Self {
        Self {
            muted: false,
            master: master.min(100) * 10,
            effects: 1000,
            voice: 1000,
            subtitles: true,
        }
    }
    pub fn valid(self) -> bool {
        self.master <= 1000 && self.effects <= 1000 && self.voice <= 1000
    }
    pub fn audible(self) -> bool {
        !self.muted && self.master != 0 && (self.effects != 0 || self.voice != 0)
    }
    fn gain(self, key: Cue, scale: i32) -> u32 {
        if self.muted {
            return 0;
        }
        // Same two rounding steps as ReleaseAudioMix. Guard damage is an effect.
        let channel = if key.key().starts_with("voice_") {
            self.voice
        } else {
            self.effects
        };
        let combined = (self.master * channel + 500) / 1000;
        (scale.clamp(0, 1000) as u32 * combined + 500) / 1000
    }
}

#[derive(Clone, Copy, Default)]
pub(super) struct Callout(Option<(&'static str, f64)>);
impl Callout {
    fn observe(&mut self, key: Cue, now: f64) {
        let text = match key {
            Cue::Achtung => "GUARD WARNING",
            Cue::Halt => "GUARD ORDERS A HALT",
            Cue::Cover => "GUARD CALLS FOR COVER",
            _ => return,
        };
        self.0 = Some((text, now + 2.25));
    }
    pub fn visible(self, now: f64) -> Option<&'static str> {
        self.0.filter(|&(_, end)| now < end).map(|(text, _)| text)
    }
}

#[derive(Default)]
pub(super) struct Mixer {
    tx: Option<Arc<Inbox>>,
    soundscape: Soundscape,
    pub calls: [Callout; 2],
    worker: Option<thread::JoinHandle<()>>,
}
impl Mixer {
    pub fn silence(&mut self) {
        if let Some(tx) = &self.tx {
            tx.silence(false);
        }
        self.soundscape = Soundscape::default();
        self.calls = Default::default();
    }
    pub fn set_mix(&mut self, root: &Path, mix: Mix) {
        if !mix.subtitles {
            self.calls = Default::default();
        }
        if mix.audible() && self.worker.is_none() {
            match Self::start(root) {
                Ok(m) => *self = m,
                Err(e) => eprintln!("Audio unavailable: {e}"),
            }
        } else if !mix.audible() && self.worker.is_some() {
            // Close any long-lived sound channels, including room ambience.
            *self = Self::default();
        }
    }
    pub fn start(root: &Path) -> std::io::Result<Self> {
        let root = std::path::absolute(root)?;
        let tx = Arc::new(Inbox::default());
        let rx = Arc::clone(&tx);
        let worker = thread::Builder::new()
            .name("Lite audio".into())
            .spawn(move || rx.run(&index(&root), send))?;
        Ok(Self {
            tx: Some(tx),
            soundscape: Soundscape::default(),
            calls: Default::default(),
            worker: Some(worker),
        })
    }
    pub fn update(&mut self, g: &mut Match<'_>, mix: Mix) {
        let now = Instant::now();
        for (i, call) in self.calls.iter_mut().take(g.players.len()).enumerate() {
            let Some(s) = match_report::take_status(g, i) else {
                continue;
            };
            self.soundscape.render(g, i, &s, |key, scale| {
                if mix.subtitles {
                    call.observe(key, g.seconds);
                }
                let gain = mix.gain(key, scale);
                if gain > 0
                    && let Some(tx) = &self.tx
                {
                    tx.push(now, key, gain);
                }
            });
        }
    }
}
impl Drop for Mixer {
    fn drop(&mut self) {
        if let Some(tx) = self.tx.take() {
            tx.silence(true);
        }
        if let Some(w) = self.worker.take() {
            let _ = w.join();
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use death_hand_lite_shell::{
        arena::{FIRE, Input, Mode},
        content::Content,
    };

    #[test]
    fn windows_mix_preserves_guard_voice_and_effects_separately() {
        let m = Mix {
            muted: false,
            master: 733,
            voice: 900,
            effects: 300,
            subtitles: true,
        };
        assert_eq!(m.gain(Cue::Achtung, 1000), 660);
        assert_eq!(m.gain(Cue::Damage, 1000), 220);
        assert_eq!(m.gain(Cue::Guard, 330), 73);
        assert_eq!(m.gain(Cue::Pistol, 500), 110);
        assert!(!Mix::from_percent(0).audible());
        let quiet = Mix { muted: true, ..m };
        assert!(!quiet.audible());
        assert_eq!(quiet.gain(Cue::Pistol, 1000), 0);
        assert_eq!(quiet.gain(Cue::Achtung, 1000), 0);
        let old: Mix =
            serde_json::from_str(r#"{"master":733,"voice":900,"effects":300,"subtitles":true}"#)
                .unwrap();
        assert_eq!(old, m);
    }

    #[test]
    #[ignore = "Windows audio device and isolated temp directory"]
    fn windows_silent_pcm_reopens_after_pause() {
        // A short, all-zero PCM sample exercises the driver without sound,
        // without changing the system mixer and without a game asset.
        let dir = PathBuf::from(std::env::var_os("DHLITE_PROFILE_FIXTURE").unwrap());
        assert_eq!(std::fs::read_to_string(dir.join("DISPOSABLE")).unwrap(), "Lite.Profile.Test.1");
        let name = dir.join("silent audio check.wav");
        let mut wave = b"RIFF".to_vec();
        wave.extend(356u32.to_le_bytes());
        wave.extend(b"WAVEfmt ");
        wave.extend(16u32.to_le_bytes());
        wave.extend([1,0,1,0]);
        wave.extend(8000u32.to_le_bytes());
        wave.extend(16000u32.to_le_bytes());
        wave.extend([2,0,16,0]);
        wave.extend(b"data");
        wave.extend(320u32.to_le_bytes());
        wave.extend([0;320]);
        use std::io::Write;
        std::fs::File::create_new(&name).unwrap().write_all(&wave).unwrap();
        let bank = Bank::from([("hit".to_owned(), vec![name])]);
        playback::silent_device_check(&bank, send);
    }

    #[test]
    #[ignore = "needs the Windows game export"]
    fn real_shots_once_per_seat_without_opening_audio_devices() {
        let root = PathBuf::from(std::env::var_os("DHLITE_MOBILE_DATA").unwrap());
        let bank = index(&root);
        for cue in Cue::ALL {
            assert!(bank.contains_key(cue.key()), "{cue:?}");
        }
        for (map, shot) in [("bunker", Cue::Pistol), ("colditz", Cue::Webley)] {
            let c = Content::load(&root, map, Mode::Survival).unwrap();
            let mut game = Match::seeded(&c.scene, &c.rules, Mode::Survival, true, 0, 0, 73, false);
            let rx = Arc::new(Inbox::default());
            let mut mixer = Mixer::default();
            mixer.tx = Some(rx.clone());
            let mut fire = Input::default();
            fire.buttons = FIRE;
            game.step(&[fire, fire], 1. / 60.);
            mixer.update(&mut game, Mix::from_percent(50));
            assert_eq!(
                rx.drain().into_iter()
                    .filter(|(_, key, gain)| *key == shot && *gain == 500)
                    .count(),
                2,
                "{map}"
            );
            mixer.update(&mut game, Mix::from_percent(50));
            assert!(rx.drain().is_empty());
            game.players[0].sound_flags = 7 << 9;
            game.players[1].sound_flags = 1 << 11;
            mixer.update(&mut game, Mix::from_percent(0));
            assert!(rx.drain().is_empty());
            assert_eq!(mixer.calls[0].visible(game.seconds), Some("GUARD WARNING"));
            assert_eq!(
                mixer.calls[1].visible(game.seconds),
                Some("GUARD CALLS FOR COVER")
            );
            assert_eq!(mixer.calls[0].visible(game.seconds + 2.25), None);
            let mut silent = Mixer::default();
            silent.update(&mut game, Mix::from_percent(0));
            assert!(silent.calls[0].visible(game.seconds).is_none());
            game.players[0].sound_flags = 1 << 10;
            silent.update(
                &mut game,
                Mix {
                    subtitles: false,
                    ..Mix::from_percent(100)
                },
            );
            assert!(silent.calls[0].visible(game.seconds).is_none());
        }
    }
}
