using System.Numerics;
using System.Security.Cryptography;
using Nightclash.Shared.ModFlags;
using SoulsFormats;

namespace Nightclash.Tools.GameData;

internal static class ArenaBotPatch
{
    const string MapPath = "map/mapstudio/m13_20_00_00.msb.dcx";

    public static void Apply(string unpackedDir, string outputDir)
    {
        byte[] original = File.ReadAllBytes(Path.Combine(unpackedDir, MapPath));
        if (Convert.ToHexString(SHA256.HashData(original)) != "E4FE7A1EAE1EC3B396A37F9A8246F5B3E73EB853F436CA3EED3B5F55D1B17EC2")
            throw new InvalidDataException($"{MapPath}: expected the original game 1.03.3 map");

        MSB_NR map = MSB_NR.Read(original);
        var enemies = map.Parts.Enemies;
        var champion = enemies.Single(e => e.EntityData.EntityID == GameFlags.Arena.BotEntity(0));
        // Additional placements reference the Tourney's own AI, character and native stats.
        for (int slot = 1; slot < GameFlags.Arena.BotSlots; slot++)
        {
            var part = (MSB_NR.Part.Enemy)champion.DeepCopy();
            part.Name = $"c0000_{9010 + slot}";
            part.InstanceID = 9010 + slot;
            part.EntityData.EntityID = (uint)GameFlags.Arena.BotEntity(slot);
            part.Position += new Vector3(slot * 2, 0, 0);
            enemies.Insert(enemies.IndexOf(champion) + slot, part);
        }

        string output = Path.Combine(outputDir, MapPath);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        map.Write(output);
        var check = MSB_NR.Read(output);
        for (int slot = 0; slot < GameFlags.Arena.BotSlots; slot++)
            _ = check.Parts.Enemies.Single(e => e.EntityData.EntityID == GameFlags.Arena.BotEntity(slot) && e.NpcParamId == 521050700);
        Console.WriteLine($"{MapPath}: {GameFlags.Arena.BotSlots} Arena bot placements");
    }
}
