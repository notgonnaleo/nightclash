using Nightclash.GameApi.Game;
using static Nightclash.GameApi.Game.Offsets.GameFunctions;

namespace Nightclash.GameApi.Repositories;

// Game thread only. Keep this allocation on the stack until PlayerIns takes
// ownership. The game releases its pool entry in the PlayerIns destructor.
internal unsafe ref struct TemporaryPlayerData
{
    struct CharacterRow
    {
        public int Id;
        public nint Row;
    }

    readonly nint manager;
    nint data;
    internal readonly nint Data => data;

    TemporaryPlayerData(nint manager, nint data)
    {
        this.manager = manager;
        this.data = data;
    }

    // Check both allocation and destruction paths against the running build.
    internal static bool Calls(int site, int target) =>
        GameMemory.Read<byte>(GameMemory.ExeBase + site) == 0xE8 &&
        GameMemory.Read<int>(GameMemory.ExeBase + site + 1) == target - site - 5;

    internal static bool Supported => GameMemory.ExeBase != 0 &&
        Calls(0x3E524F, AllocatePlayerData) && Calls(0x3E5275, ResolveCharacter) &&
        Calls(0x3E528D, InitializeCharacter) && Calls(0x3E52A1, InitializeAppearance) &&
        Calls(0x3E5391, ReleaseCharacterRow) && Calls(0x6674B1, ReleasePlayerData) &&
        GameMemory.Read<int>(GameMemory.ExeBase + 0x3E524B) == Offsets.Executable.GameDataManager - 0x3E524F;

    internal static bool TryCreate(int characterRowId, out TemporaryPlayerData result)
    {
        result = default;
        if (characterRowId < 0 || !Supported)
            return false;
        nint exe = GameMemory.ExeBase;
        nint manager = GameMemory.Read<nint>(exe + Offsets.Executable.GameDataManager);
        if (manager == 0 || GameMemory.Read<nint>(manager + 0x28) == 0)
            return false;

        CharacterRow row = new() { Id = -1, Row = 0 };
        ((delegate* unmanaged<CharacterRow*, int, void>)(exe + ResolveCharacter))(&row, characterRowId);
        nint pending = 0;
        try
        {
            if (row.Row == 0 || row.Id != characterRowId)
                return false;
            pending = ((delegate* unmanaged<nint, nint>)(exe + AllocatePlayerData))(manager);
            if (pending == 0)
                return false;
            if (GameMemory.Read<nint>(pending) != exe + Offsets.Player.GameDataTable)
                return false;
            // The allocator assigns temporary data IDs 10000..10039.
            int index = GameMemory.Read<int>(pending + 8) - 10000;
            if ((uint)index >= 40 || GameMemory.Read<nint>(GameMemory.Read<nint>(manager + 0x28) + index * 8) != pending)
                return false;
            ((delegate* unmanaged<nint, nint, CharacterRow*, byte, void>)(exe + InitializeCharacter))(manager, pending, &row, 0);
            ((delegate* unmanaged<nint, nint, CharacterRow*, void>)(exe + InitializeAppearance))(manager, pending, &row);
            result = new(manager, pending);
            pending = 0;
            return true;
        }
        finally
        {
            if (pending != 0)
                Release(manager, pending);
            ((delegate* unmanaged<CharacterRow*, void>)(exe + ReleaseCharacterRow))(&row);
        }
    }

    // Call immediately after a successful constructor, before any later setup.
    internal void TransferToPlayer() => data = 0;

    static void Release(nint owner, nint value) =>
        ((delegate* unmanaged<nint, nint, void>)(GameMemory.ExeBase + ReleasePlayerData))(owner, value);

    public void Dispose()
    {
        if (data == 0)
            return;
        Release(manager, data);
        data = 0;
    }
}
