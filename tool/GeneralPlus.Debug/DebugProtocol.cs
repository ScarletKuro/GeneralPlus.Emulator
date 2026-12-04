// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Diagnostics;

namespace GeneralPlus.Debug;

public sealed class DebugProtocol(PersistentSession session, HandheldControls controls)
{
    public const string Help =
        "state, step [N], run [N], frames [N], hits N [steps], memory ADDR [N], peripherals, disasm [ADDR] [N], backtrace\n"
        + "break ADDR, unbreak ADDR, watch ADDR [N] [r|w|rw], unwatch ADDR, clear, input ACTION [VALUE], capture PATH, save PATH, quit";

    public DebugSession Debugger { get; } = new(session.Machine, controls);

    /// <summary>Runs one command and returns its text result.</summary>
    public string Execute(DebugRequest request)
    {
        Gpl951xx machine = Debugger.Machine;
        uint Address() => checked((uint)AssertionEvaluator.ParseNumber(request.Address
            ?? throw new ArgumentException("This command needs an address; use 0x for hexadecimal.")));
        switch (request.Command)
        {
            case "help":
                return Help;
            case "state":
                return DebugText.State(machine, Debugger);
            case "step":
                return DebugText.Stop(Debugger.Run(request.Count, stopAtBreakpoints: false));
            case "run":
                return DebugText.Stop(Debugger.Run(request.Count));
            case "frames":
                return DebugText.Stop(Debugger.RunFrames(request.Count));
            case "hits":
                return DebugText.Hits(Debugger.CollectHits(request.Count, request.Limit), request.Count);
            case "memory":
                return DebugText.Memory(Address(), Debugger.ReadMemory(Address(), request.Count));
            case "peripherals":
                SpiFlashState flash = machine.Bus.Flash.CaptureState();
                return DebugText.Memory(0x7000, Debugger.ReadMemory(0x7000, 0x1000), skipZeroRows: true) + "\n"
                    + string.Create(CultureInfo.InvariantCulture,
                        $"flash command {flash.Command:x2} position {flash.Position} address {DebugText.Address(flash.Address)} status {flash.Status:x2} configuration {flash.Configuration:x2} write {(flash.WriteEnabled ? "enabled" : "disabled")}{(flash.Dirty ? " dirty" : "")}\n")
                    + string.Create(CultureInfo.InvariantCulture, $"rtc {machine.Rtc.Ticks}");
            case "disasm":
                return DebugText.Disassembly(Debugger.Disassemble(request.Address is null ? machine.Cpu.ProgramCounter : Address(), request.Count));
            case "backtrace":
                return DebugText.Calls(Debugger.CallStack());
            case "break":
                uint breakpoint = Address();
                if (breakpoint > MemoryBus.AddressMask)
                {
                    throw new ArgumentOutOfRangeException(nameof(request.Address), "Breakpoints must be within the 22-bit address space.");
                }
                Debugger.Breakpoints.Add(breakpoint);
                return DebugText.Breakpoints(Debugger.Breakpoints);
            case "unbreak":
                return Debugger.Breakpoints.Remove(Address()) ? DebugText.Breakpoints(Debugger.Breakpoints) : "no such breakpoint";
            case "watch":
                var point = new MemoryWatchpoint(Address(), checked((uint)request.Count), request.Access);
                point.Validate();
                Debugger.Watchpoints.Add(point);
                return DebugText.Watchpoints(Debugger.Watchpoints);
            case "unwatch":
                uint watched = Address();
                return Debugger.Watchpoints.RemoveAll(existing => existing.Address == watched) > 0
                    ? DebugText.Watchpoints(Debugger.Watchpoints)
                    : "no such watchpoint";
            case "clear":
                Debugger.Breakpoints.Clear();
                Debugger.Watchpoints.Clear();
                return "cleared";
            case "input":
                var command = new InputCommand(request.Action ?? throw new ArgumentException("input needs an action."), request.Value);
                Debugger.Inputs.Apply(command);
                return string.Create(CultureInfo.InvariantCulture, $"input {command.Action} {command.Value}");
            case "capture":
                machine.Render();
                string capture = NewPath(request.Path);
                PngWriter.Write(capture, machine.Pixels, machine.PixelWidth, machine.PixelHeight);
                return string.Create(CultureInfo.InvariantCulture, $"captured {machine.PixelWidth}x{machine.PixelHeight} {capture}");
            case "save":
                string save = NewPath(request.Path);
                using (var file = new FileStream(save, FileMode.CreateNew, FileAccess.Write))
                {
                    file.Write(session.CreateSaveContainer(0));
                }
                return "saved " + save;
            case "quit":
                return "bye";
            default:
                throw new ArgumentException($"Unknown command '{request.Command}'; try help.");
        }
    }

    public static DebugRequest Parse(string line)
    {
        string[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (fields.Length == 0)
        {
            throw new ArgumentException("Empty command.");
        }
        var request = new DebugRequest { Command = fields[0] };
        switch (request.Command)
        {
            case "step":
            case "run":
            case "frames":
                request.Count = fields.Length > 1 ? Integer(fields[1]) : 1;
                break;
            case "hits":
                request.Count = fields.Length > 1 ? Integer(fields[1]) : throw new ArgumentException("hits needs a count.");
                if (fields.Length > 2)
                {
                    request.Limit = long.Parse(fields[2], CultureInfo.InvariantCulture);
                }
                break;
            case "memory":
            case "disasm":
            case "break":
            case "unbreak":
            case "watch":
            case "unwatch":
                request.Address = fields.Length > 1 ? fields[1] : null;
                request.Count = fields.Length > 2 ? Integer(fields[2]) : request.Command == "disasm" ? 16 : 1;
                request.Access = fields.Length > 3 ? fields[3] : "w";
                break;
            case "input":
                request.Action = fields.Length > 1 ? fields[1] : null;
                request.Value = fields.Length > 2 ? Integer(fields[2]) : 1;
                break;
            case "save":
            case "capture":
                request.Path = fields.Length > 1 ? line.Trim()[fields[0].Length..].Trim().Trim('"') : null;
                break;
        }
        return request;
    }

    private static int Integer(string text)
    {
        return int.Parse(text, CultureInfo.InvariantCulture);
    }

    private static string NewPath(string? path)
    {
        string full = Path.GetFullPath(path ?? throw new ArgumentException("This command needs a path."));
        if (File.Exists(full))
        {
            throw new IOException("Output already exists: " + full);
        }
        return full;
    }
}
