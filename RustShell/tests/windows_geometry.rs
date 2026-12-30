use death_hand_lite_shell::{
    Scene,
    geometry::{Plane, PlaneProjection, SurfaceMaterial, WallGrid},
};
use std::fs;
use std::path::Path;

fn verify(root: &Path, map: &str) {
    let scene = Scene::decode(&fs::read(root.join(format!("{map}.dhs"))).unwrap()).unwrap();
    let reference = fs::read_to_string(root.join(format!("{map}.walls"))).unwrap();
    let mut rows = reference.lines();
    assert_eq!(rows.next(), Some("DHW1"));
    let mut grid = WallGrid::new(&scene, true);
    let mut states = 0;
    let mut tiles = 0;
    let mut blocked = 0;
    let mut rays = 0;
    let mut plane = None;
    let mut planes = 0;
    let mut samples = 0;
    let mut exposed_sky = 0;
    for (index, row) in rows.enumerate() {
        let location = format!("{map}:{} ({row})", index + 2);
        let fields: Vec<_> = row.split_ascii_whitespace().collect();
        let int = |index: usize| fields[index].parse::<i32>().unwrap();
        let float = |index: usize| fields[index].parse::<f64>().unwrap();
        match fields[0] {
            "doors" => {
                let state = int(1) as usize;
                assert_eq!(state, states);
                states += 1;
                for door in 0..scene.doors.len() {
                    assert!(
                        grid.set_door_open(
                            door,
                            state == 1 || (state >= 2 && door % 2 == state % 2)
                        )
                    );
                }
                assert!(
                    !grid.blocks_radius([scene.spawn[0], scene.spawn[1]], 0.2),
                    "{location}: spawn"
                );
            }
            "tile" => {
                assert_eq!(grid.tile_at(int(1), int(2)), int(3), "{location}");
                tiles += 1;
            }
            "block" => {
                assert_eq!(
                    grid.blocks_radius([float(1), float(2)], float(3)),
                    int(4) == 1,
                    "{location}"
                );
                blocked += 1;
            }
            "ray" => {
                let hit = grid.cast_wall([float(1), float(2)], [float(3), float(4)]);
                if int(5) == 0 {
                    assert!(hit.is_none(), "{location}, got {hit:?}");
                } else {
                    let hit = hit.unwrap_or_else(|| panic!("{location}: missing ray hit"));
                    assert_eq!(
                        (hit.tile, hit.cell, hit.x_side),
                        (int(5), [int(6), int(7)], int(8) == 1),
                        "{location}"
                    );
                    for (actual, field) in [
                        (hit.distance, 9),
                        (hit.world[0], 10),
                        (hit.world[1], 11),
                        (hit.offset, 12),
                    ] {
                        assert!(
                            (actual - float(field)).abs() < 1e-9,
                            "{location}: field {field} got {actual}"
                        );
                    }
                }
                rays += 1;
            }
            "plane" => {
                plane = Some(PlaneProjection::new(
                    [float(1), float(2)],
                    float(3),
                    float(4),
                    int(5),
                    int(6),
                    [int(7) as usize, int(8) as usize],
                    int(9) == 1,
                ));
                planes += 1;
            }
            "skip" => {
                assert!(
                    plane
                        .as_ref()
                        .unwrap()
                        .sample(int(1) as usize, int(2) as usize)
                        .is_none(),
                    "{location}"
                );
                samples += 1;
            }
            "sample" => {
                let sample = plane
                    .as_ref()
                    .unwrap()
                    .sample(int(1) as usize, int(2) as usize)
                    .unwrap_or_else(|| panic!("{location}: no plane sample"));
                assert_eq!(
                    sample.plane,
                    if int(3) == 1 {
                        Plane::Floor
                    } else {
                        Plane::Ceiling
                    },
                    "{location}"
                );
                assert!((sample.world[0] - float(4)).abs() < 1e-9, "{location}");
                assert!((sample.world[1] - float(5)).abs() < 1e-9, "{location}");
                for (night, field) in [(false, 6), (true, 7)] {
                    let material = match int(field) {
                        -3 => SurfaceMaterial::OutsideMap,
                        -2 => SurfaceMaterial::Sky,
                        n if n < 0 => SurfaceMaterial::ColorOnly,
                        n => SurfaceMaterial::Atlas(n),
                    };
                    assert_eq!(sample.material(&scene, night), material, "{location}");
                    if material == SurfaceMaterial::Sky {
                        exposed_sky += 1;
                    }
                }
                samples += 1;
            }
            other => panic!("{location}: unknown row type {other}"),
        }
    }
    assert_eq!(states, 4);
    assert_eq!(tiles, (scene.width + 2) * (scene.height + 2) * states);
    assert!(blocked > 0 && rays > 0);
    assert!(planes > 0 && samples > 0);
    if map == "colditz" {
        assert!(exposed_sky > 0, "no indoor/outdoor boundary was exercised");
    }
    println!(
        "{map}: {tiles} tile, {blocked} radius collision, {rays} ray and {samples} plane samples across {planes} camera setups matched Windows"
    );
}

// Run explicitly via Test-AndroidGeometryParity.ps1 against fresh Windows exports.
#[test]
#[ignore = "needs freshly exported DHLITE_WINDOWS_REFERENCE_DIR"]
fn matches_windows_map_export() {
    let root = std::env::var("DHLITE_WINDOWS_REFERENCE_DIR").expect("DHLITE_WINDOWS_REFERENCE_DIR");
    for map in ["bunker", "colditz"] {
        verify(Path::new(&root), map);
    }
}
