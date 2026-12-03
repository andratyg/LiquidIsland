// Compact island pill for Stage 1: eyes or clock at rest, until the full island (Stage 2a).
// Geometry follows Place.cs, Glass.cs (CenterX) and Views.cs / Side.cs (resting sizes).
use crate::config::SettingsStore;
use crate::geom::Rect;

// Island.cs / Place.cs / Side.cs constants, 1x px
pub const GAP: f32 = 9.0;
pub const PAD: f32 = 34.0;
pub const BASE_HALF: f32 = 330.0;
pub const SIDE_FLOAT: f32 = 10.0;
pub const SIDE_W: f32 = 40.0;
pub const IDLE_H: f32 = 34.0;
// Eyes.cs
pub const EYE_W: f32 = 6.0;
pub const EYE_H: f32 = 9.0;
pub const EYE_GAP: f32 = 9.5;
pub const EYE_REACH_X: f32 = 3.0;
pub const EYE_REACH_Y: f32 = 1.5;
pub const EYE_NEAR: f32 = 700.0;

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Place {
    Top,
    TopLeft,
    TopRight,
    Left,
    Right,
}

impl Place {
    // Place.cs LoadPlace: unknown ids fall back to top
    pub fn parse(id: &str) -> Self {
        match id {
            "top-left" => Self::TopLeft,
            "top-right" => Self::TopRight,
            "left" => Self::Left,
            "right" => Self::Right,
            _ => Self::Top,
        }
    }

    pub fn on_side(self) -> bool {
        matches!(self, Self::Left | Self::Right)
    }
}

#[derive(Debug, Clone, PartialEq)]
pub struct PillParams {
    pub place: Place,
    pub inset: f32,
    pub place_y: f32,
    pub shift_pct: f32,
    pub docked: bool,
    pub eyes: bool,
    pub scale: f32,
}

impl PillParams {
    pub fn read(s: &SettingsStore, scale: f32) -> Self {
        // Bar atas: the island is the notch in the middle of the bar
        let bar = s.get("desk", "biasa") == "bar";
        let place = if bar { Place::Top } else { Place::parse(&s.get("place", "top")) };
        Self {
            place,
            inset: s.get_int("place.inset", 16).clamp(0, 320) as f32,
            place_y: s.get_int("place.y", 22).clamp(0, 100) as f32 / 100.0,
            shift_pct: if bar { 0.0 } else { s.get_int("position", 0).clamp(-40, 40) as f32 },
            docked: s.get_bool("dock", true),
            eyes: s.get_bool("island.eyes", true) && s.get("idle.face", "eyes") != "clock",
            scale: scale.max(0.5),
        }
    }

    // Views.cs IdleCoreWidth / Side.cs resting size, without slots or extras
    pub fn shell_size(&self) -> (f32, f32) {
        if self.place.on_side() {
            (SIDE_W, if self.eyes { 58.0 } else { 66.0 })
        } else {
            (if self.eyes { 96.0 } else { 112.0 }, IDLE_H)
        }
    }
}

// Glass.cs CenterX: position slides the island within the free half
fn center_x(mon: Rect, p: &PillParams) -> f32 {
    let free = (mon.width() as f32 / 2.0 - (BASE_HALF + PAD) * p.scale).max(0.0);
    (mon.left + mon.width() / 2) as f32 + (p.shift_pct / 100.0 * free).round()
}

// Resting pill rectangle on screen, device px (Place.cs MidX, TopY, ShellTop)
pub fn compute_pill_bounds(mon: Rect, p: &PillParams) -> Rect {
    let (w, h) = p.shell_size();
    let s = p.scale;
    let side_gap = if p.docked { 0.0 } else { SIDE_FLOAT };
    let mid = match p.place {
        Place::Top => center_x(mon, p),
        Place::TopLeft => mon.left as f32 + (p.inset + w / 2.0) * s,
        Place::TopRight => mon.right as f32 - (p.inset + w / 2.0) * s,
        Place::Left => mon.left as f32 + (side_gap + w / 2.0) * s,
        Place::Right => mon.right as f32 - (side_gap + w / 2.0) * s,
    };
    let top = if p.place.on_side() {
        let m = 8.0 * s;
        let want = mon.top as f32 + p.place_y * mon.height() as f32;
        want.min(mon.bottom as f32 - m - h * s).max(mon.top as f32 + m)
    } else {
        mon.top as f32 + if p.docked { 0.0 } else { GAP * s }
    };
    let pw = (w * s).round() as i32;
    let ph = (h * s).round() as i32;
    let left = (mid - w * s / 2.0).round() as i32;
    Rect::from_xywh(left, top.round() as i32, pw, ph)
}

// Eyes.cs AimAt: gaze offset in 1x px, None beyond EYE_NEAR
pub fn aim_at(eye_screen: (f32, f32), cursor: (f32, f32), scale: f32) -> Option<(f32, f32)> {
    let s = scale.max(0.5);
    let dx = (cursor.0 - eye_screen.0) / s;
    let dy = (cursor.1 - eye_screen.1) / s;
    if dx * dx + dy * dy > EYE_NEAR * EYE_NEAR {
        return None;
    }
    Some((EYE_REACH_X * dx / (dx.abs() + 80.0), EYE_REACH_Y * dy / (dy.abs() + 50.0)))
}

// Eyes.cs SenseAt: quantized gaze; a change wakes the eyes
pub fn sense_sig(aim: Option<(f32, f32)>) -> i32 {
    match aim {
        None => i32::MIN,
        Some((tx, ty)) => (tx * 3.0).round() as i32 * 1000 + (ty * 3.0).round() as i32,
    }
}

// Eyes.cs BlinkClose timing: shut, hold, open in seconds
pub fn blink_phases(slow: bool, reduced: bool) -> (f32, f32, f32) {
    if slow {
        (0.16, 0.12, 0.26)
    } else if reduced {
        (0.11, 0.06, 0.18)
    } else {
        (0.07, 0.04, 0.12)
    }
}

pub const BLINK_TWICE_GAP: f32 = 0.09;

// Lid closure 0 open .. 1 shut, t seconds after the blink started; None once it is over
pub fn blink_close(t: f32, twice: bool, slow: bool, reduced: bool) -> Option<f32> {
    let (shut, hold, open) = blink_phases(slow, reduced);
    let one = shut + hold + open;
    if t < 0.0 {
        return Some(0.0);
    }
    if t >= if twice { one * 2.0 + BLINK_TWICE_GAP } else { one } {
        return None;
    }
    let mut t = t;
    if twice && t >= one {
        t -= one + BLINK_TWICE_GAP;
        if t < 0.0 {
            return Some(0.0);
        }
    }
    if t < shut {
        let u = t / shut;
        return Some(u * u * u);
    }
    if t < shut + hold {
        return Some(1.0);
    }
    let v = 1.0 - (t - shut - hold) / open;
    Some(v * v * v)
}

// Eyes.cs PaintEyeShape: blink folds toward a point below centre; (top, height) in 1x px
pub fn eye_fold(cy: f32, close: f32, k: f32) -> (f32, f32) {
    let h = EYE_H * k;
    let hv = (0.7 * k).max(h * (1.0 - 0.92 * close));
    (cy - h / 2.0 + (h - hv) * 0.62, hv)
}

// Clock text at rest: 14.30, or 2.30 with clock.24=0 (the big clock has no am/pm)
pub fn clock_text(hour: u32, minute: u32, h24: bool) -> String {
    if h24 {
        format!("{hour:02}.{minute:02}")
    } else {
        let h = if hour.is_multiple_of(12) { 12 } else { hour % 12 };
        format!("{h}.{minute:02}")
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn params(place: Place) -> PillParams {
        PillParams { place, inset: 16.0, place_y: 0.25, shift_pct: 0.0, docked: true, eyes: true, scale: 1.0 }
    }

    #[test]
    fn compute_pill_bounds_handles_all_five_places_and_bar_notch_override() {
        let mon = Rect::new(0, 0, 1920, 1080);
        let top = compute_pill_bounds(mon, &params(Place::Top));
        assert_eq!(top.center_x(), 960);
        assert_eq!((top.top, top.width(), top.height()), (0, 96, 34));

        let tl = compute_pill_bounds(mon, &params(Place::TopLeft));
        assert_eq!(tl.left, 16, "corner inset");
        let tr = compute_pill_bounds(mon, &params(Place::TopRight));
        assert_eq!(tr.right, 1920 - 16);

        let left = compute_pill_bounds(mon, &params(Place::Left));
        assert_eq!(left.left, 0, "docked side hugs the edge");
        assert!(left.height() > left.width(), "side mode stands upright");
        assert_eq!(left.top, 270, "place.y 25% of 1080");
        let right = compute_pill_bounds(mon, &PillParams { docked: false, ..params(Place::Right) });
        assert_eq!(right.right, 1920 - 10, "floating side sits 10 px off the edge");

        let mut s = SettingsStore::load_from(&std::env::temp_dir().join(format!("tyg_rs_t4_{}", std::process::id())));
        s.set_str("place", "left");
        s.set_str("position", "30");
        s.set_str("desk", "bar");
        let forced = compute_pill_bounds(mon, &PillParams::read(&s, 1.0));
        assert_eq!(forced.center_x(), 960, "Bar atas centres the notch at the top");
        assert_eq!(forced.top, 0);
    }

    #[test]
    fn pill_follows_position_shift_scale_floating_gap_and_side_clamps() {
        let mon = Rect::new(-1920, 0, 0, 1080);
        // free = 960 - 364 = 596; +40% -> 238 px right of centre
        let shifted = compute_pill_bounds(mon, &PillParams { shift_pct: 40.0, ..params(Place::Top) });
        assert_eq!(shifted.center_x(), -960 + 238);

        let hi = compute_pill_bounds(Rect::new(0, 0, 3840, 2160), &PillParams { scale: 2.0, docked: false, eyes: false, ..params(Place::Top) });
        assert_eq!((hi.width(), hi.height(), hi.top), (224, 68, 18), "clock face 112x34 at 2x, floating gap 9");

        let low = compute_pill_bounds(Rect::new(0, 0, 1920, 1080), &PillParams { place_y: 1.0, ..params(Place::Right) });
        assert_eq!(low.bottom, 1080 - 8, "side pill stays 8 px above the bottom");
        let high = compute_pill_bounds(Rect::new(0, 0, 1920, 1080), &PillParams { place_y: 0.0, ..params(Place::Left) });
        assert_eq!(high.top, 8);
        assert_eq!(Place::parse("bogus"), Place::Top);
    }

    #[test]
    fn gaze_blink_and_clock_text() {
        assert_eq!(aim_at((100.0, 100.0), (100.0, 100.0), 1.0), Some((0.0, 0.0)));
        assert_eq!(aim_at((0.0, 0.0), (701.0, 0.0), 1.0), None, "beyond EyeNear the eyes stop following");
        let (tx, ty) = aim_at((0.0, 0.0), (80.0, -50.0), 1.0).unwrap();
        assert!((tx - 1.5).abs() < 1e-6 && (ty + 0.75).abs() < 1e-6, "half reach at 80 px and 50 px");
        let (tx2, _) = aim_at((0.0, 0.0), (160.0, 0.0), 2.0).unwrap();
        assert!((tx2 - 1.5).abs() < 1e-6, "distance counts in 1x px");
        assert_eq!(sense_sig(None), i32::MIN);
        assert_eq!(sense_sig(Some((1.5, -0.75))), 5000 - 2);

        assert_eq!(blink_close(-0.1, false, false, false), Some(0.0));
        assert_eq!(blink_close(0.08, false, false, false), Some(1.0), "held shut");
        assert!((blink_close(0.035, false, false, false).unwrap() - 0.125).abs() < 1e-5, "cubic ease in");
        assert_eq!(blink_close(0.23, false, false, false), None, "a single blink lasts 0.23 s");
        assert_eq!(blink_close(0.25, true, false, false), Some(0.0), "gap between the double blink");
        assert_eq!(blink_close(0.23 + 0.09 + 0.08, true, false, false), Some(1.0));
        assert_eq!(blink_close(0.55, true, false, false), None);
        let (top, hv) = eye_fold(10.0, 1.0, 1.0);
        assert!((hv - 0.72).abs() < 1e-5 && top > 10.0 - 4.5, "shut eye is a thin line below centre");
        assert_eq!(clock_text(14, 5, true), "14.05");
        assert_eq!(clock_text(0, 30, false), "12.30");
        assert_eq!(clock_text(14, 30, false), "2.30");
    }
}
