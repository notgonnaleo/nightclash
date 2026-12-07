namespace Nightclash.Mod;
// TODO: Merge this with LoadoutSystem.cs no need fo this to be in 100 different files
// Offsets verified for Nightreign 1.03.3. All reads fail closed while the world changes.
internal static class EquipmentCapture
{
    private static T Read<T>(nint address) where T : unmanaged => EventFlags.Read<T>(address);

    internal static nint LocalGameData(nint gameBase)
    {
        nint world = Read<nint>(gameBase + 0x3c0f0a8);
        nint entries = Read<nint>(world + 0x9a58);
        nint player = Read<nint>(entries);
        nint modules = Read<nint>(player + 0x1b8);
        nint physics = Read<nint>(modules + 0x68);
        if (Read<nint>(physics) != gameBase + 0x2c13720)
            throw new InvalidOperationException("Player physics layout does not match.");
        nint data = Read<nint>(player + 0x5a0);
        if (data == 0) throw new InvalidOperationException("Player data unavailable.");
        return data;
    }

    internal static SavedEquipment Capture(nint gameBase, nint data)
    {
        var weapons = new List<SavedWeapon>();
        nint itemManager = Read<nint>(gameBase + 0x3c131c8);
        for (uint slot = 0; slot < 6; slot++)
        {
            uint id = Read<uint>(data + 0x30c + (int)slot * 4);
            if (id is 0 or 110000 or uint.MaxValue) continue;
            uint handle = Read<uint>(data + 0x28c + (int)slot * 4);
            uint custom = uint.MaxValue, skill = uint.MaxValue;
            bool found = false;
            for (int offset = 8; offset < 0x19020; offset += 8)
            {
                nint item = Read<nint>(itemManager + offset);
                if (item == 0) continue;
                try
                {
                    if (Read<uint>(item + 8) != handle) continue;
                    custom = Read<uint>(item + 0x18);
                    skill = Read<uint>(item + 0x1c);
                    found = true;
                    break;
                }
                catch (InvalidOperationException) { }
            }
            if (!found) throw new InvalidOperationException("Equipped weapon instance unavailable.");
            weapons.Add(new(slot, id, custom, skill));
        }
        uint count = Read<uint>(data + 0x3b8);
        if (count > 0x1000 || Read<uint>(data + 0x3bc) != 0x180)
            throw new InvalidOperationException("Invalid inventory size.");
        nint inventory = Read<nint>(data + 0x3d0);
        var entries = new Dictionary<uint, (uint Id, uint Quantity)>();
        for (int index = 0; index < count; index++)
        {
            nint entry = inventory + index * 0x14;
            entries[Read<uint>(entry)] = (Read<uint>(entry + 4), Read<uint>(entry + 8));
        }
        var goods = new List<SavedGood>();
        var seen = new HashSet<uint>();
        for (int slot = 0; slot < 18; slot++)
        {
            uint handle = Read<uint>(data + 0x428 + slot * 8);
            if (handle is 0 or uint.MaxValue) continue;
            if (!entries.TryGetValue(handle, out var item)) throw new InvalidOperationException("Pouch item unavailable.");
            uint row = item.Id & 0x0fffffff;
            if (item.Quantity > 999) throw new InvalidOperationException("Invalid item quantity.");
            if (item.Id >> 28 == 4 && item.Quantity > 0 && row is not (>= 1000 and <= 1025) && seen.Add(item.Id))
                goods.Add(new(item.Id, item.Quantity));
        }
        var equipment = new SavedEquipment(weapons, goods);
        equipment.Validate();
        return equipment;
    }
}
