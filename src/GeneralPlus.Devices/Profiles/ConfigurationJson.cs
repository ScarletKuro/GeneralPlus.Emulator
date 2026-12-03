// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace GeneralPlus.Devices;

/// <summary>
/// Strict JSON for user-editable configuration: bounded size and depth, no
/// duplicate or unknown properties.
/// </summary>
/// <remarks>
/// Callers pass source-generated type information (see
/// <see cref="DeviceProfileJsonContext"/>), which carries the naming and
/// unknown-member rules and survives trimming in the browser frontend.
/// </remarks>
public static class ConfigurationJson
{
    private const int MaximumLength = 262144;

    public static T Read<T>(string path, JsonTypeInfo<T> type)
    {
        if (new FileInfo(path).Length > MaximumLength)
        {
            throw new InvalidDataException("Configuration files may not exceed 256 KiB.");
        }
        return Parse(File.ReadAllText(path), type);
    }

    public static T Parse<T>(string text, JsonTypeInfo<T> type)
    {
        if (text.Length > MaximumLength)
        {
            throw new InvalidDataException("Configuration files may not exceed 256 KiB.");
        }
        using JsonDocument document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 32 });
        CheckProperties(document.RootElement);
        return JsonSerializer.Deserialize(text, type) ?? throw new InvalidDataException("The configuration is empty.");
    }

    private static void CheckProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!names.Add(property.Name))
                {
                    throw new InvalidDataException($"Duplicate JSON property '{property.Name}'.");
                }
                CheckProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in element.EnumerateArray())
            {
                CheckProperties(item);
            }
        }
    }
}
