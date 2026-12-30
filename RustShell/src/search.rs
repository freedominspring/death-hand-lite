pub const ROUND: f64 = 70.;
const FIRST_PICK:f64=8.;
pub const DEVICE: f64 = 30.;
pub const BREAK: f64 = 4.;
pub const WINS: i32 = 4;
pub const REACH: f64 = 1.2;

pub struct Search {
    pub sites: [[f64; 2]; 2],
    pub wins: [i32; 2],
    pub round: usize,
    pub armed: Option<usize>,
    pub winner: usize,
    pub time: f64,
    pub intermission: f64,
    pub actor: Option<usize>,
    pub progress: f64,
    pub bomb: [f64; 2],
    pub deployment: [f64; 2],
    pub carrier: Option<usize>,
    pub courier: Option<usize>,
    claimed: bool,
    work_site: usize,
}

impl Search {
    pub fn new(spawns: &[[f64; 2]], width: usize, height: usize) -> Option<Self> {
        if spawns.len() < 2 { return None; }
        let mut sites = [[0.;2];2];
        for site in 0..2 {
            let x = width as f64 * if site == 0 {0.35} else {0.65};
            let y = height as f64 * 0.5;
            let rank = |p: [f64; 2]| (p[0]-x).powi(2)+(p[1]-y).powi(2)
                + if site == 0 || (p[0]-sites[0][0]).abs()+(p[1]-sites[0][1]).abs() >= 8. {0.}
                    else { (width*width+height*height) as f64 };
            sites[site]=*spawns.iter().min_by(|&&a,&&b|rank(a).total_cmp(&rank(b)))?;
        }
        Some(Self{sites,wins:[0;2],round:0,armed:None,winner:0,time:ROUND,
            intermission:0.,actor:None,progress:0., bomb:spawns[0],deployment:spawns[0],
            carrier:None,courier:None,claimed:false,work_site:0})
    }

    pub fn complete(&self) -> bool { self.wins.contains(&WINS) }
    pub fn attack(&self) -> usize { self.round & 1 }
    pub fn nearest(&self, at: [f64; 2]) -> Option<usize> {
        self.sites.iter().position(|p|(p[0]-at[0]).hypot(p[1]-at[1])<=REACH)
    }
    pub fn loose(&self) -> bool {
        self.intermission==0. && !self.complete() && self.armed.is_none() && self.carrier.is_none()
    }
    pub fn priority(&self) -> f64 {
        if self.claimed || !self.loose() {0.} else {(self.time-ROUND+FIRST_PICK).max(0.)}
    }
    pub fn take(&mut self, actor:usize, team:usize) -> bool {
        if !self.loose() || team!=self.attack() {return false;}
        self.claimed=true;self.carrier=Some(actor);
        self.courier=None;
        true
    }
    pub fn release(&mut self) {
        self.carrier=None;
        self.courier=None;
        self.interrupt();
    }
    pub fn allowed(&self, actor:usize, team: usize, site: usize) -> bool {
        site<self.sites.len() && self.intermission==0. && !self.complete() &&
            self.armed.map_or(team==self.attack() && self.carrier==Some(actor),|armed|team!=self.attack() && site==armed)
    }
    pub fn work(&mut self, actor: usize, team: usize, site: usize, dt: f64) -> bool {
        if !self.allowed(actor,team,site) {return false;}
        if self.actor!=Some(actor)||self.work_site!=site{self.work_site=site;self.actor=Some(actor);self.progress=0.;}
        self.progress+=dt;
        if self.progress < if self.armed.is_some(){3.}else{2.}{return false;}
        self.interrupt();
        if self.armed.is_some(){self.win(1-self.attack());}
        else{self.carrier=None;self.bomb=self.sites[site];self.armed=Some(site);self.time=DEVICE;}
        true
    }
    pub fn interrupt(&mut self){self.actor=None;self.progress=0.;}
    fn win(&mut self, side: usize){self.winner=side;self.wins[side]+=1;self.intermission=BREAK;self.interrupt();}
    pub fn tick(&mut self, dt: f64, alive: [usize; 2]) -> bool {
        if self.complete(){return false;}
        if self.intermission>0. {
            self.intermission=(self.intermission-dt).max(0.);
            if self.intermission>0.{return false;}
            self.round+=1;self.release();self.claimed=false;self.bomb=self.deployment;self.armed=None;self.time=ROUND;
            return true;
        }
        self.time=(self.time-dt).max(0.);
        let a=self.attack();
        if self.armed.is_some() {
            if alive[1-a]==0 || self.time==0. {self.win(a);}
        } else if alive[a]==0 || self.time==0. {self.win(1-a);}
        else if alive[1-a]==0 {self.win(a);}
        false
    }
}

#[cfg(test)]
mod test {
    use super::*;
    #[test]
    fn alternating_rounds_objective_timeout_and_disarm() {
        let mut r=Search::new(&[[3.,7.],[10.,9.]],20,16).unwrap();
        assert_eq!(r.attack(),0);
        assert!(!r.work(0,0,1,3.));
        assert!(!r.take(1,1));
        assert!(r.take(0,0));
        assert!(!r.take(2,0));
        assert!(!r.work(0,0,1,1.9));
        assert!(!r.work(0,0,0,0.2));
        r.release();
        assert!(r.take(2,0));
        assert!(!r.work(2,0,1,0.2));
        assert!(r.work(2,0,1,1.81));
        assert_eq!(r.time,DEVICE);
        r.tick(1.,[0,1]);
        assert_eq!(r.wins,[0,0]);
        assert!(!r.work(1,1,0,3.));
        assert!(r.work(1,1,1,3.));
        assert_eq!(r.wins,[0,1]);
        assert!(r.tick(BREAK,[0,1]));
        assert_eq!(r.attack(),1);
        r.tick(ROUND,[1,1]);
        assert_eq!(r.wins,[1,1]);
        assert!(r.tick(BREAK,[1,1]));
        assert!(r.take(0,0));
        assert!(r.work(0,0,0,2.));
        r.tick(DEVICE,[0,1]);
        assert_eq!(r.wins,[2,1]);
        for _ in 0..2 {assert!(r.tick(BREAK,[1,1]));r.tick(0.1,[1,0]);}
        assert!(r.complete());
        assert!(!r.tick(BREAK,[1,1]));
    }
}
