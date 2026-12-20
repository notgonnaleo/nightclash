using System.Text.Json.Serialization;

namespace Nightclash.Shared.Models;

/// <summary>
/// What a player's game is doing at a heartbeat (CLOUD.md §9), as our API stores it (smallint) and sends it (the text; the Rust
/// mod sends the same texts). Never renumber: the database keeps the numbers.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<PresenceState>))]
public enum PresenceState : short
{
    /// <summary>The main menu, the Roundtable or a normal expedition: none of ours.</summary>
    [JsonStringEnumMemberName("menu")] Menu = 1,
    /// <summary>In a matchmaking queue.</summary>
    [JsonStringEnumMemberName("searching")] Searching = 2,
    /// <summary>A match found or played (from the queue, a room, or our card).</summary>
    [JsonStringEnumMemberName("in_match")] InMatch = 3,
    /// <summary>A match against bots, offline. Not sent by the C# mod yet.</summary>
    [JsonStringEnumMemberName("bots")] Bots = 4,
    /// <summary>In a custom match room, waiting for its match.</summary>
    [JsonStringEnumMemberName("in_room")] InRoom = 5,
}
