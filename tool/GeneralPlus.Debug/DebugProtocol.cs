// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Diagnostics;

namespace GeneralPlus.Debug;

public sealed class DebugProtocol(PersistentSession session, HandheldControls controls)
{
    public DebugSession Debugger { get; } = new(session.Machine, controls);

    public object Execute(DebugRequest request)
    {
        Gpl951xx machine = Debugger.Machine;
        uint Address() => checked((uint)AssertionEvaluator.ParseNumber(request.Address
            ?? throw new ArgumentException("This command needs address; use 0x for hexadecimal.")));
        switch (request.Command)
        {
            case "help":
                return new { Commands = new[] { "state", "step", "run", "memory", "peripherals", "disasm", "break", "unbreak", "watch", "unwatch", "clear", "input", "capture", "save", "quit" } };
            case "state":
                return new { machine.Frames, machine.Cycles, machine.Instructions, machine.Sleeping, machine.Waiting,
                    ProgramCounter = machine.Cpu.ProgramCounter, Cpu = machine.Cpu.State, RtcTicks = machine.Rtc.Ticks,
                    machine.Buttons, machine.Adc, machine.MicrophoneSample, Debugger.Breakpoints, Debugger.Watchpoints };
            case "step":
                return Debugger.Run(request.Count, stopAtBreakpoints: false);
            case "run":
                return Debugger.Run(request.Count);
            case "memory":
                return new { Address = Address(), Words = Debugger.ReadMemory(Address(), request.Count) };
            case "peripherals":
                return new { Address = 0x7000, RegisterShadows = Debugger.ReadMemory(0x7000, 0x1000),
                    Flash = machine.Bus.Flash.CaptureState(), RtcTicks = machine.Rtc.Ticks };
            case "disasm":
                return Debugger.Disassemble(request.Address is null ? machine.Cpu.ProgramCounter : Address(), request.Count);
            case "break":
                uint breakpoint = Address();
                if (breakpoint > MemoryBus.AddressMask)
                {
                    throw new ArgumentOutOfRangeException(nameof(request.Address));
                }
                Debugger.Breakpoints.Add(breakpoint);
                return Debugger.Breakpoints.ToArray();
            case "unbreak":
                return new { Removed = Debugger.Breakpoints.Remove(Address()) };
            case "watch":
                var point = new MemoryWatchpoint(Address(), checked((uint)request.Count), request.Access);
                point.Validate();
                Debugger.Watchpoints.Add(point);
                return Debugger.Watchpoints.ToArray();
            case "unwatch":
                return new { Removed = Debugger.Watchpoints.RemoveAll(point => point.Address == Address()) };
            case "clear":
                Debugger.Breakpoints.Clear();
                Debugger.Watchpoints.Clear();
                return new { Cleared = true };
            case "input":
                Debugger.Inputs.Apply(new InputCommand(request.Action ?? throw new ArgumentException("input needs action."), request.Value));
                return new { Applied = true };
            case "capture":
                machine.Render();
                string capture = NewPath(request.Path);
                PngWriter.Write(capture, machine.Pixels, machine.PixelWidth, machine.PixelHeight);
                return new { Path = capture, machine.PixelWidth, machine.PixelHeight };
            case "save":
                string save = NewPath(request.Path);
                using (var file = new FileStream(save, FileMode.CreateNew, FileAccess.Write))
                {
                    file.Write(session.CreateSaveContainer(0));
                }
                return new { Path = save };
            case "quit":
                return new { Closed = true };
            default:
                throw new ArgumentException($"Unknown command '{request.Command}'.");
        }
    }

    public static DebugRequest Parse(string line)
    {
        if (line.TrimStart().StartsWith('{'))
        {
            return DiagnosticJson.Deserialize<DebugRequest>(line);
        }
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
                request.Count = fields.Length > 1 ? int.Parse(fields[1]) : 1;
                break;
            case "memory":
            case "disasm":
            case "break":
            case "unbreak":
            case "watch":
            case "unwatch":
                request.Address = fields.Length > 1 ? fields[1] : null;
                request.Count = fields.Length > 2 ? int.Parse(fields[2]) : 1;
                request.Access = fields.Length > 3 ? fields[3] : "w";
                break;
            case "input":
                request.Action = fields.Length > 1 ? fields[1] : null;
                request.Value = fields.Length > 2 ? int.Parse(fields[2]) : 1;
                break;
            case "save":
            case "capture":
                request.Path = line[(fields[0].Length + 1)..].Trim().Trim('"');
                break;
        }
        return request;
    }

    private static string NewPath(string? path)
    {
        string full = System.IO.Path.GetFullPath(path ?? throw new ArgumentException("This command needs path."));
        if (File.Exists(full))
        {
            throw new IOException("Output already exists: " + full);
        }
        return full;
    }
}
