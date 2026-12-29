using Nightclash.Mod.Models;
using Nightclash.Mod.Services;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Tests;

/// <summary>
/// The title over the side menu, from the flags our dialogues set. Slot 2 has the loadout "Bow", slot 1 is empty.
/// </summary>
public class SideMenuTitleTests
{
    private const uint Custom = GameFlags.Loadout.CustomSideMenu;
    private const uint Library = GameFlags.Loadout.LibrarySideMenu;
    private const uint Review = GameFlags.Loadout.ReviewSideMenu;
    private const uint FirstSlot = GameFlags.Loadout.FirstDetailTitle;

    public SideMenuTitleTests()
    {
        SideMenuTitleService.UpdateLoadoutHeaders([null, new LoadoutMenuHeader { Title = "Bow", Summary = "1 weapon" }], "1 of 2 saved");
        SideMenuTitleService.UpdateReviewSummary("1 weapon slot changed");
    }

    [Fact]
    public void GamesOwnMenuKeepsItsTitle()
    {
        Assert.Null(GetTitle().Title);
    }

    [Fact]
    public void OurMenuIsCalledNightclash()
    {
        Assert.Equal(("NIGHTCLASH", null), GetTitle(Custom));
    }

    [Fact]
    public void ListOfLoadoutsSaysHowManyAreSaved()
    {
        Assert.Equal(("LOADOUTS", "1 of 2 saved"), GetTitle(Custom, Library));
        Assert.Equal(("LOADOUTS", "1 of 2 saved"), GetTitle(Custom, Library, FirstSlot)); // an empty slot has no menu of its own
    }

    [Fact]
    public void MenuOfALoadoutHasItsName()
    {
        Assert.Equal(("Bow", "1 weapon"), GetTitle(Custom, Library, FirstSlot + 1));
        Assert.Equal(("Bow", "1 weapon slot changed"), GetTitle(Custom, Library, FirstSlot + 1, Review));
    }

    /// <summary>
    /// The title and the summary line with these flags on.
    /// </summary>
    private static (string? Title, string? Summary) GetTitle(params uint[] flagsOn)
    {
        var text = SideMenuTitleService.GetSideMenuText(flag => flagsOn.Contains(flag));
        return (text.Title, text.Summary);
    }
}
