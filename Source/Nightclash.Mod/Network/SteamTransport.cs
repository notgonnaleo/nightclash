using System.Runtime.InteropServices;

namespace Nightclash.Mod.Network;

/// <summary>
/// IMatchTransport over ISteamNetworkingMessages of the steam_api64.dll the game already loaded (NETWORKING.md §3 T1).
/// Steam finds the other player by Steam id (relays included), so no address or port is needed.
///
/// Rules: never initialise, pump or shut Steam down (the game does); never close a session with a user (that would cut Seamless
/// Co-op's traffic with the same player); one private channel; polling only, no callbacks. Steam only accepts messages from a
/// player we have sent to ourselves, which is why MessageBus says hello to every player every few seconds.
///
/// Layouts (Steamworks SDK steamnetworkingtypes.h / steam_api_flat.h): SteamNetworkingIdentity = 136 bytes (the Steam id at +8,
/// filled by SetSteamID64); SteamNetworkingMessage_t: data pointer +0, size +8 (i32), sender identity +16, so the sender's
/// Steam id is at +24.
/// </summary>
public static unsafe partial class SteamTransport
{
    [LibraryImport("steam_api64")]
    private static partial nint SteamAPI_SteamNetworkingMessages_SteamAPI_v002();

    [LibraryImport("steam_api64")]
    private static partial int SteamAPI_ISteamNetworkingMessages_SendMessageToUser(nint self, void* identity, void* data, uint size, int flags, int channel);

    [LibraryImport("steam_api64")]
    private static partial int SteamAPI_ISteamNetworkingMessages_ReceiveMessagesOnChannel(nint self, int channel, nint* messages, int max);

    [LibraryImport("steam_api64")]
    private static partial void SteamAPI_SteamNetworkingIdentity_SetSteamID64(void* identity, ulong steamId);

    [LibraryImport("steam_api64")]
    private static partial void SteamAPI_SteamNetworkingMessage_t_Release(nint message);

    /// <summary>Our private channel number ("NR").</summary>
    public const int Channel = 0x4E52;

    /// <summary>k_nSteamNetworkingSend_Reliable (8) | AutoRestartBrokenSession (32): a broken session restarts on the next send.</summary>
    const int SendReliable = 8 | 32;
    const int ResultOk = 1;
    const int IdentitySize = 136;
    const int Batch = 16;

    /// <summary>A message bigger than this is not ours: it is dropped before any copy.</summary>
    public const int MaxMessageSize = 1024;

    /// <summary>
    /// The Steam carrier, or null when Steam's networking interface is not there (the log says why).
    /// </summary>
    public static IMatchTransport? Open(ulong localSteamId)
    {
        try
        {
            nint messages = SteamAPI_SteamNetworkingMessages_SteamAPI_v002();
            if (messages == 0)
            {
                Log.Error("[NET] Steam networking messages unavailable (the accessor returned null)");
                return null;
            }
            return new Carrier(messages, localSteamId);
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            Log.Error($"[NET] Steam networking messages unavailable: {error.Message}");
            return null;
        }
    }

    sealed class Carrier(nint messages, ulong localSteamId) : IMatchTransport
    {
        public ulong LocalSteamId => localSteamId;

        /// <summary>Messages thrown away because they were empty or too big.</summary>
        public int Dropped { get; private set; }

        public bool Send(ulong recipientSteamId, ReadOnlySpan<byte> data, out string error)
        {
            byte* identity = stackalloc byte[IdentitySize];
            new Span<byte>(identity, IdentitySize).Clear();
            SteamAPI_SteamNetworkingIdentity_SetSteamID64(identity, recipientSteamId);

            int result;
            fixed (byte* bytes = data)
                result = SteamAPI_ISteamNetworkingMessages_SendMessageToUser(messages, identity, bytes, (uint)data.Length, SendReliable, Channel);

            error = result == ResultOk ? "" : $"EResult {result}";
            return result == ResultOk;
        }

        public void Receive(List<(ulong From, byte[] Data)> received)
        {
            nint* batch = stackalloc nint[Batch];
            while (true)
            {
                int count = SteamAPI_ISteamNetworkingMessages_ReceiveMessagesOnChannel(messages, Channel, batch, Batch);
                if (count <= 0)
                    return;

                for (int index = 0; index < Math.Min(count, Batch); index++)
                {
                    nint message = batch[index];
                    if (message == 0)
                        continue;

                    // Copy the bytes out, then give the message back to Steam.
                    byte* data = *(byte**)message;
                    int size = *(int*)(message + 8);
                    ulong from = *(ulong*)(message + 24);
                    if (data != null && size is > 0 and <= MaxMessageSize)
                        received.Add((from, new ReadOnlySpan<byte>(data, size).ToArray()));
                    else
                        Dropped++;
                    SteamAPI_SteamNetworkingMessage_t_Release(message);
                }
                if (count < Batch)
                    return;
            }
        }
    }
}
