namespace Nightclash.Mod.Network;

/// <summary>
/// What carries bytes from this game to the other players' games. The rest of the mod only knows this interface, so the
/// carrier can change without touching the features: today Steam's peer-to-peer messages (SteamTransport), later a Web API
/// in the middle (another class that implements the same three members).
/// </summary>
public interface IMatchTransport
{
    /// <summary>
    /// This game's Steam id (0 = not known yet).
    /// </summary>
    ulong LocalSteamId { get; }

    /// <summary>
    /// Sends one message to one player. Reliable: it arrives once and in order, or the send fails. False = not sent,
    /// with a short reason for the log.
    /// </summary>
    bool Send(ulong recipientSteamId, ReadOnlySpan<byte> data, out string error);

    /// <summary>
    /// Moves every message that arrived since the last call into `received`, as (sender Steam id, bytes).
    /// </summary>
    void Receive(List<(ulong From, byte[] Data)> received);
}
