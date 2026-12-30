//! Read only the files used by LiteSaveTransfer.Snapshot. Never call the
//! old store's recovery path: it can rotate or rewrite the user's files.
use super::{LIMIT, MAX_PROFILES, Preview, invalid};
use serde_json::{Value, json};
use std::{
    collections::BTreeMap,
    fs,
    io::{self, Read},
    os::windows::fs::{MetadataExt, OpenOptionsExt},
    path::{Path, PathBuf},
};

const PRIVATE: [&str; 10] = [
    "Token",
    "TokenProtected",
    "UserId",
    "ServerCode",
    "ServerUrl",
    "TrustedLanOrigin",
    "TokenServerOrigin",
    "ServerPrivacyOrigin",
    "RememberServerSession",
    "DisplayDevice",
];

fn clean(body: &str) -> String {
    body.lines()
        .filter(|line| {
            line.split_once('=').is_some_and(|(key, _)| {
                !key.trim().is_empty()
                    && !PRIVATE.iter().any(|s| key.trim().eq_ignore_ascii_case(s))
            })
        })
        .collect::<Vec<_>>()
        .join("\r\n")
}

type Files = BTreeMap<PathBuf, (u64, u64, u64)>;
fn regular(path: &Path, directory: bool) -> io::Result<Option<fs::Metadata>> {
    match fs::symlink_metadata(path) {
        Ok(m) if m.is_dir() == directory && m.file_attributes() & 0x400 == 0 => Ok(Some(m)),
        Ok(_) => Err(io::Error::other(
            "Unexpected linked or invalid Lite profile path",
        )),
        Err(e) if e.kind() == io::ErrorKind::NotFound => Ok(None),
        Err(e) => Err(e),
    }
}
// Discovery is metadata only. Do not read profiles, PINs or world data until
// the user chooses the copy option. Reject junctions just like the importer.
pub(crate) fn available(root: &Path) -> io::Result<bool> {
    let profiles = root.join("profiles");
    if regular(root, true)?.is_none() || regular(&profiles, true)?.is_none() {
        return Ok(false);
    }
    for entry in fs::read_dir(profiles)? {
        let path = entry?.path();
        if path.extension().is_some_and(|ext| ext.eq_ignore_ascii_case("txt"))
            && regular(&path, false)?.is_some()
        {
            return Ok(true);
        }
    }
    Ok(false)
}

fn inventory(root: &Path) -> io::Result<Files> {
    let profiles = root.join("profiles");
    if regular(root, true)?.is_none() || regular(&profiles, true)?.is_none() {
        return Err(io::Error::other("No earlier Windows Lite profiles found"));
    }
    let mut paths = Vec::new();
    for item in fs::read_dir(&profiles)? {
        let path = item?.path();
        if path
            .extension()
            .is_some_and(|s| s.eq_ignore_ascii_case("txt"))
        {
            paths.push(path.with_extension("pin"));
            paths.push(path.with_extension("achievements"));
            paths.push(path);
            if paths.len() > 3 * MAX_PROFILES {
                return Err(io::Error::other("Too many profiles to import together"));
            }
        }
    }
    if paths.is_empty() {
        return Err(io::Error::other("No earlier Windows Lite profiles found"));
    }
    let offline = root.join("offline_json");
    if regular(&offline, true)?.is_some() {
        let world = offline.join("local_state.json");
        if offline.join("local_state.json.tmp").try_exists()?
            || (!world.try_exists()? && offline.join("local_state.json.bak").try_exists()?)
        {
            return Err(io::Error::other(
                "Finish saving or recover the earlier Lite world first",
            ));
        }
        paths.push(world);
    }
    let mut files = Files::new();
    let mut remaining = LIMIT;
    for path in paths {
        if let Some(m) = regular(&path, false)? {
            remaining = remaining.checked_sub(m.len()).ok_or_else(too_large)?;
            files.insert(path, (m.len(), m.creation_time(), m.last_write_time()));
        }
    }
    Ok(files)
}
fn too_large() -> io::Error {
    io::Error::other("Windows transfer exceeds 64 MiB. Nothing imported.")
}
fn text(files: &Files, path: &Path) -> io::Result<Option<String>> {
    let Some(&(len, _, _)) = files.get(path) else {
        return Ok(None);
    };
    let mut data = Vec::new();
    fs::OpenOptions::new()
        .read(true)
        .share_mode(1)
        .open(path)?
        .take(len + 1)
        .read_to_end(&mut data)?;
    if data.len() as u64 != len {
        return Err(changed());
    }
    let value = String::from_utf8(data).map_err(|_| invalid())?;
    Ok(Some(value.trim_start_matches('\u{feff}').to_owned()))
}
fn changed() -> io::Error {
    io::Error::other("Earlier save changed. Close the earlier game and retry.")
}
pub(in crate::unified) fn preview(root: &Path, stamp: String) -> io::Result<Preview> {
    let files = inventory(root)?;
    let state = root.join("offline_json/local_state.json");
    let world = match text(&files, &state)? {
        Some(raw) => {
            let w: Value = serde_json::from_str(&raw)?;
            if !w["users"]
                .as_object()
                .is_some_and(|u| u.values().all(Value::is_object))
                || !w["runs"]
                    .as_array()
                    .is_some_and(|r| r.iter().all(Value::is_object))
            {
                return Err(invalid());
            }
            w
        }
        None => {
            json!({"users":{},"runs":[],"totalMinedGold":"0","blockHeight":0,"lastMiningAt":stamp})
        }
    };
    let mut people = Vec::new();
    let mut paths: Vec<_> = files
        .keys()
        .filter(|p| p.extension().is_some_and(|s| s.eq_ignore_ascii_case("txt")))
        .collect();
    paths.sort_by_cached_key(|p| p.file_name().unwrap().to_string_lossy().to_lowercase());
    for path in paths {
        let id = path
            .file_stem()
            .and_then(|s| s.to_str())
            .ok_or_else(invalid)?;
        let body = clean(&text(&files, path)?.ok_or_else(changed)?);
        let name = body
            .lines()
            .find_map(|s| s.strip_prefix("Username="))
            .ok_or_else(invalid)?;
        let pin = text(&files, &path.with_extension("pin"))?;
        let earned = text(&files, &path.with_extension("achievements"))?.unwrap_or_default();
        let awards: Vec<_> = earned.lines().filter(|s| !s.is_empty()).collect();
        people.push(json!({"Id":id,"Name":name,"Data":body,"Pin":pin,"Achievements":awards}));
    }
    if files != inventory(root)? {
        return Err(changed());
    }
    let mut doc = json!({"Format":"DeathHandLite.Windows.Save.1","ExportedUtc":stamp});
    doc["Profiles"] = Value::Array(people);
    doc["World"] = world;
    let raw = serde_json::to_vec(&doc)?;
    if raw.len() as u64 > LIMIT {
        return Err(too_large());
    }
    Preview::from_data(raw)
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn excludes_legacy_credentials_and_machine_settings() {
        assert_eq!(
            clean(
                "ProfileId=A\nUsername=A\n toKEN =private\nTokenProtected=x\nServerURL=url\nDisplayDevice=monitor\nBestScore=12\n"
            ),
            "ProfileId=A\r\nUsername=A\r\nBestScore=12"
        );
    }
}
