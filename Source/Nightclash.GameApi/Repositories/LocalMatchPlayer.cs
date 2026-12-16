using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;
using System.Numerics;
using static Nightclash.GameApi.Game.Offsets.GameFunctions;
using static Nightclash.GameApi.Repositories.TemporaryPlayerData;

namespace Nightclash.GameApi.Repositories;

// Game thread only. Native construction is separate from admission to the match.
// Ownership ends on world unload or replacement of the entry, even if the next
// occupant happens to have the same slot number.
internal sealed unsafe class LocalMatchPlayer
{
    readonly nint world, actor, data;
    readonly ulong handle;
    internal int Index { get; }
    internal int Serial { get; }

    LocalMatchPlayer(nint world, nint actor, nint data, int index)
    {
        this.world = world;
        this.actor = actor;
        this.data = data;
        Index = index;
        handle = GameMemory.Read<ulong>(actor + Offsets.Character.Handle);
        Serial = GameMemory.Read<int>(actor + Offsets.Player.LocalSessionSerial);
    }

    internal static bool LayoutMatches => Supported &&
        Calls(0x3B75BA, SetAction) && Calls(0x3B7DD3, FinishActions) &&
        GameMemory.Read<uint>(GameMemory.ExeBase + BeginActions) == 0x245C8948 &&
        Calls(0xC445EA, BuildPlayerDescriptor) && Calls(0xC4463E, CreatePlayer) &&
        Calls(0xC44656, SetPlayerIndex) && Calls(0x518294, 0x4AC240) &&
        GameMemory.Read<uint>(GameMemory.ExeBase + DestroyPlayer) == 0x0FD28548;

    static nint Entry(nint entries, int index) =>
        GameMemory.Read<nint>(entries + index * Offsets.WorldCharacterManager.PlayerListEntrySize);

    internal bool StillOwned()
    {
        if (world != SessionRepository.GetWorldId() || Index <= 0 ||
            Index >= GameMemory.Read<int>(world + Offsets.WorldCharacterManager.PlayerListCapacity))
            return false;
        nint entries = GameMemory.Read<nint>(world + Offsets.WorldCharacterManager.PlayerListEntries);
        return entries != 0 && Entry(entries, Index) == actor &&
            handle == GameMemory.Read<ulong>(actor + Offsets.Character.Handle) &&
            data == GameMemory.Read<nint>(actor + Offsets.Player.GameData) &&
            Serial == GameMemory.Read<int>(actor + Offsets.Player.LocalSessionSerial) &&
            GameMemory.Read<nint>(actor + Offsets.Player.LocalSession) != 0 &&
            GameMemory.Read<nint>(actor + Offsets.Player.LocalSession) ==
                GameMemory.Read<nint>(actor + Offsets.Player.Session);
    }

    static void Destroy(nint world, nint actor) =>
        ((delegate* unmanaged<nint, nint, void>)(GameMemory.ExeBase + DestroyPlayer))(world, actor);

    internal void Place(LocalPlayer local, Vector3 position, float yaw)
    {
        if (!StillOwned() || GameMemory.Read<nint>(actor) != GameMemory.ExeBase + Offsets.Executable.PlayerClassTable)
            throw new InvalidOperationException("Native player changed before placement");
        nint modules = GameMemory.Read<nint>(actor + Offsets.Character.Modules);
        nint physics = modules == 0 ? 0 : GameMemory.Read<nint>(modules + Offsets.CharacterModule.Physics);
        if (physics == 0 || GameMemory.Read<nint>(physics) != GameMemory.ExeBase + Offsets.Executable.PhysicsModuleClassTable ||
            GameMemory.Read<nint>(physics + Offsets.CharacterModule.Owner) != actor)
            throw new InvalidOperationException("Unbound player physics");
        Vector3 origin = GameMemory.Read<Vector3>(local.Address + Offsets.Character.GridOrigin);
        GameMemory.Write(physics + Offsets.CharacterPhysicsModule.Position, position + origin);
        PlayerRepository.WriteYaw(physics, yaw);
    }

    internal readonly PlayerInputBuffer Input = new();
    readonly object directionLock = new();
    nint controller;
    Vector4 movement, facingDirection;

    internal bool TryDirection(nint input, bool facing, out Vector4 result)
    {
        result = default;
        if (input != Volatile.Read(ref controller))
            return false;
        lock (directionLock)
        {
            if (released || controller != input || GameMemory.Read<nint>(input + Offsets.Player.Input.Owner) != actor ||
                GameMemory.Read<ulong>(actor + Offsets.Character.Handle) != handle ||
                GameMemory.Read<int>(actor + Offsets.Player.LocalSessionSerial) != Serial)
                return false;
            result = facing ? facingDirection : movement;
            return true;
        }
    }

    // The engine's action module computes press/release edges and hold times.
    // Only operate on the network manipulator created with this local holder.
    internal bool ApplyInput(long now, float seconds)
    {
        nint exe = GameMemory.ExeBase;
        nint manipulator = GameMemory.Read<nint>(actor + Offsets.Player.Manipulator);
        if (manipulator == 0 || GameMemory.Read<nint>(manipulator) != exe + Offsets.Player.Input.NetworkTable ||
            GameMemory.Read<nint>(manipulator + Offsets.Player.Input.Owner) != actor)
            return false;
        nint modules = GameMemory.Read<nint>(actor + Offsets.Character.Modules);
        if (modules == 0)
            return false;
        nint actions = GameMemory.Read<nint>(modules + Offsets.CharacterModule.ActionRequests);
        if (actions == 0 || GameMemory.Read<nint>(actions) != exe + Offsets.CharacterModule.ActionTable ||
            GameMemory.Read<nint>(actions + Offsets.CharacterModule.Owner) != actor)
            return false;

        PlayerCommand command = Input.Frame(now);
        lock (directionLock)
        {
            movement = PlayerInputBuffer.Direction(command.Move, false);
            facingDirection = PlayerInputBuffer.Direction(command.Aim, true);
            Volatile.Write(ref controller, manipulator);
        }
        ulong mask = PlayerInputBuffer.Actions(command.Held);
        ((delegate* unmanaged<nint, void>)(exe + BeginActions))(actions);
        var set = (delegate* unmanaged<nint, int, byte, void>)(exe + SetAction);
        while (mask != 0)
        {
            set(actions, BitOperations.TrailingZeroCount(mask), 1);
            mask &= mask - 1;
        }
        // The action update reads delta seconds at +8 in its frame argument.
        float* frame = stackalloc float[4] { 0, 0, seconds, 0 };
        ((delegate* unmanaged<nint, float*, void>)(exe + FinishActions))(actions, frame);
        return true;
    }

    bool released;
    internal void Release()
    {
        if (released)
            return;
        lock (directionLock)
        {
            released = true;
            Volatile.Write(ref controller, 0);
        }
        if (StillOwned())
            Destroy(world, actor);
    }

    internal static LocalMatchPlayer? Create(int characterRowId)
    {
        nint world = (nint)SessionRepository.GetWorldId();
        if (world == 0 || !LayoutMatches)
            return null;
        int capacity = GameMemory.Read<int>(world + Offsets.WorldCharacterManager.PlayerListCapacity);
        nint entries = GameMemory.Read<nint>(world + Offsets.WorldCharacterManager.PlayerListEntries);
        if (capacity is < 2 or > 6 || entries == 0 || Entry(entries, 0) == 0)
            return null;
        int index = 1;
        while (index < capacity && Entry(entries, index) != 0)
            index++;
        if (index == capacity || !TryCreate(characterRowId, out var allocation))
            return null;

        nint exe = GameMemory.ExeBase;
        nint data = allocation.Data;
        try
        {
            // The constructor uses an aligned descriptor. A zero key requests
            // a distinct local holder while retaining controller type 3.
            byte* storage = stackalloc byte[0x60];
            new Span<byte>(storage, 0x60).Clear();
            byte* descriptor = (byte*)(((nuint)storage + 15) & ~(nuint)15);
            ulong key = 0;
            ((delegate* unmanaged<byte*, nint, ulong*, nint>)(exe + BuildPlayerDescriptor))(descriptor, data, &key);
            if (*(nint*)(descriptor + 0x28) != data || *(int*)(descriptor + 0x24) != 3 ||
                *(ulong*)(descriptor + 0x30) != 0 || world != SessionRepository.GetWorldId() ||
                entries != GameMemory.Read<nint>(world + Offsets.WorldCharacterManager.PlayerListEntries) ||
                Entry(entries, index) != 0)
                return null;
            int playerIndex = GameMemory.Read<int>(data + 0x98);
            if (playerIndex is < -1 or > 23)
                playerIndex = -1;
            nint created = ((delegate* unmanaged<nint, int, byte*, nint>)(exe + CreatePlayer))(world, playerIndex, descriptor);
            if (created == 0)
                return null;
            allocation.TransferToPlayer();
            bool retained = false;
            try
            {
                ((delegate* unmanaged<nint, int, void>)(exe + SetPlayerIndex))(created, playerIndex);
                var result = new LocalMatchPlayer(world, created, data, index);
                if (result.Serial < 0 || !result.StillOwned())
                    return null;
                retained = true;
                return result;
            }
            finally
            {
                if (!retained && world == SessionRepository.GetWorldId() &&
                    GameMemory.Read<nint>(created + Offsets.Player.GameData) == data)
                    Destroy(world, created);
            }
        }
        finally
        {
            allocation.Dispose();
        }
    }
}
