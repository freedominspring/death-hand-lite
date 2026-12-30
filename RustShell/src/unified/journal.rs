//! Opt-in conversion match receipt. It deliberately cannot overwrite or
//! auto-import a profile. Seat numbers refer to the original lobby order.
use death_hand_lite_shell::{
    arena::{Match, Mode},
    career::{earned_xp, write_counted_actions},
    match_report::{self, Outcome},
};
use std::{
    fs::File,
    io::{self, BufWriter, Write},
    path::Path,
};

pub(super) struct Journal {
    file: Option<BufWriter<File>>,
    activity: Vec<Activity>,
}

pub(super) use death_hand_lite_shell::career::Activity;

// Optional suffix keeps the pre-conversion columns and older transfers valid.
pub(super) fn combat_detail(line: &str) -> io::Result<Option<[i32; 7]>> {
    let Some((_, extra)) = line.split_once("\tstats1\t") else {
        return Ok(None);
    };
    let invalid = || io::Error::new(io::ErrorKind::InvalidData, "Incomplete combat statistics");
    let mut data = extra.split('\t');
    let mut totals = [0; 7];
    for t in &mut totals {
        *t = data
            .next()
            .and_then(|s| s.parse().ok())
            .filter(|v| *v >= 0)
            .ok_or_else(invalid)?;
    }
    if data.next().is_some() {
        return Err(invalid());
    }
    Ok(Some(totals))
}

fn verdict(result: Outcome) -> &'static str {
    match result {
        Outcome::Left => "Left match",
        Outcome::Survived => "Survival complete",
        Outcome::Won => "Won",
        Outcome::Lost => "Lost",
        Outcome::Draw => "Draw",
    }
}

impl Journal {
    pub(super) fn open(
        path: Option<&Path>,
        map: &str,
        mode: &str,
        seats: usize,
        bots: usize,
    ) -> io::Result<Self> {
        let file = if let Some(path) = path {
            let mut w = BufWriter::new(File::create_new(path)?);
            writeln!(w, "#DeathHandLite.Match.1\t{map}\t{mode}\t{seats}\t{bots}")?;
            w.flush()?;
            Some(w)
        } else {
            None
        };
        Ok(Self {
            file,
            activity: vec![Activity::default(); seats + bots],
        })
    }

    pub(super) fn collect(&mut self, game: &mut Match<'_>, flush: bool) -> io::Result<()> {
        if let Some(w) = &mut self.file {
            write_counted_actions(&mut game.actions, w, usize::MAX, &mut self.activity)?;
            if flush {
                w.flush()?;
            }
        } else {
            for event in game.actions.drain(..) {
                Activity::record(&mut self.activity, &event);
            }
        }
        Ok(())
    }

    pub(super) fn finish(mut self, game: &mut Match<'_>) -> io::Result<Vec<Activity>> {
        self.collect(game, false)?;
        if let Some(mut w) = self.file {
            let rows = match_report::rows(game);
            if rows.len() != self.activity.len() {
                return Err(io::Error::other("Match participants changed"));
            }
            let places = match_report::standings(
                match_report::contest(game),
                game.players.len(),
                !game.finished,
                &rows,
            );
            for (seat, ([kills, deaths, score, points], place)) in
                rows.into_iter().zip(places).enumerate()
            {
                let activity = self.activity[seat];
                let score = score.saturating_add(place.bonus);
                let points = points.saturating_add(place.bonus);
                let team = if game.mode == Mode::Deathmatch && game.team_deathmatch {
                    if seat % 2 == 0 { "0" } else { "1" }
                } else {
                    "-"
                };
                let out = verdict(place.outcome);
                if let Some(p) = game.players.get(seat) {
                    let xp = earned_xp(score, p.healed.round() as i32, p.contact_xp);
                    write!(
                        w,
                        "#player\t{seat}\t{}\t{kills}\t{deaths}\t{score}\t{points}\t{xp}\t{}\t{}\t{out}\t{team}\t{}",
                        activity.shots,
                        p.headshots,
                        p.buys,
                        p.healed.round() as i32
                    )?;
                } else {
                    write!(
                        w,
                        "#bot\t{seat}\t{kills}\t{deaths}\t{score}\t{points}\t{}\t{}\t{}\t{out}\t{team}",
                        activity.shots, activity.headshots, activity.buys
                    )?;
                }
                let [dealt, taken, downs, revives, heals, restored, cleared] =
                    game.combat_totals(seat);
                writeln!(
                    w,
                    "\tstats1\t{dealt}\t{taken}\t{downs}\t{revives}\t{heals}\t{restored}\t{cleared}"
                )?;
            }
            writeln!(
                w,
                "#end\t{}\t{}\t{}\t{}",
                game.wave,
                if game.finished { "finished" } else { "left" },
                game.seconds as u64,
                std::time::SystemTime::now()
                    .duration_since(std::time::UNIX_EPOCH)
                    .map_err(io::Error::other)?
                    .as_millis()
            )?;
            w.flush()?;
            w.get_ref().sync_all()?;
        }
        Ok(self.activity)
    }
}
