using System.Numerics;

namespace Nightclash.Mod.Models;

internal enum BotStep
{
    /// <summary>
    /// Has no character: gets a new one as soon as there is a place for it.
    /// </summary>
    Waiting,

    /// <summary>
    /// The game was asked for the character.
    /// </summary>
    Creating,

    /// <summary>
    /// The character is there, its body and its data not yet.
    /// </summary>
    Loading,

    Playing,

    Dead,
}

/// <summary>
/// What a bot does now. With a destination it walks there, fights nobody on the way and stays there. Without one it goes after its
/// opponent, or after this game's own player when it has none. With both it runs up to the opponent before it fights.
/// </summary>
internal sealed record BotGoal(Vector3? Destination, ulong? Opponent);

/// <summary>
/// One bot of the match. Its character is a new one after every death and in every Arena round.
/// </summary>
internal sealed class Bot
{
    /// <summary>
    /// The bot's number in the room (BotIds).
    /// </summary>
    public required ulong Id { get; init; }

    /// <summary>
    /// The player whose game plays the bot (Steam id): the match host in the Arena, BotDealer.GetPlayers in a Battle Royale.
    /// </summary>
    public ulong PlayedBy { get; set; }

    /// <summary>
    /// This game plays it. The others only show it.
    /// </summary>
    public bool IsPlayedHere { get; set; }

    /// <summary>
    /// The row of CharaInitParam: its Nightfarer at level 1, with the Nightfarer's own weapons. 0 = the game that plays the bot did not
    /// say it yet.
    /// </summary>
    public int Character { get; set; }

    /// <summary>
    /// Its place in every game of the match. Null for the bots of a player alone, which only this game has.
    /// </summary>
    public SharedBotPlace? Place { get; set; }

    /// <summary>
    /// How many characters it had in this match, and the Arena round the last one is for.
    /// </summary>
    public int Birth { get; set; }

    public int Round { get; set; }

    /// <summary>
    /// The last character the game that plays the bot told of. Null in that game.
    /// </summary>
    public BotAnnouncement? Announced { get; set; }

    public long AnnouncedMs { get; set; }

    /// <summary>
    /// Battle Royale: where that game said the character is, null while it did not. Not in that game.
    /// </summary>
    public Vector3? AnnouncedAt { get; set; }

    /// <summary>
    /// Where the game that plays it created its character. Null while this game was not told.
    /// </summary>
    public Vector3? BornAt { get; set; }

    /// <summary>
    /// When the tide took HP from it last, and whether it took the last of it.
    /// </summary>
    public long TideMs { get; set; }

    public bool IsKilledByTide { get; set; }

    public BotStep Step { get; set; } = BotStep.Waiting;

    public long StepSinceMs { get; set; }

    /// <summary>
    /// The character's Handle, null while there is none.
    /// </summary>
    public ulong? Handle { get; set; }

    /// <summary>
    /// The character as it was read last.
    /// </summary>
    public Player? LastSeen { get; set; }

    public long LastSeenMs { get; set; }

    /// <summary>
    /// Since when it has no HP or is down, 0 = it stands.
    /// </summary>
    public long BeatenSinceMs { get; set; }

    /// <summary>
    /// Nobody could revive it: at 0 HP it dies instead of being downed.
    /// </summary>
    public bool DiesAtOnce { get; set; }

    /// <summary>
    /// Its revive bar while it is downed, before the hits a rival may have landed since. Null while it is not.
    /// </summary>
    public float? ReviveBar { get; set; }

    public int Level { get; set; }

    public long LevelSinceMs { get; set; }

    /// <summary>
    /// Since when the deathmatch goes on without it.
    /// </summary>
    public long MissedSinceMs { get; set; }

    /// <summary>
    /// Killed in the deathmatch: it does not come back.
    /// </summary>
    public bool IsOut { get; set; }

    /// <summary>
    /// When the mod put it at another place last. The position read right after that is still the old one.
    /// </summary>
    public long MovedMs { get; set; }

    /// <summary>
    /// It got clearly nearer to the local player lately. A bot that finds no way to them, or that they outrun, does not.
    /// </summary>
    public bool IsComing { get; set; }

    /// <summary>
    /// How far from the local player it was at the last look at that, and when that was.
    /// </summary>
    public float ComingFrom { get; set; }

    public long ComingSinceMs { get; set; }

    /// <summary>
    /// When this game took it back last from another one, and how often with this character.
    /// </summary>
    public long TakenBackMs { get; set; }

    public int TimesTakenBack { get; set; }

    public BotGoal? Goal { get; set; }

    /// <summary>
    /// It runs up to its opponent (BotBrain.ShouldCloseIn).
    /// </summary>
    public bool IsClosingIn { get; set; }

    /// <summary>
    /// Where it stands still while nobody may fight, null while it may.
    /// </summary>
    public Vector3? HoldAt { get; set; }

    /// <summary>
    /// The game took the goal. False while the bot's AI still loads. Written on the game thread.
    /// </summary>
    public volatile bool IsGoalTaken;

    /// <summary>
    /// The enemy it farms and since when. One it cannot beat or reach is given up.
    /// </summary>
    public ulong FarmedEnemy { get; set; }

    public long FarmedSinceMs { get; set; }

    public HashSet<ulong> GivenUpEnemies { get; } = [];
}
