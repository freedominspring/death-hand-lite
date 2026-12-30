//! Decode packaged PNGs once with the Windows codec, then draw only from GL.
use crate::{desktop_gl as gl, world_renderer::Renderer};
use std::{os::windows::ffi::OsStrExt, path::Path, ptr};
use windows_sys::Win32::Graphics::GdiPlus::{
    BitmapData, GdipBitmapLockBits, GdipBitmapUnlockBits, GdipCreateBitmapFromFile,
    GdipDisposeImage, GdipGetImageHeight, GdipGetImageWidth, GdiplusShutdown, GdiplusStartup,
    GdiplusStartupInput, GpBitmap, ImageLockModeRead, Rect,
};

struct Codec(usize);
struct Image(*mut GpBitmap);
impl Drop for Codec {
    fn drop(&mut self) {
        unsafe { GdiplusShutdown(self.0) }
    }
}
impl Drop for Image {
    fn drop(&mut self) {
        unsafe {
            GdipDisposeImage(self.0);
        }
    }
}

pub fn upload(
    renderer: &mut Renderer,
    root: &Path,
    textures: &[(usize, String)],
) -> Result<(), String> {
    let startup = GdiplusStartupInput {
        GdiplusVersion: 1,
        DebugEventCallback: 0,
        SuppressBackgroundThread: 0,
        SuppressExternalCodecs: 1,
    };
    let mut token = 0;
    if unsafe { GdiplusStartup(&mut token, &startup, ptr::null_mut()) } != 0 {
        return Err("PNG codec unavailable".into());
    }
    let _codec = Codec(token);
    let mut limit = 0;
    unsafe {
        gl::GetIntegerv(gl::MAX_TEXTURE_SIZE, &mut limit);
    }
    for (slot, relative) in textures {
        let path = root.join(relative);
        let wide: Vec<_> = path.as_os_str().encode_wide().chain(Some(0)).collect();
        let mut raw = ptr::null_mut();
        // Renderer::reset_scene frees these before a different scene reuses the slots.
        unsafe {
            if GdipCreateBitmapFromFile(wide.as_ptr(), &mut raw) != 0 || raw.is_null() {
                return Err(format!("Cannot decode {}", path.display()));
            }
            let image = Image(raw);
            let (mut w, mut h) = (0, 0);
            if GdipGetImageWidth(image.0, &mut w) != 0
                || GdipGetImageHeight(image.0, &mut h) != 0
                || w.min(h) == 0
                || w.max(h) > limit.min(8192) as u32
            {
                return Err(format!("Invalid size for {relative}"));
            }
            if matches!(*slot, 270..324 | 384..408) && (w,h) != (2048,320) {
                return Err(format!("Invalid eight-view sheet {relative}: {w}x{h}"));
            }
            let rect = Rect {
                X: 0,
                Y: 0,
                Width: w as i32,
                Height: h as i32,
            };
            let mut data: BitmapData = std::mem::zeroed();
            const ARGB32: i32 = 0x26200a;
            if GdipBitmapLockBits(image.0, &rect, ImageLockModeRead as u32, ARGB32, &mut data) != 0
            {
                return Err(format!("Cannot read {relative}"));
            }
            if data.Scan0.is_null()
                || data.Stride != rect.Width * 4
                || data.Width != w
                || data.Height != h
            {
                GdipBitmapUnlockBits(image.0, &mut data);
                return Err(format!("Unexpected row layout for {relative}"));
            }
            let mut id = 0;
            gl::GenTextures(1, &mut id);
            gl::BindTexture(gl::TEXTURE_2D, id);
            for param in [gl::TEXTURE_MIN_FILTER, gl::TEXTURE_MAG_FILTER] {
                gl::TexParameteri(gl::TEXTURE_2D, param, gl::NEAREST as i32);
            }
            for param in [gl::TEXTURE_WRAP_S, gl::TEXTURE_WRAP_T] {
                gl::TexParameteri(gl::TEXTURE_2D, param, gl::CLAMP_TO_EDGE as i32);
            }
            gl::TexImage2D(
                gl::TEXTURE_2D,
                0,
                gl::RGBA8 as i32,
                rect.Width,
                rect.Height,
                0,
                gl::BGRA,
                gl::UNSIGNED_BYTE,
                data.Scan0,
            );
            GdipBitmapUnlockBits(image.0, &mut data);
            if *slot == 0 {
                gl::TexParameteri(gl::TEXTURE_2D, gl::TEXTURE_MAG_FILTER, gl::LINEAR as i32);
                gl::TexParameteri(gl::TEXTURE_2D, gl::TEXTURE_MAX_LEVEL, 3);
                gl::GenerateMipmap(gl::TEXTURE_2D);
                gl::TexParameteri(
                    gl::TEXTURE_2D,
                    gl::TEXTURE_MIN_FILTER,
                    gl::LINEAR_MIPMAP_LINEAR as i32,
                );
            }
            let err = gl::GetError();
            if err != gl::NO_ERROR {
                return Err(format!("Upload {relative}: GL 0x{err:x}"));
            }
            renderer.set_texture(*slot, id, rect.Width, rect.Height);
        }
    }
    Ok(())
}
