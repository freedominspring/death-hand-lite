//! Delegate drafts to the user's mail app. No network client, user data or file attachments.
pub(super) const ADDRESS: &str = "joseph@melodiumhouse.com";
const BUILD: &str = include_str!("../../../../Client/buildnumber.txt");

pub(super) fn subject(bug: bool) -> String {
    let topic = if bug { "Bug report" } else { "Suggestion" };
    format!("Death Hand Lite - {topic} - Windows {}", BUILD.trim())
}

fn mailto(bug: bool) -> String {
    let body = if bug {
        "Map and mode:\r\n\r\nWhat happened:\r\n\r\nWhat I expected:\r\n\r\nSteps to reproduce:\r\n"
    } else {
        "My suggestion:\r\n\r\nHow it would improve the game:\r\n"
    };
    let encode = |text: &str| {
        use std::fmt::Write;
        let mut out = String::new();
        for b in text.bytes() {
            if b.is_ascii_alphanumeric() || b"-._~".contains(&b) {
                out.push(b as char);
            } else {
                write!(out, "%{b:02X}").unwrap();
            }
        }
        out
    };
    format!(
        "mailto:{ADDRESS}?subject={}&body={}",
        encode(&subject(bug)),
        encode(body)
    )
}

#[link(name = "shell32")]
unsafe extern "system" {
    fn ShellExecuteW(
        hwnd: isize,
        operation: *const u16,
        file: *const u16,
        parameters: *const u16,
        directory: *const u16,
        show: i32,
    ) -> isize;
}

pub(super) fn compose(bug: bool) -> bool {
    use std::ptr::null;
    let uri: Vec<u16> = mailto(bug).encode_utf16().chain([0]).collect();
    // A fixed mailto URI only. Do not pass the text through cmd or PowerShell.
    unsafe { ShellExecuteW(0, null(), uri.as_ptr(), null(), null(), 1) > 32 }
}

#[test]
fn drafts_are_addressed_versioned_and_not_sent() {
    for bug in [false, true] {
        let uri = mailto(bug);
        assert!(uri.starts_with("mailto:joseph@melodiumhouse.com?subject=Death%20Hand%20Lite"));
        assert!(uri.contains(if bug { "Bug%20report" } else { "Suggestion" }));
        assert!(uri.contains(&BUILD.trim().replace('+', "%2B")));
        assert!(uri.contains("%0D%0A"));
        assert_eq!(uri.matches('&').count(), 1);
        assert!(!uri.bytes().any(|b| b.is_ascii_whitespace()));
    }
}
