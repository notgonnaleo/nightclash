using Nightclash.Mod.Models;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Services;

/// <summary>
/// Which title the dialogues' side menu shows (SideMenuRepository): NIGHTCLASH in our own dialogues (while the flag
/// Loadout.CustomSideMenu is ON); in the loadout menus the loadout's name and its summary line, or LOADOUTS over the slot list.
/// LoadoutModule gives the texts; the side menu asks GetSideMenuText on the game thread.
/// </summary>
public static class SideMenuTitleService
{
    private static LoadoutMenuHeader?[] loadoutHeaders = [];
    private static string slotListSummary = "";
    private static string reviewSummary = "";

    /// <summary>
    /// The texts of the loadout menus: one header per slot (null = empty slot) and the summary line of the slot list.
    /// </summary>
    public static void UpdateLoadoutHeaders(LoadoutMenuHeader?[] headers, string listSummary)
    {
        Volatile.Write(ref loadoutHeaders, headers);
        Volatile.Write(ref slotListSummary, listSummary);
    }

    /// <summary>
    /// The summary line shown while a loadout's edits are reviewed.
    /// </summary>
    public static void UpdateReviewSummary(string summary) =>
        Volatile.Write(ref reviewSummary, summary);

    /// <summary>
    /// GAME THREAD, every time the side menu writes its title: what it shows now, from the flags our dialogues set.
    /// </summary>
    public static SideMenuText GetSideMenuText()
    {
        // A flag that cannot be read (null: the flags are not loaded during a transition) counts as off.
        return GetSideMenuText(flag => EventFlagRepository.IsFlagOn(flag) == true);
    }

    internal static SideMenuText GetSideMenuText(Func<uint, bool> isFlagOn)
    {
        if (!isFlagOn(GameFlags.Loadout.CustomSideMenu))
            return default;

        if (!isFlagOn(GameFlags.Loadout.LibrarySideMenu))
            return new SideMenuText { Title = "NIGHTCLASH" };

        LoadoutMenuHeader?[] headers = Volatile.Read(ref loadoutHeaders);
        for (uint slot = 0; slot < headers.Length; slot++)
        {
            if (!isFlagOn(GameFlags.Loadout.FirstDetailTitle + slot) ||
                headers[slot] is not { } header)
                continue;

            return isFlagOn(GameFlags.Loadout.ReviewSideMenu)
                ? new SideMenuText { Title = header.Title, Summary = Volatile.Read(ref reviewSummary) }
                : new SideMenuText { Title = header.Title, Summary = header.Summary };
        }
        return new SideMenuText { Title = "LOADOUTS", Summary = Volatile.Read(ref slotListSummary) };
    }
}
