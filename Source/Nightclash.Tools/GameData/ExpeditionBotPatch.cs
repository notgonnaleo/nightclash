using System.Numerics;
using System.Security.Cryptography;
using SoulsFormats;
using static Nightclash.Shared.ModFlags.GameFlags.ExpeditionBots;

namespace Nightclash.Tools.GameData;

internal static class ExpeditionBotPatch
{
    // The small-base Nightfarer supplies placement defaults only. The five
    // expedition actors reference vanilla models, equipment, stats and AI.
    public static void Write(string unpacked, string output, byte[] routeMap)
    {
        byte[] source = File.ReadAllBytes(Path.Combine(unpacked, "map/mapstudio/m50_10_00_00.msb.dcx"));
        if (Convert.ToHexString(SHA256.HashData(source)) != "DE665F50D8AAB3AC8D68734A65BB5DDD4F802DC36D5313B029FD5B3FD226BDE6")
            throw new InvalidDataException("Unexpected small-base map version");
        MSB_NR camp = MSB_NR.Read(source);
        MSB_NR island = MSB_NR.Read(routeMap);
        var template = camp.Parts.Enemies.Single(e => e.NpcParamId == Npc(0));
        island.Models.Enemies.Add(camp.Models.Enemies.Single(m => m.Name == template.ModelName));
        for (int slot = 0; slot < Count; slot++)
        {
            var bot = (MSB_NR.Part.Enemy)template.DeepCopy();
            bot.InstanceID = 9800 + slot;
            bot.Name = $"{bot.ModelName}_{bot.InstanceID}";
            bot.EntityData.EntityID = (uint)Entity(slot);
            Array.Clear(bot.EntityData.EntityGroupIDs);
            bot.NpcParamId = Npc(slot);
            bot.NpcThinkParamId = Think(slot);
            bot.Position = new Vector3(512 + 4 * slot, 250, 1024);
            island.Parts.Enemies.Add(bot);
        }
        island.Write(output);
        MSB_NR check = MSB_NR.Read(output);
        for (int slot = 0; slot < Count; slot++)
            _ = check.Parts.Enemies.Single(e => e.EntityData.EntityID == Entity(slot) &&
                e.NpcParamId == Npc(slot) && e.NpcThinkParamId == Think(slot) && e.ModelName == template.ModelName);
        Console.WriteLine($"Limveld: {Count} dedicated expedition characters");
    }
}
