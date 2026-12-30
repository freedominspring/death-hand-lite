//! The lock protects a handful of requests only. Never hold it across a
//! decoder or driver call: slow device opens must not stall simulation.
use super::{Bank, Cue};
use std::{
    collections::VecDeque,
    sync::{Condvar, Mutex},
    time::{Duration, Instant},
};

const LIMIT: usize = 24;
const EFFECTS: usize = 12;
const FRESH: Duration = Duration::from_millis(180);
type Request = (Instant, Cue, u32);

#[derive(Default)]
struct Pending {
    queue: VecDeque<Request>,
    silence: bool,
    quit: bool,
}
#[derive(Default)]
pub(super) struct Inbox {
    state: Mutex<Pending>,
    ready: Condvar,
}
enum Work {
    Silence,
    Play(Request),
    Quit,
}
fn important(cue: Cue) -> bool {
    use Cue::*;
    matches!(
        cue,
        Pistol
            | Shotgun
            | Smg
            | Rifle
            | Webley
            | Sten
            | Mp40
            | Enfield
            | Kar
            | Thompson
            | Mg34
            | Luger
            | Reload
            | Dry
            | Hurt
            | Armor
            | Hit
            | Kill
            | Head
            | Achtung
            | Halt
            | Cover
            | Cleared
            | Wave
    )
}
impl Inbox {
    #[cfg(test)]
    pub(super) fn drain(&self) -> Vec<Request> {
        self.state.lock().unwrap().queue.drain(..).collect()
    }

    pub(super) fn push(&self, at: Instant, cue: Cue, gain: u32) {
        let mut pending = self.state.lock().unwrap();
        if pending.quit {
            return;
        }
        let q = &mut pending.queue;
        while q
            .front()
            .is_some_and(|r| at.saturating_duration_since(r.0) > FRESH)
        {
            q.pop_front();
        }
        if q.len() == LIMIT {
            // Shed older layers before discarding a fresh combat cue.
            if let Some(i) = q.iter().position(|v| !important(v.1)) {
                q.remove(i);
            } else if !important(cue) {
                return;
            } else {
                q.pop_front();
            }
        }
        q.push_back((at, cue, gain));
        self.ready.notify_one();
    }
    pub(super) fn silence(&self, quit: bool) {
        let mut pending = self.state.lock().unwrap();
        pending.queue.clear();
        pending.silence = true;
        pending.quit |= quit;
        self.ready.notify_one();
    }
    fn next(&self) -> Work {
        let mut pending = self.state.lock().unwrap();
        loop {
            if pending.quit {
                return Work::Quit;
            }
            if std::mem::take(&mut pending.silence) {
                return Work::Silence;
            }
            if let Some(request) = pending.queue.pop_front() {
                return Work::Play(request);
            }
            pending = self.ready.wait(pending).unwrap();
        }
    }

    pub(super) fn run(&self, bank: &Bank, send: impl FnMut(&str) -> u32) {
        let mut channels = Channels::new(send);
        loop {
            match self.next() {
                Work::Quit => break,
                Work::Silence => channels.clear(),
                Work::Play(request) => channels.play(bank, request),
            }
        }
    }
}

struct Channels<F: FnMut(&str) -> u32> {
    send: F,
    open: [bool; EFFECTS + 1],
    next: usize,
    last: [Option<(Instant, u32)>; Cue::ALL.len()],
    reported: Option<Instant>,
}

impl<F: FnMut(&str) -> u32> Channels<F> {
    fn new(send: F) -> Self {
        Self {
            send,
            open: [false; EFFECTS + 1],
            next: 0,
            last: [None; Cue::ALL.len()],
            reported: None,
        }
    }

    fn report(&mut self, stage: &str, code: u32) {
        if self
            .reported
            .is_none_or(|t| t.elapsed() >= Duration::from_secs(30))
        {
            eprintln!("Windows audio {stage} failed ({code})");
            self.reported = Some(Instant::now());
        }
    }

    fn close(&mut self, slot: usize) -> bool {
        if !self.open[slot] {
            return true;
        }
        let name = format!("dhvoice{slot}");
        let _ = (self.send)(&format!("stop {name}"));
        for _ in 0..2 {
            let code = (self.send)(&format!("close {name}")) & 0xffff;
            // A device lost during playback may have already released its alias.
            if matches!(code, 0 | 257 | 263) {
                self.open[slot] = false;
                return true;
            }
            self.report("close", code);
        }
        false
    }
    fn clear(&mut self) {
        for n in 0..self.open.len() {
            self.close(n);
        }
        self.last.fill(None);
    }

    fn play(&mut self, bank: &Bank, (at, cue, gain): Request) {
        if at.elapsed() > FRESH
            || self.last[cue as usize].is_some_and(|(t, previous)| {
                at.saturating_duration_since(t) < Duration::from_millis(25) && gain <= previous
            })
        {
            return;
        }
        let Some(files) = bank.get(cue.key()).filter(|f| !f.is_empty()) else {
            return;
        };
        let path = &files[self.next % files.len()];
        let kind = if path.extension().is_some_and(|v| v == "wav") {
            "waveaudio"
        } else {
            "mpegvideo"
        };
        // A fixed alias pool bounds ownership. If close fails do not reuse
        // that alias or allocate unbounded new names on the next request.
        for attempt in 0..2 {
            let slot = if cue.ambient() {
                EFFECTS
            } else {
                self.next % EFFECTS
            };
            self.next = self.next.wrapping_add(1);
            if !self.close(slot) {
                continue;
            }
            let name = format!("dhvoice{slot}");
            let mut code = (self.send)(&format!(
                "open \"{}\" type {kind} alias {name}",
                path.display()
            ));
            if code == 0 {
                self.open[slot] = true;
                let _ = (self.send)(&format!("setaudio {name} volume to {gain}"));
                code = (self.send)(&format!("play {name} from 0"));
                if code == 0 {
                    self.last[cue as usize] = Some((at, gain));
                    return;
                }
                self.report("play", code);
                self.close(slot);
            } else {
                self.report("open", code);
            }
            // Same transient Windows errors as the pre-conversion NativeAudio.
            // A bad file must not interrupt the other voices.
            if attempt != 0 || !matches!(code & 0xffff, 262 | 264 | 265 | 276 | 288 | 291 | 320) {
                return;
            }
            self.clear();
        }
    }
}
impl<F: FnMut(&str) -> u32> Drop for Channels<F> {
    fn drop(&mut self) {
        self.clear();
    }
}

#[cfg(test)]
pub(super) fn silent_device_check(bank: &Bank, send: impl FnMut(&str) -> u32) {
    let mut channels = Channels::new(send);
    for _ in 0..3 {
        for _ in 0..16 {
            let at = Instant::now();
            channels.last[Cue::Hit as usize] = None;
            channels.play(bank, (at, Cue::Hit, 500));
            assert!(
                channels.last[Cue::Hit as usize].is_some(),
                "Windows rejected silent PCM playback"
            );
        }
        channels.clear();
        assert!(!channels.open.contains(&true));
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::cell::Cell;

    fn bank() -> Bank {
        [Cue::Pistol, Cue::Roof, Cue::Kill]
            .into_iter()
            .map(|cue| (cue.key().to_owned(), vec!["test sample.wav".into()]))
            .collect()
    }

    #[test]
    fn bursts_keep_new_combat_cues_and_pause_discards_backlog() {
        let inbox = Inbox::default();
        let at = Instant::now();
        for _ in 0..LIMIT {
            inbox.push(at, Cue::Tail, 100);
        }
        inbox.push(at, Cue::Kill, 800);
        inbox.push(at, Cue::Pistol, 900);
        let batch = inbox.drain();
        assert_eq!(batch.len(), LIMIT);
        assert_eq!(batch[LIMIT - 2].1, Cue::Kill);
        assert_eq!(batch[LIMIT - 1].1, Cue::Pistol);
        for _ in 0..LIMIT {
            inbox.push(at, Cue::Pistol, 500);
        }
        inbox.push(at, Cue::Tail, 200);
        assert!(inbox.drain().iter().all(|r| r.1 == Cue::Pistol));
        inbox.push(at, Cue::Pistol, 500);
        inbox.silence(false);
        inbox.push(at, Cue::Roof, 250);
        assert!(matches!(inbox.next(), Work::Silence));
        assert_eq!(inbox.drain(), [(at, Cue::Roof, 250)]);
        inbox.silence(true);
        inbox.push(at, Cue::Pistol, 500);
        assert!(matches!(inbox.next(), Work::Quit));
        assert!(inbox.drain().is_empty());
    }

    #[test]
    fn recover_once_without_leaking_voices_or_replaying_bad_media() {
        let bank = bank();
        for (stage, error, expected) in [("open ", 276, 2), ("play ", 320, 2), ("open ", 999, 1)] {
            let calls = Cell::new(0);
            let mut channels = Channels::new(|cmd: &str| {
                if cmd.starts_with(stage) {
                    calls.set(calls.get() + 1);
                    if calls.get() == 1 {
                        return error;
                    }
                }
                0
            });
            channels.play(&bank, (Instant::now(), Cue::Pistol, 300));
            assert_eq!(calls.get(), expected);
            assert_eq!(
                channels.open.iter().filter(|b| **b).count(),
                usize::from(expected == 2)
            );
        }
        let plays = Cell::new(0);
        let mut channels = Channels::new(|cmd: &str| {
            if cmd.starts_with("play ") {
                plays.set(plays.get() + 1);
                return 276;
            }
            0
        });
        channels.play(&bank, (Instant::now(), Cue::Kill, 800));
        assert_eq!(plays.get(), 2);
        assert!(!channels.open.contains(&true));
    }

    #[test]
    fn louder_local_shot_survives_and_busy_alias_is_not_reopened() {
        let bank = bank();
        let busy = Cell::new(true);
        let plays = Cell::new(0);
        let mut channels = Channels::new(|cmd: &str| {
            if cmd == "close dhvoice0" && busy.get() {
                return 288;
            }
            if cmd.starts_with("open ") && plays.get() > 0 {
                assert!(!cmd.ends_with(" dhvoice0"));
            }
            if cmd.starts_with("play ") {
                plays.set(plays.get() + 1);
            }
            0
        });
        let at = Instant::now() + Duration::from_secs(1);
        for gain in [200, 800, 800, 100] {
            channels.play(&bank, (at, Cue::Pistol, gain));
        }
        assert_eq!(plays.get(), 2);
        channels.next = 0;
        channels.play(&bank, (Instant::now(), Cue::Kill, 700));
        assert_eq!(plays.get(), 3);
        assert!(channels.open[0]);
        busy.set(false);
        channels.clear();
        assert!(!channels.open.contains(&true));
    }

    #[test]
    fn long_split_session_recycles_only_owned_voices() {
        let bank = bank();
        let mut live = std::collections::HashSet::new();
        let mut plays = 0;
        {
            let mut channels = Channels::new(|cmd: &str| {
                let words: Vec<_> = cmd.split_whitespace().collect();
                match words[0] {
                    "open" => {
                        assert!(live.insert(words.last().unwrap().to_string()));
                        assert!(live.len() <= EFFECTS + 1);
                    }
                    "play" => {
                        assert!(live.contains(words[1]));
                        plays += 1;
                    }
                    "close" => {
                        assert!(live.remove(words[1]));
                    }
                    _ => {}
                }
                0
            });
            let start = Instant::now() + Duration::from_secs(1);
            for n in 0..30_000 {
                let at = start + Duration::from_millis(n * 100);
                channels.play(&bank, (at, Cue::Pistol, 900));
                channels.play(&bank, (at, Cue::Kill, 500));
                if n % 220 == 0 {
                    channels.play(&bank, (at, Cue::Roof, 200));
                }
                if n % 2500 == 0 {
                    channels.clear();
                }
            }
        }
        assert_eq!(plays, 60_137);
        assert!(live.is_empty());
    }
}
