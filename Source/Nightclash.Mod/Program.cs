using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Nightclash.Mod;

public static class Program
{
    [UnmanagedCallersOnly(EntryPoint = "nightclash_init", CallConvs = [typeof(CallConvCdecl)])]
    public static byte Init()
    {
        return 1;
    }
}