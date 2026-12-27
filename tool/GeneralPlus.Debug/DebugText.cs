// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using System.Text;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Dma;
using GeneralPlus.Diagnostics;
using GeneralPlus.Diagnostics.Debugging;
using GeneralPlus.Diagnostics.Disassembly;
using GeneralPlus.Diagnostics.Traces;

namespace GeneralPlus.Debug;

/// <summary>
/// The debugger's output: compact text, one fact per line, with addresses in
/// hexadecimal, named by the session's labels, and the context a reader needs
/// at a stop (access, callers and the last instructions).
/// </summary>
internal sealed partial class DebugText(DebugLabels labels)
{
    public string Stop(DebugStop stop)
    {
        var text = new StringBuilder();
        string stepped = stop.Steps > 0 ? Invariant($" after {stop.Steps} steps") : "";
        text.Append(Invariant($"stop {stop.Reason}{stepped}, frame {stop.Frame}, pc {labels.Code(stop.ProgramCounter)}"));
        if (stop.Access is { } access)
        {
            text.Append('\n').Append(Access(access));
        }
        if (stop.Interrupt is { } interrupt)
        {
            text.Append("\nentered ").Append(interrupt);
        }
        text.Append('\n').Append(Calls(stop.CallStack));
        foreach (DisassembledInstruction instruction in stop.RecentInstructions)
        {
            text.Append("\n  ").Append(Instruction(instruction));
        }
        return text.ToString();
    }

    public string Played(DebugPlayed played)
    {
        return Invariant($"played {played.Frames} of {played.Total} frames\n{Stop(played.Stop)}");
    }

    public string Hits(DebugHits hits, int requested)
    {
        var text = new StringBuilder(Invariant($"hits {hits.Hits.Length} of {requested} ({hits.Reason}) in {hits.Steps} steps"));
        foreach (DebugHit hit in hits.Hits)
        {
            text.Append('\n').Append(Invariant($"frame {hit.Frame}  {Access(hit.Access)}  {Calls(hit.CallStack)}"));
        }
        return text.ToString();
    }

    /// <summary>Busiest code regions, instruction addresses and hardware registers, with shares and per-frame counts.</summary>
    public string Profile(DebugProfile profile)
    {
        double frames = Math.Max(profile.Frames, 1);
        double instructions = Math.Max(profile.Instructions, 1);
        var text = new StringBuilder(Invariant(
            $"profile {profile.Frames} frames, {profile.Instructions} instructions ({profile.Instructions / frames:F0} per frame, stepped without fast-forward)"));
        if (profile.Stop.Reason != "frames")
        {
            text.Append('\n').Append(Stop(profile.Stop));
        }
        text.Append("\nregions (64 words):");
        foreach (DebugCount region in profile.Regions)
        {
            text.Append(Invariant($"\n  {labels.Code(region.Address),-24} {100 * region.Count / instructions,5:F1}%"));
        }
        text.Append("\naddresses:");
        foreach (DebugCount address in profile.Addresses)
        {
            text.Append(Invariant($"\n  {labels.Code(address.Address),-24} {100 * address.Count / instructions,5:F1}%"));
        }
        text.Append("\nregisters (per frame):");
        foreach (DebugAccessCount register in profile.Registers)
        {
            text.Append(Invariant($"\n  {(register.Write ? "write" : "read "),-5} [{labels.Data(register.Address)}] {register.Count / frames:F0}"));
        }
        return text.ToString();
    }

    /// <summary>One line per instruction: address, words, text and its data accesses as R[addr]=value or W[addr]=value.</summary>
    public string Trace(DebugTrace trace)
    {
        var text = new StringBuilder(Invariant($"trace {trace.Steps.Length} instructions"));
        foreach (DebugTraceStep step in trace.Steps)
        {
            text.Append("\n  ").Append(Instruction(step.Instruction));
            foreach (HardwareEvent access in step.Accesses)
            {
                text.Append(Invariant($" {(access.Write ? 'W' : 'R')}[{labels.Data(access.Address)}]={Word(access.Value)}"));
            }
        }
        if (trace.Stop.Reason != "limit")
        {
            text.Append('\n').Append(Stop(trace.Stop));
        }
        return text.ToString();
    }

    public string State(IMachine machine, DebugSession debugger)
    {
        ref readonly CpuRegisters registers = ref machine.Cpu.State.Registers;
        var spi = machine as Gpl951xx;
        string mode = machine.Sleeping ? "sleeping" : machine.Waiting ? "waiting" : "running";
        return string.Join('\n',
            Invariant($"frame {machine.Frames}, instructions {machine.Instructions}, cycles {machine.Cycles}, pc {labels.Code(machine.Cpu.ProgramCounter)}, {mode}"),
            $"sp {Word(registers[0])} r1 {Word(registers[1])} r2 {Word(registers[2])} r3 {Word(registers[3])} r4 {Word(registers[4])} bp {Word(registers[5])} sr {Word(registers[6])}",
            Invariant($"irq {(machine.Cpu.State.EnableIrq != 0 ? "on" : "off")}, fiq {(machine.Cpu.State.EnableFiq != 0 ? "on" : "off")}{(spi is null ? "" : Invariant($", rtc {spi.Rtc.Ticks}, microphone {spi.MicrophoneSample}"))}"),
            $"buttons {string.Join(' ', machine.Buttons.Select(word => Word(word)))}{(spi is null ? "" : $", adc {string.Join(' ', spi.Adc.Select(word => Word(word)))}")}",
            Breakpoints(debugger.Breakpoints),
            Watchpoints(debugger.Watchpoints),
            Interrupts(debugger.Interrupts));
    }

    /// <summary>The state of the chip's storage and other devices behind its registers.</summary>
    public static string Devices(IMachine machine)
    {
        switch (machine)
        {
            case Gpl951xx chip:
                SpiFlashState flash = chip.Bus.Flash.CaptureState();
                return Invariant($"flash command {flash.Command:x2} position {flash.Position} address {Address(flash.Address)} status {flash.Status:x2} configuration {flash.Configuration:x2} write {(flash.WriteEnabled ? "enabled" : "disabled")}{(flash.Dirty ? " dirty" : "")}\n")
                    + Invariant($"rtc {chip.Rtc.Ticks}");
            case Gpl162xx chip:
                (byte command, int page, int column) = chip.NandPosition;
                string eeprom = chip.Eeprom is { } device
                    ? Invariant($"{device.Reads} bytes read, {device.Writes} written")
                    : "none";
                return Invariant($"nand command {command:x2} page {page} column {column}, {chip.NandReads} bytes read\n")
                    + Invariant($"eeprom {eeprom}\ndma {chip.DmaTransfers} transfers completed\n")
                    + $"not modelled {(chip.UnmodelledFeatures.Count == 0 ? "none used" : string.Join(", ", chip.UnmodelledFeatures))}";
            default:
                throw new NotSupportedException("This machine's devices cannot be shown.");
        }
    }

    /// <summary>Registers firmware read that only return a stored word.</summary>
    public string Coverage(RegisterCoverage coverage)
    {
        UnansweredRead[] unanswered = coverage.Unanswered();
        var text = new StringBuilder("unanswered reads");
        if (unanswered.Length == 0)
        {
            text.Append(" none");
        }
        foreach (UnansweredRead read in unanswered)
        {
            text.Append(Invariant($"\n  [{labels.Data(read.Address)}] {read.Reads} reads, first in frame {read.FirstFrame}"));
        }
        text.Append("\nread before written ").Append(AddressList(coverage.ReadBeforeWritten()));
        text.Append("\nread back only ").Append(AddressList(coverage.ReadBack()));
        return text.ToString();
    }

    private static string AddressList(uint[] addresses) => addresses.Length == 0 ? "none" : string.Join(' ', addresses.Select(Address));

    /// <summary>Words in rows of eight; with <paramref name="skipZeroRows"/>, all-zero rows are left out.</summary>
    public string Memory(uint address, ushort[] words, bool skipZeroRows = false)
    {
        var rows = new List<string>();
        for (int offset = 0; offset < words.Length; offset += 8)
        {
            ushort[] row = words.Skip(offset).Take(8).ToArray();
            if (skipZeroRows && row.All(word => word == 0))
            {
                continue;
            }
            rows.Add($"{Address(address + (uint)offset)}: {string.Join(' ', row.Select(word => Word(word)))}");
        }
        return rows.Count == 0 ? "all zero" : string.Join('\n', rows);
    }

    /// <summary>Instructions, with a "name:" line before each labelled address.</summary>
    public string Disassembly(DisassembledInstruction[] instructions)
    {
        var text = new StringBuilder();
        foreach (DisassembledInstruction instruction in instructions)
        {
            if (labels.At(instruction.Address) is string name)
            {
                text.Append(name).Append(":\n");
            }
            text.Append(Instruction(instruction)).Append('\n');
        }
        return text.ToString().TrimEnd('\n');
    }

    public string Calls(uint[] callStack)
    {
        return callStack.Length == 0 ? "calls none" : $"calls {string.Join(" < ", callStack.Select(labels.Code))}";
    }

    public string Bookmark(string name, SessionBookmark bookmark) =>
        Invariant($"{name}: frame {bookmark.Frame}, pc {labels.Code(bookmark.ProgramCounter)}");

    public string Breakpoints(IEnumerable<uint> breakpoints)
    {
        string list = string.Join(", ", breakpoints.Order().Select(labels.Code));
        return $"breakpoints {(list.Length == 0 ? "none" : list)}";
    }

    public string Watchpoints(IEnumerable<MemoryWatchpoint> watchpoints)
    {
        string list = string.Join(", ", watchpoints.Select(point =>
            Invariant($"[{labels.Data(point.Address)}]+{point.Length} {point.Access}{(point.Value is ushort value ? $" ={Word(value)}" : "")}")));
        return $"watchpoints {(list.Length == 0 ? "none" : list)}";
    }

    public static string Interrupts(IEnumerable<int> lines)
    {
        string list = string.Join(", ", lines.Order().Select(InterruptLine.Name));
        return $"interrupts {(list.Length == 0 ? "none" : list)}";
    }

    public static string Address(uint address)
    {
        return DebugLabels.Hex(address);
    }

    private string Access(HardwareEvent access)
    {
        string by = access.ProgramCounter is uint pc ? $" by {labels.Code(pc)}" : "";
        if (access.Dma is { } dma)
        {
            by = Dma(dma) + (by.Length == 0 ? ", paced by its device" : $", started{by}");
        }
        return $"{(access.Write ? "write" : "read")} [{labels.Data(access.Address)}] = {Word(access.Value)}{by}";
    }

    private string Dma(DmaAccess access)
    {
        string unit = access.Channel == DmaAccess.SpriteCopy ? "the sprite copy" : Invariant($"DMA channel {access.Channel}");
        return $" by {unit} {(access.Write ? "from" : "to")} [{labels.Data(access.OtherAddress)}]";
    }

    /// <summary>Address, words and text, with the label of a jump or call target: "019d68  4e09  jne 19d72  <move+0x1>".</summary>
    private string Instruction(DisassembledInstruction instruction)
    {
        string words = string.Join(' ', instruction.Words.Select(word => Word(word)));
        string target = instruction.Target is uint address && labels.CodeName(address) is string name ? $"  <{name}>" : "";
        return $"{Address(instruction.Address)}  {words,-15} {instruction.Text}{target}{DataComment(instruction)}";
    }

    /// <summary>The name of the memory an instruction uses; with a question mark, of a register whose address it holds as a number.</summary>
    private string DataComment(DisassembledInstruction instruction)
    {
        if (instruction.Memory is { } memory)
        {
            return labels.DataName(memory.Address) is string name ? $"  ; {name}" : "";
        }
        return instruction.Number is >= (ushort)RegisterMap.First and <= (ushort)RegisterMap.Last
            && labels.DataName(instruction.Number.Value) is string register ? $"  ; {register}?" : "";
    }

    private static string Word(uint value)
    {
        return value.ToString("x4", CultureInfo.InvariantCulture);
    }

    private static string Invariant(FormattableString text)
    {
        return text.ToString(CultureInfo.InvariantCulture);
    }
}
