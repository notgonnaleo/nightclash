using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Nightclash.GameApi.Game;

internal static unsafe partial class BreakpointExceptionHandler
{
    internal static nint Install(nint instruction, delegate* unmanaged[Stdcall]<nint, int> callback)
    {
        // Windows calls vectored handlers even for exceptions raised by managed code. Reject unrelated
        // exceptions before crossing into NativeAOT, which fail-fasts on reverse P/Invoke in cooperative mode.
        Span<byte> code =
        [
            0x48, 0x8B, 0x01,                                     // mov rax, [rcx] (ExceptionRecord)
            0x81, 0x38, 0x04, 0x00, 0x00, 0x80,                   // cmp dword ptr [rax], EXCEPTION_SINGLE_STEP
            0x75, 0x23,                                           // jne continueSearch
            0x48, 0x8B, 0x41, 0x08,                               // mov rax, [rcx+8] (ContextRecord)
            0x48, 0xBA, 0, 0, 0, 0, 0, 0, 0, 0,                  // mov rdx, instruction
            0x48, 0x39, 0x90, 0xF8, 0x00, 0x00, 0x00,             // cmp [rax+0xF8], rdx (RIP)
            0x75, 0x0C,                                           // jne continueSearch
            0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,                  // mov rax, callback
            0xFF, 0xE0,                                           // jmp rax
            0x31, 0xC0,                                           // continueSearch: xor eax, eax
            0xC3,                                                 // ret
        ];
        BinaryPrimitives.WriteInt64LittleEndian(code[17..], instruction);
        BinaryPrimitives.WriteInt64LittleEndian(code[36..], (nint)callback);

        nuint size = (nuint)code.Length;
        nint thunk = VirtualAlloc(0, size, 0x3000 /* MEM_COMMIT | MEM_RESERVE */, 0x04 /* PAGE_READWRITE */);
        if (thunk == 0)
            throw new InvalidOperationException("Cannot allocate breakpoint filter", new Win32Exception(Marshal.GetLastPInvokeError()));

        code.CopyTo(new Span<byte>((void*)thunk, code.Length));
        if (VirtualProtect(thunk, size, 0x20 /* PAGE_EXECUTE_READ */, out _) != 0 &&
            FlushInstructionCache(-1, thunk, size) != 0)
        {
            nint handler = AddVectoredExceptionHandler(1, thunk);
            if (handler != 0)
                return handler; // The registered filter lives for the process lifetime.
        }

        int error = Marshal.GetLastPInvokeError();
        VirtualFree(thunk, 0, 0x8000 /* MEM_RELEASE */);
        throw new InvalidOperationException("Cannot install breakpoint filter", new Win32Exception(error));
    }

    [LibraryImport("kernel32", SetLastError = true)]
    private static partial nint VirtualAlloc(nint address, nuint size, uint allocationType, uint protection);

    [LibraryImport("kernel32", SetLastError = true)]
    private static partial int VirtualProtect(nint address, nuint size, uint protection, out uint oldProtection);

    [LibraryImport("kernel32", SetLastError = true)]
    private static partial int FlushInstructionCache(nint process, nint address, nuint size);

    [LibraryImport("kernel32")]
    private static partial int VirtualFree(nint address, nuint size, uint freeType);

    [LibraryImport("kernel32", SetLastError = true)]
    private static partial nint AddVectoredExceptionHandler(uint first, nint handler);
}
