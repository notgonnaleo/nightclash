using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;
using System.Numerics;
using static Nightclash.GameApi.Game.Offsets.GameFunctions;
using static Nightclash.GameApi.Repositories.TemporaryPlayerData;

namespace Nightclash.GameApi.Repositories;

// Game thread only. Native construction is separate from admission to the match.
// Ownership ends on world unload or replacement of the entry, even if the next
// occupant happens to have the same slot number.
// Gotta be honest have no fucking idea of wtf is going on here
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
        Controller = GameMemory.Read<nint>(actor + Offsets.Player.Manipulator);
        Serial = GameMemory.Read<int>(actor + Offsets.Player.LocalSessionSerial);
    }

    internal static bool LayoutMatches => Supported &&
        Calls(0x3B8B6B, ReadPlayerAngles) && Calls(0x3B918D, SetWorldTravel) &&
        Calls(0x3B9181, SetMovement) && Calls(0x3B915F, SetTurnDelta) && Calls(0x3B7C61, SetMoving) &&
        Calls(0x3B75DE, RequestFlask) && Calls(0x3B75BA, SetAction) && Calls(0x3B7DD3, FinishActions) &&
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

    internal readonly Services.HawkRideService.BotRide Ride = new();
    internal readonly PlayerInputBuffer Input = new();
    internal readonly nint Controller;
    internal volatile string? InputError;
    PlayerCommand command;
    int moves, actionFrames, attacks, travelFrames, skills, arts, heals;
    PlayerButtons previousButtons;
    Vector2 facing;
    float yaw, turnDelta, forward;
    long lastTurn;

    internal string Describe()
    {
        nint modules = GameMemory.Read<nint>(actor + Offsets.Character.Modules);
        nint physics = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Physics);
        if (physics == 0)
            return $"p{Index} physics unavailable";
        bool grounded = GameMemory.Read<byte>(physics + Offsets.CharacterPhysicsModule.OnGround) == 1;
        Vector3 point = GameMemory.Read<Vector3>(physics + Offsets.CharacterPhysicsModule.Position);
        return $"p{Index} move={moves} travel={travelFrames} actions={actionFrames} attack={attacks} " +
            $"hawk={Ride.Status} skill={skills} art={arts} heal={heals} flasks={InventoryRepository.FlaskCharges(data)} target={command.Target} " +
            $"yaw={yaw:F2} turn={turnDelta:F2} forward={forward:F2} " +
            $"ground={grounded} pos=({point.X:F1},{point.Y:F1},{point.Z:F1})";
    }

    internal bool OwnsCharacter(nint character) =>
        character == actor && Controls(Controller);

    internal bool Controls(nint input) =>
        !released && input != 0 && input == Controller &&
        GameMemory.Read<nint>(input) == GameMemory.ExeBase + Offsets.Player.Input.PadTable &&
        GameMemory.Read<nint>(input + Offsets.Player.Input.Owner) == actor &&
        GameMemory.Read<ulong>(actor + Offsets.Character.Handle) == handle &&
        GameMemory.Read<int>(actor + Offsets.Player.LocalSessionSerial) == Serial &&
        GameMemory.Read<nint>(actor + Offsets.Player.LocalSession) == GameMemory.Read<nint>(actor + Offsets.Player.Session);

    internal void Move()
    {
        long now = Environment.TickCount64;
        command = Input.Frame(now);
        Ride.Update(now, (command.Held & PlayerButtons.Dismount) != 0);
        Vector4 travel = PlayerInputBuffer.Direction(command.Move, false);
        // Match the unlocked pad path. Travel steers the body, including when
        // retreating. Stationary attacks turn towards the selected opponent.
        Vector2 target = travel == default ? command.Aim : new(travel.X, travel.Z);
        facing = PlayerInputBuffer.Turn(facing, target, now - lastTurn);
        lastTurn = now;

        byte* storage = stackalloc byte[32];
        Vector4* direction = (Vector4*)(((nuint)storage + 15) & ~(nuint)15);
        nint exe = GameMemory.ExeBase;
        ((delegate* unmanaged<nint, Vector4*, Vector4*>)(exe + ReadPlayerAngles))(actor, direction);
        yaw = direction->Y;
        var (rotation, stick) = PlayerInputBuffer.Pad(facing, travel, yaw);
        turnDelta = rotation.Y;
        forward = -stick.Z;
        *direction = rotation;
        ((delegate* unmanaged<nint, Vector4*, void>)(exe + SetTurnDelta))(Controller, direction);
        *direction = stick;
        ((delegate* unmanaged<nint, Vector4*, void>)(exe + SetMovement))(Controller, direction);
        // SetMovement resets the secondary vector. Apply the native transform last.
        *direction = PlayerInputBuffer.Direction(facing, true) * forward;
        GameMemory.Write(Controller + Offsets.Player.Input.Stick, *direction);
        ((delegate* unmanaged<nint, Vector4*, void>)(exe + SetWorldTravel))(Controller, direction);
        moves++;
        if (forward > .01f)
            travelFrames++;
    }

    internal void Actions(nint frame)
    {
        nint exe = GameMemory.ExeBase;
        nint modules = GameMemory.Read<nint>(actor + Offsets.Character.Modules);
        if (modules == 0)
            return;
        nint actions = GameMemory.Read<nint>(modules + Offsets.CharacterModule.ActionRequests);
        if (actions == 0 || GameMemory.Read<nint>(actions) != exe + Offsets.CharacterModule.ActionTable ||
            GameMemory.Read<nint>(actions + Offsets.CharacterModule.Owner) != actor)
            return;

        // The native reset has already run. Use the original frame argument
        // so hold times, releases and movement use the engine simulation clock.
        // A queued host command can outlive the last charge. Recheck on
        // this copy of the character before either half of the flask input.
        var buttons = Ride.Active ? PlayerButtons.None : command.Held;
        if ((buttons & PlayerButtons.Heal) != 0 && InventoryRepository.FlaskCharges(data) == 0)
            buttons &= ~PlayerButtons.Heal;
        ulong mask = PlayerInputBuffer.Actions(buttons);
        ((delegate* unmanaged<nint, byte, void>)(exe + SetMoving))(actions,
            forward > .01f ? (byte)1 : (byte)0);
        var set = (delegate* unmanaged<nint, int, byte, void>)(exe + SetAction);
        while (mask != 0)
        {
            set(actions, BitOperations.TrailingZeroCount(mask), 1);
            mask &= mask - 1;
        }
        // Pad button 16 shares ACTION_ARM_USE_ITEM with button 17, then
        // marks the request as a flask on this specific PlayerIns.
        if ((buttons & PlayerButtons.Heal) != 0)
            ((delegate* unmanaged<nint, void>)(exe + RequestFlask))(actor);
        ((delegate* unmanaged<nint, nint, void>)(exe + FinishActions))(actions, frame);
        actionFrames++;
        var pressed = buttons & ~previousButtons;
        previousButtons = buttons;
        if ((pressed & PlayerButtons.Attack) != 0)
            attacks++;
        if ((pressed & PlayerButtons.Skill) != 0)
            skills++;
        if ((pressed & PlayerButtons.WeaponArt) != 0)
            arts++;
        if ((pressed & PlayerButtons.Heal) != 0)
            heals++;
    }

    volatile bool released;
    internal void Release()
    {
        if (released)
            return;
        released = true;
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
            // a distinct local holder. Type 1 enables player physics and local hit reactions.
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
            *(int*)(descriptor + 0x24) = 1;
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
                if (result.Serial < 0 || !result.StillOwned() || !result.Controls(result.Controller))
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
