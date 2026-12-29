namespace Nightclash.Shared.Models;

/// <summary>
/// Something the sending game's own player did (a character_events row). Only the fields of its type are set.
/// </summary>
public sealed class PlayerEvent
{
    public required PlayerEventType Type { get; init; }
    /// <summary>The save slot (0 to 9) of the character the player had loaded.</summary>
    public required int SaveSlot { get; init; }
    /// <summary>That character's name.</summary>
    public required string CharacterName { get; init; }
    /// <summary>queue_started, queue_matched: the queue's mode.</summary>
    public MatchMode? Mode { get; init; }
    /// <summary>queue_started, queue_matched: players per team (1 solo, 2 duo, 3 trio).</summary>
    public int? TeamSize { get; init; }
    /// <summary>queue_started: how many players searched together (the party).</summary>
    public int? PartySize { get; init; }
    /// <summary>room_created: anyone can find the room in the list.</summary>
    public bool? Public { get; init; }
    /// <summary>queue_stopped, queue_matched: seconds since the search started.</summary>
    public int? WaitSeconds { get; init; }
    /// <summary>loadout_loaded: the loadout slot (1 to 10).</summary>
    public int? Slot { get; init; }
    public required DateTimeOffset OccurredAt { get; init; }
}
