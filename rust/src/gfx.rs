use std::ffi::c_void;

use windows::core::Result;
use windows::Win32::Foundation::{COLORREF, HWND, POINT, RECT, SIZE};
use windows::Win32::Graphics::Direct2D::Common::{D2D1_ALPHA_MODE_PREMULTIPLIED, D2D1_COLOR_F, D2D1_PIXEL_FORMAT};
use windows::Win32::Graphics::Direct2D::{
    D2D1CreateFactory, ID2D1DCRenderTarget, ID2D1Factory1, D2D1_FACTORY_OPTIONS, D2D1_FACTORY_TYPE_SINGLE_THREADED,
    D2D1_FEATURE_LEVEL_DEFAULT, D2D1_RENDER_TARGET_PROPERTIES, D2D1_RENDER_TARGET_TYPE_SOFTWARE,
    D2D1_RENDER_TARGET_USAGE_NONE,
};
use windows::Win32::Graphics::DirectWrite::{DWriteCreateFactory, IDWriteFactory, DWRITE_FACTORY_TYPE_SHARED};
use windows::Win32::Graphics::Dwm::DwmExtendFrameIntoClientArea;
use windows::Win32::Graphics::Dxgi::Common::DXGI_FORMAT_B8G8R8A8_UNORM;
use windows::Win32::Graphics::Gdi::{
    BitBlt, CreateCompatibleDC, CreateDIBSection, DeleteDC, DeleteObject, GdiFlush, GetDC, ReleaseDC, SelectObject,
    AC_SRC_ALPHA, AC_SRC_OVER, BITMAPINFO, BITMAPINFOHEADER, BI_RGB, BLENDFUNCTION, DIB_RGB_COLORS, HBITMAP, HDC,
    HGDIOBJ, SRCCOPY,
};
use windows::Win32::UI::Controls::MARGINS;
use windows::Win32::UI::WindowsAndMessaging::{UpdateLayeredWindow, ULW_ALPHA};

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum PresentMode {
    // Per-pixel alpha bars: Dock, TopBar, IslandStub
    LayeredAlpha,
    // Focusable sheets and thumbnail cards on a DWM glass frame
    DwmFrame,
}

pub struct D2dEngine {
    pub factory: ID2D1Factory1,
    pub dwrite: IDWriteFactory,
    dc_target: ID2D1DCRenderTarget,
}

impl D2dEngine {
    // Software target: no D3D device in the working set; DC targets read back to GDI anyway
    pub fn new() -> Result<Self> {
        let options = D2D1_FACTORY_OPTIONS::default();
        let factory: ID2D1Factory1 = unsafe { D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, Some(&options)) }?;
        let dwrite: IDWriteFactory = unsafe { DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED) }?;
        let props = D2D1_RENDER_TARGET_PROPERTIES {
            r#type: D2D1_RENDER_TARGET_TYPE_SOFTWARE,
            pixelFormat: D2D1_PIXEL_FORMAT { format: DXGI_FORMAT_B8G8R8A8_UNORM, alphaMode: D2D1_ALPHA_MODE_PREMULTIPLIED },
            dpiX: 96.0,
            dpiY: 96.0,
            usage: D2D1_RENDER_TARGET_USAGE_NONE,
            minLevel: D2D1_FEATURE_LEVEL_DEFAULT,
        };
        let dc_target = unsafe { factory.CreateDCRenderTarget(&props) }?;
        Ok(Self { factory, dwrite, dc_target })
    }

    pub fn dc_target(&self) -> &ID2D1DCRenderTarget {
        &self.dc_target
    }
}

pub fn color(r: f32, g: f32, b: f32, a: f32) -> D2D1_COLOR_F {
    D2D1_COLOR_F { r, g, b, a }
}

// Straight color in; the premultiplied target stores B,G,R scaled by A
pub fn clear_rgba(rt: &ID2D1DCRenderTarget, r: f32, g: f32, b: f32, a: f32) {
    unsafe { rt.Clear(Some(&color(r, g, b, a))) };
}

// Offscreen 32-bit top-down DIB the D2D target draws into; no pixels kept while hidden
pub struct DibSurface {
    dc: HDC,
    bitmap: HBITMAP,
    old: HGDIOBJ,
    bits: *mut u8,
    width: i32,
    height: i32,
    frame_hwnd: isize,
}

impl Default for DibSurface {
    fn default() -> Self {
        Self::new()
    }
}

impl DibSurface {
    pub fn new() -> Self {
        Self { dc: HDC::default(), bitmap: HBITMAP::default(), old: HGDIOBJ::default(), bits: std::ptr::null_mut(), width: 0, height: 0, frame_hwnd: 0 }
    }

    pub fn width(&self) -> i32 {
        self.width
    }

    pub fn height(&self) -> i32 {
        self.height
    }

    pub fn allocated_bytes(&self) -> usize {
        if self.bits.is_null() {
            0
        } else {
            self.width as usize * self.height as usize * 4
        }
    }

    pub fn ensure(&mut self, w: i32, h: i32) {
        let (w, h) = (w.max(1), h.max(1));
        if !self.bits.is_null() && self.width == w && self.height == h {
            return;
        }
        self.drop_pixels();
        let bmi = BITMAPINFO {
            bmiHeader: BITMAPINFOHEADER {
                biSize: std::mem::size_of::<BITMAPINFOHEADER>() as u32,
                biWidth: w,
                biHeight: -h,
                biPlanes: 1,
                biBitCount: 32,
                biCompression: BI_RGB.0,
                ..Default::default()
            },
            ..Default::default()
        };
        unsafe {
            let dc = CreateCompatibleDC(None);
            if dc.is_invalid() {
                return;
            }
            let mut bits: *mut c_void = std::ptr::null_mut();
            let Ok(bitmap) = CreateDIBSection(Some(dc), &bmi, DIB_RGB_COLORS, &mut bits, None, 0) else {
                let _ = DeleteDC(dc);
                return;
            };
            if bits.is_null() {
                let _ = DeleteObject(bitmap.into());
                let _ = DeleteDC(dc);
                return;
            }
            self.old = SelectObject(dc, bitmap.into());
            self.dc = dc;
            self.bitmap = bitmap;
            self.bits = bits as *mut u8;
            self.width = w;
            self.height = h;
        }
    }

    // Hidden surfaces hold zero bytes; the next show reallocates
    pub fn drop_pixels(&mut self) {
        unsafe {
            if !self.dc.is_invalid() {
                if !self.old.is_invalid() {
                    SelectObject(self.dc, self.old);
                }
                let _ = DeleteDC(self.dc);
            }
            if !self.bitmap.is_invalid() {
                let _ = DeleteObject(self.bitmap.into());
            }
        }
        self.dc = HDC::default();
        self.bitmap = HBITMAP::default();
        self.old = HGDIOBJ::default();
        self.bits = std::ptr::null_mut();
        self.width = 0;
        self.height = 0;
        self.frame_hwnd = 0;
    }

    // Binds the shared DC target to this surface only for the frame
    pub fn draw<F>(&mut self, engine: &D2dEngine, f: F) -> Result<()>
    where
        F: FnOnce(&ID2D1DCRenderTarget),
    {
        if self.bits.is_null() {
            return Ok(());
        }
        let rt = engine.dc_target();
        let rc = RECT { left: 0, top: 0, right: self.width, bottom: self.height };
        unsafe {
            rt.BindDC(self.dc, &rc)?;
            rt.BeginDraw();
            f(rt);
            let ended = rt.EndDraw(None, None);
            let _ = GdiFlush();
            ended
        }
    }

    pub fn pixels(&self) -> &[u8] {
        if self.bits.is_null() {
            return &[];
        }
        unsafe { std::slice::from_raw_parts(self.bits, self.allocated_bytes()) }
    }

    pub fn pixel_bgra(&self, x: i32, y: i32) -> [u8; 4] {
        if x < 0 || y < 0 || x >= self.width || y >= self.height {
            return [0; 4];
        }
        let i = (y as usize * self.width as usize + x as usize) * 4;
        let p = self.pixels();
        [p[i], p[i + 1], p[i + 2], p[i + 3]]
    }

    pub fn present(&mut self, hwnd: HWND, x: i32, y: i32, alpha: u8, mode: PresentMode) -> Result<()> {
        if self.bits.is_null() {
            return Ok(());
        }
        match mode {
            PresentMode::LayeredAlpha => {
                let dst = POINT { x, y };
                let size = SIZE { cx: self.width, cy: self.height };
                let src = POINT { x: 0, y: 0 };
                let blend = BLENDFUNCTION {
                    BlendOp: AC_SRC_OVER as u8,
                    BlendFlags: 0,
                    SourceConstantAlpha: alpha,
                    AlphaFormat: AC_SRC_ALPHA as u8,
                };
                unsafe {
                    UpdateLayeredWindow(hwnd, None, Some(&dst), Some(&size), Some(self.dc), Some(&src), COLORREF(0), Some(&blend), ULW_ALPHA)
                }
            }
            PresentMode::DwmFrame => {
                // Extending the frame recomposes the window: once per window, not per frame
                if self.frame_hwnd != hwnd.0 as isize {
                    let margins = MARGINS { cxLeftWidth: -1, cxRightWidth: -1, cyTopHeight: -1, cyBottomHeight: -1 };
                    unsafe { DwmExtendFrameIntoClientArea(hwnd, &margins)? };
                    self.frame_hwnd = hwnd.0 as isize;
                }
                unsafe {
                    let wdc = GetDC(Some(hwnd));
                    let r = BitBlt(wdc, 0, 0, self.width, self.height, Some(self.dc), 0, 0, SRCCOPY);
                    ReleaseDC(Some(hwnd), wdc);
                    r
                }
            }
        }
    }
}

impl Drop for DibSurface {
    fn drop(&mut self) {
        self.drop_pixels();
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use windows::core::w;
    use windows::Win32::UI::WindowsAndMessaging::{
        CreateWindowExW, DestroyWindow, WS_EX_LAYERED, WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW, WS_POPUP,
    };

    #[test]
    fn dib_surface_renders_premultiplied_alpha_and_releases_buffer_on_hide() {
        let eng = D2dEngine::new().unwrap();
        let mut surf = DibSurface::new();
        surf.ensure(120, 40);
        assert_eq!(surf.allocated_bytes(), 120 * 40 * 4);
        surf.draw(&eng, |rt| {
            // 50% white: premultiplied B,G,R land near 128 (<= A), never 255
            clear_rgba(rt, 1.0, 1.0, 1.0, 0.5);
        })
        .unwrap();
        let px = surf.pixel_bgra(60, 20);
        assert!(px[3] >= 126 && px[3] <= 129, "alpha={}", px[3]);
        assert!(px[0] <= px[3] && px[1] <= px[3] && px[2] <= px[3], "must be premultiplied: {px:?}");
        assert!(surf.pixels().as_chunks::<4>().0.iter().all(|p| p[0] <= p[3] && p[1] <= p[3] && p[2] <= p[3]), "no halo pixel anywhere");

        surf.drop_pixels();
        assert_eq!(surf.allocated_bytes(), 0);
        assert!(surf.draw(&eng, |rt| clear_rgba(rt, 0.0, 0.0, 0.0, 1.0)).is_ok(), "drawing a dropped surface is a no-op");
    }

    #[test]
    fn surface_resizes_and_shared_target_rebinds_between_surfaces() {
        let eng = D2dEngine::new().unwrap();
        let mut a = DibSurface::new();
        let mut b = DibSurface::new();
        a.ensure(10, 10);
        b.ensure(30, 6);
        a.draw(&eng, |rt| clear_rgba(rt, 1.0, 0.0, 0.0, 1.0)).unwrap();
        b.draw(&eng, |rt| clear_rgba(rt, 0.0, 0.0, 1.0, 1.0)).unwrap();
        assert_eq!(a.pixel_bgra(5, 5), [0, 0, 255, 255], "red in BGRA");
        assert_eq!(b.pixel_bgra(29, 5), [255, 0, 0, 255], "blue in BGRA");
        assert_eq!(a.pixel_bgra(99, 99), [0; 4], "out of range reads nothing");
        a.ensure(64, 64);
        assert_eq!(a.allocated_bytes(), 64 * 64 * 4);
    }

    #[test]
    fn layered_present_accepts_premultiplied_surface() {
        let eng = D2dEngine::new().unwrap();
        let mut surf = DibSurface::new();
        surf.ensure(48, 16);
        surf.draw(&eng, |rt| clear_rgba(rt, 0.2, 0.4, 0.8, 0.6)).unwrap();
        unsafe {
            // Never shown: UpdateLayeredWindow works on hidden layered windows
            let hwnd = CreateWindowExW(
                WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE,
                w!("STATIC"),
                w!("tyg-rs gfx test"),
                WS_POPUP,
                -32000,
                -32000,
                48,
                16,
                None,
                None,
                None,
                None,
            )
            .unwrap();
            let r = surf.present(hwnd, -32000, -32000, 255, PresentMode::LayeredAlpha);
            let _ = DestroyWindow(hwnd);
            r.unwrap();
        }
    }
}
