use std::ffi::c_void;

const STD_OUTPUT_HANDLE: u32 = (-11i32) as u32;
const STD_ERROR_HANDLE: u32 = (-12i32) as u32;
const ATTACH_PARENT_PROCESS: u32 = u32::MAX;

#[link(name = "kernel32")]
unsafe extern "system" {
    fn AttachConsole(process_id: u32) -> i32;
    fn GetStdHandle(kind: u32) -> *mut c_void;
    fn SetStdHandle(kind: u32, handle: *mut c_void) -> i32;
}

#[link(name = "user32")]
unsafe extern "system" {
    fn MessageBoxW(window: *mut c_void, text: *const u16, title: *const u16, flags: u32) -> i32;
}

pub fn connect_diagnostic_output() {
    // Never create a console. Keep the caller's redirected handles when present.
    unsafe {
        let output = GetStdHandle(STD_OUTPUT_HANDLE);
        let error = GetStdHandle(STD_ERROR_HANDLE);
        let present = |handle: *mut c_void| !handle.is_null() && handle as isize != -1;
        if (!present(output) || !present(error)) && AttachConsole(ATTACH_PARENT_PROCESS) != 0 {
            if present(output) {
                SetStdHandle(STD_OUTPUT_HANDLE, output);
            }
            if present(error) {
                SetStdHandle(STD_ERROR_HANDLE, error);
            }
        }
    }
}

pub fn show_launch_error(error: &str) {
    let message: Vec<u16> = format!("Death Hand Lite could not start.\n\n{error}")
        .encode_utf16()
        .chain([0])
        .collect();
    let title: Vec<u16> = "Death Hand Lite".encode_utf16().chain([0]).collect();
    // MB_ICONERROR; strings are terminated and live through the synchronous call.
    unsafe { MessageBoxW(std::ptr::null_mut(), message.as_ptr(), title.as_ptr(), 0x10) };
}
