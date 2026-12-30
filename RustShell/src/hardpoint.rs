pub(crate) const LIMIT: f64 = 120.;
pub(crate) const ROTATION: f64 = 45.;
pub(crate) const RADIUS: f64 = 2.2;

pub(crate) struct Hardpoint {
    pub sites: [[f64; 2]; 2],
    pub site: usize,
    pub time: f64,
    pub score: [f64; 2],
    pub owner: Option<usize>,
    pub contested: bool,
}

impl Hardpoint {
    pub fn new(sites: [[f64; 2]; 2]) -> Self {
        Self { sites, site:0, time:ROTATION, score:[0.;2], owner:None, contested:false }
    }
    pub fn point(&self) -> [f64; 2] { self.sites[self.site] }
    pub fn finished(&self) -> bool { self.score.contains(&LIMIT) }
    pub fn tick(&mut self, dt:f64, occupied:[bool;2]) {
        let active = self.time.min(dt);
        self.contested = occupied == [true, true];
        self.owner = match occupied {
            [true, false] => Some(0),
            [false, true] => Some(1),
            _ => None,
        };
        if let Some(i) = self.owner { self.score[i] = (self.score[i] + active).min(LIMIT); }
        self.time -= active;
        if self.time <= 0. && !self.finished() {
            self.site = (self.site + 1) % self.sites.len();
            self.time = ROTATION;
            self.owner = None;
            self.contested = false;
        }
    }
}

#[test]
fn absence_contest_rotation_and_finish() {
    let mut hill = Hardpoint::new([[3.,3.],[14.,14.]]);
    hill.tick(6.,[false,false]);
    hill.tick(1.,[true,false]);
    hill.tick(7.,[true,true]);
    assert!(hill.contested);
    assert_eq!(hill.score,[1.,0.]);
    hill.tick(32.,[false,true]);
    assert_eq!(hill.score,[1.,31.]);
    assert_eq!(hill.point(),[14.,14.]);
    assert_eq!(hill.time,ROTATION);
    hill.score[1] = LIMIT - 0.5;
    hill.tick(2.,[false,true]);
    assert!(hill.finished());
    assert_eq!(hill.score[1],LIMIT);
}
