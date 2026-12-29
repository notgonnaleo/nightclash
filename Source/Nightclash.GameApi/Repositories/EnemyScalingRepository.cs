using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// How strong enemies get with more players. How the game does it (MEMORY_MAP §19, regulation 1.03.3):
/// - every enemy names a MultiPlayCorrectionParam row; the row names one SpEffect for "1 client" (2 players in the session) and
///   one for "2 clients" (3 players); "3 clients" is -1 everywhere. With 1 player nothing is applied: the enemy's base stats;
/// - the SpEffects 7800-7869 (2 players) multiply max HP by 2, 1.74 (and attack x1.1), 1.3 or 1.1, or change nothing; 7900-7969
///   (3 players) by 3, 2.48 (and attack x1.2), 1.6 or 1.2; both also lower status build-up (bleed, frost, ...).
/// UpdateEnemyHpPercent points all three slots of every row at SpEffect 7800 (one that changes nothing in vanilla) and sets
/// 7800's max HP rate: every enemy gets its one-player stats times that rate, whatever the session size.
/// RestoreVanillaEnemyScaling puts the rows and 7800 back as the game loaded them. Memory only: the regulation file is not changed.
/// [HYPOTHESIS] the game reads the SpEffect when an enemy spawns: enemies spawned before the change keep vanilla scaling.
/// </summary>
public static class EnemyScalingRepository
{
    /// <summary>
    /// No stat change in vanilla (only the build-up and HP-sync flags of every row). Used by both changes.
    /// </summary>
    private const int NeutralSpEffect = 7800;

    private static int correctionIndex = -2, spEffectIndex = -2; // -2 = not searched yet, -1 = not found
    private static readonly Dictionary<nint, (int, int, int)> vanillaRows = [];
    private static float? vanillaRate;
    private static int? appliedPercent;

    /// <summary>
    /// The enemy max HP in force, in percent of the one-player value; null = the game's own scaling.
    /// </summary>
    public static int? GetEnemyHpPercent() => appliedPercent;

    /// <summary>
    /// Every enemy that spawns from now on: one-player stats, max HP at `hpPercent`. False (nothing changed) while the params
    /// are not loaded.
    /// </summary>
    public static bool UpdateEnemyHpPercent(int hpPercent)
    {
        if (!FindTables())
            return false;

        nint neutral = ParamRepository.GetRowAddress(spEffectIndex, NeutralSpEffect);
        if (neutral == 0)
            return false;

        if (appliedPercent is null)
        {
            vanillaRows.Clear();
            foreach (nint row in GetCorrectionRows())
                vanillaRows[row] = (GameMemory.Read<int>(row + Offsets.MultiPlayCorrectionRow.Client1SpEffect), GameMemory.Read<int>(row + Offsets.MultiPlayCorrectionRow.Client2SpEffect), GameMemory.Read<int>(row + Offsets.MultiPlayCorrectionRow.Client3SpEffect));
            vanillaRate = GameMemory.Read<float>(neutral + Offsets.SpEffectRow.MaxHpRate);
        }

        foreach (nint row in vanillaRows.Keys)
        {
            GameMemory.Write(row + Offsets.MultiPlayCorrectionRow.Client1SpEffect, NeutralSpEffect);
            GameMemory.Write(row + Offsets.MultiPlayCorrectionRow.Client2SpEffect, NeutralSpEffect);
            GameMemory.Write(row + Offsets.MultiPlayCorrectionRow.Client3SpEffect, NeutralSpEffect);
        }
        GameMemory.Write(neutral + Offsets.SpEffectRow.MaxHpRate, hpPercent / 100f);

        appliedPercent = hpPercent;
        Log.Info($"[BR-DIFFICULTY] {vanillaRows.Count} scaling rows -> SpEffect {NeutralSpEffect}: enemies at their one-player stats, max HP {hpPercent}%");
        return true;
    }

    /// <summary>
    /// The game's own scaling again.
    /// </summary>
    public static void RestoreVanillaEnemyScaling()
    {
        foreach ((nint row, (int one, int two, int three)) in vanillaRows)
        {
            GameMemory.Write(row + Offsets.MultiPlayCorrectionRow.Client1SpEffect, one);
            GameMemory.Write(row + Offsets.MultiPlayCorrectionRow.Client2SpEffect, two);
            GameMemory.Write(row + Offsets.MultiPlayCorrectionRow.Client3SpEffect, three);
        }
        nint neutral = ParamRepository.GetRowAddress(spEffectIndex, NeutralSpEffect);
        if (neutral != 0 && vanillaRate is { } rate)
            GameMemory.Write(neutral + Offsets.SpEffectRow.MaxHpRate, rate);

        appliedPercent = null;
        Log.Info($"[BR-DIFFICULTY] vanilla enemy scaling back ({vanillaRows.Count} rows)");
    }

    /// <summary>
    /// Finds the two tables once, each by a row whose values are known in game 1.03.3.
    /// </summary>
    private static bool FindTables()
    {
        const uint ProbeRow = 7705; // its "1 client" SpEffect is 7805 and its "2 clients" one 7905
        const uint ProbeSpEffect = 7801; // doubles max HP

        if (correctionIndex == -2)
        {
            correctionIndex = ParamRepository.FindParamIndex(ProbeRow, row => GameMemory.Read<int>(row + Offsets.MultiPlayCorrectionRow.Client1SpEffect) == 7805 && GameMemory.Read<int>(row + Offsets.MultiPlayCorrectionRow.Client2SpEffect) == 7905);
            spEffectIndex = ParamRepository.FindParamIndex(ProbeSpEffect, row => GameMemory.Read<float>(row + Offsets.SpEffectRow.MaxHpRate) == 2f);
            Log.Info($"[BR-DIFFICULTY] MultiPlayCorrectionParam index {correctionIndex}, SpEffectParam index {spEffectIndex}");
        }
        return correctionIndex >= 0 && spEffectIndex >= 0;
    }

    /// <summary>
    /// Every row of the scaling table: row 0 and the rows 7700-7799 (85 in 1.03.3: 7700-7783).
    /// </summary>
    private static IEnumerable<nint> GetCorrectionRows()
    {
        const uint FirstRow = 7700, LastRow = 7799;

        nint zero = ParamRepository.GetRowAddress(correctionIndex, 0);
        if (zero != 0)
            yield return zero;
        for (uint id = FirstRow; id <= LastRow; id++)
        {
            nint row = ParamRepository.GetRowAddress(correctionIndex, id);
            if (row != 0)
                yield return row;
        }
    }
}
