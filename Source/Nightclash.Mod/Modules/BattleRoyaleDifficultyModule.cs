using Nightclash.Mod.Models;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Battle Royale enemy strength (re/PROJECT_SCOPE.md, Battle Royale, Leonardo 2026-12-10: the strength of a one-player expedition, and
/// weaker still). A Battle Royale session has 2 to 6 players, so vanilla would make every enemy as strong as for a 2- or
/// 3-player team. While a match runs every enemy gets its one-player stats, with EnemyHpPercent of that HP, whatever the session
/// size (EnemyScalingRepository says how). Vanilla expeditions and the Arena keep vanilla scaling.
/// [HYPOTHESIS] enemies spawned before the mode is known (the first second at the start point) keep vanilla scaling.
/// Leonardo's comparison runs check it (hits to kill an enemy, mob and boss).
/// </summary>
public static class BattleRoyaleDifficultyModule
{
    /// <summary>
    /// Enemy max HP in a Battle Royale match, in percent of the one-player value (console br_enemy_hp; 100 = one-player).
    /// </summary>
    public static int EnemyHpPercent { get; set; } = 75;

    public static void Update(GameSnapshot session)
    {
        LocalPlayer? local = session.Local;
        if (local is null)
            return; // loading: keep whatever is applied

        bool want = MatchModeModule.Current == MatchMode.BattleRoyale && !local.IsPlayerAtRoundtable;
        if (want && EnemyScalingRepository.GetEnemyHpPercent() != EnemyHpPercent)
            EnemyScalingRepository.UpdateEnemyHpPercent(EnemyHpPercent);
        else if (!want && EnemyScalingRepository.GetEnemyHpPercent() is not null)
            EnemyScalingRepository.RestoreVanillaEnemyScaling();
    }

    /// <summary>
    /// Console `br`: the difficulty state.
    /// </summary>
    public static string Describe() => EnemyScalingRepository.GetEnemyHpPercent() is { } percent ? $"enemies one-player x {percent}% HP" : "enemy scaling vanilla";
}
