using System.Numerics;
using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;
using Nightclash.Shared;
using Nightclash.Shared.ModFlags;
using Nightclash.GameApi.Models;

namespace Nightclash.GameApi.Services;

/// <summary>Map invaders shared by expedition peers. A character handle is a game identifier.</summary>
public sealed class Invader
{
    readonly nint character;
    readonly nint data;
    readonly nint physics;
    readonly Vector3 origin;
    readonly bool arena;
    public int ExpeditionSlot { get; }
    public ulong Handle { get; }
    public int Hp { get; }
    public ulong LastAttacker { get; }
    public Vector3 Position { get; }
    public TeamType Team { get; }

    internal Invader(nint address, Vector3 origin, bool arena)
    {
        this.arena = arena;
        ExpeditionSlot = arena ? -1 : (GameMemory.Read<int>(address + 0x68) - GameFlags.ExpeditionBots.Npc(0)) / 100;
        this.origin = origin;
        character = address;
        Handle = GameMemory.Read<ulong>(address + Offsets.Character.Handle);
        Team = GameMemory.Read<TeamType>(address + Offsets.Character.Team);
        nint modules = GameMemory.Read<nint>(address + Offsets.Character.Modules);
        data = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Data);
        physics = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Physics);
        LastAttacker = GameMemory.Read<ulong>(address + Offsets.Character.LastAttacker);
        Hp = GameMemory.Read<int>(data + Offsets.CharacterDataModule.Hp);
        Position = GameMemory.Read<Vector3>(physics + Offsets.CharacterPhysicsModule.Position) - origin;
    }

    public Invader? Refresh(LocalPlayer? local = null)
    {
        try
        {
            if (!InvaderService.IsInvader(character, arena))
                return null;
            Vector3 currentOrigin = local == null ? origin : GameMemory.Read<Vector3>(local.Address + Offsets.Character.GridOrigin);
            var current = new Invader(character, currentOrigin, arena);
            return current.Handle == Handle ? current : null;
        }
        catch (InvalidOperationException) { return null; }
    }

    public bool Configure(TeamType team, Vector3? position) => Apply(team, position, null);

    public bool RestoreHealth(int hp) => hp > 0 && Apply(Team, null, hp);

    bool Apply(TeamType team, Vector3? position, int? health)
    {
        try
        {
            if (GameMemory.Read<ulong>(character + Offsets.Character.Handle) != Handle ||
                !InvaderService.IsInvader(character, arena))
                return false;
            nint modules = GameMemory.Read<nint>(character + Offsets.Character.Modules);
            if (GameMemory.Read<nint>(modules + Offsets.CharacterModule.Data) != data ||
                GameMemory.Read<nint>(modules + Offsets.CharacterModule.Physics) != physics ||
                GameMemory.Read<int>(data + Offsets.CharacterDataModule.Hp) <= 0)
                return false;
            if (Team != team)
                GameMemory.Write(character + Offsets.Character.Team, team);
            if (position is { } target && float.IsFinite(target.LengthSquared()))
                GameMemory.Write(physics + Offsets.CharacterPhysicsModule.Position, target + origin);
            if (health is int hp)
                GameMemory.Write(data + Offsets.CharacterDataModule.Hp, hp);
            return true;
        }
        catch (InvalidOperationException) { return false; }
    }
}

public static class InvaderService
{
    internal static bool IsInvader(nint character, bool arena)
    {
        uint npc = GameMemory.Read<uint>(character + 0x68);
        if (arena)
            return npc == 521050700 && GameMemory.Read<uint>(character + Offsets.Character.MapId) == MapIds.RaidersTourney;
        // Never take over the same NPC types at their ordinary camps.
        int offset = (int)npc - GameFlags.ExpeditionBots.Npc(0);
        return offset >= 0 && offset % 100 == 0 && offset / 100 < GameFlags.ExpeditionBots.Count &&
            GameMemory.Read<uint>(character + Offsets.Character.MapId) == GameFlags.ExpeditionBots.Map;
    }

    public static List<Invader> Scan(LocalPlayer local)
    {
        List<Invader> found = [];
        bool arena = local.IsInArena;
        VisitCharacters(local, (address, index, origin) =>
        {
            if (!IsInvader(address, arena))
                return;
            var invader = new Invader(address, origin, arena);
            if (((invader.Handle >> 20) & 255) == (ulong)index)
                found.Add(invader);
        });
        return found;
    }

    // A live enemy standing on collision gives an unambiguous height even on
    // layered terrain where a navmesh cell contains a cliff and a cave.
    public static List<Vector3> EnemyGround(LocalPlayer local)
    {
        List<Vector3> ground = [];
        VisitCharacters(local, (address, index, origin) =>
        {
            if (index == 14 || GameMemory.Read<TeamType>(address + Offsets.Character.Team) != TeamType.Enemy)
                return;
            nint modules = GameMemory.Read<nint>(address + Offsets.Character.Modules);
            nint physics = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Physics);
            if (GameMemory.Read<byte>(physics + Offsets.CharacterPhysicsModule.OnGround) != 1)
                return;
            nint data = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Data);
            if (GameMemory.Read<int>(data + Offsets.CharacterDataModule.Hp) <= 0)
                return;
            Vector3 position = GameMemory.Read<Vector3>(physics + Offsets.CharacterPhysicsModule.Position) - origin;
            if (float.IsFinite(position.LengthSquared()))
                ground.Add(position);
        });
        return ground;
    }

    static void VisitCharacters(LocalPlayer local, Action<nint, int, Vector3> visit)
    {
        try
        {
            Vector3 origin = GameMemory.Read<Vector3>(local.Address + Offsets.Character.GridOrigin);
            nint world = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
            if (world == 0)
                return;
            for (int index = 0; index <= 0x84; index++)
            {
                nint set = GameMemory.Read<nint>(world + 0x170B8 + index * 8);
                if (set != 0)
                    ScanSet(set, index, origin, visit);
            }
        }
        catch (InvalidOperationException) { /* world unloading */ }
    }

    static void ScanSet(nint set, int index, Vector3 origin, Action<nint, int, Vector3> visit)
    {
        try
        {
            int count = GameMemory.Read<int>(set + 0x10);
            if (count is <= 0 or > 8192)
                return;
            nint entries = GameMemory.Read<nint>(set + 0x18);
            Span<nint> slots = new nint[count * 2];
            if (!GameMemory.TryReadBytes(entries, MemoryMarshal.AsBytes(slots)))
                return;
            for (int i = 0; i < slots.Length; i += 2)
            {
                nint address = slots[i];
                if (address == 0)
                    continue;
                try
                {
                    visit(address, index, origin);
                }
                catch (InvalidOperationException) { /* unloaded during the scan */ }
            }
        }
        catch (InvalidOperationException) { /* world unloading */ }
    }
}
