using System.Diagnostics;

namespace Nightclash.Tools.GameData;

/// <summary>
/// Runs esdtool (ESDLang 0.5.1), the community tool that turns a talk script (.esd) into readable text and back.
/// SoulsFormats can read .esd files, but writing new menus into one means writing its bytecode by hand: esdtool compiles them.
/// </summary>
public sealed class EsdTool
{
    public const string DefaultPath = @"Z:\Tools\ESDLang-0.5.1\esdtool-v0.5.1\esdtool.exe";

    readonly string exe;
    readonly string unpackedDir;

    public EsdTool(string exe, string unpackedDir)
    {
        if (!File.Exists(exe))
            throw new FileNotFoundException($"esdtool not found: {exe} (ESDLang 0.5.1; pass --esdtool <path>)");
        this.exe = exe;
        this.unpackedDir = unpackedDir;
    }

    // .esd -> text (the script's state machines written as Python-like code; esdtool reads it, nothing runs it as Python).
    public void Decompile(string esdFile, string textOut) =>
        Run("-i", esdFile, "-writepy", textOut);

    // text -> .esd. `esdDir` holds every script of the bundle, loose: esdtool reads the others while compiling `scriptName`.
    public void Compile(string esdDir, string scriptName, string textIn, string esdOut) =>
        Run("-esddir", esdDir, "-f", scriptName, "-i", textIn, "-writeloose", esdOut);

    void Run(params string[] args)
    {
        // -nr: Nightreign. -noannotate: no comments that would need the game's params and menus.
        var start = new ProcessStartInfo(exe)
        {
            WorkingDirectory = Path.GetDirectoryName(exe)!, // it finds its dist/ folder (instruction lists) from here
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (string arg in new[] { "-nr", "-noannotate", "-basedir", unpackedDir }.Concat(args))
            start.ArgumentList.Add(arg);

        // esdtool targets .NET 6, but I'm always using the latest .NET version so gotta enable it to work with the LTS.
        start.Environment["DOTNET_ROLL_FORWARD"] = "LatestMajor";

        using Process process = Process.Start(start) ?? throw new InvalidOperationException($"could not start {exe}");
        Task<string> error = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        string log = output + error.Result;

        // It sometimes reports a failure in its output with exit code 0.
        bool failed = process.ExitCode != 0
            || log.Contains("ERROR") || log.Contains("Error processing") || log.Contains("Exception") || log.Contains("Error:");
        if (failed)
            throw new InvalidOperationException($"esdtool failed (exit {process.ExitCode}):\n{log}");
    }
}
