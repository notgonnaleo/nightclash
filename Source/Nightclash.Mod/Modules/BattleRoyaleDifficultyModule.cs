using Nightclash.Mod.Game;
using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Battle Royale enemy strength (re/PROJECT_SCOPE.md, Battle Royale, Leonardo 2026-12-10: the strength of a one-player expedition, and
/// weaker still). How the game scales enemies (MEMORY_MAP §19, regulation 1.03.3):
/// - every enemy names a MultiPlayCorrectionParam row; the row names one SpEffect for "1 client" (2 players in the session) and
///   one for "2 clients" (3 players); "3 clients" is -1 everywhere. With 1 player nothing is applied: the enemy's base stats;
/// - the SpEffects 7800-7869 (2 players) multiply max HP by 2, 1.74 (and attack x1.1), 1.3 or 1.1, or change nothing; 7900-7969
///   (3 players) by 3, 2.48 (and attack x1.2), 1.6 or 1.2; both also lower status build-up (bleed, frost, ...).
/// A Battle Royale session has 2 to 6 players, so vanilla would make every enemy as strong as for a 2- or 3-player team. While a
/// Battle Royale match runs, this module points all three slots of every row at SpEffect 7800 (one that changes nothing in
/// vanilla) and sets 7800's max HP rate to EnemyHpPercent: every enemy gets its one-player stats times that rate, whatever the
/// session size. Outside a Battle Royale match the rows and 7800 are put back as the game loaded them. Memory only: the
/// regulation file is not changed, so vanilla expeditions and the Arena keep vanilla scaling.
/// [HYPOTHESIS] the game reads the SpEffect when an enemy spawns: enemies spawned before the mode is known (the first second
/// at the start point) keep vanilla scaling. Leonardo's comparison runs check it (hits to kill an enemy, mob and boss).
/// </summary>
public static class BattleRoyaleDifficultyModule
{
    /// <summary>
    /// Enemy max HP in a Battle Royale match, in percent of the one-player value (console br_enemy_hp; 100 = one-player).
    /// </summary>
    public static int EnemyHpPercent { get; set; } = 75;

    const uint FirstRow = 7700, LastRow = 7799; // the rows besides 0 (85 in 1.03.3: 7700-7783)
    const uint ProbeRow = 7705; // client1 7805, client2 7905 in 1.03.3: tells the table apart
    const int NeutralSpEffect = 7800; // no stat change in vanilla (only the build-up and HP-sync flags of every row)

    static int correctionIndex = -2, spEffectIndex = -2; // -2 = not searched yet, -1 = not found
    static readonly Dictionary<nint, (int, int, int)> vanillaRows = [];
    static float? vanillaRate;
    static bool applied;
    static int appliedPercent;

    public static void Update(nint exeBase, List<Player> players)
    {
        Player? local = players.Find(p => p.IsLocalPlayer);
        if (local is null)
            return; // loading: keep whatever is applied

        bool want = MatchModeModule.Current == MatchMode.BattleRoyale && !local.IsPlayerAtRoundtable;
        if (want && (!applied || appliedPercent != EnemyHpPercent))
            Apply(exeBase);
        else if (!want && applied)
            Restore(exeBase);
    }

    static bool FindTables(nint exeBase)
    {
        if (correctionIndex == -2)
        {
            correctionIndex = FindIndex(exeBase, ProbeRow, row => GameMemory.Read<int>(row + Offsets.MultiPlayCorrectionRow.Client1SpEffect) == 7805 && GameMemory.Read<int>(row + Offsets.MultiPlayCorrectionRow.Client2SpEffect) == 7905);
            spEffectIndex = FindIndex(exeBase, 7801, row => GameMemory.Read<float>(row + Offsets.SpEffectRow.MaxHpRate) == 2f);
            Log.Info($"[BR-DIFFICULTY] MultiPlayCorrectionParam index {correctionIndex}, SpEffectParam index {spEffectIndex}");
        }
        return correctionIndex >= 0 && spEffectIndex >= 0;
    }

    static int FindIndex(nint exeBase, uint rowId, Func<nint, bool> matches)
    {
        for (int index = 0; index < 0x200; index++)
        {
            try
            {
                nint row = ParamRepository.GetRow(exeBase, index, rowId);
                if (row != 0 && matches(row))
                    return index;
            }
            catch (InvalidOperationException)
            {
                // past the last param, or one that is not loaded
            }
        }
        return -1;
    }

    static IEnumerable<nint> Rows(nint exeBase)
    {
        nint zero = ParamRepository.GetRow(exeBase, correctionIndex, 0);
        if (zero != 0)
            yield return zero;
        for (uint id = FirstRow; id <= LastRow; id++)
        {
            nint row = ParamRepository.GetRow(exeBase, correctionIndex, id);
            if (row != 0)
                yield return row;
        }
    }

    static void Apply(nint exeBase)
    {
        if (!FindTables(exeBase))
            return;

        nint neutral = ParamRepository.GetRow(exeBase, spEffectIndex, NeutralSpEffect);
        if (neutral == 0)
            return;

        if (!applied)
        {
            vanillaRows.Clear();
            foreach (nint row in Rows(exeBase))
                vanillaRows[row] = (GameMemory.Read<int>(row + Offsets.MultiPlayCorrectionRow.Client1SpEffect), GameMemory.Read<int>(row + Offsets.MultiPlayCorrectionRow.Client2SpEffect), GameMemory.Read<int>(row + Offsets.MultiPlayCorrectionRow.Client3SpEffect));
            vanillaRate = GameMemory.Read<float>(neutral + Offsets.SpEffectRow.MaxHpRate);
        }

        foreach (nint row in vanillaRows.Keys)
        {
            GameMemory.Write(row + Offsets.MultiPlayCorrectionRow.Client1SpEffect, NeutralSpEffect);
            GameMemory.Write(row + Offsets.MultiPlayCorrectionRow.Client2SpEffect, NeutralSpEffect);
            GameMemory.Write(row + Offsets.MultiPlayCorrectionRow.Client3SpEffect, NeutralSpEffect);
        }
        GameMemory.Write(neutral + Offsets.SpEffectRow.MaxHpRate, EnemyHpPercent / 100f);

        applied = true;
        appliedPercent = EnemyHpPercent;
        Log.Info($"[BR-DIFFICULTY] {vanillaRows.Count} scaling rows -> SpEffect {NeutralSpEffect}: enemies at their one-player stats, max HP {EnemyHpPercent}%");
    }

    static void Restore(nint exeBase)
    {
        foreach ((nint row, (int one, int two, int three)) in vanillaRows)
        {
            GameMemory.Write(row + Offsets.MultiPlayCorrectionRow.Client1SpEffect, one);
            GameMemory.Write(row + Offsets.MultiPlayCorrectionRow.Client2SpEffect, two);
            GameMemory.Write(row + Offsets.MultiPlayCorrectionRow.Client3SpEffect, three);
        }
        nint neutral = ParamRepository.GetRow(exeBase, spEffectIndex, NeutralSpEffect);
        if (neutral != 0 && vanillaRate is { } rate)
            GameMemory.Write(neutral + Offsets.SpEffectRow.MaxHpRate, rate);

        applied = false;
        Log.Info($"[BR-DIFFICULTY] vanilla enemy scaling back ({vanillaRows.Count} rows)");
    }

    /// <summary>
    /// Console `br`: the difficulty state.
    /// </summary>
    public static string Describe() => applied ? $"enemies one-player x {appliedPercent}% HP" : "enemy scaling vanilla";
}
