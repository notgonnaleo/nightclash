using Nightclash.Tools.Dialogues;
using Nightclash.Tools.Events;
using Nightclash.Tools.Params;
using Nightclash.Tools.Texts;

namespace Nightclash.Tools.GameData;

/// <summary>
/// Gamedata command is responsible for building the package (Build/gamedata) that me3 will load into the game.
/// </summary>
public static class GameDataCommand
{
    // TODO: Change this to appsettings or user-secrets maybe will be easier for setting up.
    public const string DefaultUnpacked = @"Z:\Tools\nr-unpacked\1.03.3";

    /// <summary>
    /// Runs the gamedata packing for the specified path (Build/gamedata) and requires the actual unpacked game (You need this on your own.)
    /// </summary>
    /// <param name="repoRoot">The repository root to path Build/gamedata.</param>
    /// <param name="unpackedDir">The unpacked game folder (DefaultUnpacked unless --unpacked is given).</param>
    /// <param name="esdToolPath">esdtool.exe, for the talk scripts (EsdTool.DefaultPath unless --esdtool is given).</param>
    public static void Run(string repoRoot, string unpackedDir, string esdToolPath)
    {
        var targetPath = Path.Combine(repoRoot, "Build", "gamedata");
        if (Directory.Exists(targetPath))
        {
            Directory.Delete(targetPath, recursive: true);
        }

        // Gather the events we are changing from the unpacked game.
        string eventsIn = Path.Combine(unpackedDir, "event");

        // Output them into the mod dist folder which we use to distribute on release.
        string eventsOut = Path.Combine(targetPath, "event");

        Parallel.Invoke(
            // Arena, Battle Royale and the matchmaking message patch different event files, so they can run together.
            () => Parallel.ForEach(ArenaEvents.Patches.Concat(BattleRoyaleEvents.Patches).Append(MatchmakingEvents.Patch),
                patch => patch.Apply(eventsIn, eventsOut)),
            () => TextFilePatch.ApplyAll(unpackedDir, targetPath,
                LoadoutTexts.Patch, CardTexts.Patch, ToastTexts.Patch, MenuTexts.Rows, MenuTexts.Title, RoundtableShortcuts.Texts,
                MatchmakingEvents.Texts, NumberOfPlayersTexts.Patch, ArenaCountdownTexts.Patch, ArenaScoreTexts.Patch),
            () => ExpeditionCards.Patch.Apply(unpackedDir, targetPath),
            () =>
            {
                // Both scripts write the same talk bundle. The second patch reads the first one's output.
                var esdTool = new EsdTool(esdToolPath, unpackedDir);
                LoadoutDialogue.Patch.Apply(unpackedDir, targetPath, esdTool);
                RoundtableShortcuts.Talk.Apply(unpackedDir, targetPath, esdTool);
            },
            () => MenuArtworkPatch.Apply(repoRoot, unpackedDir, targetPath),
            () => ScreenLayoutPatch.Apply(unpackedDir, targetPath),
            () => StatusScoreboardPatch.Apply(unpackedDir, targetPath),
            () => HudTimerPatch.Apply(unpackedDir, targetPath),
            () => SaveIconPatch.Apply(unpackedDir, targetPath),
            () => ArenaBannersPatch.Apply(unpackedDir, targetPath),
            () => HawkRoutePatch.Apply(unpackedDir, targetPath));
        // RoundtableArmoryPatch.Apply(unpackedDir, targetPath); Removed for now because we added it to round table


        Console.WriteLine($"game data ready: {targetPath}");
    }
}
