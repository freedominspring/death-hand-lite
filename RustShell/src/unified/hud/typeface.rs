//! Rasterize the Windows menu face once per GL context. The fixed layout
//! units remain valid for dense tables, button hit regions and split HUDs.
use windows_sys::Win32::Graphics::Gdi::*;

pub(super) const SIDE: usize = 64;
pub(super) const WIDTH: usize = SIDE * 16;
pub(super) const HEIGHT: usize = SIDE * 8;

struct Sheet {
    dc: HDC,
    bitmap: HBITMAP,
    font: HFONT,
}
impl Drop for Sheet {
    fn drop(&mut self) {
        unsafe {
            DeleteDC(self.dc);
            DeleteObject(self.font);
            DeleteObject(self.bitmap);
        }
    }
}

pub(super) struct Typeface {
    pub pixels: Vec<u8>,
    pub glyphs: [[f32; 4]; 128],
    pub menu: [[f32; 4]; 128],
}

pub(super) fn build() -> Option<Typeface> {
    let mut info: BITMAPINFO = unsafe { std::mem::zeroed() };
    info.bmiHeader.biSize = size_of::<BITMAPINFOHEADER>() as _;
    info.bmiHeader.biWidth = WIDTH as _;
    info.bmiHeader.biHeight = -(HEIGHT as i32);
    info.bmiHeader.biPlanes = 1;
    info.bmiHeader.biBitCount = 32;
    let mut bits = std::ptr::null_mut();
    let face: Vec<_> = "Segoe UI".encode_utf16().chain([0]).collect();
    unsafe {
        let mut sheet = Sheet {
            dc: CreateCompatibleDC(0),
            bitmap: 0,
            font: 0,
        };
        let dc = sheet.dc;
        if dc == 0 {
            return None;
        }
        sheet.bitmap = CreateDIBSection(dc, &info, DIB_RGB_COLORS, &mut bits, 0, 0);
        sheet.font = CreateFontW(
            -47,
            0,
            0,
            0,
            700,
            0,
            0,
            0,
            1,
            0,
            0,
            ANTIALIASED_QUALITY as u32,
            0,
            face.as_ptr(),
        );
        if bits.is_null()
            || sheet.bitmap == 0
            || sheet.font == 0
            || SelectObject(dc, sheet.bitmap) == 0
            || SelectObject(dc, sheet.font) == 0
        {
            return None;
        }
        bits.cast::<u8>().write_bytes(0, WIDTH * HEIGHT * 4);
        SetTextColor(dc, 0xffffff);
        SetBkColor(dc, 0);
        for i in 33..=126_u16 {
            let x = (i % 16) as i32 * SIDE as i32;
            let y = (i / 16) as i32 * SIDE as i32;
            if TextOutW(dc, x + 5, y + 1, &i, 1) == 0 {
                return None;
            }
        }
        if GdiFlush() == 0 {
            return None;
        }
        let rgba = std::slice::from_raw_parts(bits.cast::<u32>(), WIDTH * HEIGHT);
        let mut pixels: Vec<u8> = rgba.iter().map(|p| *p as u8).collect();
        // The old solid-rectangle UV addresses the centre of this block.
        for y in 0..8 {
            pixels[y * WIDTH..y * WIDTH + 8].fill(255);
        }
        let mut glyphs = [[0.; 4]; 128];
        let mut menu = [[0.; 4]; 128];
        for (i, box_uv) in glyphs.iter_mut().enumerate().take(127).skip(33) {
            let (x, y) = (i % 16 * SIDE, i / 16 * SIDE);
            let mut l = x + SIDE;
            let mut r = x;
            for v in y..y + SIDE {
                for u in x..x + SIDE {
                    if pixels[v * WIDTH + u] > 0 {
                        l = l.min(u);
                        r = r.max(u + 1);
                    }
                }
            }
            if l >= r {
                return None;
            }
            let mid = (l + r) as f32 * 0.5;
            menu[i] = [
                l.saturating_sub(1).max(x) as f32 / WIDTH as f32,
                (y + 8) as f32 / HEIGHT as f32,
                (r + 1).min(x + SIDE) as f32 / WIDTH as f32,
                (y + 59) as f32 / HEIGHT as f32,
            ];
            let half = ((r - l) as f32 * 0.5 + 1.).max(15.);
            *box_uv = [
                (mid - half).max(x as f32) / WIDTH as f32,
                (y + 8) as f32 / HEIGHT as f32,
                (mid + half).min((x + SIDE) as f32) / WIDTH as f32,
                (y + 52) as f32 / HEIGHT as f32,
            ];
        }
        Some(Typeface { pixels, glyphs, menu })
    }
}
