using System.Text.Json.Serialization;
using Nightclash.Shared.Models;

namespace Nightclash.Mod.Services;

/// <summary>
/// The JSON of what the mod sends to our API, without reflection (the mod is NativeAOT). A new model the mod sends or reads gets
/// one line here.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PresenceRequest))]
[JsonSerializable(typeof(PresenceResponse))]
[JsonSerializable(typeof(MatchRequest))]
[JsonSerializable(typeof(PlayerEventsRequest))]
[JsonSerializable(typeof(LoadoutsRequest))]
internal sealed partial class ApiJson : JsonSerializerContext;
