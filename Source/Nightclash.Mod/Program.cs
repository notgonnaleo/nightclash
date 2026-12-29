using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Nightclash.Mod.Threads;

namespace Nightclash.Mod;
public static class Program
{
    [UnmanagedCallersOnly(EntryPoint = "nightclash_init", CallConvs = [typeof(CallConvCdecl)])]
    public static byte Init()
    {
        try
        {
            var modThread = new Thread(ModThread.Run)
            {
                IsBackground = true,
                Name = "nightclash-main"
            };

            modThread.Start();
            return 1;
        }
        catch
        {
            return 0;
        }
    }
}
