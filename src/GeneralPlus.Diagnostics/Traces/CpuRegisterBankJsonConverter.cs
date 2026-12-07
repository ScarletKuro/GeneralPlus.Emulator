// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json;
using System.Text.Json.Serialization;
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Diagnostics.Traces;

/// <summary>Serializes <see cref="CpuRegisterBank"/>, an inline array, as an array of its 4 words.</summary>
internal sealed class CpuRegisterBankJsonConverter : JsonConverter<CpuRegisterBank>
{
    public override CpuRegisterBank Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var bank = new CpuRegisterBank();
        RegisterWords.Read(ref reader, bank);
        return bank;
    }

    public override void Write(Utf8JsonWriter writer, CpuRegisterBank value, JsonSerializerOptions options)
    {
        RegisterWords.Write(writer, value);
    }
}
