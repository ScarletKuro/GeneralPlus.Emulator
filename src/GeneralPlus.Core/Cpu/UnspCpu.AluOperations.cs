// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// ALU operation codes as types. Handlers generic over an operation are
/// compiled once per operation, so do_basic_alu_ops is inlined with a
/// constant code and its operation switch disappears from the hot path.
/// The semantics stay in do_basic_alu_ops.
/// </summary>
public sealed partial class UnspCpu
{
    private interface IAluOperation
    {
        static abstract ushort Code { get; }
    }

    private struct AddOperation : IAluOperation { public static ushort Code => 0x0; }
    private struct AddWithCarryOperation : IAluOperation { public static ushort Code => 0x1; }
    private struct SubtractOperation : IAluOperation { public static ushort Code => 0x2; }
    private struct SubtractWithCarryOperation : IAluOperation { public static ushort Code => 0x3; }
    private struct CompareOperation : IAluOperation { public static ushort Code => 0x4; }
    private struct NegateOperation : IAluOperation { public static ushort Code => 0x6; }
    private struct XorOperation : IAluOperation { public static ushort Code => 0x8; }
    private struct LoadOperation : IAluOperation { public static ushort Code => 0x9; }
    private struct OrOperation : IAluOperation { public static ushort Code => 0xa; }
    private struct AndOperation : IAluOperation { public static ushort Code => 0xb; }
    private struct TestOperation : IAluOperation { public static ushort Code => 0xc; }
    private struct StoreOperation : IAluOperation { public static ushort Code => 0xd; }
    // Codes 5 and 7 are undefined and have no effect.
    private struct UndefinedOperation : IAluOperation { public static ushort Code => 0x5; }
}
