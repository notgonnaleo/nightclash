# 2026-12-06: the mod's heartbeat against the deployed API (CLOUD-5 step 2), and an accidental public Arena match

Build: `dev` working tree on top of f5cce47, dev DLL built with `NRPVP_API_URL` set to the deployed API (`scripts\build.ps1`).
Game 1.03.3 (exe 1.3.3.0), Seamless Co-op 1.1.3, me3 0.11.0. One PC, Leonardo by hand; `GET /v1/stats` read in a browser.

## Heartbeat: PASS `[VERIFIED: logs dist\logs\nrpvp_2026-12-06_04-44-22.log, _04-54-35.log; /v1/stats answers]`

- `presence: on` in the log; a minute later `/v1/stats` showed `online: 1, menu: 1` (04:46 and 04:56 UTC).
- With `private_code = "leotest"` and Commence (nobody joins), the next heartbeat moved the player to `searching: 1`.
- Not seen: `in_match` and `bots` (the state code reads `mm::phase()` and the bots flags; `in_match` = MATCH READY, which lasts until
  the Roundtable).

Found on the way:
- First run (04:35): the heartbeat thread panicked on its first send: ureq 3 picks Rustls unless told, and only `native-tls` was
  compiled ("uri scheme is https, provider is Rustls but feature is not enabled"). Fixed by setting the `Agent`'s TLS provider to
  `NativeTls`. Only that thread died; the game ran on.
- A run built in another terminal had no URL baked in (`presence: off (built without NRPVP_API_URL)`): the variable must be set in
  the same command as the build.

## Accidental public Arena match with a stranger (04:46): match ready, then dropped `[VERIFIED: log _04-44-22]`

Leonardo pressed Commence on the Arena card without a private code. The search found one public lobby (hosted by a stranger, a real
player on a release build; name and Steam ID left out of this public repository), MATCH READY at 04:46:17. He entered the host's Seamless Co-op lobby at
04:46:21 (2/2 present, our net channel exchanged messages), and at 04:46:24 was out of it ("Seamless Co-op lobby ... is gone or we
are not in it"). The mod then stayed in "joining the host's lobby..." for two minutes (an invite from the host arrived at 04:46:43
and was not taken) until the host left the queue lobby at 04:48:13.

Cause UNKNOWN (only our side's log). Hypotheses: a dev build against a release build (both say `proto 4`), the host cancelling, or a
P2P drop. Open: a two-instance test (release DLL + dev DLL, same private code) to rule the first in or out; and the mod has no way out
when a joiner loses the host's SC lobby after MATCH READY (it should return to searching).
