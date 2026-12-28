using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Nightclash.Shared.UI;
using Nightclash.Shared.UI.Models;

namespace Nightclash.Gfx.Files;

/// <summary>
/// Writes a UI file as we keep it in git: always in the same order, without what has its usual value, and a piece on one line when it fits. So
/// a change in the editor changes only the lines of what changed.
/// </summary>
public static class UiFileText
{
    private static readonly JsonSerializerOptions PlainLetters = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// The file's text.
    /// </summary>
    public static string GetText(UiFile file)
    {
        JsonNode json = JsonSerializer.SerializeToNode(file, UiJson.Default.UiFile)!;
        RemoveUsualValues(json);
        return GetText(json, 0) + "\n";
    }

    /// <summary>
    /// Leaves out empty lists and an opacity of 1, which are what the reader fills in by itself.
    /// </summary>
    private static void RemoveUsualValues(JsonNode? node)
    {
        if (node is JsonArray list)
        {
            foreach (JsonNode? entry in list)
            {
                RemoveUsualValues(entry);
            }
        }
        if (node is not JsonObject fields)
        {
            return;
        }
        foreach ((string name, JsonNode? value) in fields.ToList())
        {
            bool isEmptyList = value is JsonArray { Count: 0 } && name != "pieces";
            bool isFullOpacity = name == "opacity" && value is JsonValue opacity && opacity.GetValue<double>() == 1;
            if (isEmptyList || isFullOpacity)
            {
                fields.Remove(name);
            }
            else
            {
                RemoveUsualValues(value);
            }
        }
    }

    private static string GetText(JsonNode? node, int indent)
    {
        const int LongestLine = 190;
        const int Step = 2;

        string line = GetLine(node);
        if (!NeedsLines(node) && indent + line.Length <= LongestLine)
        {
            return line;
        }

        string inside = new(' ', indent + Step);
        if (node is JsonObject fields)
        {
            IEnumerable<string> lines = fields.Select(field => $"{inside}\"{field.Key}\": {GetText(field.Value, indent + Step)}");
            return $"{{\n{string.Join(",\n", lines)}\n{new string(' ', indent)}}}";
        }
        if (node is JsonArray list)
        {
            IEnumerable<string> lines = list.Select(entry => inside + GetText(entry, indent + Step));
            return $"[\n{string.Join(",\n", lines)}\n{new string(' ', indent)}]";
        }
        return line;
    }

    /// <summary>
    /// A file, a group, a piece that moves, and a list of pieces or changes have a line for each thing in them.
    /// </summary>
    private static bool NeedsLines(JsonNode? node)
    {
        if (node is JsonObject fields)
        {
            return fields.ContainsKey("kind") || fields.ContainsKey("pieces") || (fields.ContainsKey("type") && fields.ContainsKey("animate"));
        }
        return node is JsonArray { Count: > 0 } list && list[0] is JsonObject first
            && (first.ContainsKey("type") || (first.ContainsKey("piece") && list.Count > 1));
    }

    private static string GetLine(JsonNode? node)
    {
        if (node is JsonObject fields)
        {
            return $"{{ {string.Join(", ", fields.Select(field => $"\"{field.Key}\": {GetLine(field.Value)}"))} }}";
        }
        if (node is JsonArray list)
        {
            return list.Count == 0 ? "[]" : $"[ {string.Join(", ", list.Select(GetLine))} ]";
        }
        return node?.ToJsonString(PlainLetters) ?? "null";
    }
}
