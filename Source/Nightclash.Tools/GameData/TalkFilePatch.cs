using System.Security.Cryptography;
using SoulsFormats;

namespace Nightclash.Tools.GameData;

/// <summary>
/// Changes one talk script (.esd) inside a map's talk bundle (script/talk/&lt;map&gt;.talkesdbnd.dcx): the script is turned into
/// text by esdtool, changed by our code (Patch), compiled back and put into the bundle. Every other script stays as it was.
/// </summary>
public sealed class TalkFilePatch
{
    // The bundle, relative to the unpacked game, e.g. "script/talk/m10_00_00_00.talkesdbnd.dcx".
    public required string BundlePath { get; init; }

    // SHA-256 of the game's original bundle (game 1.03.3). Another hash means the game changed: check the script again.
    public required string OriginalSha256 { get; init; }

    // The script to change, e.g. "t607001000" (file t607001000.esd in the bundle).
    public required string ScriptName { get; init; }

    // Our change: gets the decompiled script text, returns the new text.
    public required Func<string, string> Patch { get; init; }

    public void Apply(string unpackedDir, string targetPath, EsdTool esdTool)
    {
        string input = Path.Combine(unpackedDir, BundlePath);
        if (!File.Exists(input))
            throw new FileNotFoundException($"original talk bundle not found: {input}");

        byte[] original = File.ReadAllBytes(input);
        string hash = Convert.ToHexString(SHA256.HashData(original));
        if (!hash.Equals(OriginalSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{BundlePath}: hash {hash} is not the pinned game 1.03.3 file");

        string output = Path.Combine(targetPath, BundlePath);
        BND4 bundle = File.Exists(output) ? BND4.Read(output) : BND4.Read(original);
        BinderFile script = bundle.Files.FirstOrDefault(f => f.Name.EndsWith($"\\{ScriptName}.esd"))
            ?? throw new InvalidDataException($"{BundlePath}: has no {ScriptName}.esd");

        // esdtool works on loose files: every script of the bundle goes into a scratch folder (it reads the others when compiling).
        string work = Path.Combine(Path.GetTempPath(), "nightclash-talk-" + Guid.NewGuid().ToString("N"));
        string looseDir = Path.Combine(work, "loose");
        Directory.CreateDirectory(looseDir);
        try
        {
            foreach (BinderFile file in bundle.Files)
                File.WriteAllBytes(Path.Combine(looseDir, Path.GetFileName(file.Name.Replace('\\', '/'))), file.Bytes.ToArray());

            string originalText = Path.Combine(work, "original.py");
            string patchedText = Path.Combine(work, "patched.py");
            string compiled = Path.Combine(work, $"{ScriptName}.esd");

            esdTool.Decompile(Path.Combine(looseDir, $"{ScriptName}.esd"), originalText);
            File.WriteAllText(patchedText, Patch(File.ReadAllText(originalText)));
            esdTool.Compile(looseDir, ScriptName, patchedText, compiled);

            script.Bytes = File.ReadAllBytes(compiled);
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        // Same compression as read (DCX_KRAK); each script keeps its own compression inside the bundle.
        bundle.Write(output);
        Console.WriteLine($"{BundlePath}: {ScriptName} patched, {bundle.Files.Count - 1} other scripts unchanged");
    }
}
