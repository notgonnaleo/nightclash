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
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        var logPath = Path.Combine(desktop, "nightclash.log");

        int count = 0;
        while (true)
        {
            try
            {
                File.AppendAllText(logPath, $"Hello World {count}");
            }
            catch
            {
                // this write failed; skip it and keep the mod alive
            }

            count++;
            Thread.Sleep(5000);
        }
    }
}