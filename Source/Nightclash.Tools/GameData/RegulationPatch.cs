using System.Security.Cryptography;
using SoulsFormats;

namespace Nightclash.Tools.GameData;

/// <summary>
/// Reads and edits regulation.bin, the encrypted archive that holds every param (game rules as tables).
/// 1. Only Smithbox's SoulsFormats makes a regulation.bin the game loads. 
/// 2. Witchy encrypts it with the Elden Ring key. 
/// </summary>
public sealed class RegulationPatch
{
    public const string FileName = "regulation.bin";

    // regulation.bin of game 1.03.3.
    const string OriginalSha256 = "876A3CA279A4561D0C69F81FE5E510C75C59AB9A8A201694F8CF4A42C91E0268";

    /// <summary>
    /// Param file name (e.g. "NightBossMenuParam") -> the edit to make in it.
    /// </summary>
    public required Dictionary<string, Action<ParamTable>> Params { get; init; }

    /// <summary>
    /// Writes every patch into one regulation.bin. Patches that edit the same param change it one after the other.
    /// </summary>
    public static void ApplyAll(string unpackedDir, string targetPath, params RegulationPatch[] patches)
    {
        byte[] original = ReadOriginal(unpackedDir);
        BND4 regulation = SFUtil.DecryptNightreignRegulation(original);

        var changed = new Dictionary<string, byte[]>();
        foreach (RegulationPatch patch in patches)
        {
            foreach ((string paramName, Action<ParamTable> edit) in patch.Params)
            {
                BinderFile file = FindParam(regulation, paramName);
                var table = new ParamTable(paramName, file.Bytes.ToArray());
                edit(table);
                file.Bytes = table.Bytes;
                changed[paramName] = table.Bytes;
            }
        }

        byte[] output = SFUtil.EncryptNightreignRegulation(regulation, new byte[16]);
        CheckOutput(original, output, changed);

        Directory.CreateDirectory(targetPath);
        File.WriteAllBytes(Path.Combine(targetPath, FileName), output);
        Console.WriteLine($"{FileName}: {string.Join(", ", changed.Keys)} changed");
    }

    /// <summary>
    /// One param of the original regulation.bin, read only (for the param command).
    /// </summary>
    public static ParamTable ReadParam(string unpackedDir, string paramName)
    {
        BND4 regulation = SFUtil.DecryptNightreignRegulation(ReadOriginal(unpackedDir));
        return new ParamTable(paramName, FindParam(regulation, paramName).Bytes.ToArray());
    }

    static byte[] ReadOriginal(string unpackedDir)
    {
        string path = Path.Combine(unpackedDir, FileName);
        if (!File.Exists(path))
            throw new FileNotFoundException($"original {FileName} not found: {path}");

        byte[] bytes = File.ReadAllBytes(path);
        string hash = Convert.ToHexString(SHA256.HashData(bytes));
        if (!hash.Equals(OriginalSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{FileName}: hash {hash} is not the pinned game 1.03.3 file");
        return bytes;
    }

    static BinderFile FindParam(BND4 regulation, string paramName) =>
        regulation.Files.SingleOrDefault(f => f.Name.EndsWith($"\\{paramName}.param", StringComparison.OrdinalIgnoreCase))
        ?? throw new InvalidDataException($"{paramName}.param is not in {FileName}");

    /// <summary>
    /// Reads the new file back and compares it with the original: the params we edited must hold our bytes,
    /// every other file must be untouched. A broken regulation.bin closes the game with no message, so we check here.
    /// </summary>
    static void CheckOutput(byte[] original, byte[] output, Dictionary<string, byte[]> changed)
    {
        BND4 written = SFUtil.DecryptNightreignRegulation(output);
        BND4 vanilla = SFUtil.DecryptNightreignRegulation(original);
        if (written.Files.Count != vanilla.Files.Count)
            throw new InvalidDataException($"{FileName} check: file count changed");

        for (int index = 0; index < written.Files.Count; index++)
        {
            BinderFile file = written.Files[index];
            BinderFile vanillaFile = vanilla.Files[index];
            if (file.Name != vanillaFile.Name || file.ID != vanillaFile.ID)
                throw new InvalidDataException($"{FileName} check: entry {index} name or id changed");

            string paramName = Path.GetFileNameWithoutExtension(file.Name.Replace('\\', '/'));
            ReadOnlySpan<byte> expected = changed.TryGetValue(paramName, out byte[]? ours) ? ours : vanillaFile.Bytes.Span;
            if (!file.Bytes.Span.SequenceEqual(expected))
                throw new InvalidDataException($"{FileName} check: {paramName} differs from what we wrote");
        }
    }
}
