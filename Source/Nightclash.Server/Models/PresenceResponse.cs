namespace Nightclash.Server.Models;

/// <summary>Answer to a heartbeat: seconds until the next one.</summary>
public sealed record PresenceResponse(int NextS);
