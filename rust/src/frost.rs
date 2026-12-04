use std::path::{Path, PathBuf};
use std::time::SystemTime;

use windows::core::{Result, GUID, HSTRING};
use windows::Win32::Foundation::GENERIC_READ;
use windows::Win32::Graphics::Gdi::{GetSysColor, COLOR_DESKTOP};
use windows::Win32::Graphics::Imaging::{
    CLSID_WICImagingFactory, GUID_WICPixelFormat32bppBGRA, IWICImagingFactory, WICBitmapDitherTypeNone,
    WICBitmapInterpolationModeFant, WICBitmapPaletteTypeCustom, WICDecodeMetadataCacheOnDemand,
};
use windows::Win32::System::Com::{CoCreateInstance, CoInitializeEx, CoUninitialize, CLSCTX_INPROC_SERVER, COINIT_APARTMENTTHREADED};
use windows::Win32::UI::WindowsAndMessaging::{SystemParametersInfoW, SPI_GETDESKWALLPAPER, SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS};

// 1/8 of 1920x1080: the whole cache stays under 130 KB
pub const MAX_W: u32 = 240;
pub const MAX_H: u32 = 135;
const BLUR_RADIUS: usize = 2;
// Share of the height averaged around the sampled row
const BAND: f32 = 0.06;

const DARK_VEIL: [f32; 3] = [0.11, 0.11, 0.13];
const LIGHT_VEIL: [f32; 3] = [0.97, 0.97, 0.98];

type SourceSig = (PathBuf, Option<SystemTime>, u64);

#[derive(Default)]
pub struct WallpaperTint {
    width: usize,
    height: usize,
    rgba: Vec<u8>,
    source: Option<SourceSig>,
}

struct ComScope(bool);

impl ComScope {
    fn enter() -> Self {
        // S_FALSE still counts; RPC_E_CHANGED_MODE means COM is already up as MTA
        Self(unsafe { CoInitializeEx(None, COINIT_APARTMENTTHREADED) }.is_ok())
    }
}

impl Drop for ComScope {
    fn drop(&mut self) {
        if self.0 {
            unsafe { CoUninitialize() };
        }
    }
}

fn fit(w: u32, h: u32) -> (u32, u32) {
    if w == 0 || h == 0 {
        return (1, 1);
    }
    let scale = (MAX_W as f32 / w as f32).min(MAX_H as f32 / h as f32).min(1.0);
    (((w as f32 * scale).round() as u32).max(1), ((h as f32 * scale).round() as u32).max(1))
}

// One horizontal then one vertical running-sum pass over RGB
fn box_blur(rgba: &mut [u8], w: usize, h: usize, r: usize) {
    if w == 0 || h == 0 || r == 0 {
        return;
    }
    let mut tmp = vec![0u8; rgba.len()];
    let pass = |src: &[u8], dst: &mut [u8], lines: usize, len: usize, at: &dyn Fn(usize, usize) -> usize| {
        for line in 0..lines {
            for c in 0..3 {
                let mut sum = 0u32;
                let clamp = |i: isize| i.clamp(0, len as isize - 1) as usize;
                for k in -(r as isize)..=(r as isize) {
                    sum += src[at(line, clamp(k)) + c] as u32;
                }
                let n = (2 * r + 1) as u32;
                for i in 0..len {
                    dst[at(line, i) + c] = (sum / n) as u8;
                    sum += src[at(line, clamp(i as isize + r as isize + 1)) + c] as u32;
                    sum -= src[at(line, clamp(i as isize - r as isize)) + c] as u32;
                }
            }
            for i in 0..len {
                dst[at(line, i) + 3] = 255;
            }
        }
    };
    pass(rgba, &mut tmp, h, w, &|y, x| (y * w + x) * 4);
    pass(&tmp, rgba, w, h, &|x, y| (y * w + x) * 4);
}

fn source_sig(path: &Path) -> Option<SourceSig> {
    let meta = std::fs::metadata(path).ok()?;
    meta.is_file().then(|| (path.to_path_buf(), meta.modified().ok(), meta.len()))
}

// Original path first; Windows keeps its own copy when that file is gone
pub fn current_wallpaper_path() -> Option<PathBuf> {
    let mut buf = [0u16; 520];
    let ok = unsafe {
        SystemParametersInfoW(SPI_GETDESKWALLPAPER, buf.len() as u32, Some(buf.as_mut_ptr() as *mut _), SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS(0))
    };
    if ok.is_ok() {
        let n = buf.iter().position(|&c| c == 0).unwrap_or(buf.len());
        let p = PathBuf::from(String::from_utf16_lossy(&buf[..n]));
        if n > 0 && p.is_file() {
            return Some(p);
        }
    }
    let appdata = std::env::var_os("APPDATA")?;
    let transcoded = PathBuf::from(appdata).join(r"Microsoft\Windows\Themes\TranscodedWallpaper");
    transcoded.is_file().then_some(transcoded)
}

fn decode_fit(path: &Path) -> Result<(usize, usize, Vec<u8>)> {
    let _com = ComScope::enter();
    unsafe {
        let wic: IWICImagingFactory = CoCreateInstance(&CLSID_WICImagingFactory, None, CLSCTX_INPROC_SERVER)?;
        let decoder = wic.CreateDecoderFromFilename(&HSTRING::from(path.as_os_str()), None, GENERIC_READ, WICDecodeMetadataCacheOnDemand)?;
        let frame = decoder.GetFrame(0)?;
        let (mut w, mut h) = (0u32, 0u32);
        frame.GetSize(&mut w, &mut h)?;
        let (tw, th) = fit(w, h);
        // Fant averages every source pixel: the downscale is itself the first blur
        let scaler = wic.CreateBitmapScaler()?;
        scaler.Initialize(&frame, tw, th, WICBitmapInterpolationModeFant)?;
        let conv = wic.CreateFormatConverter()?;
        let fmt: GUID = GUID_WICPixelFormat32bppBGRA;
        conv.Initialize(&scaler, &fmt, WICBitmapDitherTypeNone, None, 0.0, WICBitmapPaletteTypeCustom)?;
        let mut px = vec![0u8; tw as usize * th as usize * 4];
        conv.CopyPixels(std::ptr::null(), tw * 4, &mut px)?;
        for p in px.as_chunks_mut::<4>().0 {
            p.swap(0, 2);
            p[3] = 255;
        }
        Ok((tw as usize, th as usize, px))
    }
}

impl WallpaperTint {
    pub fn new() -> Self {
        Self::default()
    }

    pub fn from_rgba(width: usize, height: usize, rgba: Vec<u8>) -> Self {
        assert_eq!(rgba.len(), width * height * 4);
        let mut t = Self { width, height, rgba, source: None };
        t.rgba.shrink_to_fit();
        t
    }

    pub fn size(&self) -> (usize, usize) {
        (self.width, self.height)
    }

    pub fn buffer_bytes(&self) -> usize {
        self.rgba.capacity()
    }

    fn store(&mut self, w: usize, h: usize, mut px: Vec<u8>) {
        box_blur(&mut px, w, h, BLUR_RADIUS);
        px.shrink_to_fit();
        self.width = w;
        self.height = h;
        self.rgba = px;
    }

    pub fn load_file(&mut self, path: &Path) -> Result<()> {
        let (w, h, px) = decode_fit(path)?;
        self.store(w, h, px);
        self.source = source_sig(path);
        Ok(())
    }

    // Solid desktop color: one pixel says it all
    fn load_solid(&mut self) {
        let c = unsafe { GetSysColor(COLOR_DESKTOP) };
        let (r, g, b) = ((c & 0xff) as u8, ((c >> 8) & 0xff) as u8, ((c >> 16) & 0xff) as u8);
        self.width = 1;
        self.height = 1;
        self.rgba = vec![r, g, b, 255];
        self.source = None;
    }

    // Call on WM_SETTINGCHANGE (SPI_SETDESKWALLPAPER) or at startup
    pub fn refresh_if_needed(&mut self, force: bool) {
        let path = current_wallpaper_path();
        let sig = path.as_deref().and_then(source_sig);
        if !force && !self.rgba.is_empty() && sig == self.source {
            return;
        }
        match path {
            Some(p) if self.load_file(&p).is_ok() => {}
            _ => self.load_solid(),
        }
    }

    // Straight RGBA for the glass fill behind a bar at norm_y (0 top, 1 bottom)
    pub fn sample_bar_color(&self, norm_y: f32, dark: bool) -> [f32; 4] {
        let (veil, mix) = if dark { (DARK_VEIL, 0.6) } else { (LIGHT_VEIL, 0.55) };
        if self.rgba.is_empty() || self.width == 0 || self.height == 0 {
            return [veil[0], veil[1], veil[2], 0.85];
        }
        let h = self.height as f32;
        let y = norm_y.clamp(0.0, 1.0);
        let y0 = (((y - BAND) * h).floor().max(0.0) as usize).min(self.height - 1);
        let y1 = (((y + BAND) * h).ceil() as usize).clamp(y0 + 1, self.height);
        let mut sum = [0u64; 3];
        for row in y0..y1 {
            let line = &self.rgba[row * self.width * 4..(row + 1) * self.width * 4];
            for p in line.as_chunks::<4>().0 {
                sum[0] += p[0] as u64;
                sum[1] += p[1] as u64;
                sum[2] += p[2] as u64;
            }
        }
        let n = ((y1 - y0) * self.width) as f32 * 255.0;
        let mut out = [0.0f32; 4];
        for c in 0..3 {
            out[c] = (sum[c] as f32 / n) * (1.0 - mix) + veil[c] * mix;
        }
        out[3] = 0.78;
        out
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn luma(c: [f32; 4]) -> f32 {
        0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2]
    }

    // 24-bit bottom-up BMP: top half red, bottom half blue
    fn write_split_bmp(path: &Path, w: u32, h: u32) {
        let stride = (w * 3).div_ceil(4) * 4;
        let size = 54 + stride * h;
        let mut b = Vec::with_capacity(size as usize);
        b.extend_from_slice(b"BM");
        b.extend_from_slice(&size.to_le_bytes());
        b.extend_from_slice(&0u32.to_le_bytes());
        b.extend_from_slice(&54u32.to_le_bytes());
        b.extend_from_slice(&40u32.to_le_bytes());
        b.extend_from_slice(&(w as i32).to_le_bytes());
        b.extend_from_slice(&(h as i32).to_le_bytes());
        b.extend_from_slice(&1u16.to_le_bytes());
        b.extend_from_slice(&24u16.to_le_bytes());
        b.extend_from_slice(&[0u8; 24]);
        for row in 0..h {
            // Bottom-up: first stored rows are the bottom (blue)
            let px: [u8; 3] = if row < h / 2 { [255, 0, 0] } else { [0, 0, 255] };
            for _ in 0..w {
                b.extend_from_slice(&px);
            }
            b.resize(b.len() + (stride - w * 3) as usize, 0);
        }
        std::fs::write(path, b).unwrap();
    }

    #[test]
    fn wallpaper_tint_buffer_stays_under_130kb() {
        let mut wt = WallpaperTint::new();
        wt.refresh_if_needed(true);
        assert!(wt.buffer_bytes() <= 130 * 1024, "{} bytes", wt.buffer_bytes());
        assert!(wt.buffer_bytes() > 0, "solid fallback or a decoded wallpaper");
        let (w, h) = wt.size();
        assert!(w as u32 <= MAX_W && h as u32 <= MAX_H);
        let before = wt.buffer_bytes();
        wt.refresh_if_needed(false);
        assert_eq!(wt.buffer_bytes(), before, "unchanged wallpaper is not decoded again");
    }

    #[test]
    fn decodes_scales_blurs_and_samples_a_real_image_file() {
        let path = std::env::temp_dir().join(format!("tyg_rs_t3_wall_{}.bmp", std::process::id()));
        write_split_bmp(&path, 640, 360);
        let mut wt = WallpaperTint::new();
        wt.load_file(&path).unwrap();
        let _ = std::fs::remove_file(&path);
        assert_eq!(wt.size(), (240, 135));
        assert!(wt.buffer_bytes() <= 130 * 1024);

        let top = wt.sample_bar_color(0.0, false);
        let bottom = wt.sample_bar_color(1.0, false);
        assert!(top[0] > top[2] + 0.2, "top band reads red: {top:?}");
        assert!(bottom[2] > bottom[0] + 0.2, "bottom band reads blue: {bottom:?}");
        assert_eq!(top[3], 0.78);
    }

    #[test]
    fn veil_keeps_text_contrast_on_any_backdrop() {
        let white = WallpaperTint::from_rgba(2, 2, vec![255; 16]);
        let black = WallpaperTint::from_rgba(2, 2, [0, 0, 0, 255].repeat(4));
        assert!(luma(white.sample_bar_color(0.0, true)) < 0.5, "dark bar stays dark on white");
        assert!(luma(black.sample_bar_color(0.0, false)) > 0.5, "light bar stays light on black");
        let empty = WallpaperTint::new();
        assert_eq!(empty.sample_bar_color(0.5, true)[3], 0.85, "no wallpaper: plain veil");
        assert_eq!(fit(1920, 1080), (240, 135));
        assert_eq!(fit(100, 50), (100, 50), "small images are never upscaled");
        assert_eq!(fit(3440, 1440), (240, 100));
    }
}
