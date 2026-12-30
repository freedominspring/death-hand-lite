//! Windows profile compatibility at the conversion boundary. No file access
//! here: a host must separately authorize and commit a whole set of profiles.
use std::io::{self, ErrorKind};

fn invalid() -> io::Error {
    io::Error::new(
        ErrorKind::InvalidData,
        "Invalid or ambiguous Windows profile",
    )
}

const KEYS: [&str; 6] = [
    "TotalXp",
    "Level",
    "GamesPlayed",
    "CareerKills",
    "BestScore",
    "BestWave",
];

#[derive(Clone, Copy, Default)]
pub struct Gain {
    pub xp: i64,
    pub kills: i32,
    pub score: i32,
    pub wave: i32,
}

pub use crate::career::LevelTable;

/// Preserve every unowned field, BOM, line ending and the old ID. Reject a
/// wrong owner, partial save or duplicate instead of guessing at a repair.
pub fn credit(input: &str, owner: &str, gain: Gain, table: &LevelTable) -> io::Result<String> {
    if owner.is_empty() || gain.xp < 0 || gain.kills < 0 || gain.score < 0 || gain.wave < 0 {
        return Err(invalid());
    }
    let body = input.strip_prefix('\u{feff}').unwrap_or(input);
    let mut found = false;
    let mut fields = [None; KEYS.len()];
    for line in body.lines() {
        let Some((k, v)) = line.split_once('=') else {
            continue;
        };
        // The C# reader trims keys. Reject disguised duplicates it would honor.
        if k != k.trim() && (k.trim() == "ProfileId" || KEYS.contains(&k.trim())) {
            return Err(invalid());
        }
        if k == "ProfileId" {
            if found || v != owner {
                return Err(invalid());
            }
            found = true;
        }
        if let Some(i) = KEYS.iter().position(|f| *f == k) {
            let value = v.parse::<i32>().map_err(|_| invalid())?;
            if value < 0 || fields[i].replace(value).is_some() {
                return Err(invalid());
            }
        }
    }
    if !found || fields.contains(&None) {
        return Err(invalid());
    }
    let [xp, _, games, kills, score, wave] = fields.map(Option::unwrap);
    let xp = xp.saturating_add(gain.xp.min(i32::MAX as i64) as i32);
    let next = [
        xp,
        table.level(xp) as i32,
        games.saturating_add(1),
        kills.saturating_add(gain.kills),
        score.max(gain.score),
        wave.max(gain.wave),
    ];
    let mut out = String::with_capacity(input.len() + 24);
    out.push_str(&input[..input.len() - body.len()]);
    for line in body.split_inclusive('\n') {
        if let Some((k, v)) = line.split_once('=')
            && let Some(i) = KEYS.iter().position(|f| *f == k)
        {
            out.push_str(k);
            out.push('=');
            out.push_str(&next[i].to_string());
            out.push_str(&v[v.trim_end_matches(['\r', '\n']).len()..]);
        } else {
            out.push_str(line);
        }
    }
    Ok(out)
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn legacy_profile_is_lossless_and_owner_bound() {
        let fixture = "\u{feff}ProfileId=one\r\nTotalXp=90\r\nLevel=1\r\nGamesPlayed=3\r\nCareerKills=6\r\nBestScore=250\r\nBestWave=2\r\nCombatProgression=a=b==\nFuture=value";
        let levels = LevelTable::read("0\n100\n200").unwrap();
        let gain = Gain {
            xp: 10,
            kills: 2,
            score: 221,
            wave: 3,
        };
        let output = credit(fixture, "one", gain, &levels).unwrap();
        assert_eq!(
            output,
            fixture
                .replace("Xp=90", "Xp=100")
                .replace("Level=1", "Level=2")
                .replace("Played=3", "Played=4")
                .replace("Kills=6", "Kills=8")
                .replace("Wave=2", "Wave=3")
        );
        assert!(credit(fixture, "two", gain, &levels).is_err());
        assert!(credit(&format!("{fixture}\nTotalXp=75"), "one", gain, &levels).is_err());
        assert!(credit(&fixture.replace("Level=", "Other="), "one", gain, &levels).is_err());
        assert!(
            credit(
                &output,
                "one",
                Gain {
                    xp: i64::MAX,
                    ..gain
                },
                &levels
            )
            .unwrap()
            .contains("TotalXp=2147483647\r\nLevel=3")
        );
        assert!(LevelTable::read("0 10 4").is_err());
    }
}
