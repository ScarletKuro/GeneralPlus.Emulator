// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json;

namespace GeneralPlus.Diagnostics.Traces;

/// <summary>Reads and writes a fixed-length register file as a JSON array of numbers.</summary>
internal static class RegisterWords
{
    public static void Read(ref Utf8JsonReader reader, scoped Span<uint> words)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException("Expected an array of register words.");
        }
        int count = 0;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (count == words.Length)
            {
                throw new JsonException($"Expected {words.Length} register words.");
            }
            words[count++] = reader.GetUInt32();
        }
        if (count != words.Length)
        {
            throw new JsonException($"Expected {words.Length} register words.");
        }
    }

    public static void Write(Utf8JsonWriter writer, ReadOnlySpan<uint> words)
    {
        writer.WriteStartArray();
        foreach (uint word in words)
        {
            writer.WriteNumberValue(word);
        }
        writer.WriteEndArray();
    }
}
