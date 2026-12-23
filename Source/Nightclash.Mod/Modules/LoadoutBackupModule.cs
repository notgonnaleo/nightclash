using System.Text.Json;
using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;
using Nightclash.Mod.Services;
using Nightclash.Shared.Models;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Keeps a backup of the player's saved loadouts on our API (POST /v1/loadouts, CLOUD.md): every slot once when the mod first
/// reads loadouts.json, and again after each change. Several changes close together go as one send.
/// </summary>
public static class LoadoutBackupModule
{
    private static Loadout?[]? waiting; // the slots to send, null = nothing new
    private static long changedAtMs;
    private static bool sending;

    /// <summary>
    /// The saved slots changed (or were read for the first time): index 0 = slot 1.
    /// </summary>
    public static void UpdateBackup(Loadout?[] slots)
    {
        waiting = (Loadout?[])slots.Clone();
        changedAtMs = Environment.TickCount64;
    }

    public static async void Update()
    {
        const long QuietForMs = 5_000; // a burst of saves goes as one

        Loadout?[]? slots = waiting;
        if (sending || slots == null || Environment.TickCount64 - changedAtMs < QuietForMs)
        {
            return;
        }

        ulong steamId = SteamService.GetLocalInstanceSteamId();
        if (steamId == 0)
        {
            return; // Steam is not up yet: the backup waits
        }

        waiting = null;
        List<LoadoutSlot> saved = GetSavedSlots(slots);
        var request = new LoadoutsRequest
        {
            SteamId = (long)steamId,
            GameName = SteamService.GetName(steamId),
            ModVersion = ApiBuild.ModVersion,
            Slots = saved,
        };

        sending = true;
        bool sent = await ApiClient.Post("v1/loadouts", request);
        sending = false;
        if (sent)
        {
            Log.Info($"[LOADOUT BACKUP] {saved.Count} saved slot(s) sent");
        }
    }

    /// <summary>
    /// The slots with a loadout, numbered as in the menu (index 0 = slot 1).
    /// </summary>
    internal static List<LoadoutSlot> GetSavedSlots(Loadout?[] slots)
    {
        var saved = new List<LoadoutSlot>();
        for (int index = 0; index < slots.Length; index++)
        {
            Loadout? loadout = slots[index];
            if (loadout != null)
            {
                saved.Add(new LoadoutSlot
                {
                    Slot = index + 1,
                    Name = loadout.Name,
                    Loadout = JsonSerializer.SerializeToElement(loadout, LoadoutJsonContext.Default.Loadout),
                });
            }
        }
        return saved;
    }
}
