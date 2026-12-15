using Nightclash.GameApi.Game;
using Nightclash.GameApi.Repositories;
using Nightclash.Shared;

namespace Nightclash.GameApi.Services;

/// <summary>
/// Matchmaking Settings > Number of Players reads Solo / Duo / Trio, our queues. Seamless Co-op turns the game's values (One / Two /
/// Three players) into "Solo Mission" / "Up to 6 players" in its hook of the game's text lookup; the game's CL_MenuText getter
/// runs before that lookup, so a detour on its first instruction swaps those three ids (edx) for ours and Seamless Co-op never
/// sees them (the old build did the same with a breakpoint, MEMORY_MAP "CL_MenuText getter", seen in game and on two PCs).
/// Installed only once our texts are loaded (the game data package): without them the row would be blank.
/// The detour is plain code, no call: it runs on whatever thread asks for a text.
/// </summary>
public static class NumberOfPlayersLabelService
{
    // mov [rsp+8], rcx at the getter's entry on game 1.03.3 (push rbx; sub rsp, 0x30 follow).
    static readonly byte[] GetterEntryBytes = [0x48, 0x89, 0x4C, 0x24, 0x08];
    const long RetryEveryMs = 2000;

    static bool installed, failed;
    static long nextTryMs;

    /// <summary>
    /// Main loop, every tick once the game is up: installs the detour once our texts are there.
    /// </summary>
    public static void Update()
    {
        if (installed || failed)
            return;
        long now = Environment.TickCount64;
        if (now < nextTryMs)
            return;
        nextTryMs = now + RetryEveryMs;
        try
        {
            if (TextRepository.FindText(NumberOfPlayersText.Solo) == 0 || TextRepository.FindText(NumberOfPlayersText.Duo) == 0 ||
                TextRepository.FindText(NumberOfPlayersText.Trio) == 0)
                return; // the text tables are not loaded yet, or the game data package is missing: the game's labels stay
        }
        catch (InvalidOperationException)
        {
            return; // the tables cannot be read yet (a map load): next try
        }

        try
        {
            CallSitePatcher.Detour(GameMemory.ExeBase + Offsets.GameFunctions.MenuTextGetter, GetterEntryBytes, DetourCode(), 0, DataPointerAt);
            installed = true;
            Log.Info($"[MATCHMAKING] Number of Players shows Solo / Duo / Trio (detour at exe+0x{Offsets.GameFunctions.MenuTextGetter:X})");
        }
        catch (InvalidOperationException error)
        {
            failed = true;
            Log.Error($"[MATCHMAKING] Number of Players keeps the game's labels: {error.Message}");
        }
    }

    const int DataPointerAt = 58; // 3 x 13 bytes of swaps, 5 replaced, 14 of jump back; then 8 unused bytes (the detour needs no data)

    /// <summary>
    /// cmp edx, game id; jne +5; mov edx, our id (three times); the replaced mov [rsp+8], rcx; jmp back after it.
    /// </summary>
    static byte[] DetourCode()
    {
        var code = new List<byte>();
        foreach (var (game, ours) in new[]
                 {
                     (NumberOfPlayersText.GameOne, NumberOfPlayersText.Solo),
                     (NumberOfPlayersText.GameTwo, NumberOfPlayersText.Duo),
                     (NumberOfPlayersText.GameThree, NumberOfPlayersText.Trio),
                 })
        {
            code.AddRange([0x81, 0xFA, .. BitConverter.GetBytes(game)]); // cmp edx, imm32
            code.AddRange([0x75, 0x05]);                                  // jne past the mov
            code.AddRange([0xBA, .. BitConverter.GetBytes(ours)]);        // mov edx, imm32
        }
        code.AddRange(GetterEntryBytes);                                  // mov [rsp+8], rcx
        code.AddRange([0xFF, 0x25, 0x00, 0x00, 0x00, 0x00]);              // jmp [rip]
        code.AddRange(BitConverter.GetBytes((long)(GameMemory.ExeBase + Offsets.GameFunctions.MenuTextGetter + GetterEntryBytes.Length)));
        if (code.Count != DataPointerAt)
            throw new InvalidOperationException($"the detour is {code.Count} bytes, expected {DataPointerAt}");
        code.AddRange(new byte[8]);
        return [.. code];
    }
}
