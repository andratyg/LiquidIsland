use std::f32::consts::TAU;

use windows::Win32::UI::WindowsAndMessaging::{SystemParametersInfoW, SPI_GETCLIENTAREAANIMATION, SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS};

use crate::config::SettingsStore;

// Base.cs Spring: small fixed sub-steps stay stable at any frame time
const MAX_STEP: f32 = 0.002;
const DEFAULT_EPSILON: f32 = 0.001;

#[derive(Debug, Clone)]
pub struct Spring {
    value: f32,
    velocity: f32,
    target: f32,
    omega: f32,
    damp: f32,
    epsilon: f32,
}

impl Spring {
    // freq in Hz, damp as zeta: 1 is critical, below 1 bounces
    pub fn new(freq: f32, damp: f32, initial: f32) -> Self {
        Self { value: initial, velocity: 0.0, target: initial, omega: TAU * freq.max(0.01), damp: damp.max(0.0), epsilon: DEFAULT_EPSILON }
    }

    // Pixel-scale springs settle on a coarser threshold
    pub fn with_epsilon(mut self, epsilon: f32) -> Self {
        self.epsilon = epsilon.max(1e-6);
        self
    }

    // Springs.Tune: new response without moving the value
    pub fn tune(&mut self, freq: f32, damp: f32) {
        self.omega = TAU * freq.max(0.01);
        self.damp = damp.max(0.0);
    }

    pub fn set_target(&mut self, t: f32) {
        self.target = t;
    }

    pub fn target(&self) -> f32 {
        self.target
    }

    pub fn snap(&mut self, v: f32) {
        self.value = v;
        self.target = v;
        self.velocity = 0.0;
    }

    pub fn value(&self) -> f32 {
        self.value
    }

    pub fn velocity(&self) -> f32 {
        self.velocity
    }

    // A flick: the next steps carry it
    pub fn kick(&mut self, velocity: f32) {
        self.velocity += velocity;
    }

    pub fn settled(&self) -> bool {
        (self.target - self.value).abs() < self.epsilon && self.velocity.abs() < 6.0 * self.epsilon
    }

    // True while still moving; reduced motion never overshoots (Anim.Damping)
    pub fn step(&mut self, dt: f32, reduced: bool) -> bool {
        if self.settled() {
            self.snap(self.target);
            return false;
        }
        let zeta = if reduced { self.damp.max(1.0) } else { self.damp };
        let k = self.omega * self.omega;
        let d = 2.0 * zeta * self.omega;
        let dt = if dt.is_finite() { dt.clamp(0.0, 0.1) } else { 0.016 };
        let mut n = (dt / MAX_STEP).ceil() as i32;
        if n < 1 {
            n = 1;
        }
        let h = dt / n as f32;
        for _ in 0..n {
            let accel = k * (self.target - self.value) - d * self.velocity;
            self.velocity += accel * h;
            self.value += self.velocity * h;
        }
        if self.settled() {
            self.snap(self.target);
            return false;
        }
        true
    }
}

// Anim.Dt: a long idle gap counts as one 60 Hz frame
pub fn sane_dt(seconds: f64) -> f32 {
    if seconds > 0.1 || seconds <= 0.0 {
        0.016
    } else {
        seconds as f32
    }
}

#[derive(Debug, Clone, Copy, PartialEq)]
pub struct MotionPrefs {
    pub reduced: bool,
    pub pace: f32,
    pub bounce: f32,
}

impl MotionPrefs {
    // Anim.Read: motion.feel tenang/bawaan/lincah, motion.reduce auto/1/0
    pub fn read(s: &SettingsStore) -> Self {
        Self::from_values(&s.get("motion.feel", "bawaan"), &s.get("motion.reduce", "auto"), system_reduced_motion)
    }

    pub fn from_values(feel: &str, reduce: &str, system: impl FnOnce() -> bool) -> Self {
        let (pace, bounce) = match feel {
            "tenang" => (1.15, 0.0),
            "lincah" => (0.88, 0.85),
            _ => (1.0, 1.0),
        };
        let reduced = match reduce {
            "1" => true,
            "0" => false,
            _ => system(),
        };
        Self { reduced, pace, bounce }
    }

    pub fn response(&self, seconds: f32) -> f32 {
        seconds * self.pace
    }

    // Calm never overshoots
    pub fn damping(&self, zeta: f32) -> f32 {
        if self.reduced || self.bounce == 0.0 {
            return zeta.max(1.0);
        }
        if zeta >= 1.0 {
            zeta
        } else {
            (zeta * self.bounce).max(0.45)
        }
    }
}

// Windows "Show animations in Windows" off means reduced motion
pub fn system_reduced_motion() -> bool {
    let mut on: i32 = 1;
    let ok = unsafe {
        SystemParametersInfoW(
            SPI_GETCLIENTAREAANIMATION,
            0,
            Some(&mut on as *mut i32 as *mut _),
            SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS(0),
        )
    };
    ok.is_ok() && on == 0
}

#[cfg(test)]
mod tests {
    use super::*;

    fn run(s: &mut Spring, reduced: bool) -> (f32, usize) {
        let mut peak = s.value();
        let mut frames = 0;
        while s.step(1.0 / 60.0, reduced) {
            peak = peak.max(s.value());
            frames += 1;
            assert!(frames < 2000, "spring never settled");
        }
        (peak, frames)
    }

    #[test]
    fn spring_converges_bounces_when_underdamped_and_never_overshoots_when_reduced() {
        let mut crit = Spring::new(3.0, 1.0, 0.0);
        crit.set_target(1.0);
        let (peak, frames) = run(&mut crit, false);
        assert!(peak <= 1.0 + 1e-3, "critical damping must not overshoot: {peak}");
        assert_eq!(crit.value(), 1.0, "settled spring snaps exactly to target");
        assert!(frames > 5);

        let mut bouncy = Spring::new(3.0, 0.5, 0.0);
        bouncy.set_target(1.0);
        let (peak, _) = run(&mut bouncy, false);
        assert!(peak > 1.05, "underdamped spring should overshoot: {peak}");

        let mut calm = Spring::new(3.0, 0.5, 0.0);
        calm.set_target(1.0);
        let (peak, _) = run(&mut calm, true);
        assert!(peak <= 1.0 + 1e-3, "reduced motion must not overshoot: {peak}");

        assert!(!calm.step(1.0 / 60.0, false), "settled spring reports idle");
    }

    #[test]
    fn spring_stays_stable_on_huge_or_bad_frame_times() {
        let mut s = Spring::new(8.0, 0.4, 0.0).with_epsilon(0.5);
        s.set_target(400.0);
        s.step(5.0, false);
        assert!(s.value().is_finite() && s.value().abs() < 1000.0);
        s.step(f32::NAN, false);
        assert!(s.value().is_finite());
        assert_eq!(sane_dt(3.0), 0.016);
        assert_eq!(sane_dt(-1.0), 0.016);
        assert!((sane_dt(0.008) - 0.008).abs() < 1e-6);
    }

    #[test]
    fn motion_prefs_match_csharp_anim_read() {
        let calm = MotionPrefs::from_values("tenang", "0", || true);
        assert!(!calm.reduced);
        assert_eq!(calm.damping(0.6), 1.0, "tenang never bounces");
        assert!((calm.response(0.2) - 0.23).abs() < 1e-6);

        let lively = MotionPrefs::from_values("lincah", "auto", || false);
        assert!((lively.damping(0.6) - 0.51).abs() < 1e-6);
        assert_eq!(lively.damping(0.3), 0.45);

        assert!(MotionPrefs::from_values("bawaan", "auto", || true).reduced, "auto follows Windows");
        assert!(MotionPrefs::from_values("bawaan", "1", || false).reduced);
        let _ = system_reduced_motion();
    }
}
