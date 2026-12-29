using System.Security.Cryptography;
using SoulsFormats;

namespace Nightclash.Tools.GameData;

/// <summary>
/// This class is responsible for modifying all the text type files from the unpacked game files.
/// </summary>
public sealed class TextFilePatch
{
    const string BundleName = "menu_dlc01.msgbnd.dcx";

    // The English bundle of game 1.03.3: the version check for all languages (they change together in a game patch).
    const string EnglishBundleSha256 = "E33F1C338878DA423D95CF54589072D99425F2A92C10603E5C93BDA9323184DB";

    // The text file inside the bundle, without folder and extension (e.g. "EventTextForTalk_dlc01").
    public required string FmgName { get; init; }
    public required Dictionary<int, string> Entries { get; init; }

    public void Apply(string unpackedDir, string targetPath) => ApplyAll(unpackedDir, targetPath, this);

    internal static void ApplyAll(string unpackedDir, string targetPath, params TextFilePatch[] patches)
    {
        string msgDir = Path.Combine(unpackedDir, "msg");

        string english = Path.Combine(msgDir, "engus", BundleName);
        if (!File.Exists(english))
            throw new FileNotFoundException($"original text bundle not found: {english}");
        string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(english)));
        if (!hash.Equals(EnglishBundleSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"msg/engus/{BundleName}: hash {hash} is not the pinned game 1.03.3 file");

        string[] languages = Directory.GetDirectories(msgDir)
            .Where(dir => File.Exists(Path.Combine(dir, BundleName)))
            .ToArray();

        Parallel.ForEach(languages, languageDir =>
        {
            string language = Path.GetFileName(languageDir);
            string outputDir = Path.Combine(targetPath, "msg", language);
            string output = Path.Combine(outputDir, BundleName);

            BND4 bundle = BND4.Read(File.Exists(output) ? output : Path.Combine(languageDir, BundleName));

            // Each language has its own bundle. Apply its patches in order before writing it once.
            foreach (TextFilePatch patch in patches)
            {
                BinderFile file = bundle.Files.FirstOrDefault(f => f.Name.EndsWith($"\\{patch.FmgName}.fmg"))
                    ?? throw new InvalidDataException($"{language}: {patch.FmgName}.fmg is not in {BundleName}");
                FMG fmg = FMG.Read(file.Bytes);

                foreach ((int id, string text) in patch.Entries)
                {
                    if (fmg.Entries.Exists(e => e.ID == id))
                        throw new InvalidDataException($"{language}: {patch.FmgName} already has text id {id}");
                    fmg.Entries.Add(new FMG.Entry(fmg, id, text));
                }

                file.Bytes = fmg.Write();
            }

            Directory.CreateDirectory(outputDir);
            bundle.Write(output);
        });

        foreach (TextFilePatch patch in patches)
            Console.WriteLine($"{patch.FmgName}: +{patch.Entries.Count} texts in {languages.Length} languages");
    }
}
