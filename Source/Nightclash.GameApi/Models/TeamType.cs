namespace Nightclash.GameApi.Models;

public enum TeamType : byte
{
    /// <summary>
    /// A player at the Roundtable. Also the beast the Executor turns into (MEMORY_MAP §39).
    /// </summary>
    RoundtablePlayer = 1,

    /// <summary>
    /// A player in an expedition (co-op): the normal value.
    /// </summary>
    Coop = 2,

    /// <summary>
    /// Most enemies. A player set to this is ignored by monsters and breaks the night (MEMORY_MAP §4, TRAPS).
    /// </summary>
    Enemy = 6,

    Boss = 7,

    /// <summary>
    /// In the game's own rules an enemy of players, monsters and rivals, and a friend of itself: a team of bots that must not
    /// fight each other, as Indiscriminates do (MEMORY_MAP §4).
    /// </summary>
    SecondBotTeam = 21,

    FriendlyNpc = 26,

    /// <summary>
    /// Can be attacked by a Coop player: what we give to rivals. Never to the local player (Sites of Grace stop working).
    /// </summary>
    Indiscriminate = 29,

    Object = 30,

    /// <summary>
    /// The Revenant's family: Helen, Frederick and Sebastian. A friend of every player (MEMORY_MAP §39).
    /// </summary>
    SpiritSummon = 47,

    UnknownEnemy = 48,

    /// <summary>
    /// The same rules as SecondBotTeam, and the two are enemies of each other.
    /// </summary>
    FirstBotTeam = 80,
}