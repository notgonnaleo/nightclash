namespace Nightclash.Shared.Models;

/// <summary>
/// Answer to a log upload: the code the player copies to Discord, which finds the upload.
/// </summary>
public sealed record LogUploadResponse
{
    public required Guid Code { get; init; }
}
