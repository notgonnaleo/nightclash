namespace Nightclash.GameApi.Models;

/// <summary>
/// Kill runes the game is about to give the local player (RuneCreditRepository asks the Mod whether to pay them). A struct: it is
/// made on the game thread at every credit, so nothing is allocated.
/// </summary>
public readonly struct RuneCredit
{
    /// <summary>
    /// How the game came to give them.
    /// </summary>
    public required RuneCreditType Type { get; init; }

    /// <summary>
    /// How many runes, always more than 0 (a credit of 0 is not asked about).
    /// </summary>
    public required float Amount { get; init; }

    /// <summary>
    /// The character handle of who landed the killing blow, as this game saw it; null when this game did not see it (the blow
    /// was another game's, or damage with no attacker: bleed, poison, fire over time, some projectiles and skills). Always null
    /// for EnemyFarAway.
    /// </summary>
    public required ulong? KillingBlowBy { get; init; }

    /// <summary>
    /// The handle of whoever hit the dying enemy last, as this game recorded it; 0 or ulong.MaxValue = nobody recorded. Only read
    /// for EnemyNearby when KillingBlowBy is null; ulong.MaxValue otherwise.
    /// </summary>
    public required ulong LastAttacker { get; init; }
}
