using Nightclash.Mod.Globals;

namespace Nightclash.Mod.Utils;

public static class GameUtils
{
    public static bool IsPlayerInRoundTable()
    {
        return EventFlags.TryRead(GameGlobals.BaseAddress + 0x3c0f0a8, out nint worldAddress) && worldAddress != 0 &&
            EventFlags.TryRead(worldAddress + 0x9a58, out nint playerListAddress) &&
            EventFlags.TryRead(playerListAddress, out nint playerAddress) && playerAddress != 0 &&
            EventFlags.TryRead(playerAddress + 0x70, out uint characterType) && characterType == 0;
    }

    // Resolve the local player through the world list and verify the physics module layout.
    internal static nint FindLocalPlayerGameDataAddress(nint gameExecutableAddress)
    {
        nint worldAddress = EventFlags.Read<nint>(gameExecutableAddress + 0x3c0f0a8);
        nint playerListAddress = EventFlags.Read<nint>(worldAddress + 0x9a58);
        nint playerAddress = EventFlags.Read<nint>(playerListAddress);
        nint playerModulesAddress = EventFlags.Read<nint>(playerAddress + 0x1b8);
        nint physicsModuleAddress = EventFlags.Read<nint>(playerModulesAddress + 0x68);
        if (EventFlags.Read<nint>(physicsModuleAddress) != gameExecutableAddress + 0x2c13720)
            throw new InvalidOperationException("Player physics layout does not match.");
        nint playerGameDataAddress = EventFlags.Read<nint>(playerAddress + 0x5a0);
        if (playerGameDataAddress == 0) throw new InvalidOperationException("Player data unavailable.");
        return playerGameDataAddress;
    }

    // Search the loaded parameter table for a row with the requested identifier.
    internal static bool HasParameterRow(nint gameExecutableAddress, int parameterTableIndex, uint requestedRowIdentifier)
    {
        nint parameterRepositoryAddress = EventFlags.Read<nint>(gameExecutableAddress + 0x3c28880);
        nint parameterSlotAddress = parameterRepositoryAddress + parameterTableIndex * 0x48;
        if (EventFlags.Read<uint>(parameterSlotAddress + 0x80) == 0) return false;
        nint parameterResourceAddress = EventFlags.Read<nint>(parameterSlotAddress + 0x88);
        nint parameterFileHolderAddress = EventFlags.Read<nint>(parameterResourceAddress + 0x80);
        nint parameterFileAddress = EventFlags.Read<nint>(parameterFileHolderAddress + 0x80);
        int parameterFileSize = EventFlags.Read<int>(parameterFileAddress - 0x10);
        int rowCount = EventFlags.Read<int>(parameterFileAddress - 0xc);
        if (parameterFileSize < 0 || parameterFileSize > 0x40000000 || rowCount is <= 0 or > 0x100000)
            throw new InvalidOperationException("Invalid game parameter table.");
        nint sortedRowTableAddress = parameterFileAddress + ((parameterFileSize + 15) & ~15);
        int firstRowIndex = 0, lastRowIndex = rowCount - 1;
        while (firstRowIndex <= lastRowIndex)
        {
            int middleRowIndex = firstRowIndex + (lastRowIndex - firstRowIndex) / 2;
            int middleRowIdentifier = EventFlags.Read<int>(sortedRowTableAddress + middleRowIndex * 8);
            if (middleRowIdentifier == (int)requestedRowIdentifier) return EventFlags.Read<int>(sortedRowTableAddress + middleRowIndex * 8 + 4) >= 0;
            if (middleRowIdentifier < (int)requestedRowIdentifier) firstRowIndex = middleRowIndex + 1;
            else lastRowIndex = middleRowIndex - 1;
        }
        return false;
    }
}
