//! nrpvp: PvPvE mod for ELDEN RING NIGHTREIGN, loaded by me3 as a native DLL.
//!
//! T-001 skeleton: on `DLL_PROCESS_ATTACH` spawn one thread (nothing else happens under the loader
//! lock); that thread sets up file logging next to the DLL and writes the startup banner.
//! T-006: the same thread then discovers engine singletons (see `game`).
//! T-007a: it then recovers RTTI and, on F9 (see `hotkey`) and automatically, dumps ChrIns objects.
//! T-008: team-type debug controls (see `game::team`, config in `nrpvp.toml`).
//! T-013: in-game ImGui debug overlay (see `overlay`) and configurable hotkeys (see `hotkey`).

// R1: the player build (`--no-default-features`) leaves out the developer tooling, so helpers only that tooling calls (overlay
// snapshot readers, dev commands, log-ring readers) are unused there by design.
#![cfg_attr(not(feature = "dev"), allow(dead_code))]

mod config;
#[cfg(feature = "dev")]
mod console;
mod dr;
mod features;
mod game;
mod hwbp;
mod logging;
mod logring;
mod mark;
mod mm;
mod modes;
mod net;
mod overlay;
mod rules;
mod startup;
mod steam;
mod sysinfo;

use std::ffi::c_void;
use std::sync::atomic::{AtomicIsize, Ordering};

use windows::Win32::Foundation::{HINSTANCE, TRUE};
use windows::Win32::System::SystemServices::DLL_PROCESS_ATTACH;

/// CLOUD-6: the release version (`NRPVP_VERSION`, set by the release workflow at build time, the same as `VERSION.txt`), else the
/// crate version (developer builds). Sent in the heartbeat and written in the startup line and the console.
pub(crate) const MOD_VERSION: &str =
    pick_version(option_env!("NRPVP_VERSION"), env!("CARGO_PKG_VERSION"));

/// CLOUD-6 (pure): the baked release version when set and not empty, else the crate version.
const fn pick_version(baked: Option<&'static str>, crate_version: &'static str) -> &'static str {
    match baked {
        Some(v) if !v.is_empty() => v,
        _ => crate_version,
    }
}

/// Handle of this DLL (set in `DllMain`, read by the mod thread to find the DLL's directory).
static DLL_HANDLE: AtomicIsize = AtomicIsize::new(0);

/// # Safety
/// Called by the Windows loader with the loader lock held. Does no work other than storing the module
/// handle and spawning a thread.
#[no_mangle]
pub unsafe extern "system" fn DllMain(
    hinst: HINSTANCE,
    reason: u32,
    _reserved: *mut c_void,
) -> windows::core::BOOL {
    if reason == DLL_PROCESS_ATTACH {
        DLL_HANDLE.store(hinst.0 as isize, Ordering::SeqCst);
        // If spawning fails there is nowhere to log yet; the DLL just stays inert. Never fail the load.
        let _ = std::thread::Builder::new()
            .name("nrpvp-main".into())
            .spawn(startup::run);
    }
    TRUE
}

/// Module handle stored by `DllMain`, as a raw value (0 if `DllMain` has not run).
pub(crate) fn dll_handle() -> isize {
    DLL_HANDLE.load(Ordering::SeqCst)
}

#[cfg(test)]
mod version_tests {
    use super::pick_version;

    #[test]
    fn the_release_version_wins_and_an_empty_or_missing_one_falls_back_to_the_crate() {
        assert_eq!(pick_version(Some("0.4.8"), "0.4.0"), "0.4.8");
        assert_eq!(pick_version(Some(""), "0.4.0"), "0.4.0");
        assert_eq!(pick_version(None, "0.4.0"), "0.4.0");
    }
}
