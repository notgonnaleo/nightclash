using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Nightclash.Mod;

public static class Program
{
    [UnmanagedCallersOnly(EntryPoint = "nightclash_init", CallConvs = [typeof(CallConvCdecl)])]
    public static byte Init()
    {
        try
        {
            var logFileThread = new Thread(WriteLogFiles) 
            { 
                IsBackground = true, 
                Name = "nightclash-logger" 
            };
            
            logFileThread.Start();
            return 1;
        }
        catch
        {
            return 0;
        }
    }

    static void WriteLogFiles()
    {
        try
        {
            Log.Init(Native.DllDirectory());
        }
        catch (Exception e)
        {
            // Could not find our own folder: log to the Desktop instead, so the error is still visible.
            Log.Init(Environment.GetFolderPath(Environment.SpecialFolder.Desktop));
            Log.Error($"could not find the DLL folder, logging to the Desktop: {e.Message}");
        }   

        Log.Info("nightclash mod loaded");

        int count = 0;
        while (true)
        {
            Thread.Sleep(5000);
            count++;
            Log.Info($"still running ({count})");
        }
    }
}