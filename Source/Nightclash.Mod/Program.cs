using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Nightclash.Mod.Game;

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

        GameModule? game = null;
        try
        {
            game = GameModule.Find();
            Log.Info($"game exe: {game.Path}");
            Log.Info($"game exe version: {game.FileVersion ?? "unknown"}");
            Log.Info($"game exe in memory: base=0x{game.Base:X} size=0x{game.Size:X}");
        }
        catch (Exception e)
        {
            Log.Error($"could not read the game exe: {e.Message}");
        }

        // Our offsets only hold for one game build. On any other, never touch game memory.
        bool canReadGame = game is not null && game.FileVersion == Offsets.GameVersion;
        if (!canReadGame)
            Log.Error($"game version is not {Offsets.GameVersion}: the mod will not read game memory");

        nint lastWorldChrMan = -1; // -1 = "not read yet", so the first read is always logged
        int ticks = 0;
        while (true)
        {
            Thread.Sleep(500);
            ticks++;

            if (canReadGame)
            {
                nint worldChrMan = WorldChrMan.Address(game!);
                if (worldChrMan != lastWorldChrMan)
                {
                    Log.Info(worldChrMan == 0
                        ? "WorldChrMan: empty (title screen or loading)"
                        : $"WorldChrMan: 0x{worldChrMan:X}");
                    lastWorldChrMan = worldChrMan;
                }
            }

            if (ticks % 20 == 0) // every 10 s
                Log.Info($"still running ({ticks / 20})");
        }
    }
}