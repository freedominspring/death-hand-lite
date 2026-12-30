#![cfg_attr(windows, windows_subsystem = "windows")]

use death_hand_lite_shell::Scene;
use std::fs;
use std::io::{Read, Result};
use std::path::Path;
use std::process::ExitCode;

#[cfg(all(windows, not(feature = "unified")))]
mod game_host;
#[cfg(windows)]
mod windows;

#[cfg(windows)]
mod windows_startup;

#[cfg(all(windows, feature = "unified"))]
#[allow(unsafe_op_in_unsafe_fn)] // gl_generator 0.14 emits pre-2024 bindings.
mod desktop_gl {
    include!(concat!(env!("OUT_DIR"), "/gl33.rs"));
}
#[cfg(all(windows, feature = "unified"))]
mod hit_marker;
#[cfg(all(windows, feature = "unified"))]
mod live_board;
#[cfg(all(windows, feature = "unified"))]
mod world_renderer;
#[cfg(all(windows, feature = "unified"))]
mod unified;

#[cfg(windows)]
#[unsafe(no_mangle)]
pub static NvOptimusEnablement: u32 = 1;

#[cfg(windows)]
#[unsafe(no_mangle)]
pub static AmdPowerXpressRequestHighPerformance: u32 = 1;

fn load(path: &Path) -> Result<Scene> {
    let mut bytes = Vec::new();
    fs::File::open(path)?
        .take((16 * 1024 * 1024 + 1) as u64)
        .read_to_end(&mut bytes)?;
    Scene::decode(&bytes)
}

fn inspect(path: &Path) -> Result<()> {
    let scene = load(path)?;
    let outdoor = scene.cells.iter().filter(|cell| cell.exterior).count();
    let ceilings = scene
        .cells
        .iter()
        .filter(|cell| cell.ceiling.is_some())
        .count();
    println!(
        "{}: {}x{}, {} rooms, {} door footprints, {} facade surfaces, {} exterior tiles, {} ceiling tiles",
        path.display(),
        scene.width,
        scene.height,
        scene.rooms.len(),
        scene.doors.len(),
        scene.facades.len(),
        outdoor,
        ceilings
    );
    println!("  authored spawn: {:?}", scene.spawn);
    Ok(())
}

#[cfg(all(windows, feature = "unified"))]
fn game_data(base: &Path) -> std::path::PathBuf {
    // The raw exporter uses data/. Setup reserves that name for private saves.
    let installed = base.join("GameData");
    if installed.exists() || base.join("VERSION.txt").exists() {
        installed
    } else {
        base.join("data")
    }
}

fn main() -> ExitCode {
    let paths: Vec<_> = std::env::args_os().skip(1).collect();
    #[cfg(windows)]
    let play = paths.first().is_none_or(|arg| arg == "--play");
    #[cfg(windows)]
    if !play {
        windows_startup::connect_diagnostic_output();
    }
    // The unified binary must run even on a machine with no legacy engine.
    // Keep its data and writable career store separate from the release.
    #[cfg(all(windows, feature = "unified"))]
    if play {
        let result = (|| -> std::result::Result<(),String> {
            let exe=std::env::current_exe().map_err(|e|e.to_string())?;
            let base=exe.parent().ok_or("Missing game folder")?;
            let mut args = vec![std::ffi::OsString::from("--rust-play")];
            if paths.len()==3 {
                args.extend_from_slice(&paths[1..]);
            } else if paths.len()<=1 {
                args.push(game_data(base).into_os_string());
                args.push(base.join("RustProfiles").into_os_string());
            } else {
                return Err("Rust build: expected --play [data-directory profile-directory]".into());
            }
            unified::run(&args, paths.len() <= 1 && base.join("GameData").is_dir())
        })();
        return match result {
            Ok(())=>ExitCode::SUCCESS,
            Err(e)=>{windows_startup::show_launch_error(&e); ExitCode::FAILURE}
        };
    }
    #[cfg(all(windows, feature = "unified"))]
    if matches!(paths.first().and_then(|v|v.to_str()),Some("--rust-match"|"--verify-rust-match"|"--rust-play"|"--verify-rust-lobby"|"--rust-import"|"--rust-import-profiles"|"--rust-export"|"--rust-restore")) {
        let mut paths = paths;
        if paths.len() == 1 && paths[0] == "--verify-rust-lobby" {
            match std::env::current_exe() {
                Ok(exe) => paths.push(game_data(exe.parent().unwrap()).into_os_string()),
                Err(e) => { eprintln!("Cannot locate installed game: {e}"); return ExitCode::FAILURE; }
            }
        }
        return match unified::run(&paths, false) {
            Ok(()) => ExitCode::SUCCESS,
            Err(e) => { eprintln!("Rust match: {e}"); ExitCode::FAILURE }
        };
    }
    #[cfg(windows)]
    if paths.len() == 1 && paths[0] == "--gpu-info" {
        return match windows::gpu_info() {
            Ok(info) => {
                println!("{info}");
                ExitCode::SUCCESS
            }
            Err(error) => {
                eprintln!("Death Hand Lite: {error}");
                ExitCode::FAILURE
            }
        };
    }
    #[cfg(all(windows, not(feature = "unified")))]
    if paths.is_empty()
        || paths[0] == "--play"
        || paths[0] == "--smoke-game"
        || paths[0] == "--test-exit-window"
    {
        let result = if paths.first().is_some_and(|arg| arg == "--test-exit-window") {
            if paths.len() != 3 {
                Err("Usage: --test-exit-window <engine.exe> <new-test-directory>".into())
            } else {
                game_host::play(Path::new(&paths[1]), Some(Path::new(&paths[2])))
            }
        } else if paths.first().is_some_and(|arg| arg == "--smoke-game") {
            if paths.len() != 3 {
                Err("Usage: --smoke-game <engine.exe> <new-test-directory>".into())
            } else {
                game_host::smoke(Path::new(&paths[1]), Path::new(&paths[2]))
            }
        } else if paths.len() <= 2 {
            let engine = paths.get(1).map(std::path::PathBuf::from).or_else(|| {
                std::env::current_exe()
                    .ok()
                    .map(|exe| exe.with_file_name("DeathHandLiteEngine.exe"))
            });
            match engine {
                Some(path) => game_host::play(&path, None),
                None => Err("Cannot locate the Lite engine.".into()),
            }
        } else {
            Err("Usage: --play [engine.exe]".into())
        };
        return match result {
            Ok(()) => ExitCode::SUCCESS,
            Err(error) => {
                if play {
                    windows_startup::show_launch_error(&error);
                } else {
                    eprintln!("Death Hand Lite: {error}");
                }
                ExitCode::FAILURE
            }
        };
    }
    #[cfg(windows)]
    if paths.len() == 2 && (paths[0] == "--preview" || paths[0] == "--smoke-window") {
        return match load(Path::new(&paths[1]))
            .map_err(|error| error.to_string())
            .and_then(|scene| windows::show(scene, paths[0] == "--smoke-window"))
        {
            Ok(()) => ExitCode::SUCCESS,
            Err(error) => {
                eprintln!("{error}");
                ExitCode::FAILURE
            }
        };
    }
    if paths.is_empty() {
        eprintln!("Usage: death-hand-lite-shell <exported scene.dhs> [scene.dhs ...]");
        return ExitCode::from(2);
    }
    for path in paths {
        if let Err(error) = inspect(Path::new(&path)) {
            eprintln!("{}: {error}", path.to_string_lossy());
            return ExitCode::FAILURE;
        }
    }
    ExitCode::SUCCESS
}
