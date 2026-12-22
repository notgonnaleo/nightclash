using System.Numerics;
using System.Security.Cryptography;
using SoulsFormats;

namespace Nightclash.Tools.GameData;

internal static class RoundtableArmoryPatch
{
    const string MapPath = "map/mapstudio/m10_00_00_00.msb.dcx";
    const string OriginalSha256 = "5B2241E8A9AA918A13BD08236A1FEFBB00985C8B13BDB308BFA0F45AC1CD99A9";

    public static void Apply(string unpackedDir, string outputDir)
    {
        byte[] original = File.ReadAllBytes(Path.Combine(unpackedDir, MapPath));
        if (Convert.ToHexString(SHA256.HashData(original)) != OriginalSha256)
            throw new InvalidDataException($"{MapPath}: expected the original game 1.03.3 map");

        MSB_NR map = MSB_NR.Read(original);
        var interaction = map.Parts.Enemies.Single(part => part.TalkID == 607001000);
        var equipment = map.Parts.Assets.Single(part => part.Name == "AEG589_150_3000");
        var guide = map.Regions.GetEntries().Single(region => region.Common_EntityID == 10002045);
        var table = map.Parts.Assets.Single(part => part.Name == "AEG574_567_2500");

        // Anchor the guide on the floor east of the table and preserve its offset from the prompt and equipment.
        Vector3 offset = new Vector3(1.441f, 10.664f, 68.720f) - guide.Position;
        interaction.Position += offset;
        equipment.Position += offset;
        equipment.Rotation += new Vector3(0f, 270f, 0f);
        guide.Position += offset;
        equipment.DisplayData = table.DisplayData;
        // A player standing on the rack should use the Roundtable's collision context.
        // This is to avoid fucking up the lighting when player stands on sack close to armory
        equipment.PartName3 = table.PartName3;
        equipment.PartName5 = table.PartName5;

        string output = Path.Combine(outputDir, MapPath);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        map.Write(output);
        Console.WriteLine($"{MapPath}: moved Sparring Equipment beside the Roundtable");
    }
}
