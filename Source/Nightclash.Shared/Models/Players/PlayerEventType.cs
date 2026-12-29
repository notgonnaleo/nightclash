using System.Text.Json.Serialization;

namespace Nightclash.Shared.Models;

/// <summary>
/// What a player did outside a match. Our API stores the number (smallint) and sends the text: never renumber, the database keeps the numbers.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<PlayerEventType>))]
public enum PlayerEventType : short
{
    /// <summary>Made a custom match room (public or private).</summary>
    [JsonStringEnumMemberName("room_created")] RoomCreated = 1,
    /// <summary>Entered someone else's room.</summary>
    [JsonStringEnumMemberName("room_joined")] RoomJoined = 2,
    /// <summary>Left a room (the owner leaving closes it).</summary>
    [JsonStringEnumMemberName("room_left")] RoomLeft = 3,
    /// <summary>Invited a friend to the room, or opened Steam's invite window for it.</summary>
    [JsonStringEnumMemberName("invite_sent")] InviteSent = 4,
    /// <summary>Accepted a Steam invite to a room.</summary>
    [JsonStringEnumMemberName("invite_accepted")] InviteAccepted = 5,
    /// <summary>Started searching in the queue.</summary>
    [JsonStringEnumMemberName("queue_started")] QueueStarted = 6,
    /// <summary>Stopped searching without a match.</summary>
    [JsonStringEnumMemberName("queue_stopped")] QueueStopped = 7,
    /// <summary>The queue found a match.</summary>
    [JsonStringEnumMemberName("queue_matched")] QueueMatched = 8,
    /// <summary>Put on a saved loadout at the Roundtable.</summary>
    [JsonStringEnumMemberName("loadout_loaded")] LoadoutLoaded = 9,
}
