namespace Nightclash.Mod;

// These functions must only be called from a game thread.
// TODO: Merge this with LoadoutSystem.cs no need fo this to be in 100 different files

internal static unsafe class EquipmentRestore
{
    private static T Read<T>(nint address) where T : unmanaged => EventFlags.Read<T>(address);

    internal static void Apply(nint gameBase, nint data, SavedEquipment target)
    {
        target.Validate();
        byte[] signature = [0x48, 0x89, 0x5c, 0x24, 0x18, 0x55, 0x56, 0x57, 0x41, 0x54];
        for (int i = 0; i < signature.Length; i++)
            if (Read<byte>(gameBase + 0x1f3e90 + i) != signature[i])
                throw new InvalidOperationException("Item removal signature does not match this game build.");
        var previous = EquipmentCapture.Capture(gameBase, data);
        var removals = new SortedDictionary<uint, uint>();
        foreach (var weapon in previous.Weapons)
            removals[Read<uint>(data + 0x1e0 + (int)weapon.Slot * 4)] = 1;
        uint count = Read<uint>(data + 0x3b8);
        nint inventory = Read<nint>(data + 0x3d0);
        var ids = new Dictionary<uint, uint>();
        for (int i = 0; i < count; i++)
        {
            nint entry = inventory + i * 0x14;
            ids[Read<uint>(entry)] = Read<uint>(entry + 4);
        }
        var quantities = previous.Goods.ToDictionary(g => g.Id, g => g.Quantity);
        int retainedPouchSlots = 0;
        for (int slot = 0; slot < 18; slot++)
        {
            nint entry = data + 0x428 + slot * 8;
            uint handle = Read<uint>(entry), index = Read<uint>(entry + 4);
            if (index != uint.MaxValue && ids.TryGetValue(handle, out uint id) && quantities.TryGetValue(id, out uint qty))
                removals[index] = qty;
            else if (index != uint.MaxValue)
                retainedPouchSlots++;
        }
        if (retainedPouchSlots + target.Goods.Count > 18)
            throw new InvalidOperationException("The saved quick items do not fit in the pouch.");
        if (removals.Any(pair => pair.Key == uint.MaxValue || pair.Value > 999))
            throw new InvalidOperationException("Invalid inventory removal.");
        nint gear = data + 0x1d8;
        var remove = (delegate* unmanaged<nint, uint, int, byte, int>)(gameBase + 0x1f3e90);
        var equip = (delegate* unmanaged<nint, int, int, byte, ulong>)(gameBase + 0x1f3430);
        var add = (delegate* unmanaged<nint, uint*, uint, byte, byte, byte, uint>)(gameBase + 0x1f05f0);
        var free = (delegate* unmanaged<nint, int>)(gameBase + 0x1f2540);
        var pouch = (delegate* unmanaged<nint, int, uint, ulong>)(gameBase + 0x1f3960);
        foreach (var pair in removals) remove(gear, pair.Key, -(int)pair.Value, 1);
        for (int slot = 0; slot < 6; slot++) equip(gear, slot, -1, 0);
        uint* spec = stackalloc uint[20];
        foreach (var weapon in target.Weapons)
        {
            new Span<uint>(spec, 20).Clear();
            spec[0] = weapon.Id;
            uint before = Read<uint>(data + 0x3b8);
            uint index = add(gear, spec, 1, 0, 0, 0);
            if (Read<uint>(data + 0x3b8) <= before) throw new InvalidOperationException("Cannot add weapon.");
            equip(gear, (int)weapon.Slot, (int)index, 0);
            if (Read<uint>(data + 0x30c + (int)weapon.Slot * 4) != weapon.Id) throw new InvalidOperationException("Cannot equip weapon.");
            uint handle = Read<uint>(data + 0x28c + (int)weapon.Slot * 4);
            nint manager = Read<nint>(gameBase + 0x3c131c8);
            nint instance = 0;
            for (int offset = 8; offset < 0x19020; offset += 8)
            {
                nint candidate = Read<nint>(manager + offset);
                if (candidate == 0) continue;
                try { if (Read<uint>(candidate + 8) == handle) { instance = candidate; break; } }
                catch (InvalidOperationException) { }
            }
            if (instance == 0) throw new InvalidOperationException("Weapon instance unavailable.");
            EventFlags.Write(instance + 0x18, weapon.Custom);
            EventFlags.Write(instance + 0x1c, weapon.Skill);
        }
        foreach (var item in target.Goods)
        {
            new Span<uint>(spec, 20).Clear();
            spec[0] = item.Id;
            uint index = add(gear, spec, item.Quantity, 0, 0, 0);
            int slot = free(gear);
            if (slot is < 32 or >= 50) throw new InvalidOperationException("Pouch is full.");
            pouch(gear, slot, index);
        }
    }
}

