use crate::Scene;

const MAX_DEPTH: f64 = 72.0;
const AXIS_EPSILON: f64 = 0.000001;
const DISABLED_AXIS: f64 = 1e30;

/// A camera-facing quad has constant forward depth. Retain a margin for f32 rounding.
pub fn billboard_visible(
    delta: [f64; 2],
    dir: [f64; 2],
    tan_half_fov: f64,
    half_width: f64,
) -> bool {
    let f = delta[0] * dir[0] + delta[1] * dir[1];
    let side = delta[1] * dir[0] - delta[0] * dir[1];
    f >= 0. && side.abs() <= f * tan_half_fov + half_width + 0.002
}

#[test]
fn billboard_culling_keeps_visible_edges_for_both_seats() {
    for yaw in [0.0_f64, 0.8, 2.6, -1.3] {
        let (s, c) = yaw.sin_cos();
        for tan in [0.35, 0.59] {
            let at = |forward, side| [forward * c - side * s, forward * s + side * c];
            assert!(billboard_visible(at(5., 5. * tan + 0.49), [c, s], tan, 0.5));
            assert!(!billboard_visible(
                at(5., 5. * tan + 0.52),
                [c, s],
                tan,
                0.5
            ));
            assert!(!billboard_visible(at(-3., 0.), [c, s], tan, 0.5));
        }
    }
}

#[derive(Debug, Clone, Copy, PartialEq)]
pub struct WallHit {
    pub cell: [i32; 2],
    pub x_side: bool,
    pub tile: i32,
    pub distance: f64,
    pub world: [f64; 2],
    pub offset: f64,
}

/// Base tiles and dynamic door footprints only. Props, actors and shots have
/// additional geometry in the gameplay engine and do not belong to this grid.
pub struct WallGrid<'a> {
    scene: &'a Scene,
    door_open: Vec<bool>,
    closed_door_count: Vec<u16>,
}

impl<'a> WallGrid<'a> {
    pub fn new(scene: &'a Scene, initially_open: bool) -> Self {
        let mut grid = Self {
            scene,
            door_open: vec![true; scene.doors.len()],
            closed_door_count: vec![0; scene.cells.len()],
        };
        if !initially_open {
            for door in 0..scene.doors.len() {
                grid.set_door_open(door, false);
            }
        }
        grid
    }

    pub fn set_door_open(&mut self, index: usize, open: bool) -> bool {
        let Some(state) = self.door_open.get_mut(index) else {
            return false;
        };
        if *state == open {
            return true;
        }
        *state = open;
        let door = &self.scene.doors[index];
        for y in door.y..door.y + door.height {
            for x in door.x..door.x + door.width {
                let count = &mut self.closed_door_count[y * self.scene.width + x];
                // Decode bounds the total door count to 4096.
                if open {
                    *count -= 1;
                } else {
                    *count += 1;
                }
            }
        }
        true
    }

    pub fn tile_at(&self, x: i32, y: i32) -> i32 {
        if x < 0 || y < 0 || x as usize >= self.scene.width || y as usize >= self.scene.height {
            return 1;
        }
        let index = y as usize * self.scene.width + x as usize;
        let base = self.scene.cells[index].tile;
        if base > 0 {
            base
        } else if self.closed_door_count[index] > 0 {
            4
        } else {
            0
        }
    }

    pub fn blocks_radius(&self, position: [f64; 2], radius: f64) -> bool {
        let [x, y] = position;
        if !x.is_finite() || !y.is_finite() || !radius.is_finite() || radius < 0.0 {
            return true;
        }
        [
            [x, y],
            [x - radius, y - radius],
            [x + radius, y - radius],
            [x - radius, y + radius],
            [x + radius, y + radius],
        ]
        .iter()
        .any(|&[x, y]| self.tile_at(x.floor() as i32, y.floor() as i32) > 0)
    }

    pub fn cast_wall(&self, origin: [f64; 2], direction: [f64; 2]) -> Option<WallHit> {
        let [ox, oy] = origin;
        let [dx, dy] = direction;
        if !ox.is_finite()
            || !oy.is_finite()
            || ox < 0.0
            || oy < 0.0
            || ox >= self.scene.width as f64
            || oy >= self.scene.height as f64
            || !dx.is_finite()
            || !dy.is_finite()
            || dx.abs().max(dy.abs()) < AXIS_EPSILON
        {
            return None;
        }
        let (mut x, mut y) = (ox.floor() as i32, oy.floor() as i32);
        let (step_x, delta_x, mut next_x) = axis(ox, x, dx);
        let (step_y, delta_y, mut next_y) = axis(oy, y, dy);
        let mut distance = 0.0;
        while distance < MAX_DEPTH {
            // Windows steps Y on an exact corner tie and samples the final step even
            // when it crosses the depth limit. Match that for stable wall occlusion.
            let x_side = next_x < next_y;
            if x_side {
                distance = next_x;
                next_x += delta_x;
                x += step_x;
            } else {
                distance = next_y;
                next_y += delta_y;
                y += step_y;
            }
            let tile = self.tile_at(x, y);
            if tile > 0 {
                let world = [ox + dx * distance, oy + dy * distance];
                let across = if x_side { world[1] } else { world[0] };
                return Some(WallHit {
                    cell: [x, y],
                    x_side,
                    tile,
                    distance: distance.max(0.01),
                    world,
                    offset: across - across.floor(),
                });
            }
        }
        None
    }
}

fn axis(origin: f64, cell: i32, direction: f64) -> (i32, f64, f64) {
    let delta = if direction.abs() < AXIS_EPSILON {
        DISABLED_AXIS
    } else {
        (1.0 / direction).abs()
    };
    if direction < 0.0 {
        (-1, delta, (origin - cell as f64) * delta)
    } else {
        (1, delta, (cell as f64 + 1.0 - origin) * delta)
    }
}

/// World sampling for the Windows floor/ceiling pass. This describes the plane
/// sample only; the renderer still has to compose walls, facades and depth.
pub struct PlaneProjection {
    camera: [f64; 2],
    left: [f64; 2],
    span: [f64; 2],
    height: f64,
    horizon: i32,
    buffer: [usize; 2],
    ceiling_rows: bool,
}

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Plane {
    Floor,
    Ceiling,
}

#[derive(Clone, Copy, Debug)]
pub struct PlaneSample {
    pub plane: Plane,
    pub world: [f64; 2],
}

/// Out-of-map samples need the Windows fallback material contract; they are
/// distinct from sky and from in-map cells with a color-only material.
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum SurfaceMaterial {
    OutsideMap,
    Sky,
    ColorOnly,
    Atlas(i32),
}

impl PlaneProjection {
    pub fn new(
        camera: [f64; 2],
        yaw: f64,
        fov: f64,
        height: i32,
        horizon: i32,
        buffer: [usize; 2],
        ceiling_rows: bool,
    ) -> Self {
        let (left_y, left_x) = (yaw - fov / 2.0).sin_cos();
        let (right_y, right_x) = (yaw + fov / 2.0).sin_cos();
        Self {
            camera,
            left: [left_x, left_y],
            span: [right_x - left_x, right_y - left_y],
            height: height as f64,
            horizon,
            buffer,
            ceiling_rows,
        }
    }

    pub fn sample(&self, x: usize, y: usize) -> Option<PlaneSample> {
        let [width, height] = self.buffer;
        if x >= width || y >= height || self.height <= 0.0 {
            return None;
        }
        let y_delta = (y as f64 + 0.5) / height as f64 * self.height - self.horizon as f64;
        let plane = if y_delta > 1.0 {
            Plane::Floor
        } else if self.ceiling_rows && y_delta < -1.0 {
            Plane::Ceiling
        } else {
            return None;
        };
        let reach = self.height * 0.52 / y_delta.abs();
        let world = std::array::from_fn(|axis| {
            self.camera[axis]
                + reach * self.left[axis]
                + x as f64 * (reach * self.span[axis] / width as f64)
        });
        Some(PlaneSample { plane, world })
    }
}

/// Windows combat clock: 54 seconds into a 150-second daylight cycle on spawn.
pub fn floor_lighting(seconds: f64) -> (f32, f32, bool) {
    let phase = (54. + seconds).rem_euclid(150.) / 150.;
    let sun = 0.5 + 0.5 * ((phase - 0.18) * std::f64::consts::TAU).sin();
    let slow = 0.5 + 0.5 * (seconds * 1.35 + (seconds * 0.27).sin() * 1.7).sin();
    let buzz = 0.5 + 0.5 * (seconds * 16.5 + (seconds * 3.1).sin() * 2.4).sin();
    (
        sun as f32,
        (0.18 + 0.34 * slow + 0.24 * buzz.powi(5)) as f32,
        1. - sun * 1.45 > 0.55,
    )
}

pub fn floor_accent(room: &str) -> usize {
    let groups: &[&[&str]] = &[
        &["furnace", "generator"],
        &["infirmary", "lab", "cryo"],
        &["sewer", "greenhouse"],
        &["archive", "quarters"],
        &["loading"],
    ];
    groups
        .iter()
        .position(|words| words.iter().any(|w| room.contains(w)))
        .unwrap_or(5)
}

#[test]
fn floor_clock_and_room_groups() {
    let (day, f, night) = floor_lighting(0.);
    assert!(!night && day > 0.94 && (f - 0.3575).abs() < 0.0001);
    assert!(floor_lighting(75.).2);
    assert_eq!(floor_lighting(150.).0, day);
    assert_eq!(
        [
            "generator",
            "cryo",
            "greenhouse",
            "quarters",
            "loading",
            "other"
        ]
        .map(floor_accent),
        [0, 1, 2, 3, 4, 5]
    );
}

impl PlaneSample {
    pub fn material(&self, scene: &Scene, night: bool) -> SurfaceMaterial {
        let [x, y] = self.world;
        if !x.is_finite()
            || !y.is_finite()
            || x < 0.0
            || y < 0.0
            || x >= scene.width as f64
            || y >= scene.height as f64
        {
            return SurfaceMaterial::OutsideMap;
        }
        let cell = &scene.cells[y as usize * scene.width + x as usize];
        let texture = match self.plane {
            Plane::Floor => Some(if night {
                cell.floor_night
            } else {
                cell.floor_day
            })
            .filter(|texture| *texture >= 0),
            Plane::Ceiling if cell.exterior => return SurfaceMaterial::Sky,
            Plane::Ceiling => cell.ceiling,
        };
        texture.map_or(SurfaceMaterial::ColorOnly, SurfaceMaterial::Atlas)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::{Cell, Door};

    fn room() -> Scene {
        Scene {
            arena_sky: None,
            wall_heights: Vec::new(),
            layout: Default::default(),
            width: 4,
            height: 4,
            spawn: [1.5, 1.5, 0.0],
            rooms: vec!["hall".into()],
            cells: (0..16)
                .map(|index| Cell {
                    tile: if index == 11 { 3 } else { 0 },
                    room: 0,
                    floor_day: 1,
                    floor_night: 2,
                    ceiling: Some(3),
                    wall: 4,
                    exterior: false,
                })
                .collect(),
            doors: (0..2)
                .map(|_| Door {
                    x: 2,
                    y: 2,
                    width: 2,
                    height: 1,
                })
                .collect(),
            facades: Vec::new(),
        }
    }

    #[test]
    fn overlapping_doors_and_real_walls_take_precedence() {
        let scene = room();
        let mut grid = WallGrid::new(&scene, false);
        assert_eq!(grid.tile_at(2, 2), 4);
        assert_eq!(grid.tile_at(3, 2), 3);
        assert!(grid.blocks_radius([1.9, 2.5], 0.2));
        assert!(grid.set_door_open(0, true));
        assert!(grid.set_door_open(0, true));
        assert_eq!(grid.tile_at(2, 2), 4);
        assert!(grid.set_door_open(1, true));
        assert_eq!(grid.tile_at(2, 2), 0);
        assert!(!grid.blocks_radius([1.9, 2.5], 0.2));
        assert_eq!(grid.tile_at(3, 2), 3);
        assert_eq!(grid.tile_at(-1, 2), 1);
        assert!(!grid.set_door_open(2, false));
    }

    #[test]
    fn ray_samples_door_then_wall_without_color_or_position_guesswork() {
        let scene = room();
        let mut grid = WallGrid::new(&scene, false);
        let closed = grid.cast_wall([1.5, 2.75], [1.0, 0.0]).unwrap();
        assert_eq!((closed.tile, closed.cell, closed.offset), (4, [2, 2], 0.75));
        assert_eq!(closed.distance, 0.5);
        grid.set_door_open(0, true);
        grid.set_door_open(1, true);
        let open = grid.cast_wall([1.5, 2.75], [1.0, 0.0]).unwrap();
        assert_eq!((open.tile, open.cell, open.distance), (3, [3, 2], 1.5));
        // At the corner the Y step hits the closed door before the X step hits the wall.
        grid.set_door_open(0, false);
        let corner = grid.cast_wall([2.5, 1.5], [1.0, 1.0]).unwrap();
        assert_eq!(
            (corner.cell, corner.x_side, corner.distance),
            ([2, 2], false, 0.5)
        );
        assert!(grid.cast_wall([1.5, 2.75], [0.0, 0.0]).is_none());
    }

    #[test]
    fn sky_only_removes_the_ceiling_and_does_not_remove_courtyard_floor() {
        let mut scene = room();
        scene.cells[5].exterior = true;
        scene.cells[5].ceiling = None;
        let mut sample = PlaneSample {
            plane: Plane::Floor,
            world: [1.5, 1.5],
        };
        assert_eq!(sample.material(&scene, false), SurfaceMaterial::Atlas(1));
        assert_eq!(sample.material(&scene, true), SurfaceMaterial::Atlas(2));
        sample.plane = Plane::Ceiling;
        assert_eq!(sample.material(&scene, false), SurfaceMaterial::Sky);
        sample.world = [2.5, 1.5];
        assert_eq!(sample.material(&scene, false), SurfaceMaterial::Atlas(3));
        sample.world = [-0.1, 1.5];
        assert_eq!(sample.material(&scene, false), SurfaceMaterial::OutsideMap);
    }
}
