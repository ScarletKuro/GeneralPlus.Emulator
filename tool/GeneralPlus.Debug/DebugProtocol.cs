// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Diagnostics;

namespace GeneralPlus.Debug;

public sealed class DebugProtocol(PersistentSession session, HandheldControls controls)
{
    public DebugSession Debugger { get; } = new(session.Machine, controls);

    /// <summary>Runs one command; its result is serialized through the command's own source-generated metadata.</summary>
    public JsonElement Execute(DebugRequest request)
    {
        Gpl951xx machine = Debugger.Machine;
        uint Address() => checked((uint)AssertionEvaluator.ParseNumber(request.Address
            ?? throw new ArgumentException("This command needs address; use 0x for hexadecimal.")));
        switch (request.Command)
        {
            case "help":
                return Result(new DebugCommands(["state", "step", "run", "memory", "peripherals", "disasm", "backtrace", "break", "unbreak", "watch", "unwatch", "clear", "input", "capture", "save", "quit"]), Json.DebugCommands);
            case "state":
                return Result(new DebugMachineState(machine.Frames, machine.Cycles, machine.Instructions, machine.Sleeping,
                    machine.Waiting, machine.Cpu.ProgramCounter, machine.Cpu.State, machine.Rtc.Ticks, machine.Buttons, machine.Adc,
                    machine.MicrophoneSample, Debugger.Breakpoints.ToArray(), Debugger.Watchpoints.ToArray()), Json.DebugMachineState);
            case "step":
                return Result(Debugger.Run(request.Count, stopAtBreakpoints: false), Json.DebugStop);
            case "run":
                return Result(Debugger.Run(request.Count), Json.DebugStop);
            case "memory":
                return Result(new DebugMemory(Address(), Debugger.ReadMemory(Address(), request.Count)), Json.DebugMemory);
            case "peripherals":
                return Result(new DebugPeripherals(0x7000, Debugger.ReadMemory(0x7000, 0x1000), machine.Bus.Flash.CaptureState(),
                    machine.Rtc.Ticks), Json.DebugPeripherals);
            case "disasm":
                return Result(Debugger.Disassemble(request.Address is null ? machine.Cpu.ProgramCounter : Address(), request.Count),
                    Json.DisassembledInstructionArray);
            case "backtrace":
                return Result(Debugger.CallStack(), Json.UInt32Array);
            case "break":
                uint breakpoint = Address();
                if (breakpoint > MemoryBus.AddressMask)
                {
                    throw new ArgumentOutOfRangeException(nameof(request.Address));
                }
                Debugger.Breakpoints.Add(breakpoint);
                return Result(Debugger.Breakpoints.ToArray(), Json.UInt32Array);
            case "unbreak":
                return Result(new DebugBreakpointRemoval(Debugger.Breakpoints.Remove(Address())), Json.DebugBreakpointRemoval);
            case "watch":
                var point = new MemoryWatchpoint(Address(), checked((uint)request.Count), request.Access);
                point.Validate();
                Debugger.Watchpoints.Add(point);
                return Result(Debugger.Watchpoints.ToArray(), Json.MemoryWatchpointArray);
            case "unwatch":
                return Result(new DebugWatchpointRemoval(Debugger.Watchpoints.RemoveAll(existing => existing.Address == Address())),
                    Json.DebugWatchpointRemoval);
            case "clear":
                Debugger.Breakpoints.Clear();
                Debugger.Watchpoints.Clear();
                return Result(new DebugCleared(true), Json.DebugCleared);
            case "input":
                Debugger.Inputs.Apply(new InputCommand(request.Action ?? throw new ArgumentException("input needs action."), request.Value));
                return Result(new DebugApplied(true), Json.DebugApplied);
            case "capture":
                machine.Render();
                string capture = NewPath(request.Path);
                PngWriter.Write(capture, machine.Pixels, machine.PixelWidth, machine.PixelHeight);
                return Result(new DebugCapture(capture, machine.PixelWidth, machine.PixelHeight), Json.DebugCapture);
            case "save":
                string save = NewPath(request.Path);
                using (var file = new FileStream(save, FileMode.CreateNew, FileAccess.Write))
                {
                    file.Write(session.CreateSaveContainer(0));
                }
                return Result(new DebugSaved(save), Json.DebugSaved);
            case "quit":
                return Result(new DebugClosed(true), Json.DebugClosed);
            default:
                throw new ArgumentException($"Unknown command '{request.Command}'.");
        }
    }

    public static DebugRequest Parse(string line)
    {
        if (line.TrimStart().StartsWith('{'))
        {
            return DiagnosticJson.Deserialize(line, Json.DebugRequest);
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

    private static DebugJsonContext Json => DebugJsonContext.Default;

    private static JsonElement Result<T>(T value, JsonTypeInfo<T> type)
    {
        return JsonSerializer.SerializeToElement(value, type);
    }

    private static string NewPath(string? path)
    {
        string full = Path.GetFullPath(path ?? throw new ArgumentException("This command needs path."));
        if (File.Exists(full))
        {
            throw new IOException("Output already exists: " + full);
        }
        return full;
    }
}
