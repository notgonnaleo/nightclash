using System.Numerics;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;

namespace Nightclash.GameApi.Services;

/// <summary>
/// Puts items on the ground with the game's own drop function; anyone picks them up (MEMORY_MAP §24).
/// </summary>
public static unsafe class ItemDropService
{
    /// <summary>
    /// GAME THREAD. Drops the items where the player is, also when their body is dead. Answers where they landed and what the
    /// game's function returned.
    /// </summary>
    public static (uint MapId, Vector3 Position, ulong Result) Drop(LocalPlayer player, List<(uint ItemId, ushort Count)> items)
    {
        nint mapItemManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.MapItemManager);
        if (mapItemManager == 0)
            throw new InvalidOperationException("no MapItemMan");

        var getMap = (delegate* unmanaged<nint, uint*, uint*>)(GameMemory.ExeBase + Offsets.GameFunctions.CharacterMapId);
        var getPosition = (delegate* unmanaged<nint, float*, float*>)(GameMemory.ExeBase + Offsets.GameFunctions.CharacterBlockPosition);
        var makeEntry = (delegate* unmanaged<byte*, uint*, ushort, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.ItemDropEntry);
        var drop = (delegate* unmanaged<nint, ulong*, float*, uint*, float, ulong>)(GameMemory.ExeBase + Offsets.GameFunctions.ItemDrop);

        uint mapOut = 0;
        float* positionOut = stackalloc float[3];
        uint map = *getMap(player.Address, &mapOut);
        float* position = getPosition(player.Address, positionOut);
        float* place = stackalloc float[3] { position[0], position[1], position[2] };

        byte* entries = stackalloc byte[items.Count * Offsets.ItemDropEntry.Size];
        new Span<byte>(entries, items.Count * Offsets.ItemDropEntry.Size).Clear();
        for (int index = 0; index < items.Count; index++)
        {
            uint id = items[index].ItemId;
            makeEntry(entries + index * Offsets.ItemDropEntry.Size, &id, items[index].Count);
        }

        // Vector header: [0] unused, [1] begin, [2] end, [3] capacity end. The function does not take ownership.
        ulong begin = (ulong)entries, end = begin + (ulong)(items.Count * Offsets.ItemDropEntry.Size);
        ulong* vector = stackalloc ulong[4] { 0, begin, end, end };
        ulong result = drop(mapItemManager, vector, place, &map, 0f);
        return (map, new Vector3(place[0], place[1], place[2]), result);
    }
}
