// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Compilation.Wasm;
using Xunit;

namespace GeneralPlus.Compilation.Tests;

public sealed class WasmModuleBuilderTests
{
    [Fact]
    public void BuildsAModuleUsingTheHostMemory()
    {
        // (func (export "f") (param i32 i32) (result i32)
        //   *p = *p + n; return *p) with env.memory imported, as run in a browser runtime.
        var module = new WasmModuleBuilder();
        int type = module.AddType([WasmValueType.I32, WasmValueType.I32], [WasmValueType.I32]);
        module.AddFunction(type, "f")
            .LocalGet(0).LocalGet(0).I32Load().LocalGet(1).Op(WasmOp.I32Add).I32Store()
            .LocalGet(0).I32Load();

        byte[] expected =
        [
            0x00, 0x61, 0x73, 0x6d, 0x01, 0x00, 0x00, 0x00,
            0x01, 0x07, 0x01, 0x60, 0x02, 0x7f, 0x7f, 0x01, 0x7f,
            0x02, 0x0f, 0x01, 0x03, 0x65, 0x6e, 0x76, 0x06, 0x6d, 0x65, 0x6d, 0x6f, 0x72, 0x79, 0x02, 0x00, 0x01,
            0x03, 0x02, 0x01, 0x00,
            0x07, 0x05, 0x01, 0x01, 0x66, 0x00, 0x00,
            0x0a, 0x16, 0x01, 0x14, 0x00,
            0x20, 0x00, 0x20, 0x00, 0x28, 0x02, 0x00, 0x20, 0x01, 0x6a, 0x36, 0x02, 0x00,
            0x20, 0x00, 0x28, 0x02, 0x00, 0x0b,
        ];
        Assert.Equal(expected, module.ToArray());
    }

    [Fact]
    public void ReusesIdenticalTypesAndGroupsLocals()
    {
        var module = new WasmModuleBuilder();
        int first = module.AddType([WasmValueType.I32], []);
        int second = module.AddType([WasmValueType.I32], []);
        WasmCode code = module.AddFunction(first, "g");
        int a = code.AddLocal(WasmValueType.I32);
        int b = code.AddLocal(WasmValueType.I32);
        int c = code.AddLocal(WasmValueType.I64);
        code.LocalGet(a).LocalSet(b).I64Const(0).LocalSet(c);

        byte[] bytes = module.ToArray();

        Assert.Equal(first, second);
        Assert.Equal((1, 2, 3), (a, b, c));
        // Body: size, two local runs (2 x i32, 1 x i64), then the instructions.
        byte[] body = [0x0e, 0x02, 0x02, 0x7f, 0x01, 0x7e, 0x20, 0x01, 0x21, 0x02, 0x42, 0x00, 0x21, 0x03, 0x0b];
        Assert.Equal(body, bytes[^body.Length..]);
    }

    [Theory]
    [InlineData(0UL, new byte[] { 0x00 })]
    [InlineData(127UL, new byte[] { 0x7f })]
    [InlineData(128UL, new byte[] { 0x80, 0x01 })]
    [InlineData(624485UL, new byte[] { 0xe5, 0x8e, 0x26 })]
    public void EncodesUnsignedLeb128(ulong value, byte[] expected)
    {
        var output = new List<byte>();
        WasmEncoding.WriteUnsigned(output, value);
        Assert.Equal(expected, output);
    }

    [Theory]
    [InlineData(0L, new byte[] { 0x00 })]
    [InlineData(63L, new byte[] { 0x3f })]
    [InlineData(64L, new byte[] { 0xc0, 0x00 })]
    [InlineData(-1L, new byte[] { 0x7f })]
    [InlineData(-64L, new byte[] { 0x40 })]
    [InlineData(-65L, new byte[] { 0xbf, 0x7f })]
    [InlineData(-123456L, new byte[] { 0xc0, 0xbb, 0x78 })]
    public void EncodesSignedLeb128(long value, byte[] expected)
    {
        var output = new List<byte>();
        WasmEncoding.WriteSigned(output, value);
        Assert.Equal(expected, output);
    }
}
