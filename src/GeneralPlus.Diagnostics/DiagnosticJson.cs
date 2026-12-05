// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace GeneralPlus.Diagnostics;

/// <summary>
/// Reads and writes diagnostic JSON through source-generated metadata only:
/// every type is declared on a context such as <see cref="DiagnosticJsonContext"/>,
/// so anonymous and reflection-serialized objects cannot be written.
/// </summary>
public static class DiagnosticJson
{
    /// <summary>Serializes <paramref name="value"/> with its source-generated metadata.</summary>
    public static string Serialize<T>(T value, JsonTypeInfo<T> type)
    {
        return JsonSerializer.Serialize(value, type);
    }

    /// <summary>Deserializes a <typeparamref name="T"/> with its source-generated metadata.</summary>
    /// <exception cref="FormatException">The text is the JSON literal null.</exception>
    /// <exception cref="System.Text.Json.JsonException">The text is not valid JSON for <typeparamref name="T"/>.</exception>
    public static T Deserialize<T>(string text, JsonTypeInfo<T> type)
    {
        return JsonSerializer.Deserialize(text, type) ?? throw new FormatException($"Expected {typeof(T).Name}, got null.");
    }
}
