using System.Runtime.InteropServices;
using System.Text;
using Nightclash.Mod.Game;
using Nightclash.Mod.Models;
using Nightclash.Mod.Modules;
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
    // The map-load callers at exe+0x604DC8, +0x6062A2 and +0x610077 only enter +0xDF2910 from
    // protocol 7. That native routine switches to 8 and coordinates the peer reload.
    const int MapReentryReadyProtocol = 7, MapReentryProtocol = 8;
    const int MapReentryCounter = 0x74C; // cleared by the native protocol-7 initializer at exe+0xDF28E0

    // Confirmed departure/reset entry points from MEMORY_MAP §§12 and 25, for the version pinned by ModThread.
    const int DepartOffset = 0xDF9B60, ResetOffset = 0xDF61E0;
    static readonly uint[] ComparedFlags =
    [
        69990, 6020, 7000, 7001, 7500, 7501, 7502, 7503, 7504, 7505, 7506, 7507, 7508, 7509,
        7510, 7511, 7512, 7513, 7521, 7523, 7525, 7530, 9015, 9052, 9089, 9095, 9097, 9098,
        GameFlags.Arena.WarpFlag, GameFlags.Arena.BlackScreenFlag, GameFlags.Arena.FadeInFlag,
        GameFlags.Arena.CameraSpawnAFlag, GameFlags.Arena.CameraSpawnBFlag, GameFlags.Arena.HealFlag,
        GameFlags.Arena.RefillFlasksFlag, GameFlags.Arena.ImmortalFlag, GameFlags.Arena.WinFlag,
        GameFlags.Arena.LoseFlag, GameFlags.Arena.InvincibleFlag, GameFlags.Arena.DirectMatchFlag,
        GameFlags.Arena.ReturnToRoundtableFlag, GameFlags.MatchMode.Arena, GameFlags.MatchMode.BattleRoyale,
        GameFlags.MatchMode.FreeForAll,
    ];
    static long nextArmAt;
    static nint departAddress, resetAddress;
    static int departHits, resetHits;
    static nint departCaller, resetCaller;
    static bool enabled, armedReported, probesInitialized;
    static long baselineStartedAt, baselineFinishAt, missingSessionSince;
    static string? lastBaseline;
    static long nextBaselineDumpAt;
    internal const long DumpIntervalMs = 750;

    public static bool Enabled => enabled;

    public static void SetEnabled(nint exeBase, bool value)
    {
        if (enabled == value)
            return;

        enabled = value;
        baselineStartedAt = baselineFinishAt = missingSessionSince = nextBaselineDumpAt = nextArmAt = 0;
        lastBaseline = null;
        Log.Info($"[ARENA-TRACE] memory dumps {(enabled ? "enabled" : "disabled")}");
        if (!enabled)
        {
            if (armedReported)
            {
                DebugRegisters.Remove(2, departAddress);
                DebugRegisters.Remove(3, resetAddress);
                armedReported = false;
            }
            return;
        }

        Interlocked.Exchange(ref departHits, 0);
        Interlocked.Exchange(ref resetHits, 0);
        Interlocked.Exchange(ref departCaller, 0);
        Interlocked.Exchange(ref resetCaller, 0);
        // The exception handlers live for the process lifetime. Install them only on first use.
        if (probesInitialized)
            return;
        probesInitialized = true;
        try
        {
            departAddress = exeBase + DepartOffset;
            resetAddress = exeBase + ResetOffset;
            BreakpointExceptionHandler.Install(departAddress, &OnDeparture);
            BreakpointExceptionHandler.Install(resetAddress, &OnReset);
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

        // Wait for a real party before touching the extra debug registers. The session is still
        // being negotiated when Steam first reports lobby membership.
        // Battle Royale owns slots 2 and 3 (DeathHoldService, ReviveGuardService): the probes stay off there.
        bool partyLoaded = players.Any(p => !p.IsLocalPlayer);
        if (departAddress != 0 && now >= nextArmAt && (partyLoaded || baselineStartedAt != 0) &&
            MatchModeModule.Current != MatchMode.BattleRoyale &&
            (baselineStartedAt != 0 || SessionRepository.GetRole(exeBase) != SessionRole.None))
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
            nextBaselineDumpAt = 0;
            return;
        }

        Player? local = players.FirstOrDefault(p => p.IsLocalPlayer);
        if (baselineStartedAt == 0)
        {
            if (local is not { IsPlayerAtRoundtable: true } ||
                (!partyLoaded && !GameLobbyRepository.Read(exeBase).Held && SessionRepository.GetRole(exeBase) == SessionRole.None))
                return;
            baselineStartedAt = now;
        }

        // The native transition can temporarily report no active role. Keep sampling across character select and loading.
        if (local is { IsPlayerAtRoundtable: false } && baselineFinishAt == 0)
            baselineFinishAt = now + 30000; // Include Experimental Arena's second map load and spawn placement.
        if (SessionRepository.GetRole(exeBase) != SessionRole.None || players.Count > 1)
            missingSessionSince = 0;
        else if (missingSessionSince == 0)
            missingSessionSince = now;

        string snapshot = Capture(exeBase, players);
        bool changed = snapshot != lastBaseline;
        if (changed)
        {
            lastBaseline = snapshot;
            Log.Info($"[ARENA-BASELINE] +{now - baselineStartedAt} ms {snapshot}");
        }

        if (changed || now >= nextBaselineDumpAt)
        {
            nextBaselineDumpAt = now + DumpIntervalMs;
            LogRaw(exeBase, players, "LEGACY", now - baselineStartedAt, snapshot);
        }

        if ((baselineFinishAt != 0 && now >= baselineFinishAt) ||
            (missingSessionSince != 0 && now - missingSessionSince >= 120000))
        {
            Log.Info("[ARENA-BASELINE] recording complete");
            baselineStartedAt = baselineFinishAt = missingSessionSince = 0;
            lastBaseline = null;
            nextBaselineDumpAt = 0;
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

    /// <summary>Bounded dumps of the objects involved in departure and reload. Pointers are read, never written.</summary>
    public static void LogRaw(nint exeBase, List<Player> players, string path, long elapsed, string summary)
    {
        if (!enabled)
            return;

        var dump = new StringBuilder();
        dump.Append($"[ARENA-MEMORY] path={path} +{elapsed} ms tick={Environment.TickCount64} utc={DateTime.UtcNow:O} exe=0x{exeBase:X} {summary}");
        AppendObject(dump, exeBase, "session", Offsets.Executable.SessionManager, 0x750, PlayersBegin, PlayersEnd, PlayerEntrySize);
        AppendObject(dump, exeBase, "gameLobby", Offsets.Executable.GameLobby, 0x100,
            Offsets.GameLobby.Members, Offsets.GameLobby.Members + 8, Offsets.GameLobby.MemberSize);
        AppendObject(dump, exeBase, "party", 0x3C21F48, 0x100);
        AppendObject(dump, exeBase, "world", Offsets.Executable.WorldChrManSlot, 0x100);
        AppendObject(dump, exeBase, "eventFlagManager", Offsets.Executable.EventFlagManager, 0x80);

        foreach (Player player in players.Take(MaxSessionPlayers))
        {
            dump.Append($"\n  player[{player.Slot}] pos={player.Position} hp={player.HealthPoints}/{player.MaxHealthPoints}");
            AppendRange(dump, $"player[{player.Slot}].character", player.Address, 0x200);
            string playerData = ReadSection(() =>
            {
                nint data = PlayerRepository.GetGameData(exeBase, player);
                AppendRange(dump, $"player[{player.Slot}].gameData", data, 0x8A0);
                return "";
            });
            if (playerData.Length > 0)
                dump.Append($"\n  player[{player.Slot}].gameData {playerData}");
        }

        Log.Info(dump.ToString());
    }

    static void AppendObject(StringBuilder dump, nint exeBase, string name, int slot, int size,
        int beginOffset = 0, int endOffset = 0, int entrySize = 0)
    {
        try
        {
            nint address = GameMemory.Read<nint>(exeBase + slot);
            AppendRange(dump, name, address, size);
            if (address == 0 || entrySize == 0)
                return;

            nint begin = GameMemory.Read<nint>(address + beginOffset);
            nint end = GameMemory.Read<nint>(address + endOffset);
            long length = end - begin;
            if (length == 0)
                return;
            if (begin == 0 || length < 0 || length > MaxSessionPlayers * entrySize || length % entrySize != 0)
            {
                dump.Append($"\n  {name}.members invalid vector begin=0x{begin:X} end=0x{end:X}");
                return;
            }
            AppendRange(dump, $"{name}.members", begin, (int)length);
        }
        catch (InvalidOperationException error)
        {
            dump.Append($"\n  {name} unavailable: {error.Message}");
        }
    }

    static void AppendRange(StringBuilder dump, string name, nint address, int length)
    {
        Span<byte> bytes = stackalloc byte[length];
        if (address == 0 || !GameMemory.TryReadBytes(address, bytes))
        {
            dump.Append($"\n  {name} at 0x{address:X} unavailable");
            return;
        }

        for (int offset = 0; offset < bytes.Length; offset += 32)
        {
            ReadOnlySpan<byte> line = bytes.Slice(offset, Math.Min(32, bytes.Length - offset));
            dump.Append($"\n  {name} 0x{address:X}+0x{offset:X4} {Convert.ToHexString(line)}");
        }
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
        string mapReentry = protocol switch
        {
            MapReentryReadyProtocol => "ready",
            MapReentryProtocol => "loading",
            _ => "inactive",
        };
        string counter = ReadSection(() => GameMemory.Read<uint>(session + MapReentryCounter).ToString(), "?");
        return $"role={role} protocol={protocol} mapReentry={mapReentry} reentryCounter={counter} migration=0x{migration:X2} host={host} peers={peers}";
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
