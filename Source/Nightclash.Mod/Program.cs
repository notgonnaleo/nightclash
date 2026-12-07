using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Nightclash.Mod.Globals;
using Nightclash.Mod.Systems;

namespace Nightclash.Mod;
public static class Program
{
    public static string CurrentVersion = "1.3.3.0"; // Configure the game version

    [UnmanagedCallersOnly(EntryPoint = "nightclash_init", CallConvs = [typeof(CallConvCdecl)])]
    public static byte Init()
    {
        try
        {
            // Init main game thread
            var mainGameThread = new Thread(MainGameThread) 
            { 
                IsBackground = true, 
                Name = "nightclash-logger" 
            };
            
            mainGameThread.Start();
            return 1;
        }
        catch
        {
            return 0;
        }
    }

    static void MainGameThread()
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

        string? executablePath = Environment.ProcessPath;
        string? modVersion = executablePath is null ? null : System.Diagnostics.FileVersionInfo.GetVersionInfo(executablePath).FileVersion;
        if (modVersion != CurrentVersion)
        {
            Log.Error($"Saved loadouts require game version {CurrentVersion}; found {modVersion ?? "unknown"}.");
            return;
        }
        // Init Game Globals
        GameGlobals.BaseAddress = System.Diagnostics.Process.GetCurrentProcess().MainModule?.BaseAddress ?? 0;
        
        if (GameGlobals.BaseAddress == 0)
        {
            Log.Error("Could not find the game executable.");
            return;
        }

        GameThread.Init();
        
        // Proves in nightclash-*.log that startup got past the runtime calls above: without this line the
        // process was still paused on the debugger's attach break, or the mod thread died before the loop.
        Log.Info($"Saved loadouts: watching for the Roundtable (game {modVersion}).");


        var loadoutSystem = new LoadoutSystem();

        string? lastError = null;

        // Game Loop
        while (true)
        {
            try
            {
                // Update current globals based on the current game state
                GameGlobals.Update(); 

                // Process game systems
                loadoutSystem.Update();

                // If we need to wait for something we can just use async instead of initiating a new thread

                // Error handling
                lastError = null;
            }
            catch (Exception error)
            {
                string message = error.ToString();
                if (message != lastError) Log.Error($"Saved loadouts: {message}");
                lastError = message;
            }
            Thread.Sleep(100); // Investigate if this makes sense as the game runs at 60fps
        }
    }
}
