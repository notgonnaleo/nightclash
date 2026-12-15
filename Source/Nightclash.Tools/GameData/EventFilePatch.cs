using System.Security.Cryptography;
using SoulsFormats;

namespace Nightclash.Tools.GameData;

/// <summary>
/// This class is responsible for modifying all the .emevd.dcx type files from the unpacked game files.
/// </summary>
public sealed class EventFilePatch
{
    public required string FileName { get; init; }
    public required string OriginalSha256 { get; init; }
    public List<EMEVD.Event> NewEvents { get; init; } = [];
    public Dictionary<long, List<EMEVD.Instruction>> NewBodies { get; init; } = [];

    /// <summary>
    /// Events that run another body only when the expedition was started from one card; on any other card they stay vanilla.
    /// </summary>
    public Dictionary<long, CardBody> CardBodies { get; init; } = [];

    public void Apply(string inputDir, string outputDir)
    {
        string input = Path.Combine(inputDir, FileName);
        if (!File.Exists(input))
            throw new FileNotFoundException($"original event file not found: {input}");
        byte[] original = File.ReadAllBytes(input);

        string hash = Convert.ToHexString(SHA256.HashData(original));
        if (!hash.Equals(OriginalSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{FileName}: hash {hash} is not the pinned game 1.03.3 file");

        EMEVD emevd = EMEVD.Read(original);

        foreach ((long id, List<EMEVD.Instruction> body) in NewBodies)
        {
            EMEVD.Event target = emevd.Events.Find(e => e.ID == id) 
                ?? throw new InvalidDataException($"{FileName}: event {id} to replace does not exist");
            target.Instructions = body;
            target.Parameters.Clear();
        }

        foreach ((long id, CardBody cardBody) in CardBodies)
        {
            EMEVD.Event target = emevd.Events.Find(e => e.ID == id)
                ?? throw new InvalidDataException($"{FileName}: event {id} to change does not exist");
            cardBody.Apply(target, FileName);
        }

        if (NewEvents.Count > 0)
        {
            // Limveld's global layer ships with a completely empty event file.
            if (emevd.Events.Count == 0)
                emevd.Events.Add(Instructions.NewEvent(0));
            EMEVD.Event start = emevd.Events.Find(e => e.ID == 0)
                ?? throw new InvalidDataException($"{FileName}: has no event 0 to start our events");
            foreach (EMEVD.Event ours in NewEvents)
            {
                if (emevd.Events.Exists(e => e.ID == ours.ID))
                    throw new InvalidDataException($"{FileName}: event id {ours.ID} already exists");
                emevd.Events.Add(ours);
                start.Instructions.Add(Instructions.InitializeEvent(ours.ID));
            }
        }

        Directory.CreateDirectory(outputDir);
        emevd.Write(Path.Combine(outputDir, FileName));
        Console.WriteLine($"{FileName}: +{NewEvents.Count} events, {NewBodies.Count} replaced, {CardBodies.Count} changed on one card");
    }
}
