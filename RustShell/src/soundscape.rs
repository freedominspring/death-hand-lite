//! Convert simulation events to presentation-only cues. Sound variation must
//! never consume gameplay randomness or change a bot's hearing or decisions.
use crate::{arena::Match, match_report::STATUS_LEN};

macro_rules! sound_bank {
    ($($id:ident => $key:literal),+ $(,)?) => {
        #[derive(Clone, Copy, Debug, Eq, PartialEq)]
        #[repr(u8)]
        pub enum Cue { $($id),+ }
        impl Cue {
            pub const ALL:&[Self]=&[$(Self::$id),+];
            pub fn key(self) -> &'static str {
                match self { $(Self::$id => $key),+ }
            }
        }
        // Java interns this table once, not a string for every shot.
        pub const ANDROID_NAMES:&str=concat!($($key,"\n",)+ "\0");
    };
}
sound_bank! {
    Pistol=>"pistol", Shotgun=>"shotgun", Smg=>"smg", Rifle=>"rifle",
    Webley=>"webley_fire", Sten=>"sten_fire", Mp40=>"mp40_fire", Enfield=>"lee_enfield_fire",
    Kar=>"kar98k_fire", Thompson=>"thompson_fire", Mg34=>"mg34_fixed_fire", Luger=>"luger_p08_fire",
    Reload=>"reload", Wave=>"wave", Door=>"door", Melee=>"melee", Powerup=>"powerup",
    Prop=>"prop_break", Glass=>"glass_break", Explosion=>"explosion", Achtung=>"voice_guard_achtung",
    Halt=>"voice_guard_halt", Cover=>"voice_guard_take_cover", Hit=>"hit", Kill=>"kill", Head=>"headshot",
    Armor=>"armorhit", Hurt=>"playerhit", Growl=>"zombie_growl", Frag=>"grenade_throw",
    Bottle=>"molotov_throw", Decoy=>"decoy_throw", Ignite=>"molotov_ignite", Distract=>"decoy_start",
    Cleared=>"wave_complete", Dry=>"dry", Zombie=>"zombie", Death=>"guard_death", Damage=>"guard_damage",
    Rush=>"rush", Rotor=>"support_rotor",
    Inner=>"courtyard_fog_ambience", Outer=>"outer_courtyard_occupied_loop", Chapel=>"chapel_reverb_ambience",
    Quarters=>"barracks_roomtone", Guard=>"guard_quarters_roomtone", Kitchen=>"kitchen_service_roomtone",
    Attic=>"attic_hidden_workshop_loop", Cells=>"cells_detention_roomtone",
    Roof=>"roof_wind_cold_loop", Terrace=>"terrace_cliff_wind_loop",
    Mechanism=>"pistol_mech", Tail=>"pistol_tail", Pump=>"shotgun_pump", ShotgunTail=>"shotgun_tail",
    SmgMech=>"smg_mech", SmgTail=>"smg_tail", Bolt=>"rifle_bolt", RifleTail=>"rifle_tail",
    Magazine=>"reload_mag", Rack=>"reload_rack", Latch=>"door_latch", Creak=>"door_creak",
    Blood=>"impact_blood", Dust=>"impact_dust", Spark=>"impact_spark", Shards=>"impact_glass",
    Crack=>"headshot_crack", Marker=>"kill_marker", Breath=>"player_breath", Cloth=>"cloth_hit",
    Ping=>"armor_ping", Pickup=>"pickup_spark", Stinger=>"wave_stinger", Tension=>"wave_tension",
    Blast=>"explosion_tail", Debris=>"explosion_debris", Fire=>"explosion_fire", Swing=>"knife_swing",
}
use Cue::*;

impl Cue {
    pub fn ambient(self) -> bool {
        matches!(
            self,
            Inner | Outer | Chapel | Quarters | Guard | Kitchen | Attic | Cells | Roof | Terrace
        )
    }
}

fn weapon(g: &Match<'_>, index: usize) -> Cue {
    let Some(w) = g.rules.weapons.get(index) else {
        return Pistol;
    };
    match w.id.as_str() {
        "ww2_webley_mk_vi" => Webley,
        "ww2_sten_mk_ii" => Sten,
        "ww2_captured_mp40" => Mp40,
        "ww2_lee_enfield_no4" => Enfield,
        "ww2_captured_kar98k" => Kar,
        "ww2_thompson_m1a1" => Thompson,
        _ => match w.sound.as_str() {
            "smg" => Smg,
            "rifle" => Rifle,
            "shotgun" => Shotgun,
            _ => Pistol,
        },
    }
}

fn room_tone(id: &str) -> Option<Cue> {
    Some(match id {
        "inner" => Inner,
        "outer" => Outer,
        "chapel" => Chapel,
        "quarters" => Quarters,
        "guard" => Guard,
        "kitchen" => Kitchen,
        "attic" => Attic,
        "cells" => Cells,
        "roof" => Roof,
        "terrace" => Terrace,
        _ => return None,
    })
}

// Bit 0 is a local shot. Bit 15 is a lethal headshot (one kill and one headshot).
const EVENTS: [Cue; 32] = [
    Pistol, Reload, Wave, Door, Melee, Powerup, Prop, Glass, Explosion, Achtung, Halt, Cover, Hit,
    Kill, Head, Head, Armor, Hurt, Growl, Frag, Bottle, Decoy, Ignite, Distract, Cleared, Dry,
    Zombie, Death, Damage, Rush, Rotor, Rifle,
];

#[derive(Default)]
pub struct Soundscape {
    last_room: Option<(i32, f64)>,
    growl_after: f64,
    random: u32,
}

impl Soundscape {
    pub const fn new() -> Self {
        Self {
            last_room: None,
            growl_after: 0.,
            random: 0,
        }
    }
    // Android's original 36 HUD values stay unchanged. A preallocated suffix
    // contains the event count, then a cue ID and per-mille gain per word.
    pub fn android_events(
        &mut self,
        g: &Match<'_>,
        seat: usize,
        status: &[i32; STATUS_LEN],
        out: &mut [i32],
    ) -> usize {
        let Some((count, words)) = out.split_first_mut() else {
            return 0;
        };
        *count = 0;
        self.render(g, seat, status, |cue, gain| {
            if let Some(word) = words.get_mut(*count as usize) {
                *word = (gain << 16) | cue as i32;
                *count += 1;
            }
        });
        1 + *count as usize
    }
    fn roll(&mut self) -> u32 {
        self.random = self.random.wrapping_mul(1664525).wrapping_add(1013904223);
        self.random >> 16
    }
    fn emit(&mut self, key: Cue, gain: i32, play: &mut impl FnMut(Cue, i32)) {
        if gain <= 0 {
            return;
        }
        play(key, gain);
        let layers: &[(Cue, u32)] = match key {
            Pistol => &[(Mechanism, 58), (Tail, 48)],
            Shotgun => &[(Pump, 82), (ShotgunTail, 72)],
            Smg => &[(SmgMech, 42), (SmgTail, 34)],
            Rifle => &[(Bolt, 54), (RifleTail, 62)],
            Reload => &[(Magazine, 72), (Rack, 45)],
            Door => &[(Latch, 56), (Creak, 48)],
            Hit => {
                let impact = [Blood, Dust, Spark, Shards][self.roll() as usize % 4];
                if self.roll() % 100 < 62 {
                    play(impact, gain * 86 / 100)
                }
                return;
            }
            Head => &[(Crack, 90), (Blood, 72)],
            Kill => &[(Marker, 78)],
            Hurt => &[(Breath, 46), (Cloth, 52)],
            Armor => &[(Ping, 74)],
            Powerup => &[(Pickup, 64)],
            Wave => &[(Stinger, 78), (Tension, 42)],
            Explosion => &[(Blast, 94), (Debris, 82), (Fire, 58)],
            Melee => &[(Swing, 80)],
            _ => return,
        };
        for &(layer, odds) in layers {
            if self.roll() % 100 < odds {
                play(
                    layer,
                    if matches!(layer, Crack | Marker) {
                        gain
                    } else {
                        gain * 86 / 100
                    },
                );
            }
        }
    }

    pub fn render(
        &mut self,
        g: &Match<'_>,
        seat: usize,
        status: &[i32; STATUS_LEN],
        mut play: impl FnMut(Cue, i32),
    ) {
        let mut flags = status[14] as u32;
        if flags & (1 << 15) != 0 {
            flags = (flags & !(1 << 15)) | (1 << 13) | (1 << 14);
        }
        if flags & 0x6000 != 0 {
            flags &= !(1 << 12)
        }
        if flags & (1 << 27) != 0 {
            flags &= !(1 << 28)
        }
        // Select exactly the call that Android captions, even during a crowd burst.
        let calls = flags & (7 << 9);
        flags = (flags ^ calls) | (calls & calls.wrapping_neg());
        while flags != 0 {
            let bit = flags.trailing_zeros() as usize;
            flags &= flags - 1;
            let key = if bit == 0 {
                weapon(g, status[3] as usize)
            } else {
                EVENTS[bit]
            };
            if key == Growl {
                if g.seconds < self.growl_after {
                    continue;
                }
                self.growl_after = g.seconds + 0.75;
            }
            self.emit(key, if key == Rotor { 700 } else { 1000 }, &mut play);
        }
        let report = status[26];
        if report != 0 {
            let key = match report {
                -2 => Mp40,
                -3 => Mg34,
                -4 => Kar,
                n if n > 0 => weapon(g, n as usize - 1),
                _ => Luger,
            };
            self.emit(key, status[27].clamp(0, 1000), &mut play);
        }
        // Only one environment bed for shared speakers. Use game seconds so
        // pausing can't play a new room loop underneath the menu.
        let room = status[28];
        if seat == 0
            && !g.scene.facades.is_empty()
            && room >= 0
            && self
                .last_room
                .is_none_or(|(last, at)| g.seconds - at >= if room == last { 22. } else { 4. })
        {
            if let Some(id) = g.scene.rooms.get(room as usize) {
                self.last_room = Some((room, g.seconds));
                if let Some(tone) = room_tone(id) {
                    play(tone, 330);
                }
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::{
        arena::Mode,
        content::{Content, MAPS},
        match_report,
    };
    fn root() -> std::path::PathBuf {
        std::env::var_os("DHLITE_MOBILE_DATA").unwrap().into()
    }
    #[test]
    fn names_are_stable_and_fit_android_voice_ids() {
        assert_eq!(ANDROID_NAMES.as_bytes().last(), Some(&0));
        let names: Vec<_> = ANDROID_NAMES.trim_end_matches('\0').lines().collect();
        assert_eq!(names.len(), Cue::ALL.len());
        for (n, key) in Cue::ALL.iter().enumerate() {
            assert_eq!(n, *key as usize);
            assert_eq!(names[n], key.key());
            assert!(key.key().is_ascii());
            assert!(!names[..n].contains(&names[n]));
        }
    }
    #[test]
    #[ignore = "needs exported game assets"]
    fn catalog_includes_every_cue_and_all_maps() {
        let mut assets = std::collections::HashSet::new();
        for dir in ["sound", "sound/_generated"] {
            for item in std::fs::read_dir(root().join(dir)).unwrap() {
                let path = item.unwrap().path();
                if !matches!(
                    path.extension().and_then(|v| v.to_str()),
                    Some("mp3" | "wav")
                ) {
                    continue;
                }
                let id = path.file_stem().unwrap().to_str().unwrap();
                let base = id
                    .rsplit_once('_')
                    .filter(|(_, n)| n.len() == 2 && n.parse::<u8>().is_ok())
                    .map_or(id, |(base, _)| base);
                assets.insert(base.to_owned());
            }
        }
        let missing: Vec<_> = Cue::ALL
            .iter()
            .filter(|c| !assets.contains(c.key()))
            .collect();
        assert!(missing.is_empty(), "{missing:?}");
        for map in MAPS {
            let c = Content::load(&root(), map, Mode::Deathmatch).unwrap();
            let g = Match::seeded(&c.scene, &c.rules, Mode::Deathmatch, true, 0, 0, 73, false);
            for (i, w) in g.rules.weapons.iter().enumerate() {
                let cue = weapon(&g, i);
                if w.id.starts_with("ww2_") {
                    assert!(cue.key().ends_with("_fire"))
                } else {
                    assert_eq!(cue.key(), w.sound)
                }
                let mut status = match_report::status(&g, 1).unwrap();
                status[14] = 1;
                status[3] = i as i32;
                status[26] = i as i32 + 1;
                status[27] = 225;
                let mut audio = Soundscape::new();
                let mut packet = [-1; 137];
                let used = Soundscape::new().android_events(&g, 1, &status, &mut packet);
                assert_eq!(used, 1 + packet[0] as usize);
                let mut event = Vec::new();
                let mut words = Vec::new();
                audio.render(&g, 1, &status, |k, v| {
                    if k == cue {
                        event.push(v)
                    }
                    words.push((v << 16) | k as i32);
                });
                assert_eq!(&packet[1..used], words);
                assert_eq!(event, [1000, 225], "{} on {map}", w.id);
            }
        }
    }
    #[test]
    #[ignore = "needs exported game assets"]
    fn split_voices_cooldowns_and_headshots() {
        let c = Content::load(&root(), "colditz", Mode::Survival).unwrap();
        let mut g = Match::seeded(&c.scene, &c.rules, Mode::Survival, true, 0, 0, 73, false);
        let mut audio = Soundscape::default();
        let mut s = match_report::status(&g, 0).unwrap();
        let mut packet = [0; 137];
        s[14] = -1;
        s[26] = 1;
        s[27] = 1000;
        let used = Soundscape::new().android_events(&g, 0, &s, &mut packet);
        assert!(used > 20 && used < packet.len());
        assert_eq!(Soundscape::new().android_events(&g, 0, &s, &mut []), 0);
        assert_eq!(
            Soundscape::new().android_events(&g, 0, &s, &mut packet[..1]),
            1
        );
        assert_eq!(packet[0], 0);
        s[14] = (7 << 9) | 0xf000 | (1 << 27) | (1 << 28) | (1 << 18) | (1 << 30) | i32::MIN;
        s[26] = -3;
        s[27] = 210;
        s[28] = g.scene.rooms.iter().position(|n| n == "inner").unwrap() as i32;
        let mut out = Vec::new();
        audio.render(&g, 1, &s, |k, v| out.push((k, v)));
        for event in [
            (Achtung, 1000),
            (Head, 1000),
            (Kill, 1000),
            (Death, 1000),
            (Growl, 1000),
            (Rotor, 700),
            (Rifle, 1000),
            (Mg34, 210),
        ] {
            assert_eq!(out.iter().filter(|e| **e == event).count(), 1, "{event:?}");
        }
        assert!(
            !out.iter()
                .any(|(c, _)| matches!(c, Halt | Cover | Damage | Hit | Inner))
        );
        s[14] = 1 << 18;
        s[26] = 0;
        out.clear();
        audio.render(&g, 0, &s, |k, v| out.push((k, v)));
        assert_eq!(out, [(Inner, 330)]);
        s[28] = g.scene.rooms.iter().position(|n| n == "outer").unwrap() as i32;
        s[14] = 0;
        for (time, count) in [(3.9, 1), (4., 2), (25.9, 2), (26., 3)] {
            g.seconds = time;
            audio.render(&g, 0, &s, |k, v| out.push((k, v)));
            assert_eq!(out.len(), count);
        }
        assert_eq!(out[1], (Outer, 330));
    }
}
