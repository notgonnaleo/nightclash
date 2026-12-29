using System.Text.Json;
using System.Text.Json.Serialization;
using Nightclash.Shared.UI.Models;

namespace Nightclash.Shared.UI;

/// <summary>
/// Reads and writes the JSON files of UI/. A word the format does not have is an error, so a typo cannot go by unseen.
/// In the models, a property with a value of its own is `set` and not `init`: the reader would lose the value of an `init` one that is not in
/// the file.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowOutOfOrderMetadataProperties = true,
    UseStringEnumConverter = true,
    WriteIndented = true)]
[JsonSerializable(typeof(UiFile))]
public partial class UiJson : JsonSerializerContext
{
    /// <summary>
    /// The file in `json`. Throws when it is not one of ours.
    /// </summary>
    public static UiFile GetFile(Stream json)
    {
        return JsonSerializer.Deserialize(json, Default.UiFile) ?? throw new JsonException("the file is empty");
    }
}
