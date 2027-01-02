// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace GeneralPlus.Devices.Profiles;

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
    /// <summary>The longest configuration file, in bytes.</summary>
    public const int MaximumLength = 262144;

    /// <summary>What to say about a longer one.</summary>
    public const string TooLong = "Configuration files may not exceed 256 KiB.";

    /// <summary>Reads a configuration file of at most 256 KiB.</summary>
    /// <returns>The deserialized configuration.</returns>
    /// <exception cref="InvalidDataException">The file is too large, empty or contains duplicate properties.</exception>
    /// <exception cref="JsonException">The JSON is malformed, too deep or has unknown properties.</exception>
    public static string ReadText(string path)
    {
        if (new FileInfo(path).Length > MaximumLength)
        {
            throw new InvalidDataException(TooLong);
        }
        return File.ReadAllText(path);
    }

    /// <summary>Deserializes configuration text of at most 256 KiB and 32 nesting levels.</summary>
    /// <typeparam name="T">The configuration type.</typeparam>
    /// <param name="text">The JSON text.</param>
    /// <param name="type">Source-generated metadata for <typeparamref name="T"/>.</param>
    /// <returns>The deserialized configuration.</returns>
    /// <exception cref="InvalidDataException">The text is too large, empty or contains duplicate properties.</exception>
    /// <exception cref="JsonException">The JSON is malformed, too deep or has unknown properties.</exception>
    public static T Parse<T>(string text, JsonTypeInfo<T> type)
    {
        // Counted as UTF-8, in which the text is stored: one from another encoding can grow.
        if (Encoding.UTF8.GetByteCount(text) > MaximumLength)
        {
            throw new InvalidDataException(TooLong);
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
