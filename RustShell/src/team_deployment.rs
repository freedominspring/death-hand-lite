const OFFSETS: [[f64; 2]; 21] = [
    [0.,0.],[1.,0.],[-1.,0.],[0.,1.],[0.,-1.],[1.,1.],[-1.,1.],[1.,-1.],[-1.,-1.],
    [2.,0.],[-2.,0.],[0.,2.],[0.,-2.],[2.,1.],[-2.,1.],[2.,-1.],[-2.,-1.],
    [1.,2.],[-1.,2.],[1.,-2.],[-1.,-2.],
];

pub(crate) type Zones = [[[f64; 2]; 6]; 2];

pub(crate) fn build(starts: &[[f64; 2]], width: usize, height: usize,
    standing: impl Fn([f64; 2]) -> bool, visible: impl Fn([f64; 2], [f64; 2]) -> bool,
) -> Option<Zones> {
    let mut choices = Vec::new();
    for &origin in starts {
        if !standing(origin) { continue; }
        let mut candidates = OFFSETS.iter().filter_map(|&[dx, dy]| {
            (1..=5).all(|n| {
                let t = 0.92 * n as f64 / 5.;
                standing([origin[0] + t*dx, origin[1] + t*dy])
            }).then_some([origin[0] + 0.92*dx, origin[1] + 0.92*dy])
        });
        let mut slots = [[0.;2];6];
        if slots.iter_mut().all(|slot| candidates.next().is_some_and(|at| { *slot=at;true })) {
            choices.push(slots);
        }
    }
    let (mut best, mut best_cost) = (None, f64::INFINITY);
    let dist2 = |a: [f64;2], b: [f64;2]| (a[0]-b[0]).powi(2)+(a[1]-b[1]).powi(2);
    let (w,h) = (width as f64, height as f64);
    for left in &choices {
        for right in &choices {
            let (a,b) = (left[0], right[0]);
            if a[0]>=b[0] || dist2(a,b)<144. {continue;}
            let mut cost = dist2(a,[w*0.20,h*0.5])+dist2(b,[w*0.80,h*0.5]);
            if cost >= best_cost {continue;}
            if left.iter().any(|&l| right.iter().any(|&r| visible(l,r))) {cost+=w*w+h*h;}
            if cost < best_cost {best=Some([*left,*right]);best_cost=cost;}
        }
    }
    best
}
