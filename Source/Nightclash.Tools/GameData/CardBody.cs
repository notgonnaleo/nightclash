using SoulsFormats;

namespace Nightclash.Tools.GameData;

/// <summary>
/// Another body for a vanilla event, run only when the expedition was started from one card, or when the mod says so. The event becomes:
/// "MatchFlag is ON or card is CardRow? go to our label" + the vanilla instructions + End + our label + Body. On any other card it runs its
/// own instructions as before, so a normal expedition is untouched.
/// </summary>
/// <param name="CardRow">The NightBossMenuParam row of the card (ExpeditionCards).</param>
/// <param name="MatchFlag">The flag the mod holds ON in a match that departed without a card.</param>
/// <param name="Body">What the event does on that card.</param>
/// <param name="EntityParameters">Body lines whose first argument (the entity id) comes from the event's own parameters:
/// (index in Body, source byte of the parameter: 0 = X0, 12 = X12, ...).</param>
public sealed record CardBody(int CardRow, uint MatchFlag, EMEVD.Instruction[] Body, (int Line, int SourceByte)[]? EntityParameters = null)
{
    const int LabelBank = 1014;
    const int HighestLabel = 20;

    public void Apply(EMEVD.Event target, string fileName)
    {
        // A label the vanilla instructions do not use.
        var used = target.Instructions.Where(i => i.Bank == LabelBank).Select(i => i.ID).ToHashSet();
        int label = Enumerable.Range(0, HighestLabel + 1).Reverse().FirstOrDefault(l => !used.Contains(l), -1);
        if (label < 0)
            throw new InvalidDataException($"{fileName}: event {target.ID} uses every label");

        int vanillaCount = target.Instructions.Count;
        var instructions = new List<EMEVD.Instruction>(vanillaCount + Body.Length + 4)
        {
            Instructions.GotoIfFlagOn((byte)label, MatchFlag),
            Instructions.GotoIfExpeditionCard((byte)label, CardRow),
        };
        int added = instructions.Count;
        instructions.AddRange(target.Instructions);
        instructions.Add(Instructions.End());
        instructions.Add(Instructions.Label(label));
        int bodyStart = instructions.Count;
        instructions.AddRange(Body);

        // The vanilla parameters point at instruction indices, which moved down by the lines we put first.
        foreach (EMEVD.Parameter parameter in target.Parameters)
            parameter.InstructionIndex += added;
        foreach ((int line, int sourceByte) in EntityParameters ?? [])
            target.Parameters.Add(new EMEVD.Parameter(bodyStart + line, 0, sourceByte, 4));

        target.Instructions = instructions;
    }
}
