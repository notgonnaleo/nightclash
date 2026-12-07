using System.Diagnostics;
using Nightclash.Mod.Globals;
using Nightclash.Mod.Utils;

namespace Nightclash.Mod.Systems;
public enum LoadoutActions : uint
{
    Save = 10007800,
    Load = 10007810,
    Occupied = 10007820,
    Ready = 10007830,
    Done = 10007831,
    Error = 10007832,
    Refresh = 10007834
}

public class LoadoutSystem
{
    private readonly string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NightreignPvP", "loadouts.toml");
    private LoadoutStore? store;
    private nint session;
    private bool published;
    private Pending? pending;

    private sealed class Pending
    {
        // 0 = queued, 1 = running, 2 = success, 3 = failure, 4 = cancelled.
        public  int State;
        public  readonly long Started = Stopwatch.GetTimestamp();
    }

    public  void Update()
    {
        // Pump the game thread to execute any pending loadout jobs.
        GameThread.UpdateThreadExecutionBreakpoints();


        if (!GameUtils.IsPlayerInRoundTable())
        {
            // TODO: refactor this if not int he roundtable then cancel layout save
            if (pending is not null && Interlocked.CompareExchange(ref pending.State, 4, 0) == 0)
                GameThread.CancelQueued();
            bool wasInRoundtable = session != 0;
            session = 0;
            published = false;
            if (!wasInRoundtable || GameGlobals.CurrentWorldAddress == 0) return;
            try
            {
                EventFlags.Set(GameGlobals.BaseAddress, (uint)LoadoutActions.Ready, false);
                for (uint flag = (uint)LoadoutActions.Save; flag < (uint)LoadoutActions.Occupied; flag++) EventFlags.Set(GameGlobals.BaseAddress, flag, false);
            }
            catch (InvalidOperationException) { }
            return;
        }

        // Get current world
        nint world = GameGlobals.CurrentWorldAddress;
       
        if (world != session)
        {
            for (uint flag = (uint)LoadoutActions.Save; flag < (uint)LoadoutActions.Occupied; flag++) EventFlags.Set(GameGlobals.BaseAddress, flag, false);
            for (uint flag = (uint)LoadoutActions.Ready; flag <= (uint)LoadoutActions.Refresh; flag++) EventFlags.Set(GameGlobals.BaseAddress, flag, false);
            session = world;
            published = false;
            Log.Info("Saved loadouts: Roundtable session detected.");
        }
        if (store is null)
        {
            try { store = LoadoutStore.Read(path); }
            catch
            {
                EventFlags.Set(GameGlobals.BaseAddress, (uint)LoadoutActions.Ready, false);
                throw;
            }
        }
        if (!published || EventFlags.Get(GameGlobals.BaseAddress, (uint)LoadoutActions.Refresh))
        {
            for (int slot = 0; slot < 10; slot++) EventFlags.Set(GameGlobals.BaseAddress, (uint)LoadoutActions.Occupied  + (uint)slot, store[slot] is not null);
            EventFlags.Set(GameGlobals.BaseAddress, (uint)LoadoutActions.Refresh, false);
            EventFlags.Set(GameGlobals.BaseAddress, (uint)LoadoutActions.Ready, true);
            published = true;
        }
        if (pending is not null)
        {
            int state = Volatile.Read(ref pending.State);
            if (state == 0 && Stopwatch.GetElapsedTime(pending.Started) > TimeSpan.FromSeconds(12))
            {
                if (Interlocked.CompareExchange(ref pending.State, 4, 0) == 0)
                {
                    GameThread.CancelQueued();
                    state = 4;
                }
                else state = Volatile.Read(ref pending.State);
            }
            if (state >= 2)
            {
                EventFlags.Set(GameGlobals.BaseAddress, state == 2 ? (uint)LoadoutActions.Done : (uint)LoadoutActions.Error, true);
                pending = null;
            }
        }
        for (uint flag = (uint)LoadoutActions.Save; flag < (uint)LoadoutActions.Occupied; flag++)
        {
            if (!EventFlags.Get(GameGlobals.BaseAddress, flag)) continue;
            EventFlags.Set(GameGlobals.BaseAddress, flag, false);
            try
            {
                if (pending is not null) throw new InvalidOperationException("A load is already in progress.");
                bool save = flag < (uint)LoadoutActions.Load;
                int slot = (int)(flag - (save ? (uint)LoadoutActions.Save : (uint)LoadoutActions.Load));
                nint data = EquipmentCapture.LocalGameData(GameGlobals.BaseAddress);
                if (save)
                {
                    store.Save(path, slot, EquipmentCapture.Capture(GameGlobals.BaseAddress, data));
                    published = false;
                    Log.Info($"Saved loadouts: saved slot {slot + 1}.");
                    EventFlags.Set(GameGlobals.BaseAddress, (uint)LoadoutActions.Done, true);
                }
                else
                {
                    var target = store[slot] ?? throw new InvalidOperationException("Loadout slot is empty.");
                    foreach (var weapon in target.Weapons)
                        if (!GameParams.HasWeapon(GameGlobals.BaseAddress, weapon.Id))
                            throw new InvalidOperationException("A saved weapon is unavailable in this game build.");
                    var request = new Pending();
                    pending = request;
                    GameThread.Enqueue(() => Apply(request, world, data, target));
                }
            }
            catch (Exception error)
            {
                Log.Error($"Saved loadout request failed: {error}");
                EventFlags.Set(GameGlobals.BaseAddress, (uint)LoadoutActions.Error, true);
            }
            break;
        }
    }

    private void Apply(Pending request, nint world, nint data, SavedEquipment target)
    {
        if (Interlocked.CompareExchange(ref request.State, 1, 0) != 0) return;
        try
        {
            if (GameUtils.IsPlayerInRoundTable() || EquipmentCapture.LocalGameData(GameGlobals.BaseAddress) != data) throw new InvalidOperationException("Player left the Roundtable.");
            var previous = EquipmentCapture.Capture(GameGlobals.BaseAddress, data);
            try
            {
                EquipmentRestore.Apply(GameGlobals.BaseAddress, data, target);
                var actual = EquipmentCapture.Capture(GameGlobals.BaseAddress, data);
                if (!actual.Weapons.OrderBy(weapon => weapon.Slot).SequenceEqual(target.Weapons.OrderBy(weapon => weapon.Slot)) ||
                    !actual.Goods.SequenceEqual(target.Goods))
                    throw new InvalidOperationException("Restored equipment differs from the saved loadout.");
            }
            catch
            {
                try { EquipmentRestore.Apply(GameGlobals.BaseAddress, data, previous); }
                catch (Exception rollback) { Log.Error($"Loadout rollback failed: {rollback}"); }
                throw;
            }
            Volatile.Write(ref request.State, 2);
            Log.Info("Saved loadouts: load completed.");
        }
        catch (Exception error)
        {
            Log.Error($"Loadout restore failed: {error}");
            Volatile.Write(ref request.State, 3);
        }
    }
}
