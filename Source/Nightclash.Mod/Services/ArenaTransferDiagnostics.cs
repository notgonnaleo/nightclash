using System.Runtime.InteropServices;
using Nightclash.Mod.Game;
using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Services;

/// <summary>
/// Read-only snapshots of the game state involved in the arena transfer. Reads can fail during a world reload.
/// </summary>
internal static unsafe class ArenaTransferDiagnostics
{
    // CSSessionManager fields from MEMORY_MAP §25.
    const int ProtocolState = 0x10, MigrationEnabled = 0x1E, HostSteamId = 0xA0;
    const int PlayersBegin = 0x78, PlayersEnd = 0x80, PlayerEntrySize = 0xF0, PlayerSteamId = 0x10;
    const int MaxSessionPlayers = 6;

    // Confirmed departure/reset entry points from MEMORY_MAP §§12 and 25, for the version pinned by ModThread.
    const int DepartOffset = 0xDF9B60, ResetOffset = 0xDF61E0;
    static readonly uint[] ComparedFlags = [69990, 7500, 7502, 7503, 7505, 7507, 7508, 7510, 9052, GameFlags.Arena.DirectMatchFlag];
    static long nextArmAt;
    static nint departAddress, resetAddress;
    static int departHits, resetHits;
    static nint departCaller, resetCaller;
    static bool enabled, armedReported;
    static long baselineStartedAt, baselineFinishAt, missingSessionSince;
    static string? lastBaseline;

    public static void Init(nint exeBase, string dllDirectory)
    {
        enabled = File.Exists(Path.Combine(dllDirectory, "arena-trace.enabled"));
        if (!enabled)
            return;

        try
        {
            departAddress = exeBase + DepartOffset;
            resetAddress = exeBase + ResetOffset;
            BreakpointExceptionHandler.Install(departAddress, &OnDeparture);
            BreakpointExceptionHandler.Install(resetAddress, &OnReset);
            Log.Info("[ARENA-TRACE] comparison recording enabled");
        }
        catch (Exception error)
        {
            departAddress = resetAddress = 0;
            Log.Error($"[ARENA-TRACE] native call probes unavailable: {error.Message}");
        }
    }

    public static void Update(nint exeBase, List<Player> players, bool matchmakingIdle, long now)
    {
        if (!enabled)
            return;

        if (departAddress != 0 && now >= nextArmAt)
        {
            nextArmAt = now + 2000;
            int departureThreads = DebugRegisters.Apply(2, departAddress, out _);
            int resetThreads = DebugRegisters.Apply(3, resetAddress, out _);
            if (!armedReported)
            {
                armedReported = true;
                Log.Info($"[ARENA-TRACE] probe coverage: departure={departureThreads} reset={resetThreads} threads");
            }
        }

        if (!matchmakingIdle)
        {
            baselineStartedAt = baselineFinishAt = missingSessionSince = 0;
            lastBaseline = null;
            return;
        }

        Player? local = players.FirstOrDefault(p => p.IsLocalPlayer);
        if (baselineStartedAt == 0)
        {
            if (local is not { IsPlayerAtRoundtable: true } || !players.Any(p => !p.IsLocalPlayer))
                return;
            baselineStartedAt = now;
        }

        // The native transition can temporarily report no active role. Keep sampling across character select and loading.
        if (local is { IsPlayerAtRoundtable: false } && baselineFinishAt == 0)
            baselineFinishAt = now + 30000; // Include Legacy Arena's second map load and spawn placement.
        if (SessionRepository.GetRole(exeBase) != SessionRole.None || players.Count > 1)
            missingSessionSince = 0;
        else if (missingSessionSince == 0)
            missingSessionSince = now;

        string snapshot = Capture(exeBase, players);
        if (snapshot != lastBaseline)
        {
            lastBaseline = snapshot;
            Log.Info($"[ARENA-BASELINE] +{now - baselineStartedAt} ms {snapshot}");
        }

        if ((baselineFinishAt != 0 && now >= baselineFinishAt) ||
            (missingSessionSince != 0 && now - missingSessionSince >= 120000))
        {
            Log.Info("[ARENA-BASELINE] recording complete");
            baselineStartedAt = baselineFinishAt = missingSessionSince = 0;
            lastBaseline = null;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    static int OnDeparture(nint exception) => RecordCall(exception, ref departHits, ref departCaller);

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    static int OnReset(nint exception) => RecordCall(exception, ref resetHits, ref resetCaller);

    static int RecordCall(nint exception, ref int hits, ref nint caller)
    {
        byte* context = *(byte**)(exception + IntPtr.Size);
        nint stack = *(nint*)(context + 0x98); // x64 CONTEXT.Rsp at function entry
        Interlocked.Exchange(ref caller, *(nint*)stack);
        Interlocked.Increment(ref hits);
        *(uint*)(context + 0x44) |= 0x10000; // ResumeFlag
        return -1; // EXCEPTION_CONTINUE_EXECUTION
    }

    public static string Capture(nint exeBase, List<Player> players)
    {
        string world = ReadSection(() => $"0x{GameMemory.Read<nint>(exeBase + Offsets.Executable.WorldChrManSlot):X}");
        string session = ReadSection(() => ReadSession(exeBase));
        string lobby = ReadSection(() => ReadLobby(exeBase));
        string warpFlag = ReadSection(() => EventFlagRepository.IsOn(exeBase, GameFlags.Arena.WarpFlag).ToString());
        string characters = string.Join(", ", players.Select(p =>
            $"slot={p.Slot}/steam={p.SteamId}/session=0x{p.SessionId:X}/map=0x{p.MapId:X8}/type={p.CharacterTypeId}/team={p.Team}"));

        string details = enabled ? CaptureDetails(exeBase, players) : "";
        return $"world={world} warpFlag={warpFlag} session=({session}) gameLobby=({lobby}) characters=[{characters}]{details}";
    }

    static string CaptureDetails(nint exeBase, List<Player> players)
    {
        string flags = string.Join(",", ComparedFlags.Select(flag =>
            $"{flag}:{ReadSection(() => EventFlagRepository.IsOn(exeBase, flag) ? "1" : "0", "?")}"));
        string ready = string.Join(",", players.Select(player =>
            $"{player.Slot}:{ReadSection(() => GameMemory.Read<byte>(PlayerRepository.GetGameData(exeBase, player) + 0x880).ToString(), "?")}"));

        string Caller(nint address) => address == 0 ? "-" : $"exe+0x{address - exeBase:X}";
        return $" flags=[{flags}] ready=[{ready}] nativeDepart={Volatile.Read(ref departHits)}" +
               $" departCaller={Caller(Volatile.Read(ref departCaller))} nativeReset={Volatile.Read(ref resetHits)}" +
               $" resetCaller={Caller(Volatile.Read(ref resetCaller))}";
    }

    static string ReadSession(nint exeBase)
    {
        nint session = GameMemory.Read<nint>(exeBase + Offsets.Executable.SessionManager);
        if (session == 0)
            return "absent";

        int role = GameMemory.Read<int>(session + Offsets.SessionManager.Role);
        int protocol = GameMemory.Read<int>(session + ProtocolState);
        byte migration = GameMemory.Read<byte>(session + MigrationEnabled);
        ulong host = GameMemory.Read<ulong>(session + HostSteamId);
        string peers = ReadSection(() => ReadPeers(session));
        return $"role={role} protocol={protocol} migration=0x{migration:X2} host={host} peers={peers}";
    }

    static string ReadPeers(nint session)
    {
        nint begin = GameMemory.Read<nint>(session + PlayersBegin);
        nint end = GameMemory.Read<nint>(session + PlayersEnd);
        long bytes = end - begin;
        if (bytes == 0)
            return "[]";
        if (begin == 0 || bytes < 0 || bytes > MaxSessionPlayers * PlayerEntrySize || bytes % PlayerEntrySize != 0)
            return "unavailable (invalid session vector)";

        var peers = new List<ulong>();
        for (int offset = 0; offset < bytes; offset += PlayerEntrySize)
            peers.Add(GameMemory.Read<ulong>(begin + offset + PlayerSteamId));
        return $"[{string.Join(", ", peers)}]";
    }

    static string ReadLobby(nint exeBase)
    {
        nint lobby = GameMemory.Read<nint>(exeBase + Offsets.Executable.GameLobby);
        if (lobby == 0)
            return "absent";

        uint active = GameMemory.Read<uint>(lobby + Offsets.GameLobby.Active);
        byte state = GameMemory.Read<byte>(lobby + Offsets.GameLobby.State);
        (_, int members) = GameLobbyRepository.Read(exeBase);
        return $"active={active} state={state} members={members}";
    }

    static string ReadSection(Func<string> read, string unavailable = "unavailable (memory read failed)")
    {
        try
        {
            return read();
        }
        catch (Exception error) when (error is InvalidOperationException or DivideByZeroException)
        {
            return unavailable;
        }
    }
}
