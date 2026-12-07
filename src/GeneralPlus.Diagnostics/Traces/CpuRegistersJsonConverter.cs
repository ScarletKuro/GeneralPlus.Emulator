// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json;
using System.Text.Json.Serialization;
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Diagnostics.Traces;

/// <summary>Serializes <see cref="CpuRegisters"/>, an inline array, as an array of its 16 words.</summary>
internal sealed class CpuRegistersJsonConverter : JsonConverter<CpuRegisters>
{
    public override CpuRegisters Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var registers = new CpuRegisters();
        RegisterWords.Read(ref reader, registers);
        return registers;
    }

    public override void Write(Utf8JsonWriter writer, CpuRegisters value, JsonSerializerOptions options)
    {
        RegisterWords.Write(writer, value);
    }
}
