namespace Nightclash.Bot.Models;

/// <summary>
/// The "Discord" config section. User secrets locally, env vars on the server (Discord__GuildId,
/// Discord__Channels__Menu, ...). Discord:Token lives in the same section and is read by NetCord itself.
/// </summary>
public sealed class DiscordOptions
{
    public ulong GuildId { get; set; }

    /// <summary>Stat name (Online, Menu, Searching, InMatch, Bots, BrInMatch, ArenaInMatch, FfaInMatch) → id of the locked voice channel that shows it.</summary>
    public Dictionary<string, ulong> Channels { get; set; } = [];
}
