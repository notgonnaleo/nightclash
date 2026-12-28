# 2026-12-28: one bot on two games (BOTS-4)

Arena 1v1, two instances on one PC (`nclab`), game 1.03.3, C# mod, Leonardo. Logs `nightclash-i1-793335be`, `nightclash-i2-f41dd600`, lines `[BOTTEST]`.
4 bots (Raider, place 34, player number 1) over 2 rounds, 13:29:10 to 13:31:12.

| Question | Result |
|---|---|
| Is it on both games? | **Yes**, 4 of 4: same handle and id, body loaded about 0.1 s after its creation on each |
| Same place? | **Yes**: within 1 m in the samples of both logs (taken 0.1 s apart), while it walked and fought |
| Same HP? | **Yes**: every loss is in both logs, 780 to 0 for bot 2 |
| Same death? | **Yes**: 0 HP at 13:30:54.784 and .786 |
| Does it hurt both players? | Very likely: both players lost the same amount (33, then 39) at the same moments, 13:30:03 and 13:30:05, on both games |
| Does it take the hits of the other game's player? | **Not shown**: the killing hit was the host's, and the log had no attacker for the others. The log has it now |
| Does the host's game keep it? | **No**: the other game played it 13:29:25 to :28, :49 to :58, 13:30:10 to :13 and 13:31:10 to the end. The bot went on, without the orders of the host's mod |
| Anything else? | Bot 2 stood still for its first 8 s: nobody owned it. Bots 3 and 4 were replaced after 6 s by a mistake of the test, which read the bot before them |

After the run: the other game's copy has the game's own companion mark, so that game does not claim it, and the host's game takes a bot back at once
when it is not its player (MEMORY_MAP §42). Not run yet.
