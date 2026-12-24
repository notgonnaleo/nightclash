using Avalonia;
using System;
using Nightclash.Launcher.Repositories;
using Nightclash.Launcher.Services;

namespace Nightclash.Launcher;

class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            CrashRepository.AddCrash(LauncherUpdateService.GetInstalledVersion(), e.ExceptionObject.ToString() ?? "");

        if (!LauncherUpdateRepository.RunInstaller(args))
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .LogToTrace();
}
