namespace Nightclash.Mod;
// TODO: could be better
internal static class GameParams
{
    internal static bool HasWeapon(nint gameBase, uint id) => HasRow(gameBase, 0, id) || HasRow(gameBase, 0x9e, id);

    private static bool HasRow(nint gameBase, int index, uint id)
    {
        nint repo = EventFlags.Read<nint>(gameBase + 0x3c28880);
        nint slot = repo + index * 0x48;
        if (EventFlags.Read<uint>(slot + 0x80) == 0) return false;
        nint resource = EventFlags.Read<nint>(slot + 0x88);
        nint holder = EventFlags.Read<nint>(resource + 0x80);
        nint file = EventFlags.Read<nint>(holder + 0x80);
        int size = EventFlags.Read<int>(file - 0x10);
        int count = EventFlags.Read<int>(file - 0xc);
        if (size < 0 || size > 0x40000000 || count is <= 0 or > 0x100000)
            throw new InvalidOperationException("Invalid game parameter table.");
        nint table = file + ((size + 15) & ~15);
        int low = 0, high = count - 1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            int found = EventFlags.Read<int>(table + middle * 8);
            if (found == (int)id) return EventFlags.Read<int>(table + middle * 8 + 4) >= 0;
            if (found < (int)id) low = middle + 1;
            else high = middle - 1;
        }
        return false;
    }
}
