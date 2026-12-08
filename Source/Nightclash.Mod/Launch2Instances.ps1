# Two games on this PC, both with the mod (Launch2Instances.bat runs this). Leo's PC only: it uses the instance folders
# Z:\nro-instances\i1 and i2 that nro made earlier (a copy of the game each, with an emulated Steam account: gbe_fork).
#
# What it does, the same way nro did it (crates\nro\src\emu.rs, session.rs):
#   1. Builds the DLL, then four-instances.ps1 -Prepare (closes Steam, game windowed 960x540, all LOW).
#   2. For each instance: points Steam's registry key ActiveProcess at that instance's emulated steamclient64.dll, starts
#      the game with me3, waits until the game has loaded that dll. Without this, Seamless Co-op looks for the real Steam,
#      which is closed, and the game crashes in nrsc.dll (0xc0000409, 2026-12-07).
#   3. Once our mod is up in that game, closes two named objects inside it that would kill the next game (below).
#   4. Puts the registry key back, waits for you to close both games, then four-instances.ps1 -Restore.
# Keep this window open while you play: its process id is the "Steam pid" the games were given.
#
# The two named objects (.claude/orchestrator/MULTI-INSTANCE.md §12 and §15; the Rust mod did this from inside, multi_instance.rs):
#   - Global\SekiroMutex: the game's own "only one copy" lock; a second game that finds it exits.
#   - Local\DEARXAN_SCHEDULED_AFTER_ARXAN: made by me3's host (crate dearxan); it holds a pointer into the FIRST game's memory and the
#     second game's me3 uses it: access violation in ntdll at startup (the crash seen 2026-12-07).
# Closing the first game's handles removes the names; the first game keeps working (dearxan keeps its mapped view).
$ErrorActionPreference = 'Stop'

$instances = 'Z:\nro-instances'
$steamKey = 'HKCU:\Software\Valve\Steam\ActiveProcess'
$repo = Resolve-Path "$PSScriptRoot\..\.."

if (Get-Process nightreign -ErrorAction SilentlyContinue) {
    throw 'A nightreign.exe is still running (it also locks the DLL, so the build would fail). Close every game first.'
}

# Closes, from outside, the handles another process holds to the two named objects above. C# 5 (Windows PowerShell's compiler).
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class GameHandles
{
    [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int cls, IntPtr buf, int len, out int ret);
    [DllImport("ntdll.dll")] static extern int NtQueryObject(IntPtr h, int cls, IntPtr buf, int len, out int ret);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DuplicateHandle(IntPtr srcProc, IntPtr src, IntPtr dstProc, out IntPtr dst, int access, bool inherit, int options);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateMutexW(IntPtr attr, bool owner, string name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateFileMappingW(IntPtr file, IntPtr attr, int protect, int high, int low, string name);

    const int SystemExtendedHandleInformation = 0x40;
    const int ObjectNameInformation = 1;
    const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);
    const int ProcessDupHandle = 0x40;
    const int DuplicateCloseSource = 1;
    const int DuplicateSameAccess = 2;
    const int EntrySize = 40; // SYSTEM_HANDLE_TABLE_ENTRY_INFO_EX on x64

    struct Entry { public long Handle; public int Type; }

    // Every handle that process pid holds: its value and its object type number.
    static List<Entry> Handles(long pid)
    {
        int len = 1 << 22;
        while (true)
        {
            IntPtr buf = Marshal.AllocHGlobal(len);
            try
            {
                int ret;
                int status = NtQuerySystemInformation(SystemExtendedHandleInformation, buf, len, out ret);
                if (status == StatusInfoLengthMismatch)
                {
                    len = Math.Max(len * 2, ret + 65536);
                    if (len > (1 << 30)) return new List<Entry>();
                    continue;
                }
                if (status < 0) return new List<Entry>();
                long count = Math.Min(Marshal.ReadInt64(buf), (len - 16) / EntrySize);
                List<Entry> list = new List<Entry>();
                for (long i = 0; i < count; i++)
                {
                    IntPtr e = new IntPtr(buf.ToInt64() + 16 + i * EntrySize);
                    if (Marshal.ReadInt64(e, 8) != pid) continue;
                    Entry x;
                    x.Handle = Marshal.ReadInt64(e, 16);
                    x.Type = Marshal.ReadInt16(e, 30) & 0xFFFF;
                    list.Add(x);
                }
                return list;
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
    }

    // The type number of a probe object made here (a mutex, a section): the numbers differ between Windows builds.
    static int TypeOf(IntPtr probe)
    {
        int type = -1;
        foreach (Entry e in Handles(System.Diagnostics.Process.GetCurrentProcess().Id))
            if (e.Handle == probe.ToInt64()) { type = e.Type; break; }
        CloseHandle(probe);
        return type;
    }

    static string Name(IntPtr h)
    {
        IntPtr buf = Marshal.AllocHGlobal(2048);
        try
        {
            int ret;
            if (NtQueryObject(h, ObjectNameInformation, buf, 2048, out ret) < 0) return null;
            int bytes = Marshal.ReadInt16(buf) & 0xFFFF;   // UNICODE_STRING: Length, MaximumLength, (pad), Buffer
            IntPtr text = Marshal.ReadIntPtr(buf, 8);
            if (bytes == 0 || text == IntPtr.Zero) return null;
            return Marshal.PtrToStringUni(text, bytes / 2);
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    // Closes, inside process pid, its handles to the mutex SekiroMutex and to sections named DEARXAN_*. Returns the names closed.
    public static string[] CloseBlockers(int pid)
    {
        List<string> closed = new List<string>();
        IntPtr proc = OpenProcess(ProcessDupHandle, false, pid);
        if (proc == IntPtr.Zero) throw new InvalidOperationException("cannot open the game process, error " + Marshal.GetLastWin32Error());
        try
        {
            int mutexType = TypeOf(CreateMutexW(IntPtr.Zero, false, null));
            int sectionType = TypeOf(CreateFileMappingW(new IntPtr(-1), IntPtr.Zero, 4 /* PAGE_READWRITE */, 0, 4096, null));
            foreach (Entry e in Handles(pid))
            {
                bool isMutex = e.Type == mutexType;
                bool isSection = e.Type == sectionType;
                if (!isMutex && !isSection) continue; // only these two types: asking the name of some others (pipes) can hang

                IntPtr copy;
                if (!DuplicateHandle(proc, new IntPtr(e.Handle), GetCurrentProcess(), out copy, 0, false, DuplicateSameAccess)) continue;
                string name = Name(copy);
                CloseHandle(copy);
                if (name == null) continue;

                string last = name.Substring(name.LastIndexOf('\\') + 1);
                bool blocks = (isMutex && string.Equals(last, "SekiroMutex", StringComparison.OrdinalIgnoreCase))
                    || (isSection && last.StartsWith("DEARXAN_", StringComparison.Ordinal));
                if (!blocks) continue;

                IntPtr unused;
                if (DuplicateHandle(proc, new IntPtr(e.Handle), IntPtr.Zero, out unused, 0, false, DuplicateCloseSource))
                    closed.Add(name);
            }
        }
        finally { CloseHandle(proc); }
        return closed.ToArray();
    }
}
'@

& powershell -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\PrepareLoadoutData.ps1"
if ($LASTEXITCODE -ne 0) { throw 'PrepareLoadoutData.ps1 failed' }
& dotnet publish "$PSScriptRoot\Nightclash.Mod.csproj" -c Release
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
& powershell -NoProfile -ExecutionPolicy Bypass -File "$repo\scripts\four-instances.ps1" -Prepare
if ($LASTEXITCODE -ne 0) { throw 'four-instances.ps1 -Prepare failed' }

# The values nro also saved and put back afterwards.
$saved = Get-ItemProperty $steamKey -Name pid, SteamClientDll64

try {
    foreach ($n in 1, 2) {
        $game = "$instances\i$n\game"
        $exe = "$game\nightreign.exe"
        $emulator = "$game\steamclient64.dll"
        $me3Profile = "$PSScriptRoot\Profiles\me3-loader.leo-i$n.toml"

        Set-ItemProperty $steamKey -Name SteamClientDll64 -Value $emulator
        Set-ItemProperty $steamKey -Name pid -Value $PID -Type DWord

        Write-Host "Starting instance $n..."
        $launchedAt = Get-Date
        Start-Process me3 -ArgumentList "launch -g nightreign -e `"$exe`" -p `"$me3Profile`" --skip-steam-init true --no-boot-boost true"

        # Wait until this game has loaded its emulated Steam (up to 60 s), so the next one can get the key.
        $deadline = (Get-Date).AddSeconds(60)
        $loaded = $false
        while (-not $loaded -and (Get-Date) -lt $deadline) {
            Start-Sleep -Milliseconds 500
            $proc = Get-Process nightreign -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
            try {
                $loaded = [bool]($proc.Modules | Where-Object { $_.FileName -eq $emulator })
            } catch {
                # the process can refuse to list its modules for a moment while it starts
            }
        }
        if (-not $loaded) { throw "instance $n did not load its emulated Steam within 60 s (did the game crash?)" }

        # Then wait for our mod to say "game found" in a log made by this launch: me3 attaching to two games at the same time
        # crashed the second one in ntdll (2026-12-07), so the next game only starts once this one is fully up (up to 90 s).
        $deadline = (Get-Date).AddSeconds(90)
        $modUp = $false
        while (-not $modUp -and (Get-Date) -lt $deadline) {
            Start-Sleep -Milliseconds 500
            $modUp = [bool](Get-ChildItem "$PSScriptRoot\bin\Release\net10.0\win-x64\publish\nightclash-*.log" -ErrorAction SilentlyContinue |
                Where-Object { $_.LastWriteTime -gt $launchedAt } |
                Select-String -Pattern 'game found' -SimpleMatch -List)
        }
        if (-not $modUp) { throw "instance $n started but the mod never logged 'game found' within 90 s" }

        # Close the two objects that would kill the next game; keep trying for 30 s until both kinds are gone.
        $gamePid = (Get-Process nightreign | Where-Object { $_.Path -eq $exe } | Select-Object -First 1).Id
        $mutexClosed = $false
        $sectionClosed = $false
        $deadline = (Get-Date).AddSeconds(30)
        while (-not ($mutexClosed -and $sectionClosed) -and (Get-Date) -lt $deadline) {
            foreach ($name in [GameHandles]::CloseBlockers($gamePid)) {
                Write-Host "  closed $name"
                if ($name -like '*SekiroMutex') { $mutexClosed = $true }
                if ($name -like '*DEARXAN_*') { $sectionClosed = $true }
            }
            if (-not ($mutexClosed -and $sectionClosed)) { Start-Sleep -Seconds 1 }
        }
        if (-not ($mutexClosed -and $sectionClosed)) {
            throw "instance ${n}: could not close the blockers (mutex closed: $mutexClosed, dearxan section closed: $sectionClosed)"
        }
        Write-Host "Instance $n is up."
    }
}
finally {
    Set-ItemProperty $steamKey -Name SteamClientDll64 -Value $saved.SteamClientDll64
    Set-ItemProperty $steamKey -Name pid -Value $saved.pid -Type DWord
    Write-Host 'Steam registry key put back.'
}

Write-Host ''
Write-Host 'Both games are up. When you are done, CLOSE BOTH GAMES, then press Enter here to put your graphics settings back.'
Read-Host | Out-Null
& powershell -NoProfile -ExecutionPolicy Bypass -File "$repo\scripts\four-instances.ps1" -Restore
