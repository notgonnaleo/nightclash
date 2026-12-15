using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Models;

/// <summary>
/// The local player's ultimate art: the charge when it was read, and the charge a full gauge holds.
/// </summary>
public sealed class UltimateGauge
{
    readonly nint address;

    internal UltimateGauge(nint address, float charge, float needed)
    {
        this.address = address;
        Charge = charge;
        Needed = needed;
    }

    public float Charge { get; }
    public float Needed { get; }

    public void SetCharge(float charge) => GameMemory.Write(address + Offsets.CharacterGauges.UltimateCharge, charge);
}
