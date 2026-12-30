use std::io::{Cursor, Error, ErrorKind, Read, Result};

pub mod arena;
pub mod aim;
pub mod career;
pub mod classes;
pub mod economy;
pub mod match_report;
pub mod soundscape;
#[cfg(feature = "unified")]
pub mod windows_profile;
mod hardpoint;
mod search;
mod team_deployment;
pub mod geometry;
pub mod touch_overlay;
pub mod wheel;
pub mod simulation;
pub mod content;

#[derive(Debug)]
pub struct Cell {
    pub tile: i32,
    pub room: usize,
    pub floor_day: i32,
    pub floor_night: i32,
    pub ceiling: Option<i32>,
    pub wall: i32,
    pub exterior: bool,
}

#[derive(Debug)]
pub struct Door {
    pub x: usize,
    pub y: usize,
    pub width: usize,
    pub height: usize,
}

#[derive(Debug)]
pub struct Facade {
    pub vertices: [[f64; 3]; 4],
    pub day_argb: u32,
    pub night_argb: u32,
    pub shade: f64,
    pub alpha: f32,
    pub uv_origin: [f64; 2],
    pub material: u8,
}

#[derive(Debug)]
pub struct Scene {
    pub width: usize,
    pub height: usize,
    pub spawn: [f64; 3],
    pub rooms: Vec<String>,
    pub cells: Vec<Cell>,
    pub doors: Vec<Door>,
    pub facades: Vec<Facade>,
    pub arena_sky: Option<[u32;2]>,
    pub wall_heights: Vec<f32>,
    pub(crate) layout: std::sync::OnceLock<minimap::Layout>,
}

pub mod minimap;

fn invalid(message: &'static str) -> Error {
    Error::new(ErrorKind::InvalidData, message)
}

fn read<const N: usize>(stream: &mut impl Read) -> Result<[u8; N]> {
    let mut bytes = [0; N];
    stream.read_exact(&mut bytes)?;
    Ok(bytes)
}

fn integer(stream: &mut impl Read) -> Result<i32> {
    Ok(i32::from_le_bytes(read(stream)?))
}

fn bounded(stream: &mut impl Read, limit: usize) -> Result<usize> {
    let value = integer(stream)?;
    usize::try_from(value)
        .ok()
        .filter(|n| *n <= limit)
        .ok_or_else(|| invalid("integer outside surface-contract bounds"))
}

fn finite(stream: &mut impl Read) -> Result<f64> {
    let value = f64::from_le_bytes(read(stream)?);
    if !value.is_finite() || value.abs() > 1_000_000.0 {
        return Err(invalid("invalid surface coordinate or parameter"));
    }
    Ok(value)
}

impl Scene {
    pub fn decode(bytes: &[u8]) -> Result<Self> {
        const MAX_SCENE_BYTES: usize = 16 * 1024 * 1024;
        if bytes.len() > MAX_SCENE_BYTES {
            return Err(invalid("surface contract is oversized"));
        }
        let mut stream = Cursor::new(bytes);
        let arena = match &read::<4>(&mut stream)? {
            b"DHS1" => false,
            b"DHS2" => true,
            _ => return Err(invalid("unknown surface contract version")),
        };
        let width = bounded(&mut stream, 512)?;
        let height = bounded(&mut stream, 512)?;
        if width == 0 || height == 0 {
            return Err(invalid("empty map dimensions"));
        }
        let spawn = [
            finite(&mut stream)?,
            finite(&mut stream)?,
            finite(&mut stream)?,
        ];
        let room_count = bounded(&mut stream, 4096)?;
        let door_count = bounded(&mut stream, 4096)?;
        let facade_count = bounded(&mut stream, 32768)?;
        let arena_sky = if arena {
            Some([u32::from_le_bytes(read(&mut stream)?),u32::from_le_bytes(read(&mut stream)?)])
        } else {None};
        if room_count == 0 {
            return Err(invalid("map has no room definitions"));
        }
        let mut rooms = Vec::with_capacity(room_count);
        for _ in 0..room_count {
            let mut key = vec![0; bounded(&mut stream, 256)?];
            stream.read_exact(&mut key)?;
            let key = String::from_utf8(key).map_err(|_| invalid("room ID is not UTF-8"))?;
            if key.is_empty() || rooms.contains(&key) {
                return Err(invalid("room ID is empty or duplicated"));
            }
            rooms.push(key);
        }
        let mut cells = Vec::with_capacity(width * height);
        let mut wall_heights = if arena {Vec::with_capacity(width*height)} else {Vec::new()};
        for _ in 0..width * height {
            let tile = integer(&mut stream)?;
            let room = bounded(&mut stream, room_count - 1)?;
            let floor_day = integer(&mut stream)?;
            let floor_night = integer(&mut stream)?;
            let ceiling = integer(&mut stream)?;
            let wall = integer(&mut stream)?;
            let exterior = match read::<1>(&mut stream)?[0] {
                0 => false,
                1 => true,
                _ => return Err(invalid("noncanonical exterior value")),
            };
            if exterior && ceiling >= 0 {
                return Err(invalid("exterior tile has an indoor ceiling"));
            }
            if arena {
                let height = f32::from_le_bytes(read(&mut stream)?);
                if !(0.75..=3.0).contains(&height) {return Err(invalid("invalid arena wall height"));}
                wall_heights.push(height);
            }
            cells.push(Cell {
                tile,
                room,
                floor_day,
                floor_night,
                ceiling: (ceiling >= 0).then_some(ceiling),
                wall,
                exterior,
            });
        }
        let mut doors = Vec::with_capacity(door_count);
        for _ in 0..door_count {
            let x = bounded(&mut stream, width - 1)?;
            let y = bounded(&mut stream, height - 1)?;
            let w = bounded(&mut stream, width - x)?;
            let h = bounded(&mut stream, height - y)?;
            if w == 0 || h == 0 {
                return Err(invalid("empty door footprint"));
            }
            doors.push(Door {
                x,
                y,
                width: w,
                height: h,
            });
        }
        let mut facades = Vec::with_capacity(facade_count);
        for _ in 0..facade_count {
            let mut vertices = [[0.0; 3]; 4];
            for component in vertices.iter_mut().flatten() {
                *component = finite(&mut stream)?;
            }
            let day_argb = u32::from_le_bytes(read(&mut stream)?);
            let night_argb = u32::from_le_bytes(read(&mut stream)?);
            let shade = finite(&mut stream)?;
            let alpha = f32::from_le_bytes(read(&mut stream)?);
            let uv_origin = [finite(&mut stream)?, finite(&mut stream)?];
            let material = read::<1>(&mut stream)?[0];
            if !(0.0..=1.0).contains(&alpha) || material > 2 {
                return Err(invalid("unknown facade material or opacity"));
            }
            facades.push(Facade {
                vertices,
                day_argb,
                night_argb,
                shade,
                alpha,
                uv_origin,
                material,
            });
        }
        if stream.position() != bytes.len() as u64 {
            return Err(invalid("unexpected trailing surface data"));
        }
        let (sx, sy) = (spawn[0].floor(), spawn[1].floor());
        if sx < 0.0 || sy < 0.0 || sx >= width as f64 || sy >= height as f64 {
            return Err(invalid("spawn is outside the map"));
        }
        if cells[sy as usize * width + sx as usize].tile != 0 {
            return Err(invalid("spawn occupies solid geometry"));
        }
        Ok(Self {
            width,
            height,
            spawn,
            rooms,
            cells,
            doors,
            facades,
            arena_sky,
            wall_heights,
            layout: Default::default(),
        })
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn fixture() -> (Vec<u8>, usize) {
        let mut bytes = b"DHS1".to_vec();
        bytes.extend(1i32.to_le_bytes());
        bytes.extend(1i32.to_le_bytes());
        for value in [0.5f64, 0.5, 0.0] {
            bytes.extend(value.to_le_bytes());
        }
        for value in [1i32, 0, 0, 4] {
            bytes.extend(value.to_le_bytes());
        }
        bytes.extend(b"yard");
        let start = bytes.len();
        for value in [0i32, 0, 1, 2, -1, 3] {
            bytes.extend(value.to_le_bytes());
        }
        bytes.push(1);
        (bytes, start)
    }

    #[test]
    fn outdoor_tile_has_no_ceiling() {
        let (bytes, _) = fixture();
        let scene = Scene::decode(&bytes).unwrap();
        assert_eq!(scene.rooms[scene.cells[0].room], "yard");
        assert!(scene.cells[0].exterior);
        assert_eq!(scene.cells[0].ceiling, None);
        assert_eq!(scene.cells[0].floor_night, 2);
    }

    #[test]
    fn refuses_invalid_geometry() {
        let (bytes, start) = fixture();
        let mut wrong_ceiling = bytes.clone();
        wrong_ceiling[start + 16..start + 20].copy_from_slice(&2i32.to_le_bytes());
        assert!(Scene::decode(&wrong_ceiling).is_err());
        let mut wrong_room = bytes.clone();
        wrong_room[start + 4..start + 8].copy_from_slice(&1i32.to_le_bytes());
        assert!(Scene::decode(&wrong_room).is_err());
        let mut solid_spawn = bytes.clone();
        solid_spawn[start..start + 4].copy_from_slice(&1i32.to_le_bytes());
        assert!(Scene::decode(&solid_spawn).is_err());
        assert!(Scene::decode(&bytes[..bytes.len() - 1]).is_err());
        let mut trailing = bytes;
        trailing.push(0);
        assert!(Scene::decode(&trailing).is_err());
    }
}
