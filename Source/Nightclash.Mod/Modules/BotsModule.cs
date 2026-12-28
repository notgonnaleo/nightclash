using System.Collections.Concurrent;
using System.Numerics;
using Nightclash.Mod.Models;
using Nightclash.Mod.Network;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The bots of a custom match (BOTS.md). One game plays each bot (Bot.PlayedBy): the match host's in the Arena, in a Battle Royale each
/// player's game some of them (BotDealer). It does for them what it does for its own player: it creates them, gives them their level, sends
/// them after somebody, says who killed them and brings them back. It tells the other games of every character it makes (BotAnnouncement).
/// They make the same one and only show it: the game itself keeps its position and HP the same everywhere.
/// Every tick each game adds the bots to the snapshot's players, so the rules of the match treat them like any other player.
/// - Arena and Free-for-All: a new character on its spawn for every round, at the players' level. It stands still until the round starts.
/// - Battle Royale: it starts far from the others, beside an enemy, farms, levels up with time and comes back after a death. The first
///   one starts near the local player. They go after the local player from far away, and when none keeps them busy the farthest is
///   brought near (Hunt): the ones this game plays, for its own player. Far away they do not walk out of the tide: they are put into the circle (EscapeTide). In the deathmatch
///   they go after the nearest rival, and a death is final. A teammate stays with its player. Another game only has the character while its
///   own player is near enough to have the ground there. When a player leaves, other games go on with their bots.
/// </summary>
public static class BotsModule
{
    private const int ArenaLevel = 15;
    private const int FirstCharacter = 90000; // the row of CharaInitParam of the Wylder
    private const long RetryMs = 2000; // a waiting bot asks for a character this often
    private const float FarFromPlayer = 150f; // farther away the game hardly moves a bot (MEMORY_MAP §42), and nobody sees it

    private static readonly ConcurrentQueue<(Bot Bot, ulong? Handle)> created = new(); // answers from the game thread
    private static List<Bot> bots = [];
    private static bool active;
    private static long activeSinceMs;
    private static int bornForRound; // the Arena round the characters were made for
    private static int failedInARow;
    private static List<Character> enemies = [];
    private static long enemiesReadMs;
    private static long lastThoughtMs;
    private static long lastHuntMs; // 0 = the local player has not landed yet
    private static long lastFightMs; // a rival bot was close to the local player, 0 = not since they came to the island
    private static bool hasStartedNearPlayer; // the match's first rival bot did
    private static int hitsOnDownedSeen;
    private static long lastLoggedMs;
    private static long lastAnnouncedMs;
    private static bool hasReportedNoPlace;
    private static readonly Dictionary<ulong, uint> playerNumbers = []; // by Steam id, the players' numbers in the game (Stats.MarkerOwnerId)
    private static int[] characters = [];

    /// <summary>
    /// This game plays bots of the match: it decides what they do, their HP and who killed them. All of them in the Arena, some in a
    /// Battle Royale.
    /// </summary>
    internal static bool PlaysBots => MatchmakingModule.HasBots && (MatchmakingModule.IsMatchHost || !MatchmakingModule.MatchedMode.IsArena());

    /// <summary>
    /// There are other games in the match, which show the same bots.
    /// </summary>
    private static bool AreBotsShared => !MatchmakingModule.IsAloneWithBots;

    /// <summary>
    /// A bot of this Battle Royale match is about to get a new character: it is not out, although nobody sees it.
    /// </summary>
    public static bool IsSomeoneComingBack => active && bots.Any(bot => bot.Step != BotStep.Playing && !bot.IsOut && !IsStandingElsewhere(bot));

    /// <summary>
    /// The bots of a Battle Royale that this game has no character of, because they are far away: another game plays them. Who they are and
    /// whether they stand, nothing else.
    /// </summary>
    public static List<Player> GetBotsElsewhere()
    {
        if (!active || MatchmakingModule.MatchedMode.IsArena())
        {
            return [];
        }
        return [.. bots.Where(bot => !bot.IsPlayedHere && !IsShown(bot)).Select(bot =>
        {
            BotIdentity identity = BotIds.GetIdentity(bot.Id);
            uint health = IsStandingElsewhere(bot) ? 1u : 0u;
            Hero? hero = bot.Character == 0 ? null : (Hero)(bot.Character - FirstCharacter + 1); // the rows are in the order of Hero
            return new Player { Slot = Player.FirstBotSlot, SteamId = bot.Id, SessionId = identity.SessionId, GameName = identity.Name, Hero = hero, HealthPoints = health };
        })];
    }

    /// <summary>
    /// The game that plays the bot said a moment ago that it stands.
    /// </summary>
    private static bool IsStandingElsewhere(Bot bot)
    {
        const long SaidWithinMs = 5000;

        return !bot.IsPlayedHere && !bot.IsOut && bot.Announced != null && Environment.TickCount64 - bot.AnnouncedMs < SaidWithinMs;
    }

    /// <summary>
    /// The match has the bot among its players here.
    /// </summary>
    private static bool IsShown(Bot bot)
    {
        return bot.LastSeen != null && bot.Step is BotStep.Playing or BotStep.Dead;
    }

    /// <summary>
    /// Every bot stands in this game with its level, for this Arena round (1 = the first). True in a match without bots.
    /// </summary>
    public static bool AreBotsReady(int round)
    {
        const long SettleMs = 500; // the new level's HP reaches the character a moment later

        long now = Environment.TickCount64;
        return !active || bots.All(bot => bot.Round >= round && bot.Step == BotStep.Playing && now - bot.StepSinceMs >= SettleMs);
    }

    public static void Update(GameSnapshot snapshot)
    {
        Player? local = snapshot.Local;
        if (local == null)
        {
            // A loading screen: the characters may be gone, and nobody may be sent after a place in memory that is something else now.
            BotRepository.ClearOpponents();
            foreach (Bot bot in bots)
            {
                bot.Goal = null;
            }
            ForgetMessages(); // said again every second
            return;
        }

        if (!MatchmakingModule.HasBots || local.IsPlayerAtRoundtable)
        {
            if (active)
            {
                Stop();
            }
            ForgetMessages(); // nothing from an old match makes a bot in the next one
            return;
        }

        long now = Environment.TickCount64;
        if (!active)
        {
            Start(now);
        }

        bool isArena = MatchmakingModule.MatchedMode.IsArena();
        UpdateWhoPlays(snapshot.Players, isArena, now);
        TakeCreated(now);
        UpdateSeen(snapshot.Players, local, isArena, now);
        TakeAnnouncements(now);
        ShowAnnounced(local, isArena, now);
        if (!isArena)
        {
            UpdateBattleRoyale(snapshot, local, now);
        }
        else if (PlaysBots)
        {
            UpdateArena(local, now);
        }

        foreach (Bot bot in bots.Where(IsShown))
        {
            snapshot.Players.Add(bot.LastSeen!);
        }
        if (PlaysBots)
        {
            Think(snapshot.Players, local, isArena, now);
        }
        if (PlaysBots && AreBotsShared)
        {
            KeepBots(now);
            Announce(snapshot, isArena, now);
        }
        LogBots(local, now);
    }

    /// <summary>
    /// Where every bot is and what it does, a few times a minute: nobody can see in the log otherwise why one does nothing.
    /// </summary>
    private static void LogBots(Player local, long now)
    {
        const long EveryMs = 5000;

        if (now - lastLoggedMs < EveryMs)
        {
            return;
        }
        lastLoggedMs = now;

        foreach (Bot bot in bots)
        {
            Player? player = bot.LastSeen;
            if (player == null || bot.Step != BotStep.Playing)
            {
                Log.Info($"[BOTS] {BotIds.GetName(bot.Id)}: {bot.Step} for {(now - bot.StepSinceMs) / 1000.0:F1} s{(bot.Handle == null ? "" : ", " + BotRepository.GetDrawState(bot.Handle.Value))}");
                continue;
            }

            string owner = bot.Place == null ? "" : $", {BotRepository.GetOwnerState(bot.Place)}";
            string goal = !bot.IsPlayedHere ? $"played by {bot.PlayedBy}" : bot.Goal?.Destination != null ? $"goes to {bot.Goal.Destination:F0}" : $"after {bot.Goal?.Opponent:X}";
            Log.Info($"[BOTS] {BotIds.GetName(bot.Id)}: at {player.Position:F0}, {Vector3.Distance(player.Position, local.Position):F0} m from the player, level {player.Stats?.Level} (given {bot.Level}), HP {player.HealthPoints}/{player.MaxHealthPoints}, state {player.CombatState}, team {player.Team}, {goal}{(bot.IsGoalTaken || !bot.IsPlayedHere ? "" : " (not taken)")}{owner}, {BotRepository.GetDrawState(player.Handle)}");
        }
    }

    private static void Start(long now)
    {
        // The Revenant and the Executor stay out: their family and beast are characters of their own, and the game counts them as
        // friends of every player.
        characters = [90000, 90001, 90002, 90003, 90004, 90006]; // Wylder, Guardian, Ironeye, Duchess, Raider, Recluse

        Random.Shared.Shuffle(characters);
        bots = [];
        foreach (ulong id in MatchmakingModule.Teams!.Players.Where(BotIds.IsBot))
        {
            bots.Add(new Bot { Id = id });
        }
        active = true;
        activeSinceMs = now;
        bornForRound = 0;
        failedInARow = 0;
        enemies = [];
        enemiesReadMs = 0;
        lastHuntMs = 0;
        lastFightMs = 0;
        hasStartedNearPlayer = false;
        hitsOnDownedSeen = DownedRepository.GetReviveBlockCounts()?.HitsOnBlockedPlayers ?? 0;
        created.Clear();
        lastAnnouncedMs = 0;
        hasReportedNoPlace = false;
        playerNumbers.Clear();
        Log.Info($"[BOTS] match with {bots.Count} bot(s), {(AreBotsShared ? "for every game of it" : "only on this game")}");
    }

    /// <summary>
    /// Which game plays each bot. A bot of a player who left goes to another game, which gives it a new character.
    /// </summary>
    private static void UpdateWhoPlays(List<Player> players, bool isArena, long now)
    {
        const uint MostPlayers = 6;

        foreach (Player player in players.Where(player => !player.IsBot && player.Stats?.MarkerOwnerId is > 0 and <= MostPlayers))
        {
            playerNumbers[player.IsLocalPlayer ? CustomRoomModule.OwnId : player.SteamId] = player.Stats!.MarkerOwnerId;
        }

        Dictionary<ulong, ulong> dealt = [];
        if (!isArena && AreBotsShared)
        {
            dealt = BotDealer.GetPlayers(MatchmakingModule.Teams!, [.. MatchmakingModule.Teams!.Players.Where(id => !BotIds.IsBot(id) && CanPlayBots(id, players, now))]);
        }

        foreach (Bot bot in bots)
        {
            ulong playedBy = dealt.GetValueOrDefault(bot.Id, MatchmakingModule.MatchHost);
            if (playedBy == bot.PlayedBy)
            {
                continue;
            }

            bool isTakenOver = bot.PlayedBy != 0;
            bot.PlayedBy = playedBy;
            bot.IsPlayedHere = playedBy == CustomRoomModule.OwnId;
            bot.Goal = null;
            if (bot.IsPlayedHere && bot.Character == 0)
            {
                bot.Character = characters.First(character => bots.All(other => other.Character != character));
            }
            bot.MissedSinceMs = now;
            if (bot.IsPlayedHere && isTakenOver && bot.Step != BotStep.Dead)
            {
                UpdateStep(bot, BotStep.Waiting, now - RetryMs);
            }
            Log.Info($"[BOTS] {BotIds.GetName(bot.Id)} is played {(bot.IsPlayedHere ? $"here, Nightfarer {bot.Character}" : $"by {playedBy}")}{(isTakenOver ? ", by another game until now" : "")}");
        }
    }

    /// <summary>
    /// The player is in the match, and the games would keep their bots' HP the same (SharedBotPlace.LastPlayerNumber).
    /// </summary>
    private static bool CanPlayBots(ulong id, List<Player> players, long now)
    {
        bool isHere = id == CustomRoomModule.OwnId || players.Any(player => player.SteamId == id) || MatchmakingModule.IsHeard(MessageBus.GetLastHeardMs(id), now);
        return isHere && playerNumbers.GetValueOrDefault(id) <= SharedBotPlace.LastPlayerNumber;
    }

    private static void ForgetMessages()
    {
        MessageBus.Take(MessageBus.Topics.Bots);
        MessageBus.Take(MessageBus.Topics.BotPositions);
        MessageBus.Take(MessageBus.Topics.BotBirthplaces);
    }

    private static void Stop()
    {
        active = false;
        bots = [];
        enemies = [];
        BotRepository.ClearOpponents();
        Log.Info("[BOTS] match left");
    }

    // ---- Their characters ----

    /// <summary>
    /// Gives the bot a new character there, and takes the old one out of the game.
    /// </summary>
    private static void Create(Bot bot, Vector3 position, float facing, long now)
    {
        ulong? old = bot.Handle;
        int character = bot.Character;
        SharedBotPlace? place = bot.Place;
        if (bot.IsPlayedHere)
        {
            bot.BornAt = position;
        }
        Vector3 bornAt = bot.BornAt ?? position;
        UpdateStep(bot, BotStep.Creating, now);
        bot.Handle = null;
        bot.BeatenSinceMs = 0;
        bot.Goal = null;
        bot.HoldAt = position;
        bot.DiesAtOnce = false;
        bot.ReviveBar = null;
        bot.TimesTakenBack = 0;
        bot.IsKilledByTide = false;
        bot.IsComing = true;
        bot.ComingSinceMs = 0;
        bot.FarmedEnemy = 0;
        bot.GivenUpEnemies.Clear();
        Log.Info($"[BOTS] {BotIds.GetName(bot.Id)}: new character at ({position.X:F0}, {position.Y:F0}, {position.Z:F0})");
        GameThread.Enqueue(() =>
        {
            ulong? handle = null;
            try
            {
                if (old != null)
                {
                    BotRepository.RemoveBot(old.Value);
                }
                handle = place == null
                    ? BotRepository.CreateBot(character, position, facing)
                    : BotRepository.CreateSharedBot(character, position, facing, place, bornAt);
            }
            finally
            {
                created.Enqueue((bot, handle));
            }
        });
    }

    private static void TakeCreated(long now)
    {
        const int GiveUpAfter = 5;

        while (created.TryDequeue(out (Bot Bot, ulong? Handle) answer))
        {
            Bot bot = answer.Bot;
            if (!bots.Contains(bot))
            {
                continue; // of an old match
            }
            if (bot.Step != BotStep.Creating)
            {
                bot.Handle ??= answer.Handle; // another game's until a moment ago: the next character takes this one out of the game
                continue;
            }

            if (answer.Handle == null)
            {
                UpdateStep(bot, BotStep.Waiting, now);
                failedInARow++;
                Log.Error($"[BOTS] {BotIds.GetName(bot.Id)}: the game made no character ({failedInARow} in a row), {BotRepository.GetTakenPlaces()}");
                if (failedInARow == GiveUpAfter)
                {
                    ToastRepository.ShowToast("The bots could not enter the match");
                }
                continue;
            }

            failedInARow = 0;
            foreach (Bot other in bots.Where(other => other.Handle == answer.Handle))
            {
                other.Handle = null; // its character is gone, and the game gave the number to this one
            }
            bot.Handle = answer.Handle;
            bot.LastSeen = null;
            bot.LastSeenMs = now;
            UpdateStep(bot, BotStep.Loading, now);
        }
    }

    /// <summary>
    /// Reads every character: who finished loading, who fell, who is gone.
    /// </summary>
    private static void UpdateSeen(List<Player> players, Player local, bool isArena, long now)
    {
        const long LoadsWithinMs = 20000;
        const long GoneAfterMs = 1000;
        const long DeadAfterMs = 800; // a down follows HP 0 within 100 ms
        const long BleedsOutAfterMs = 20000; // down that long: nobody picks a bot up

        Dictionary<ulong, Player> seen = GetBotsInGame().ToDictionary(player => player.SteamId);

        int hitsOnDowned = DownedRepository.GetReviveBlockCounts()?.HitsOnBlockedPlayers ?? 0;
        int newHitsOnDowned = hitsOnDowned - hitsOnDownedSeen;
        hitsOnDownedSeen = hitsOnDowned;
        Bot? hitByLocal = newHitsOnDowned <= 0 ? null : bots.Where(bot => bot.Step == BotStep.Playing && bot.LastSeen?.CombatState == 1 && !MatchTeams.IsTeammate(bot.Id))
            .MinBy(bot => Vector3.Distance(bot.LastSeen!.Position, local.Position));

        foreach (Bot bot in bots.Where(bot => bot.Handle != null))
        {
            if (bot.Step == BotStep.Loading && now - bot.StepSinceMs >= LoadsWithinMs)
            {
                Log.Error($"[BOTS] {BotIds.GetName(bot.Id)}: its character never loaded");
                UpdateStep(bot, BotStep.Waiting, now);
                continue;
            }

            if (!seen.TryGetValue(bot.Id, out Player? player))
            {
                if (bot.Step is BotStep.Playing or BotStep.Dead && now - bot.LastSeenMs >= GoneAfterMs)
                {
                    if (!BotRepository.IsBotListed(bot.Handle!.Value))
                    {
                        bot.Handle = null;
                    }
                    // Only its body is gone otherwise: the bot keeps the number, so that Create takes the rest out of the game too.
                    OnGone(bot, now);
                }
                continue;
            }

            bot.LastSeen = player;
            bot.LastSeenMs = now;
            if (bot.Step == BotStep.Waiting && !bot.IsPlayedHere)
            {
                UpdateStep(bot, BotStep.Loading, now); // it was too far away, and the game loaded its body again
            }
            if (bot.Step == BotStep.Loading)
            {
                if (player.Stats != null && player.HealthPoints > 0)
                {
                    long loadedMs = now - bot.StepSinceMs;
                    if (bot.Place != null && player.Team != TeamType.Coop)
                    {
                        PlayerRepository.UpdateTeamType(player, TeamType.Coop); // PvpModule makes a rival of it from there
                    }
                    UpdateLevel(bot, player, bot.IsPlayedHere || bot.Announced == null ? GetLevel(now) : bot.Announced.Level, now);
                    UpdateStep(bot, BotStep.Playing, now);
                    if (bot.IsPlayedHere)
                    {
                        GameThread.Enqueue(() => BotRepository.PlayArrival(player));
                    }
                    else if (bot.BornAt != null)
                    {
                        Vector3 bornAt = bot.BornAt.Value; // once more: the loading may have set it again
                        GameThread.Enqueue(() => BotRepository.UpdateBirthplace(player, bornAt));
                    }
                    Log.Info($"[BOTS] {BotIds.GetName(bot.Id)} is in the game after {loadedMs} ms: {player.Hero}, handle {player.Handle:X}, team {player.Team}, HP {player.HealthPoints}/{player.MaxHealthPoints}");
                }
                continue;
            }

            bool canBeRevived = !isArena && HasTeammateStanding(player, [.. players, .. seen.Values]);
            if (bot.IsPlayedHere && bot.Step == BotStep.Playing && bot.DiesAtOnce == canBeRevived)
            {
                bot.DiesAtOnce = !canBeRevived;
                GameThread.Enqueue(() => PlayerRepository.UpdateInstantDeath(player, !canBeRevived));
            }

            bool isBeaten = player.HealthPoints == 0 || player.CombatState == 1;
            if (bot.Step != BotStep.Playing || !isBeaten)
            {
                bot.BeatenSinceMs = 0;
                bot.ReviveBar = null;
                continue;
            }
            if (bot.BeatenSinceMs == 0)
            {
                bot.BeatenSinceMs = now;
            }

            bool isDown = player.CombatState == 1;
            if (isDown && !isArena && !bot.IsPlayedHere)
            {
                continue; // the game that plays it says how that ends
            }
            if (isDown && canBeRevived)
            {
                ShortenBleedOut(bot, player, [.. players, .. seen.Values], bot == hitByLocal ? newHitsOnDowned : 0);
            }
            if (now - bot.BeatenSinceMs >= (isDown && canBeRevived ? BleedsOutAfterMs : DeadAfterMs))
            {
                OnDeath(bot, now);
                if (isDown && bot.IsPlayedHere)
                {
                    // Its last teammate fell, or nobody came. Left on the ground it would get up again: hits fill its revive bar.
                    GameThread.Enqueue(() => PlayerRepository.KillPlayer(player));
                }
            }
        }
    }

    /// <summary>
    /// The characters of the bots whose body is loaded.
    /// </summary>
    private static List<Player> GetBotsInGame()
    {
        var identities = new Dictionary<ulong, BotIdentity>();
        var seen = new List<Player>();
        foreach (Bot bot in bots.Where(bot => bot.Handle != null))
        {
            if (bot.Place == null)
            {
                identities[bot.Handle!.Value] = BotIds.GetIdentity(bot.Id);
                continue;
            }

            Player? player = BotRepository.GetSharedBot(bot.Place, BotIds.GetIdentity(bot.Id));
            if (player != null && player.Handle == bot.Handle)
            {
                seen.Add(player);
            }
        }
        seen.AddRange(BotRepository.GetBots(identities));
        return seen;
    }

    /// <summary>
    /// A rival's hits on a downed bot finish it, as they do a downed player: they take time off the bleed-out and never fill the revive
    /// bar. `hitsByLocal`: the local player's own, which the game already kept off the bar.
    /// </summary>
    private static void ShortenBleedOut(Bot bot, Player player, List<Player> players, int hitsByLocal)
    {
        if (player.Downed == null)
        {
            return;
        }

        List<ulong> rivals = [.. players.Where(other => MatchTeams.SideOf(other) != MatchTeams.SideOf(player)).Select(other => other.Handle)];
        int hits = hitsByLocal;
        if (ReviveGuardService.IsRivalHitOnReviveBar(bot.ReviveBar ?? float.NaN, player.Downed.ReviveBar, player.LastAttacker ?? 0, rivals))
        {
            DownedRepository.UpdateReviveBar(player, bot.ReviveBar!.Value);
            hits++;
        }
        else
        {
            bot.ReviveBar = player.Downed.ReviveBar;
        }

        float? clock = hits == 0 ? null : ReviveGuardService.GetBleedOutAfterRivalHits(player.Downed.BleedOutClock, hits);
        if (clock != null)
        {
            DownedRepository.UpdateBleedOutClock(player, clock.Value);
            DownedRepository.UpdateBleedOutPause(player, 0);
            Log.Info($"[BOTS] {BotIds.GetName(bot.Id)} is down: {hits} rival hit(s), bleed-out {player.Downed.BleedOutClock:F1} -> {clock:F1} s");
        }
    }

    /// <summary>
    /// The game took the character away. After a fall that is its death. A Battle Royale bot with HP left was only too far from the local
    /// player for the game to keep it: it gets another place. One that another game plays is still there: this game makes it again.
    /// </summary>
    private static void OnGone(Bot bot, long now)
    {
        if (bot.LastSeen == null)
        {
            return; // it never loaded
        }

        bool hadHealth = bot.LastSeen.HealthPoints > 0;
        if (bot.Step == BotStep.Playing && hadHealth && (!bot.IsPlayedHere || !MatchmakingModule.MatchedMode.IsArena()))
        {
            Log.Info($"[BOTS] {BotIds.GetName(bot.Id)}: its character is gone, {(bot.IsPlayedHere ? "it gets another one" : "on this game only")}");
            UpdateStep(bot, BotStep.Waiting, now);
            return;
        }

        if (bot.Step == BotStep.Playing)
        {
            OnDeath(bot, now);
        }
        bot.LastSeen = GetFallen(bot.LastSeen);
    }

    private static bool HasTeammateStanding(Player fallen, List<Player> players)
    {
        return players.Any(player => player.Handle != fallen.Handle && player.HealthPoints > 0 && player.CombatState != 1 && MatchTeams.SideOf(player) == MatchTeams.SideOf(fallen));
    }

    private static void OnDeath(Bot bot, long now)
    {
        UpdateStep(bot, BotStep.Dead, now);
        bot.BeatenSinceMs = 0;
        Log.Info($"[BOTS] {BotIds.GetName(bot.Id)} died, last hit by {bot.LastSeen!.LastAttacker:X}");
        if (bot.IsPlayedHere && BattleRoyaleModule.IsDeathmatch)
        {
            LeaveMatch(bot);
        }
    }

    /// <summary>
    /// The bot is out of the match, for every game. The others hear it from the one that plays the bot.
    /// </summary>
    private static void LeaveMatch(Bot bot)
    {
        bot.IsOut = true;
        BattleRoyaleEndModule.ReportBotDefeat(bot.Id);
        Log.Info($"[BOTS] {BotIds.GetName(bot.Id)} is out of the match");
    }

    /// <summary>
    /// A dead bot whose character is gone: what the match still needs to know of it.
    /// </summary>
    private static Player GetFallen(Player last)
    {
        return new Player
        {
            Slot = last.Slot,
            SessionId = last.SessionId,
            SteamId = last.SteamId,
            GameName = last.GameName,
            Hero = last.Hero,
            MapId = last.MapId,
            CharacterTypeId = last.CharacterTypeId,
            Team = last.Team,
            HealthPoints = 0,
            MaxHealthPoints = last.MaxHealthPoints,
            Position = last.Position,
            LastAttacker = last.LastAttacker,
            DowningAttacker = last.DowningAttacker,
        };
    }

    private static int GetLevel(long now)
    {
        return MatchmakingModule.MatchedMode.IsArena() ? ArenaLevel : BotBrain.GetBattleRoyaleLevel((now - activeSinceMs) / 1000.0);
    }

    /// <summary>
    /// The level with the HP it brings, full, as a player who levels up at a Site of Grace.
    /// </summary>
    private static void UpdateLevel(Bot bot, Player player, int level, long now)
    {
        bot.Level = level;
        bot.LevelSinceMs = now;
        GameThread.Enqueue(() => PlayerRepository.UpdateLevel(player, level));
    }

    private static void FillHealth(Bot bot, long now)
    {
        const long AfterLevelMs = 2000;

        Player player = bot.LastSeen!;
        bool isNewLevel = now - bot.LevelSinceMs < AfterLevelMs;
        if ((isNewLevel || bot.HoldAt != null) && player.HealthPoints > 0 && player.HealthPoints < player.MaxHealthPoints)
        {
            PlayerRepository.UpdateCurrentHealthPoints(player, (int)(player.MaxHealthPoints - player.HealthPoints));
        }
    }

    private static void UpdateStep(Bot bot, BotStep step, long now)
    {
        bot.Step = step;
        bot.StepSinceMs = now;
    }

    // ---- The rules of each mode ----

    private static void UpdateArena(Player local, long now)
    {
        int? round = ArenaRoundModule.UpcomingRound;
        if (round != null && round != bornForRound)
        {
            bornForRound = round.Value;
            foreach (Bot bot in bots)
            {
                UpdateStep(bot, BotStep.Waiting, now - RetryMs);
            }
        }

        foreach (Bot bot in bots)
        {
            if (bot.Step == BotStep.Waiting && round != null && now - bot.StepSinceMs >= RetryMs && UpdatePlace(bot, local))
            {
                bot.Birth++;
                bot.Round = round.Value;
                (Vector3 position, float yaw) = ArenaModule.GetSpawnOf(bot.Id);
                Create(bot, position, yaw, now);
            }
            if (bot.Step != BotStep.Playing)
            {
                continue;
            }

            if (ArenaRoundModule.IsFighting)
            {
                bot.HoldAt = null;
            }
            else
            {
                bot.HoldAt ??= bot.LastSeen!.Position;
                if (round != null)
                {
                    FillHealth(bot, now);
                }
            }
        }
    }

    /// <summary>
    /// Where the bot's next character goes in the games of the match: among the companions of this game's own player. False while that is
    /// not known, and when the games would not keep its HP the same there.
    /// </summary>
    private static bool UpdatePlace(Bot bot, Player local)
    {
        if (!AreBotsShared)
        {
            bot.Place = null;
            return true;
        }
        if (local.Stats == null)
        {
            return false; // still loading
        }

        uint number = local.Stats.MarkerOwnerId;
        if (number is 0 or > SharedBotPlace.LastPlayerNumber)
        {
            if (!hasReportedNoPlace)
            {
                hasReportedNoPlace = true;
                Log.Error($"[BOTS] this player has number {number}: the games would not keep the bots' HP the same");
                ToastRepository.ShowToast("The bots could not enter the match");
            }
            return false;
        }

        bot.Place = GetPlace(bot.Id, (byte)number, isPlayedHere: true);
        return true;
    }

    /// <summary>
    /// The bots have the last places of the player's companions: the copies a Revenant raises take the first free ones.
    /// </summary>
    internal static SharedBotPlace GetPlace(ulong bot, byte playerNumber, bool isPlayedHere)
    {
        return new SharedBotPlace { PlayerNumber = playerNumber, Slot = SharedBotPlace.LastSlot - BotIds.GetIndex(bot), IsPlayedHere = isPlayedHere };
    }

    // ---- The same bots in every game ----

    /// <summary>
    /// The game that plays the bots: tells the others of each one's character, again and again. A game that still loads misses it.
    /// </summary>
    private static void Announce(GameSnapshot snapshot, bool isArena, long now)
    {
        const long EveryMs = 1000;

        bool isAnybodyHere = snapshot.Players.Any(player => !player.IsLocalPlayer && !player.IsBot);
        if (!isAnybodyHere || now - lastAnnouncedMs < EveryMs)
        {
            return;
        }
        lastAnnouncedMs = now;

        foreach (Bot bot in bots.Where(bot => bot.IsPlayedHere && bot.Place != null && IsInTheMatch(bot)))
        {
            Vector3? position = isArena ? null : GetPosition(bot);
            var announcement = new BotAnnouncement
            {
                BotIndex = BotIds.GetIndex(bot.Id),
                Birth = bot.Birth,
                Round = bot.Round,
                Level = bot.Step == BotStep.Playing ? bot.Level : GetLevel(now),
                Character = bot.Character,
                PlayerNumber = bot.Place!.PlayerNumber,
            };
            (uint key, uint value) = announcement.Encode();
            MessageBus.Publish(MessageBus.Topics.Bots, key, value);
            if (position != null && bot.BornAt != null)
            {
                PublishPlace(MessageBus.Topics.BotBirthplaces, bot, bot.BornAt.Value);
                PublishPlace(MessageBus.Topics.BotPositions, bot, position.Value);
            }
        }
    }

    private static void PublishPlace(ushort topic, Bot bot, Vector3 position)
    {
        Vector3? onIsland = IslandMapService.GetOnIsland(position);
        if (onIsland != null)
        {
            (uint key, uint value) = new BotPosition { BotIndex = BotIds.GetIndex(bot.Id), Birth = bot.Birth, OnIsland = onIsland.Value }.Encode();
            MessageBus.Publish(topic, key, value);
        }
    }

    /// <summary>
    /// It has a character that stands, loads, or is down and may be revived.
    /// </summary>
    private static bool IsInTheMatch(Bot bot)
    {
        return bot.Step == BotStep.Loading || (bot.Step == BotStep.Playing && (bot.BeatenSinceMs == 0 || bot.LastSeen!.CombatState == 1));
    }

    /// <summary>
    /// The game that plays the bots: takes back one that another game plays, or nobody. It would stand still, or not do what this game says.
    /// </summary>
    private static void KeepBots(long now)
    {
        const long AgainAfterMs = 500;
        const int LoggedTimes = 5;

        foreach (Bot bot in bots.Where(bot => bot.IsPlayedHere && bot.Place != null && bot.Step == BotStep.Playing && bot.BeatenSinceMs == 0 && now - bot.TakenBackMs >= AgainAfterMs))
        {
            if (BotRepository.IsPlayedHere(bot.Place!))
            {
                continue;
            }

            Player player = bot.LastSeen!;
            bot.TakenBackMs = now;
            bot.Goal = null; // said again: whoever played it meanwhile gave it none
            bot.TimesTakenBack++;
            if (bot.TimesTakenBack <= LoggedTimes)
            {
                Log.Info($"[BOTS] {BotIds.GetName(bot.Id)} is not played here ({BotRepository.GetOwnerState(bot.Place!)}): taken back{(bot.TimesTakenBack == LoggedTimes ? ", no more lines about it" : "")}");
            }
            GameThread.Enqueue(() => BotRepository.UpdateOwnerToThisGame(player));
        }
    }

    /// <summary>
    /// For the bots that other games play: the last character this one was told of, and where it is.
    /// </summary>
    private static void TakeAnnouncements(long now)
    {
        foreach (ReceivedMessage message in MessageBus.Take(MessageBus.Topics.Bots))
        {
            BotAnnouncement announcement = BotAnnouncement.Decode(message.Message.Key, message.Message.Value);
            Bot? bot = bots.Find(other => BotIds.GetIndex(other.Id) == announcement.BotIndex);
            if (bot != null && !bot.IsPlayedHere && message.From == bot.PlayedBy && announcement.PlayerNumber is not 0 and <= SharedBotPlace.LastPlayerNumber)
            {
                if (bot.Announced?.Birth != announcement.Birth)
                {
                    bot.AnnouncedAt = null; // of the character before
                    bot.BornAt = null;
                }
                bot.Announced = announcement;
                bot.AnnouncedMs = now;
            }
        }

        foreach (ReceivedMessage message in MessageBus.Take(MessageBus.Topics.BotBirthplaces))
        {
            BotPosition birthplace = BotPosition.Decode(message.Message.Key, message.Message.Value);
            Bot? bot = GetBotOf(birthplace, message.From);
            if (bot != null)
            {
                bot.BornAt = IslandMapService.GetPosition(birthplace.OnIsland);
            }
        }
        foreach (ReceivedMessage message in MessageBus.Take(MessageBus.Topics.BotPositions))
        {
            BotPosition position = BotPosition.Decode(message.Message.Key, message.Message.Value);
            Bot? bot = GetBotOf(position, message.From);
            if (bot != null)
            {
                bot.AnnouncedAt = IslandMapService.GetPosition(position.OnIsland);
            }
        }
    }

    /// <summary>
    /// The bot a position is about, null when it is of a character before this one or comes from a game that does not play the bot.
    /// </summary>
    private static Bot? GetBotOf(BotPosition position, ulong from)
    {
        Bot? bot = bots.Find(other => BotIds.GetIndex(other.Id) == position.BotIndex);
        bool isOfItsCharacter = bot?.Announced != null && (bot.Announced.Birth & BotPosition.BirthBits) == position.Birth;
        return isOfItsCharacter && !bot!.IsPlayedHere && from == bot.PlayedBy ? bot : null;
    }

    /// <summary>
    /// Makes the characters other games told of. In the Arena once this game's own player is on the way to the next round too, in a Battle
    /// Royale once that player is near enough. One that was lost here is made again where it was: the game that plays it moves it on.
    /// </summary>
    private static void ShowAnnounced(Player local, bool isArena, long now)
    {
        const long AliveWithinMs = 2000; // the other game goes on telling of it only while it stands
        const float ShownWithin = 300f; // farther away this game may not have the ground there

        foreach (Bot bot in bots.Where(bot => !bot.IsPlayedHere && bot.Announced != null && bot.Step != BotStep.Creating))
        {
            BotAnnouncement announced = bot.Announced!;
            if (!isArena)
            {
                UpdateShown(bot, announced, now);
                bool isNear = bot.AnnouncedAt != null && bot.BornAt != null && BotBrain.GetFlatDistance(bot.AnnouncedAt.Value, local.Position) <= ShownWithin && IsPlayerOnTheIsland(local, now);
                if (isNear && bot.Step == BotStep.Waiting && now - bot.StepSinceMs >= RetryMs && now - bot.AnnouncedMs < AliveWithinMs)
                {
                    Create(bot, bot.AnnouncedAt!.Value, 0f, now);
                }
                continue;
            }

            bool isNew = announced.Birth != bot.Birth && ArenaRoundModule.UpcomingRound != null;
            bool isLost = announced.Birth == bot.Birth && bot.Step == BotStep.Waiting && now - bot.StepSinceMs >= RetryMs && now - bot.AnnouncedMs < AliveWithinMs;
            if (!isNew && !isLost)
            {
                continue;
            }

            (Vector3 position, float yaw) = ArenaModule.GetSpawnOf(bot.Id);
            bot.BornAt = position;
            if (isLost && bot.LastSeen != null)
            {
                position = bot.LastSeen.Position;
            }
            bot.Birth = announced.Birth;
            bot.Round = announced.Round;
            bot.Character = announced.Character;
            bot.Place = GetPlace(bot.Id, announced.PlayerNumber, isPlayedHere: false);
            Create(bot, position, yaw, now);
        }
    }

    /// <summary>
    /// Battle Royale, a bot another game plays: takes over its new character's data and its level. The character itself is only made when it is near.
    /// </summary>
    private static void UpdateShown(Bot bot, BotAnnouncement announced, long now)
    {
        bool isNew = announced.Birth != bot.Birth || announced.PlayerNumber != bot.Place?.PlayerNumber;
        if (isNew)
        {
            if (bot.Handle != null)
            {
                ulong old = bot.Handle.Value;
                GameThread.Enqueue(() => BotRepository.RemoveBot(old));
            }
            bot.Handle = null;
            bot.LastSeen = null;
            bot.BeatenSinceMs = 0;
            bot.Birth = announced.Birth;
            bot.Character = announced.Character;
            bot.Place = GetPlace(bot.Id, announced.PlayerNumber, isPlayedHere: false);
            UpdateStep(bot, BotStep.Waiting, now - RetryMs);
        }
        else if (announced.Level > bot.Level && bot.Step == BotStep.Playing && bot.BeatenSinceMs == 0)
        {
            UpdateLevel(bot, bot.LastSeen!, announced.Level, now);
        }
    }

    private static void UpdateBattleRoyale(GameSnapshot snapshot, Player local, long now)
    {
        const long ReadEnemiesEveryMs = 2000;
        const long ComesBackAfterMs = 14000;
        const long ComesBackWithinMs = 60000; // in the deathmatch, where everybody waits for it to know who is left
        const float KeptWithin = 450f; // farther from the local player the game has no ground for the bot to stand on

        if (now - enemiesReadMs >= ReadEnemiesEveryMs)
        {
            enemiesReadMs = now;
            enemies = [.. EnemyRepository.GetLivingEnemies().Where(IsReachable)];
        }

        TideCircle? circle = NightTideRepository.GetCircle(local);
        foreach (Bot bot in bots.Where(bot => !bot.IsPlayedHere))
        {
            bot.IsOut = BattleRoyaleEndModule.IsKnownDefeated(bot.Id);
        }
        foreach (Bot bot in bots.Where(bot => bot.IsPlayedHere))
        {
            if (bot.Step == BotStep.Playing || !BattleRoyaleModule.IsDeathmatch)
            {
                bot.MissedSinceMs = now;
            }
            else if (!bot.IsOut && now - bot.MissedSinceMs >= ComesBackWithinMs)
            {
                Log.Error($"[BOTS] {BotIds.GetName(bot.Id)} did not come back in the deathmatch");
                LeaveMatch(bot);
                UpdateStep(bot, BotStep.Dead, now - 1); // nobody killed it: nothing to report
            }

            if (bot.Step == BotStep.Playing)
            {
                bot.HoldAt = null;
                FillHealth(bot, now);
                TakeTideDamage(bot, circle, now);
                int level = GetLevel(now);
                if (level > bot.Level && bot.BeatenSinceMs == 0 && !IsRivalNear(bot, snapshot.Players))
                {
                    UpdateLevel(bot, bot.LastSeen!, level, now);
                }
                if (!EscapeTide(bot, snapshot.Players, circle, now) && Vector3.Distance(bot.LastSeen!.Position, local.Position) > KeptWithin && !bot.LastSeen.IsDead)
                {
                    Log.Info($"[BOTS] {BotIds.GetName(bot.Id)} is too far from the player: it gets another place");
                    UpdateStep(bot, BotStep.Waiting, now - RetryMs);
                }
            }
            else if (bot.Step == BotStep.Dead && bot.StepSinceMs == now)
            {
                ReportDeath(bot, snapshot.Players, circle);
            }
            else if (bot.Step == BotStep.Dead && !bot.IsOut && now - bot.StepSinceMs >= ComesBackAfterMs)
            {
                UpdateStep(bot, BotStep.Waiting, now - RetryMs);
            }

            if (bot.Step == BotStep.Waiting && now - bot.StepSinceMs >= RetryMs && IsPlayerOnTheIsland(local, now))
            {
                Vector3? place = UpdatePlace(bot, local) ? GetStartPlace(bot, snapshot.Players, local, circle) : null;
                if (place != null)
                {
                    bot.Birth++;
                    Create(bot, Vector3.Round(place.Value), 0f, now); // whole meters: the other games are told no more than that
                }
                else
                {
                    UpdateStep(bot, BotStep.Waiting, now);
                }
            }
        }
        Hunt(snapshot.Players, local, circle, now);
    }

    /// <summary>
    /// The game's tide does nothing to a bot. In the deathmatch it takes from one what it takes from a player: a bot that never gets into the
    /// last circle would keep the match open for ever, and so would the last two when the circle is gone.
    /// </summary>
    private static void TakeTideDamage(Bot bot, TideCircle? circle, long now)
    {
        const int HealthPointsASecond = 34;
        const long EveryMs = 1000;

        Player player = bot.LastSeen!;
        if (circle == null || !BattleRoyaleModule.IsDeathmatch || bot.BeatenSinceMs != 0 || BotBrain.IsInside(player.Position, circle) || now - bot.TideMs < EveryMs)
        {
            return;
        }

        bot.TideMs = now;
        if (player.HealthPoints > HealthPointsASecond)
        {
            PlayerRepository.UpdateCurrentHealthPoints(player, -HealthPointsASecond);
            return;
        }
        bot.IsKilledByTide = true;
        GameThread.Enqueue(() => PlayerRepository.KillPlayer(player));
        Log.Info($"[BOTS] {BotIds.GetName(bot.Id)} dies in the tide at {player.Position:F0}");
    }

    /// <summary>
    /// Puts a bot that has to leave the tide into the circle at once when nobody sees it: far from every player who is not
    /// defeated and only watches. True when it was moved.
    /// </summary>
    private static bool EscapeTide(Bot bot, List<Player> players, TideCircle? circle, long now)
    {
        const long AgainAfterMs = 3000;
        const long NextBotAfterMs = 500; // each one's place counts on where the others are by then
        const float NearEnoughToRun = 40f;

        Player player = bot.LastSeen!;
        bool isUnseen = players.Where(other => other.IsLocalPlayer ? !BattleRoyaleEndModule.IsDefeated : !other.IsDead)
            .All(other => BotBrain.GetFlatDistance(player.Position, other.Position) > FarFromPlayer);
        if (!isUnseen || now - bot.MovedMs < AgainAfterMs || bots.Any(other => now - other.MovedMs < NextBotAfterMs) || bot.BeatenSinceMs != 0 || MatchTeams.IsTeammate(bot.Id))
        {
            return false;
        }

        Vector3? refuge = BotBrain.GetRefuge(player.Position, circle, BattleRoyaleModule.IsDeathmatch);
        if (refuge == null || BotBrain.GetFlatDistance(player.Position, refuge.Value) <= NearEnoughToRun)
        {
            return false;
        }

        List<Vector3> others = [.. bots.Where(other => other != bot).Select(GetPosition).Where(position => position != null).Select(position => position!.Value)];
        Vector3? place = BotBrain.GetPlaceInCircle(circle!, others, enemies);
        if (place == null)
        {
            return false; // it runs, as far as the game lets it
        }

        Log.Info($"[BOTS] {BotIds.GetName(bot.Id)} leaves the tide: from {player.Position:F0} to {place.Value:F0}");
        Move(bot, place.Value + new Vector3(3f, 0f, 0f), now);
        return true;
    }

    /// <summary>
    /// Puts a bot at a place at once. What it did there is over.
    /// </summary>
    private static void Move(Bot bot, Vector3 place, long now)
    {
        Player player = bot.LastSeen!;
        Vector3 target = place + new Vector3(0f, 2f, 0f); // the ground there may be a little higher
        bot.MovedMs = now;
        bot.Goal = null;
        bot.FarmedEnemy = 0;
        GameThread.Enqueue(() => BotRepository.UpdatePosition(player, target));
    }

    /// <summary>
    /// Keeps the local player busy: when no rival bot fights them or is on its way, the farthest one is brought near them, with its
    /// team. While one team is there a second one joins it later (BotBrain.ShouldHunt). Only bots this game plays, and none that is with
    /// another player now.
    /// </summary>
    private static void Hunt(List<Player> players, Player local, TideCircle? circle, long now)
    {
        const float WithAnotherPlayer = 60f;
        const float OutOfSight = 50f;
        const float FromPlayer = 80f;

        if (local.HealthPoints == 0 || local.CombatState == 1 || BattleRoyaleEndModule.IsDefeated)
        {
            lastFightMs = 0; // the next one may come as soon as they are back
            return;
        }
        if (!IsPlayerOnTheIsland(local, now))
        {
            return;
        }
        if (lastHuntMs == 0)
        {
            lastHuntMs = now;
        }

        List<Bot> rivals = [.. bots.Where(bot => bot.Step == BotStep.Playing && bot.BeatenSinceMs == 0 && !MatchTeams.IsTeammate(bot.Id))];
        foreach (Bot bot in rivals)
        {
            UpdateComing(bot, BotBrain.GetFlatDistance(bot.LastSeen!.Position, local.Position), now);
        }
        if (rivals.Any(bot => BotBrain.IsOnPlayer(BotBrain.GetFlatDistance(bot.LastSeen!.Position, local.Position), isComing: false)))
        {
            lastFightMs = now;
        }

        List<Bot> onPlayer = [.. rivals.Where(bot => BotBrain.IsOnPlayer(BotBrain.GetFlatDistance(bot.LastSeen!.Position, local.Position), bot.IsComing))];
        if (!BotBrain.ShouldHunt(onPlayer.Select(bot => MatchTeams.SideOf(bot.LastSeen!)).Distinct().Count(), now - lastHuntMs, now - lastFightMs))
        {
            return;
        }

        List<Player> others = [.. players.Where(player => !player.IsLocalPlayer && !player.IsDead)];
        List<Bot> far = [.. rivals.Where(bot => bot.IsPlayedHere && !onPlayer.Contains(bot) && others.All(other => BotBrain.GetFlatDistance(bot.LastSeen!.Position, other.Position) > WithAnotherPlayer) && BotBrain.GetFlatDistance(bot.LastSeen!.Position, local.Position) > OutOfSight)];
        Bot? farthest = far.MaxBy(bot => BotBrain.GetFlatDistance(bot.LastSeen!.Position, local.Position));
        if (farthest == null)
        {
            return;
        }

        Vector3? place = BotBrain.GetHuntPlace(local.Position, farthest.LastSeen!.Position, enemies, circle, FromPlayer);
        if (place == null)
        {
            return; // no enemy there now: the next tick looks again
        }

        lastHuntMs = now;
        Vector3 position = place.Value;
        foreach (Bot bot in far.Where(bot => bot == farthest || MatchTeams.AreTeammates(bot.Id, farthest.Id)))
        {
            position += new Vector3(3f, 0f, 0f);
            Log.Info($"[BOTS] {BotIds.GetName(bot.Id)} hunts: from {BotBrain.GetFlatDistance(bot.LastSeen!.Position, local.Position):F0} m to {BotBrain.GetFlatDistance(position, local.Position):F0} m from the player");
            Move(bot, position, now);
            bot.IsComing = true;
            bot.ComingFrom = BotBrain.GetFlatDistance(position, local.Position);
            bot.ComingSinceMs = now;
        }
    }

    /// <summary>
    /// Looks every few seconds whether the bot got nearer to the local player.
    /// </summary>
    private static void UpdateComing(Bot bot, float distance, long now)
    {
        const long EveryMs = 10000;
        const float Nearer = 10f;

        if (bot.ComingSinceMs != 0 && now - bot.ComingSinceMs < EveryMs)
        {
            return;
        }

        bot.IsComing = bot.ComingSinceMs == 0 || distance < bot.ComingFrom - Nearer;
        bot.ComingFrom = distance;
        bot.ComingSinceMs = now;
    }

    /// <summary>
    /// The enemy stands where one can walk, not on a roof or a tower: a bot falls off there, and never gets back up to it.
    /// </summary>
    private static bool IsReachable(Character enemy)
    {
        const float GroundWithin = 5f;

        bool isGroundKnown = IslandMapService.Centre != null;
        return !isGroundKnown || IslandMapService.IsOnWalkableGround(enemy.Position, GroundWithin);
    }

    /// <summary>
    /// Somebody of another side is close enough to fight the bot: no new level now, it would heal it.
    /// </summary>
    private static bool IsRivalNear(Bot bot, List<Player> players)
    {
        const float NearWithin = 40f;

        Player player = bot.LastSeen!;
        List<Player> others = [.. players, .. bots.Where(other => other != bot && other.Step == BotStep.Playing).Select(other => other.LastSeen!)];
        return others.Any(other => MatchTeams.SideOf(other) != MatchTeams.SideOf(player) && Vector3.Distance(other.Position, player.Position) < NearWithin);
    }

    /// <summary>
    /// The local player landed. Until then they are in the air, and the game loads the island bit by bit.
    /// </summary>
    private static bool IsPlayerOnTheIsland(Player local, long now)
    {
        const float GroundWithin = 5f;
        const long LandedAfterMs = 90000; // whatever the map says

        bool isThere = local.HealthPoints > 0 || BattleRoyaleEndModule.IsDefeated;
        return isThere && (IslandMapService.IsOnWalkableGround(local.Position, GroundWithin) || now - activeSinceMs >= LandedAfterMs);
    }

    /// <summary>
    /// A teammate starts beside the local player, a rival beside the first of its team, and that one far from everybody. The match's first
    /// rival starts near the local player: somebody to fight right after the landing.
    /// </summary>
    private static Vector3? GetStartPlace(Bot bot, List<Player> players, Player local, TideCircle? circle)
    {
        Vector3 beside = new Vector3(3f, 2f, 0f); // 2 m up: the ground there may be a little higher

        if (MatchTeams.IsTeammate(bot.Id))
        {
            return local.Position + beside;
        }

        List<Bot> playing = [.. bots.Where(other => other != bot && other.Step is BotStep.Creating or BotStep.Loading or BotStep.Playing)];
        Bot? partner = playing.Find(other => MatchTeams.AreTeammates(other.Id, bot.Id));
        if (partner != null)
        {
            Vector3? position = GetPosition(partner);
            return position == null ? null : position.Value + beside;
        }

        if (!hasStartedNearPlayer)
        {
            const float FromPlayer = 55f;

            hasStartedNearPlayer = true; // without an enemy there, Hunt brings one a few seconds later
            Vector3? near = BotBrain.GetHuntPlace(local.Position, local.Position, enemies, circle, FromPlayer);
            if (near != null)
            {
                Log.Info($"[BOTS] {BotIds.GetName(bot.Id)} starts {BotBrain.GetFlatDistance(near.Value, local.Position):F0} m from the player");
                return near.Value + beside;
            }
        }

        List<Vector3> others = [.. playing.Where(other => !MatchTeams.IsTeammate(other.Id)).Select(GetPosition).Where(position => position != null).Select(position => position!.Value)];
        others.AddRange(players.Where(player => !player.IsLocalPlayer && !player.IsDead).Select(player => player.Position));
        Vector3? place = BotBrain.GetStartPlace(local.Position, others, enemies, circle);
        if (place == null && circle != null && BattleRoyaleModule.IsDeathmatch)
        {
            // The last circle is too small to be far from anybody. The local player may be out of it, watching.
            return (BotBrain.GetPlaceInCircle(circle, others, enemies) ?? local.Position) + beside;
        }
        return place == null ? null : place.Value + beside;
    }

    private static Vector3? GetPosition(Bot bot)
    {
        if (!bot.IsPlayedHere)
        {
            return IsShown(bot) ? bot.LastSeen!.Position : bot.AnnouncedAt;
        }
        return bot.Step == BotStep.Playing ? bot.LastSeen!.Position : bot.HoldAt;
    }

    private static void ReportDeath(Bot bot, List<Player> players, TideCircle? circle)
    {
        Player fallen = bot.LastSeen!;
        bool byTide = bot.IsKilledByTide || !BotBrain.IsInside(fallen.Position, circle);
        KillFeedModule.ReportBotDeath(fallen, bot.IsKilledByTide ? null : GetKiller(fallen, [.. players, .. bots.Where(other => other != bot && other.LastSeen != null).Select(other => other.LastSeen!)]), byTide);
    }

    /// <summary>
    /// The player or bot of another side whose hit was the bot's last one, null when it was an enemy, a fall or the tide.
    /// </summary>
    internal static Player? GetKiller(Player fallen, List<Player> players)
    {
        if (fallen.LastAttacker == null)
        {
            return null;
        }
        return players.Find(player => player.Handle == fallen.LastAttacker && MatchTeams.SideOf(player) != MatchTeams.SideOf(fallen));
    }

    /// <summary>
    /// The same in an Arena round, where the only rival there is did it when the last hit names nobody, as for a player
    /// (ArenaRoundModule.KillerOf).
    /// </summary>
    internal static Player? GetArenaKiller(Player fallen, List<Player> players)
    {
        List<Player> rivals = [.. players.Where(player => MatchTeams.SideOf(player) != MatchTeams.SideOf(fallen))];
        return GetKiller(fallen, players) ?? (rivals.Count == 1 ? rivals[0] : null);
    }

    // ---- What they do ----

    /// <summary>
    /// Chooses what each bot does, and tells the game when it is something else than before.
    /// </summary>
    private static void Think(List<Player> players, Player local, bool isArena, long now)
    {
        const long EveryMs = 500;

        if (now - lastThoughtMs < EveryMs)
        {
            return;
        }
        lastThoughtMs = now;

        List<Player> standing = [.. players.Where(player => player.HealthPoints > 0 && player.CombatState != 1 && !(isArena && ArenaRoundModule.IsOutOfRound(player)))];
        TideCircle? circle = isArena ? null : NightTideRepository.GetCircle(local);
        foreach (Bot bot in bots.Where(bot => bot.IsPlayedHere && bot.Step == BotStep.Playing && bot.BeatenSinceMs == 0))
        {
            BotGoal goal = GetGoal(bot, standing, circle, isArena, now);
            Vector3? opponentAt = goal.Destination == null ? GetPositionOf(goal.Opponent, standing) : null;
            bot.IsClosingIn = opponentAt != null && BotBrain.ShouldCloseIn(bot.IsClosingIn, Vector3.Distance(opponentAt.Value, bot.LastSeen!.Position));
            if (bot.IsClosingIn)
            {
                goal = goal with { Destination = opponentAt };
            }
            if (!IsNewGoal(bot.Goal, goal) && bot.IsGoalTaken)
            {
                continue;
            }

            Player player = bot.LastSeen!;
            bot.Goal = goal;
            bot.IsGoalTaken = false;
            GameThread.Enqueue(() => bot.IsGoalTaken = BotRepository.UpdateOpponent(player, goal.Opponent) && BotRepository.UpdateDestination(player, goal.Destination));
        }
    }

    private static Vector3? GetPositionOf(ulong? opponent, List<Player> standing)
    {
        Character? player = standing.Find(other => other.Handle == opponent);
        return (player ?? enemies.Find(enemy => enemy.Handle == opponent))?.Position;
    }

    private static BotGoal GetGoal(Bot bot, List<Player> standing, TideCircle? circle, bool isArena, long now)
    {
        const long GivesUpAfterMs = 45000;

        if (bot.HoldAt != null)
        {
            return new BotGoal(bot.HoldAt, null);
        }

        Player player = bot.LastSeen!;
        List<Player> rivals = [.. standing.Where(other => MatchTeams.SideOf(other) != MatchTeams.SideOf(player))];
        ulong? current = bot.Goal?.Opponent;
        if (isArena)
        {
            return new BotGoal(null, BotBrain.GetNearest(player.Position, rivals, current, float.MaxValue));
        }

        bool followsPlayer = MatchTeams.IsTeammate(bot.Id) && standing.Any(other => other.IsLocalPlayer);
        if (followsPlayer)
        {
            return new BotGoal(null, null); // the game's own way: it stays with the local player and fights what comes near
        }

        if (bot.FarmedEnemy != 0 && now - bot.FarmedSinceMs >= GivesUpAfterMs)
        {
            bot.GivenUpEnemies.Add(bot.FarmedEnemy);
        }
        Player? leader = standing.Where(other => MatchTeams.SideOf(other) == MatchTeams.SideOf(player)).MinBy(other => other.SteamId);
        List<Character> farmed = [.. enemies.Where(enemy => !bot.GivenUpEnemies.Contains(enemy.Handle))];
        BotGoal goal = BotBrain.GetBattleRoyaleGoal(player, rivals, farmed, leader?.SteamId == bot.Id ? null : leader, circle, BattleRoyaleModule.IsDeathmatch, current);

        ulong farming = goal.Opponent != null && farmed.Any(enemy => enemy.Handle == goal.Opponent) ? goal.Opponent.Value : 0;
        if (farming != bot.FarmedEnemy)
        {
            bot.FarmedEnemy = farming;
            bot.FarmedSinceMs = now;
        }
        return goal;
    }

    /// <summary>
    /// Another opponent, or another place to go. A destination that moved a little is the same one.
    /// </summary>
    internal static bool IsNewGoal(BotGoal? before, BotGoal now)
    {
        const float SamePlaceWithin = 3f;

        if (before == null || before.Opponent != now.Opponent || (before.Destination == null) != (now.Destination == null))
        {
            return true;
        }
        return now.Destination != null && Vector3.Distance(before.Destination!.Value, now.Destination.Value) > SamePlaceWithin;
    }
}
