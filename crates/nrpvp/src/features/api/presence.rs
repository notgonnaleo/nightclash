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
    /// CLOUD-6: `br`, `arena` or `ffa` while searching, in a match or against bots; null in the menu.
    mode: Option<&'static str>,
    /// CLOUD-6: players per team (1 Solo / Free-for-All, 2 Duo, 3 Trio), null when unknown (menu, Battle Royale against bots).
    team_size: Option<u8>,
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
            Some(id) => match send(&agent, &url, id, current()) {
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
fn send(agent: &ureq::Agent, url: &str, steam_id: u64, p: Presence) -> Result<u64, ureq::Error> {
    let body = PresenceRequest {
        schema: 2,
        steam_id,
        state: p.state,
        mode: p.mode,
        team_size: p.team_size,
        mod_version: crate::MOD_VERSION,
    };
    let mut resp = agent.post(url).send_json(&body)?;
    let r: PresenceResponse = resp.body_mut().read_json()?;
    Ok(r.next_s)
}

/// What one heartbeat says about the player.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
struct Presence {
    state: &'static str,
    mode: Option<&'static str>,
    team_size: Option<u8>,
}

/// The player's presence now (read from the matchmaking and bots globals).
fn current() -> Presence {
    presence(
        crate::features::bots::bots_match(),
        crate::mm::arena_bots_size(),
        crate::mm::phase(),
        crate::mm::queue_kind(),
    )
}

/// CLOUD-6 (pure): the state for the server (`bots`, `searching`, `in_match` (MATCH READY lasts until the Roundtable) or `menu`),
/// with the mode and team size beside it. A vanilla or Offline expedition shows as `menu` (the queue is idle there).
/// `queue` is the worker's `(arena, mode)` of the queue being searched or matched.
fn presence(
    br_bots: bool,
    arena_bots_size: u8,
    phase: u8,
    queue: Option<(bool, crate::mm::Mode)>,
) -> Presence {
    use crate::mm::Mode;
    if arena_bots_size > 0 {
        return Presence {
            state: "bots",
            mode: Some("arena"),
            team_size: Some(arena_bots_size),
        };
    }
    if br_bots {
        return Presence {
            state: "bots",
            mode: Some("br"),
            team_size: None,
        };
    }
    let state = match phase {
        crate::mm::PHASE_SEARCHING => "searching",
        crate::mm::PHASE_MATCHED => "in_match",
        _ => {
            return Presence {
                state: "menu",
                mode: None,
                team_size: None,
            }
        }
    };
    let (mode, team_size) = match queue {
        Some((_, Mode::Ffa)) => (Some("ffa"), Some(1)),
        Some((arena, m)) => (
            Some(if arena { "arena" } else { "br" }),
            u8::try_from(m.team_size()).ok(),
        ),
        None => (None, None),
    };
    Presence {
        state,
        mode,
        team_size,
    }
}

#[cfg(test)]
mod tests {
    use super::{presence, Presence};
    use crate::mm::{Mode, PHASE_IDLE, PHASE_MATCHED, PHASE_SEARCHING};

    fn p(state: &'static str, mode: Option<&'static str>, team_size: Option<u8>) -> Presence {
        Presence {
            state,
            mode,
            team_size,
        }
    }

    #[test]
    fn the_heartbeat_names_the_mode_and_team_size_in_every_state() {
        // Menu: nothing beside the state.
        assert_eq!(presence(false, 0, PHASE_IDLE, None), p("menu", None, None));
        // Battle Royale Duo, searching then in the match.
        let br_duo = Some((false, Mode::Duo));
        assert_eq!(
            presence(false, 0, PHASE_SEARCHING, br_duo),
            p("searching", Some("br"), Some(2))
        );
        assert_eq!(
            presence(false, 0, PHASE_MATCHED, br_duo),
            p("in_match", Some("br"), Some(2))
        );
        // Arena Solo (1v1) and Trio (3v3) matches.
        assert_eq!(
            presence(false, 0, PHASE_MATCHED, Some((true, Mode::Solo))),
            p("in_match", Some("arena"), Some(1))
        );
        assert_eq!(
            presence(false, 0, PHASE_MATCHED, Some((true, Mode::Squad))),
            p("in_match", Some("arena"), Some(3))
        );
        // Free-for-All: everyone on their own.
        assert_eq!(
            presence(false, 0, PHASE_MATCHED, Some((true, Mode::Ffa))),
            p("in_match", Some("ffa"), Some(1))
        );
        // Against bots: Arena Trio, and Battle Royale (no team size known).
        assert_eq!(
            presence(false, 3, PHASE_IDLE, None),
            p("bots", Some("arena"), Some(3))
        );
        assert_eq!(
            presence(true, 0, PHASE_IDLE, None),
            p("bots", Some("br"), None)
        );
        // Searching with the kind not published yet: the state alone.
        assert_eq!(
            presence(false, 0, PHASE_SEARCHING, None),
            p("searching", None, None)
        );
    }
}
