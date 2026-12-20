//! CLOUD-5: the heartbeat (CLOUD.md §9). One background thread, never the game thread, sends `POST /v1/presence` a minute
//! after start, then every `next_s` seconds the server answers. A failed send is dropped, not retried. No switch for players
//! (DECISIONS 2026-12-06).
//!
//! The API URL is baked in at build time from the environment variable `NRPVP_API_URL` (the release workflow takes it from the
//! repository variable of the same name), so the server's address is not in the public source. Built without it = no heartbeat:
//! `scripts\build.ps1` normally builds without it, so daily runs and `nro` puppets never count as players.

use std::time::Duration;

use serde::{Deserialize, Serialize};

/// The API base URL, from `NRPVP_API_URL` at build time (`None` or empty = no heartbeat).
const API_URL: Option<&str> = option_env!("NRPVP_API_URL");

/// Wait after a failed send, or while the Steam ID is not read yet (the server's `next_s` today).
const FALLBACK_S: u64 = 120;

#[derive(Serialize)]
struct PresenceRequest {
    schema: u32,
    steam_id: u64,
    state: &'static str,
    mod_version: &'static str,
}

#[derive(Deserialize)]
struct PresenceResponse {
    next_s: u64,
}

/// Starts the heartbeat thread (called once from startup). The thread is never joined: it ends with the process.
pub(crate) fn spawn() {
    let Some(base) = API_URL.filter(|u| !u.trim().is_empty()) else {
        tracing::info!("presence: off (built without NRPVP_API_URL)");
        return;
    };
    let r = std::thread::Builder::new()
        .name("nrpvp-presence".into())
        .spawn(move || run(base));
    match r {
        Ok(_) => tracing::info!("presence: on"),
        Err(e) => tracing::warn!("presence: thread not started: {e}"),
    }
}

fn run(base: &str) {
    let agent: ureq::Agent = ureq::Agent::config_builder()
        .timeout_global(Some(Duration::from_secs(10)))
        // Windows' own TLS (Cargo feature `native-tls`); ureq picks Rustls unless told, and panics on the first https request.
        .tls_config(
            ureq::tls::TlsConfig::builder()
                .provider(ureq::tls::TlsProvider::NativeTls)
                .build(),
        )
        .build()
        .into();
    let url = format!("{}/v1/presence", base.trim_end_matches('/'));
    std::thread::sleep(Duration::from_secs(60));
    loop {
        let next = match crate::steam::steam_id() {
            Some(id) => match send(&agent, &url, id, state()) {
                Ok(next) => next,
                Err(e) => {
                    tracing::debug!("presence: send failed: {e}");
                    FALLBACK_S
                }
            },
            None => FALLBACK_S,
        };
        std::thread::sleep(Duration::from_secs(next.clamp(30, 3600)));
    }
}

/// One heartbeat; returns the server's `next_s`.
fn send(
    agent: &ureq::Agent,
    url: &str,
    steam_id: u64,
    state: &'static str,
) -> Result<u64, ureq::Error> {
    let body = PresenceRequest {
        schema: 1,
        steam_id,
        state,
        mod_version: env!("CARGO_PKG_VERSION"),
    };
    let mut resp = agent.post(url).send_json(&body)?;
    let r: PresenceResponse = resp.body_mut().read_json()?;
    Ok(r.next_s)
}

/// The player's state for the server: `bots`, `searching`, `in_match` (MATCH READY lasts until the Roundtable) or `menu`.
/// A vanilla or Offline expedition shows as `menu` (the queue is idle there).
fn state() -> &'static str {
    if crate::features::bots::bots_match() || crate::mm::arena_bots() {
        return "bots";
    }
    match crate::mm::phase() {
        crate::mm::PHASE_SEARCHING => "searching",
        crate::mm::PHASE_MATCHED => "in_match",
        _ => "menu",
    }
}
