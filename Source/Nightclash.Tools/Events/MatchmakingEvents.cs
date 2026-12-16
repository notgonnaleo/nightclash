using Nightclash.Shared.ModFlags;
using SoulsFormats;
using Nightclash.Tools.GameData;
using static Nightclash.Tools.GameData.Instructions;

namespace Nightclash.Tools.Events;

internal static class MatchmakingEvents
{
    const int SearchingMessage = 99100500;
    // "Searching for players (n of m)": text and event SearchingCountMessage + slot, flag SearchingCountFirst + slot (the old build's ids).
    const int SearchingCountMessage = 99100520;

    internal static readonly EventFilePatch Patch = new()
    {
        FileName = "m10_00_00_00.emevd.dcx",
        OriginalSha256 = "A4D87CAEBE834496F66B958E1FCDE0190006CB97ACE6805AB1A02A00C642D55B",
        NewEvents =
        [
            BlinkingMessage(SearchingMessage, GameFlags.Matchmaking.Searching, SearchingMessage),
            .. CountSlots().Select(slot => BlinkingMessage(SearchingCountMessage + slot.Slot,
                GameFlags.Matchmaking.SearchingCountFirst + (uint)slot.Slot, SearchingCountMessage + slot.Slot)),
        ],
    };

    internal static readonly TextFilePatch Texts = new()
    {
        FmgName = "EventTextForMap_dlc01",
        Entries = new Dictionary<int, string>(CountSlots().Select(slot =>
                new KeyValuePair<int, string>(SearchingCountMessage + slot.Slot, $"Searching for players ({slot.N} of {slot.M})")))
        {
            [SearchingMessage] = "Searching for players...",
        },
    };

    /// <summary>
    /// A Roundtable event of this game only: waits for `flag`, shows `text` as a blinking message, turns the flag OFF, waits again.
    /// </summary>
    static EMEVD.Event BlinkingMessage(int eventId, uint flag, int text) =>
        NewEvent(eventId,
            NetworkSyncOff(),
            WaitForFlagOn(flag),
            ShowBlinkingMessage(text),
            SetFlag(flag, on: false),
            Restart());

    static IEnumerable<(int N, int M, int Slot)> CountSlots() =>
        from m in Enumerable.Range(2, 5)
        from n in Enumerable.Range(1, m)
        select (n, m, GameFlags.Matchmaking.SearchCountSlot(n, m));
}
