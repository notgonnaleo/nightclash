using System.Runtime.InteropServices;

namespace Nightclash.Lab;

/// <summary>
/// Two named objects in a running game stop the next game from starting (.claude/orchestrator/MULTI-INSTANCE.md §12 and §15):
///   - SekiroMutex: the game's own "only one copy" lock; a second game that finds it exits;
///   - Local\DEARXAN_SCHEDULED_AFTER_ARXAN: made by me3's host (crate dearxan); it holds a pointer into the FIRST game's memory and
///     the next game's me3 uses it: an access violation in ntdll at startup (2026-12-07).
/// CloseBlockers closes, from outside, the game's handles to them. That removes the names; the running game keeps working (dearxan
/// keeps its mapped view).
/// </summary>
public static class GameHandles
{
    const int SystemExtendedHandleInformation = 0x40;
    const int ObjectNameInformation = 1;
    const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);
    const int ProcessDupHandle = 0x40;
    const int DuplicateCloseSource = 1;
    const int DuplicateSameAccess = 2;
    const int EntrySize = 40; // SYSTEM_HANDLE_TABLE_ENTRY_INFO_EX on x64

    readonly record struct Entry(long Handle, int Type);

    /// <summary>Closes, inside process pid, its handles to the mutex SekiroMutex and to sections named DEARXAN_*. Returns the names closed.</summary>
    public static List<string> CloseBlockers(int pid)
    {
        var closed = new List<string>();
        nint process = OpenProcess(ProcessDupHandle, false, pid);
        if (process == 0)
            throw new InvalidOperationException($"cannot open the game process, Windows error {Marshal.GetLastWin32Error()}");
        try
        {
            int mutexType = TypeOf(CreateMutexW(0, false, null));
            int sectionType = TypeOf(CreateFileMappingW(-1, 0, 4 /* PAGE_READWRITE */, 0, 4096, null));
            foreach (Entry entry in Handles(pid))
            {
                bool isMutex = entry.Type == mutexType;
                bool isSection = entry.Type == sectionType;
                if (!isMutex && !isSection)
                    continue; // only these two types: asking the name of some others (pipes) can hang

                if (!DuplicateHandle(process, (nint)entry.Handle, GetCurrentProcess(), out nint copy, 0, false, DuplicateSameAccess))
                    continue;
                string? name = Name(copy);
                CloseHandle(copy);
                if (name is null)
                    continue;

                string last = name[(name.LastIndexOf('\\') + 1)..];
                bool blocks = (isMutex && last.Equals("SekiroMutex", StringComparison.OrdinalIgnoreCase))
                    || (isSection && last.StartsWith("DEARXAN_", StringComparison.Ordinal));
                if (blocks && DuplicateHandle(process, (nint)entry.Handle, 0, out _, 0, false, DuplicateCloseSource))
                    closed.Add(name);
            }
        }
        finally
        {
            CloseHandle(process);
        }
        return closed;
    }

    // Every handle that process pid holds: its value and its object type number.
    static List<Entry> Handles(long pid)
    {
        int length = 1 << 22;
        while (true)
        {
            nint buffer = Marshal.AllocHGlobal(length);
            try
            {
                int status = NtQuerySystemInformation(SystemExtendedHandleInformation, buffer, length, out int needed);
                if (status == StatusInfoLengthMismatch)
                {
                    length = Math.Max(length * 2, needed + 65536);
                    if (length > 1 << 30)
                        return [];
                    continue;
                }
                if (status < 0)
                    return [];
                long count = Math.Min(Marshal.ReadInt64(buffer), (length - 16) / EntrySize);
                var list = new List<Entry>();
                for (long index = 0; index < count; index++)
                {
                    nint entry = buffer + 16 + (nint)(index * EntrySize);
                    if (Marshal.ReadInt64(entry, 8) != pid)
                        continue;
                    list.Add(new Entry(Marshal.ReadInt64(entry, 16), Marshal.ReadInt16(entry, 30) & 0xFFFF));
                }
                return list;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    // The type number of a probe object made here (a mutex, a section): the numbers differ between Windows builds.
    static int TypeOf(nint probe)
    {
        int type = Handles(Environment.ProcessId).FirstOrDefault(entry => entry.Handle == probe, new Entry(0, -1)).Type;
        CloseHandle(probe);
        return type;
    }

    static string? Name(nint handle)
    {
        nint buffer = Marshal.AllocHGlobal(2048);
        try
        {
            if (NtQueryObject(handle, ObjectNameInformation, buffer, 2048, out _) < 0)
                return null;
            int bytes = Marshal.ReadInt16(buffer) & 0xFFFF; // UNICODE_STRING: Length, MaximumLength, (pad), Buffer
            nint text = Marshal.ReadIntPtr(buffer, 8);
            return bytes == 0 || text == 0 ? null : Marshal.PtrToStringUni(text, bytes / 2);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int cls, nint buffer, int length, out int needed);
    [DllImport("ntdll.dll")] static extern int NtQueryObject(nint handle, int cls, nint buffer, int length, out int needed);
    [DllImport("kernel32.dll", SetLastError = true)] static extern nint OpenProcess(int access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DuplicateHandle(nint sourceProcess, nint source, nint targetProcess, out nint target, int access, bool inherit, int options);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll")] static extern nint GetCurrentProcess();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint CreateMutexW(nint attributes, bool owner, string? name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern nint CreateFileMappingW(nint file, nint attributes, int protect, int high, int low, string? name);
}
