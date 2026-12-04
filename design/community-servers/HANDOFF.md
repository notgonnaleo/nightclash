# Working one ticket at a time

## Prompt to give the next model

> Work on ticket **<ID>** in **<brief path>** under design/community-servers. Read its dependency results in HANDOFF.md and the relevant section of CONTRACTS.md. Inspect the listed repository anchors and applicable project instructions. Implement only this ticket's deliverable. Run its acceptance checks and the closest existing regression test. Record the exact commands, environment, results, changed paths and remaining uncertainties in the ledger below. Link any larger evidence file. If a prerequisite or an in-game result is unavailable, record exactly what was observed and which step remains for a suitably equipped tester. Never mark a downstream runtime capability proven from a mock. End with the next ready ticket ID.

A cheap model can take the next ready ID by searching this directory for its heading. For code-heavy tickets, split at the first independently testable deliverable, append child IDs to the ledger, and retain the parent's acceptance criteria. One worker owns each changed interface at a time. Resolve contract changes before downstream workers adopt them.

## Work ledger

Initial state for every ticket is **planned**. The first ready jobs are M01 (priority), C01 and S01. After M01, prioritize M02 before spending time on full import fidelity. Use one row per attempt. Allowed states are planned, active, blocked, tested locally, verified, and superseded. Use verified only when the ticket's stated environment passes.

| Ticket | State | Commit / changed paths | Command or scenario / environment | Result and evidence | Next action |
|---|---|---|---|---|---|
| M01 | planned | — | — | Original BSP fixture and inspector pending | Start here |

## Decision and test record

For a technical fork, record the question, alternatives, chosen behavior, evidence, limitations, affected ticket IDs and a condition for revisiting it. Put lasting project decisions in [DECISIONS.md](../../.claude/DECISIONS.md). In-game evidence includes game build, mod revision, profile, SC/me3 versions when applicable, map/package hash, player count, expected/observed behavior, and logs or captures from both sides. Keep proprietary input files and machine credentials out of evidence. Use the repo's existing [testing log](../../.claude/testing-log).
