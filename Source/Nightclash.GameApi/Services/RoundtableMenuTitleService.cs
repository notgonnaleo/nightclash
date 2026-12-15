using System.Runtime.InteropServices;
using System.Text;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;
using Nightclash.GameApi.Repositories;
using Nightclash.Shared;
using Nightclash.Shared.ModFlags;

namespace Nightclash.GameApi.Services;

/// <summary>
/// The side menu our own dialogues open is titled NIGHTCLASH (while the flag Loadout.CustomSideMenu is ON); the loadout menus show
/// the loadout's name and a summary line instead.
/// </summary>
public static unsafe class RoundtableMenuTitleService
{
    // Nightreign 1.03.3. The side-menu dialog writes two title fields and looks up
    // the main title under the same movie clip as our optional summary field.
    const int SetText = 0x792C70;
    const int FindMember = 0x792FA0;
    const int MenuTitleLookupCall = 0x973241;
    const int MenuTitleCall = 0x973258;
    const int StatusTitleCall = 0x973295;
    const int BaseValueVtable = 0x2BE4990;
    const int ReleaseValue = 0xECAAE0;

    static readonly byte[] SummaryMember = Encoding.UTF8.GetBytes(LoadoutMenuText.SummaryField + '\0');
    static Header?[] loadouts = [];
    static string librarySummary = "";
    static string editSummary = "";

    sealed record Header(string Title, string Summary);

    public static void PublishLoadouts(SavedEquipment?[] slots, int equippedSlot)
    {
        var headers = new Header?[slots.Length];
        int saved = 0;
        for (int slot = 0; slot < slots.Length; slot++)
        {
            if (slots[slot] is not { } equipment)
                continue;

            saved++;
            string name = equipment.Name?.Trim() ?? LoadoutMenuText.DefaultName;
            string weapons = equipment.Weapons.Count == 1 ? "1 weapon" : $"{equipment.Weapons.Count} weapons";
            string pouch = equipment.QuickItems.Count == 1 ? "1 pouch slot" : $"{equipment.QuickItems.Count} pouch slots";
            string summary = $"{weapons}  ·  {pouch}";
            if (slot == equippedSlot)
                summary = $"Equipped  ·  {summary}";

            headers[slot] = new Header(name, summary);
        }

        Volatile.Write(ref loadouts, headers);
        Volatile.Write(ref librarySummary, $"{saved} of {slots.Length} saved");
    }

    public static void PublishReview(SavedEquipment saved, SavedEquipment draft)
    {
        int changedHands = 0;
        for (uint hand = 0; hand < SavedEquipment.HandSlotCount; hand++)
        {
            var previous = saved.Weapons.Find(weapon => weapon.HandSlot == hand);
            var next = draft.Weapons.Find(weapon => weapon.HandSlot == hand);
            if (previous != next)
                changedHands++;
        }

        string weapons = changedHands switch
        {
            0 => "Weapons unchanged",
            1 => "1 weapon slot changed",
            _ => $"{changedHands} weapon slots changed",
        };
        string pouch = saved.QuickItems.SequenceEqual(draft.QuickItems) ? "Pouch unchanged" : "Pouch changed";
        Volatile.Write(ref editSummary, $"{weapons}  ·  {pouch}");
    }

    public static void Init()
    {
        nint exeBase = GameMemory.ExeBase;
        nint setText = exeBase + SetText;
        nint titleHook = (nint)(delegate* unmanaged<nint, char*, void>)&SetTitle;
        nint lookupHook = (nint)(delegate* unmanaged<nint, nint, byte*, nint>)&FindTitle;
        CallSitePatcher.Redirect(exeBase + MenuTitleCall, setText, titleHook);
        CallSitePatcher.Redirect(exeBase + StatusTitleCall, setText, titleHook);
        CallSitePatcher.Redirect(exeBase + MenuTitleLookupCall, exeBase + FindMember, lookupHook);
    }

    static (string? Title, string? Summary) GetHeader()
    {
        try
        {
            if (!EventFlagRepository.IsOn(GameFlags.Loadout.CustomSideMenu))
                return default;

            if (!EventFlagRepository.IsOn(GameFlags.Loadout.LibrarySideMenu))
                return ("NIGHTCLASH", null);

            Header?[] headers = Volatile.Read(ref loadouts);
            for (uint slot = 0; slot < headers.Length; slot++)
            {
                if (!EventFlagRepository.IsOn(GameFlags.Loadout.FirstDetailTitle + slot) ||
                    headers[slot] is not { } header)
                    continue;

                return EventFlagRepository.IsOn(GameFlags.Loadout.ReviewSideMenu)
                    ? (header.Title, Volatile.Read(ref editSummary))
                    : (header.Title, header.Summary);
            }
            return ("LOADOUTS", Volatile.Read(ref librarySummary));
        }
        catch (InvalidOperationException)
        {
            return default; // The event manager can be absent during a transition.
        }
    }

    [UnmanagedCallersOnly]
    static void SetTitle(nint textField, char* originalTitle)
    {
        var setText = (delegate* unmanaged<nint, char*, void>)(GameMemory.ExeBase + SetText);
        fixed (char* title = GetHeader().Title)
            setText(textField, title == null ? originalTitle : title);
    }

    [UnmanagedCallersOnly]
    static nint FindTitle(nint parent, nint storage, byte* member)
    {
        var find = (delegate* unmanaged<nint, nint, byte*, nint>)(GameMemory.ExeBase + FindMember);
        string? summary = GetHeader().Summary;
        if (summary is not null)
        {
            byte* value = stackalloc byte[0x60];
            // The Scaleform lookup returns a temporary game value with a reference to the field.
            fixed (byte* name = SummaryMember)
                find(parent, (nint)value, name);

            var setText = (delegate* unmanaged<nint, char*, void>)(GameMemory.ExeBase + SetText);
            if (*(nint*)(value + 8) != 0)
            {
                fixed (char* text = summary)
                    setText((nint)value + 8, text);
            }

            *(nint*)value = GameMemory.ExeBase + BaseValueVtable;
            ((delegate* unmanaged<nint, void>)(GameMemory.ExeBase + ReleaseValue))((nint)value + 0x28);
        }
        return find(parent, storage, member);
    }
}
