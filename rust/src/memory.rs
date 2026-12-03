use std::time::{Duration, Instant};

use windows::Win32::System::ProcessStatus::{GetProcessMemoryInfo, PROCESS_MEMORY_COUNTERS, PROCESS_MEMORY_COUNTERS_EX};
use windows::Win32::System::Threading::{GetCurrentProcess, SetProcessWorkingSetSize};

// Trim waits until animations have been quiet this long
pub const IDLE_TRIM_DELAY: Duration = Duration::from_secs(3);

const MB: f64 = 1024.0 * 1024.0;

pub struct MemoryGuard {
    armed: bool,
    last_activity: Option<Instant>,
}

impl Default for MemoryGuard {
    fn default() -> Self {
        Self::new()
    }
}

impl MemoryGuard {
    pub fn new() -> Self {
        Self { armed: false, last_activity: None }
    }

    fn counters() -> Option<PROCESS_MEMORY_COUNTERS_EX> {
        let mut pmc = PROCESS_MEMORY_COUNTERS_EX {
            cb: std::mem::size_of::<PROCESS_MEMORY_COUNTERS_EX>() as u32,
            ..Default::default()
        };
        let ok = unsafe {
            GetProcessMemoryInfo(
                GetCurrentProcess(),
                &mut pmc as *mut PROCESS_MEMORY_COUNTERS_EX as *mut PROCESS_MEMORY_COUNTERS,
                pmc.cb,
            )
        };
        ok.ok().map(|_| pmc)
    }

    pub fn working_set_mb() -> f64 {
        Self::counters().map_or(0.0, |c| c.WorkingSetSize as f64 / MB)
    }

    pub fn private_mb() -> f64 {
        Self::counters().map_or(0.0, |c| c.PrivateUsage as f64 / MB)
    }

    // A surface hid or a burst of work ended: trim once things settle
    pub fn request_trim(&mut self, now: Instant) {
        self.armed = true;
        self.last_activity = Some(now);
    }

    // Any frame pushes the trim back; the work that drew it also grew the set
    pub fn on_activity(&mut self, now: Instant) {
        self.armed = true;
        self.last_activity = Some(now);
    }

    pub fn is_armed(&self) -> bool {
        self.armed
    }

    // True when the trim ran
    pub fn poll_idle_trim(&mut self, now: Instant) -> bool {
        let Some(last) = self.last_activity else { return false };
        if !self.armed || now.saturating_duration_since(last) < IDLE_TRIM_DELAY {
            return false;
        }
        self.armed = false;
        Self::trim_now();
        true
    }

    // Pages go back to the standby list; touched ones fault back in cheaply
    pub fn trim_now() {
        unsafe {
            let _ = SetProcessWorkingSetSize(GetCurrentProcess(), usize::MAX, usize::MAX);
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn memory_guard_waits_3s_after_last_activity_and_reads_live_counters() {
        assert!(MemoryGuard::working_set_mb() > 0.5);
        assert!(MemoryGuard::private_mb() > 0.1);
        let t0 = Instant::now();
        let mut mg = MemoryGuard::new();
        assert!(!mg.poll_idle_trim(t0 + Duration::from_secs(10)), "never armed: no trim");
        mg.request_trim(t0);
        assert!(!mg.poll_idle_trim(t0 + Duration::from_millis(2500)));
        mg.on_activity(t0 + Duration::from_millis(2000));
        assert!(!mg.poll_idle_trim(t0 + Duration::from_millis(4500)));
        assert!(mg.poll_idle_trim(t0 + Duration::from_millis(5100)));
        assert!(!mg.is_armed());
        assert!(!mg.poll_idle_trim(t0 + Duration::from_millis(9000)), "one trim per settle");
    }
}
