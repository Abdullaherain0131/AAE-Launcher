use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::Arc;
use std::thread;
use std::time::Duration;

#[cfg(windows)]
use windows_sys::Win32::Foundation::{POINT, RECT};
#[cfg(windows)]
use windows_sys::Win32::Graphics::Gdi::ClientToScreen;
#[cfg(windows)]
use windows_sys::Win32::UI::WindowsAndMessaging::{
    ClipCursor, GetClientRect, GetForegroundWindow, GetWindowThreadProcessId,
};

/// Confines mouse cursor strictly to the game PID's foreground client area,
/// releasing automatically on Alt+Tab or game exit.
pub fn spawn_mouse_lock_for_pid(target_pid: u32, active: Arc<AtomicBool>) {
    #[cfg(windows)]
    thread::spawn(move || {
        let mut locked = false;
        while active.load(Ordering::Relaxed) {
            unsafe {
                let fg = GetForegroundWindow();
                let mut fg_pid: u32 = 0;
                if !fg.is_null() {
                    GetWindowThreadProcessId(fg, &mut fg_pid);
                }

                if fg_pid == target_pid && !fg.is_null() {
                    let mut rc = RECT {
                        left: 0,
                        top: 0,
                        right: 0,
                        bottom: 0,
                    };
                    if GetClientRect(fg, &mut rc) != 0 && (rc.right - rc.left) > 100 && (rc.bottom - rc.top) > 100 {
                        let mut tl = POINT { x: rc.left, y: rc.top };
                        let mut br = POINT { x: rc.right, y: rc.bottom };
                        ClientToScreen(fg, &mut tl);
                        ClientToScreen(fg, &mut br);
                        let clip = RECT {
                            left: tl.x + 2,
                            top: tl.y + 2,
                            right: br.x - 2,
                            bottom: br.y - 2,
                        };
                        ClipCursor(&clip);
                        locked = true;
                    }
                } else if locked {
                    ClipCursor(std::ptr::null());
                    locked = false;
                }
            }
            thread::sleep(Duration::from_millis(120));
        }
        unsafe {
            ClipCursor(std::ptr::null());
        }
    });
}
