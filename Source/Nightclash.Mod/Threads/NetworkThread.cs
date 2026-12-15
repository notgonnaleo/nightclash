using Nightclash.Mod.Network;

namespace Nightclash.Mod.Threads;

/// <summary>
/// The network thread ("nightclash-net"): the only thread that talks to Steam's networking. Every PassMs it runs
/// MessageBus.Pump, which sends what the features published and sorts what arrived; the features only touch MessageBus's
/// mailboxes, so neither the mod thread nor the game waits for Steam.
/// </summary>
public static class NetworkThread
{
    const int PassMs = 50;

    static bool started;

    /// <summary>
    /// Mod thread, at startup: starts the network thread once.
    /// </summary>
    public static void Start()
    {
        if (started)
            return;
        started = true;
        new Thread(Run) { IsBackground = true, Name = "nightclash-net" }.Start();
    }

    static void Run()
    {
        Log.Info($"[NET] network thread started (a pass every {PassMs} ms)");
        string? lastError = null;
        while (true)
        {
            try
            {
                MessageBus.Pump();
            }
            catch (Exception e)
            {
                // The same error every pass would flood the log: only log when it changes.
                string message = e.ToString();
                if (message != lastError)
                    Log.Error($"[NET] {message}");
                lastError = message;
            }
            Thread.Sleep(PassMs);
        }
    }
}
