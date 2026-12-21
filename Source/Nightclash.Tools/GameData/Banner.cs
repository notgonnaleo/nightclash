namespace Nightclash.Tools.GameData;

/// <summary>
/// The game's big centre-screen banners, for ShowBanner: the row ids of FeTextEffectParam (regulation.bin) and the English
/// text each row shows (its text id in CL_MenuText). Read from game 1.03.3 with `Nightclash.Tools param FeTextEffectParam`.
/// </summary>
public enum Banner
{
    DemigodFelled = 1000,
    LegendFelled = 1010,
    GreatEnemyFelled = 1020,
    EnemyFelled = 1030,
    NightlordSlain = 1040,
    NightRepulsed = 1050,
    NightlordFelled = 1051,
    BalanceDisrupted = 1052,
    CalamityOvercome = 1053,
    RivalFelled = 1060,
    DarknessBanished = 1061,
    VictoryAchieved = 1070,
    HeirOfFireDestroyed = 1080,
    InvaderVanquished = 1100,
    Commence = 1200,

    /// <summary>
    /// "VICTORY" drawn like the FELLED banners (not the expedition's end, which is Victory).
    /// </summary>
    VictoryFelledStyle = 1201,

    LostGraceDiscovered = 2000,
    PowerGained = 2200,
    LegendForged = 2210,
    ObjectiveAchieved = 2300,

    /// <summary>
    /// "YOU DIED". The game's death handler shows this one or YouDiedAlternate (archive/research/M5-8-death.md).
    /// </summary>
    YouDied = 3000,
    YouDiedAlternate = 3010,

    /// <summary>
    /// The expedition's end: the Nightlord maps show these before the result screen. Only the end of a match uses them.
    /// </summary>
    Victory = 4000,
    Defeat = 4010,

    DayOne = 4099,
    DayTwo = 4100,
    DayThree = 4101,
}
