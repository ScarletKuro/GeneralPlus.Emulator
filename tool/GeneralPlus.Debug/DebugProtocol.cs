// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices;
using GeneralPlus.Diagnostics;
using GeneralPlus.Diagnostics.Debugging;
using GeneralPlus.Diagnostics.Disassembly;
using GeneralPlus.Diagnostics.Scenarios;
using GeneralPlus.Diagnostics.Sound;
using GeneralPlus.Diagnostics.Video;

namespace GeneralPlus.Debug;

internal sealed partial class DebugProtocol(DiagnosticSession session, DebugLabels labels)
{
    public const string Help =
        "state, step [N], run [N], frames [N], play SCRIPT, hits N [steps], profile [FRAMES], trace [N], memory ADDR [N]\n"
        + "peripherals, disasm [ADDR] [N], xref ADDR, backtrace, break ADDR, unbreak ADDR, watch ADDR [N] [r|w|rw] [=VALUE], unwatch ADDR, interrupt [fiq|irq0-irq7|any|off], clear, input ACTION [VALUE]\n"
        + "search start [ADDR WORDS], search = VALUE, search != VALUE, search changed|same|up|down, search +N, search -N, search, search undo\n"
        + "bookmark NAME, back [NAME], bookmarks\n"
        + "video, video sprites, video pixel X Y, video dump NEW_DIRECTORY\n"
        + "export start, export stop NEW_DIRECTORY\n"
        + "sound, sound start, sound stop NEW_DIRECTORY\n"
        + "label ADDR NAME [note], unlabel ADDR, labels, capture PATH, save PATH, load PATH, card PATH, card-info, eject, quit; ADDR may be a label or register name\n"
        + "Numbers are decimal or 0x hexadecimal. hits N counts watchpoint hits: to count how often code runs, watch ADDR 1 r (reads include fetches), then hits N.";

    private readonly DebugText _text = new(labels);
    private readonly MemorySearch _search = new(session.Device.Machine);

    // Going back to a bookmark replaces these with those of the reopened game.
    private DiagnosticSession _session = session;

    // Attached for the whole session: a gap shows only if every earlier write was seen.
    private RegisterCoverage _coverage = new(session.Device.Machine);

    private SoundInspector _sound = new(session.Device.Machine);

    public DebugSession Debugger { get; private set; } = new(session.Device.Machine, session.Controls);

    /// <summary>The chip whose external SPI slot takes cards.</summary>
    private Gpl951xx CardMachine => _session.Device.Machine as Gpl951xx
        ?? throw new NotSupportedException("This device has no card slot.");

    /// <summary>Runs one command and returns its text result.</summary>
    public string Execute(DebugRequest request)
    {
        IMachine machine = Debugger.Machine;
        uint Address() => ResolveAddress(request.Address
            ?? throw new ArgumentException("This command needs an address: a label, or a number with 0x for hexadecimal."));
        switch (request.Command)
        {
            case "card":
                string path = request.Text ?? throw new ArgumentException("Supply a card image path.");
                byte[] image = File.ReadAllBytes(path);
                CardImage.Validate(image, _session.Controls.CardSlot
                    ?? throw new ArgumentException("This device has no card slot."));
                CardMachine.InsertRemovableFlash(image, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(image)), Path.GetFileName(path));
                return $"inserted {CardMachine.RemovableFlashName}";
            case "eject":
                CardMachine.EjectRemovableFlash();
                return "card ejected";
            case "card-info":
                return CardMachine.RemovableFlash is { } card
                    ? $"card {CardMachine.RemovableFlashName} sha256 {CardMachine.RemovableFlashHash} bytes {card.Data.Length}\nheader {Convert.ToHexString(card.Data.Span[..80])}"
                    : "no card inserted";
            case "help":
                return Help;
            case "state":
                return _text.State(machine, Debugger);
            case "step":
                return _text.Stop(Debugger.Run(request.Count, stopAtBreakpoints: false));
            case "run":
                return _text.Stop(Debugger.Run(request.Count));
            case "frames":
                return _text.Stop(Debugger.RunFrames(request.Count));
            case "play":
                string script = Path.GetFullPath(request.Text ?? throw new ArgumentException("play needs a script path."));
                return _text.Played(Debugger.Play(ScenarioFile.Read(script, _session.Controls)));
            case "hits":
                return _text.Hits(Debugger.CollectHits(request.Count, request.Limit), request.Count);
            case "profile":
                return _text.Profile(Debugger.Profile(request.Count));
            case "trace":
                return _text.Trace(Debugger.Trace(request.Count));
            case "memory":
                return _text.Memory(Address(), Debugger.ReadMemory(Address(), request.Count));
            case "peripherals":
                const int count = (int)(RegisterMap.Last - RegisterMap.First + 1);
                return _text.Memory(RegisterMap.First, Debugger.ReadMemory(RegisterMap.First, count), skipZeroRows: true)
                    + "\n" + DebugText.Devices(machine) + "\n" + _text.Coverage(_coverage);
            case "disasm":
                return _text.Disassembly(Debugger.Disassemble(request.Address is null ? machine.Cpu.ProgramCounter : Address(), request.Count));
            case "xref":
                return _text.References(Address(), CrossReferences.Find(Address(), machine.Peek));
            case "backtrace":
                return _text.Calls(Debugger.CallStack());
            case "break":
                uint breakpoint = Address();
                if (breakpoint > UnspArchitecture.ProgramCounterMask)
                {
                    throw new ArgumentOutOfRangeException(nameof(request.Address), "Breakpoints must be within the 22-bit address space.");
                }
                Debugger.Breakpoints.Add(breakpoint);
                return _text.Breakpoints(Debugger.Breakpoints);
            case "unbreak":
                return Debugger.Breakpoints.Remove(Address()) ? _text.Breakpoints(Debugger.Breakpoints) : "no such breakpoint";
            case "watch":
                var point = new MemoryWatchpoint(Address(), checked((uint)request.Count), request.Access, request.Match);
                point.Validate();
                Debugger.Watchpoints.Add(point);
                return _text.Watchpoints(Debugger.Watchpoints);
            case "unwatch":
                uint watched = Address();
                return Debugger.Watchpoints.RemoveAll(existing => existing.Address == watched) > 0
                    ? _text.Watchpoints(Debugger.Watchpoints)
                    : "no such watchpoint";
            case "interrupt":
                return Interrupt(request.Text);
            case "clear":
                Debugger.Breakpoints.Clear();
                Debugger.Watchpoints.Clear();
                Debugger.Interrupts.Clear();
                return "cleared";
            case "input":
                var command = new InputCommand(request.Action ?? throw new ArgumentException("input needs an action."), request.Value);
                Debugger.Inputs.Apply(command);
                return string.Create(CultureInfo.InvariantCulture, $"input {command.Action} {command.Value}");
            case "label":
                uint labelled = Address();
                labels.Set(labelled, request.Text ?? throw new ArgumentException("label needs a name."), request.Note);
                return $"label {labels.Data(labelled)}";
            case "unlabel":
                return labels.Remove(Address()) ? "unlabelled" : "no such label";
            case "labels":
                return labels.List();
            case "capture":
                machine.Render();
                string capture = NewPath(request.Text);
                PngWriter.Write(capture, machine.Pixels, machine.PixelWidth, machine.PixelHeight);
                return string.Create(CultureInfo.InvariantCulture, $"captured {machine.PixelWidth}x{machine.PixelHeight} {capture}");
            case "video":
                return Video(new VideoInspector(machine), request);
            case "bookmark":
                return Bookmark(request.Text);
            case "back":
                return Back(request.Text);
            case "bookmarks":
                return Bookmarks();
            case "load":
                return Load(request.Text);
            case "search":
                return Search(request);
            case "sound":
                return Sound(request);
            case "export":
                return Export(request);
            case "save":
                string save = NewPath(request.Text);
                using (var file = new FileStream(save, FileMode.CreateNew, FileAccess.Write))
                {
                    // Without a host time: an app that resumes the save must not add the time since to the guest's clock.
                    file.Write(_session.Device.CreateSaveContainer(null));
                }
                return $"saved {save}";
            case "quit":
                return "bye";
            default:
                throw new ArgumentException($"Unknown command '{request.Command}'; try help.");
        }
    }

    private string Interrupt(string? name)
    {
        switch (name)
        {
            case null:
                break;
            case "any":
                Debugger.Interrupts.UnionWith(InterruptLine.All);
                break;
            case "off":
                Debugger.Interrupts.Clear();
                break;
            default:
                Debugger.Interrupts.Add(InterruptLine.Parse(name));
                break;
        }
        return DebugText.Interrupts(Debugger.Interrupts);
    }

    private string Search(DebugRequest request)
    {
        string condition = request.Action ?? "";
        switch (condition)
        {
            case "":
                break;
            case "start" when request.Address is null:
                _search.Start();
                return $"search {_search.Count} words of internal RAM; change the value in the game, then search again";
            case "start":
                _search.Start(ResolveAddress(request.Address), request.Count);
                return $"search {_search.Count} words; change the value in the game, then search again";
            case "undo":
                _search.Undo();
                break;
            case "changed":
                _search.Keep((before, now) => now != before);
                break;
            case "same":
                _search.Keep((before, now) => now == before);
                break;
            case "up":
                _search.Keep((before, now) => MemorySearch.Change(before, now) > 0);
                break;
            case "down":
                _search.Keep((before, now) => MemorySearch.Change(before, now) < 0);
                break;
            default:
                SearchValue(condition);
                break;
        }
        return _text.Search(_search);
    }

    private void SearchValue(string condition)
    {
        if (condition.StartsWith("!=", StringComparison.Ordinal))
        {
            ushort value = WordValue(condition[2..]);
            _search.Keep((_, now) => now != value);
        }
        else if (condition.StartsWith('='))
        {
            ushort value = WordValue(condition[1..]);
            _search.Keep((_, now) => now == value);
        }
        else if (condition[0] is '+' or '-')
        {
            ushort step = WordValue(condition.TrimStart('+'));
            _search.Keep((before, now) => (ushort)(now - before) == step);
        }
        else
        {
            throw new ArgumentException($"Unknown search '{condition}'; try help.");
        }
    }

    private string Sound(DebugRequest request)
    {
        switch (request.Action)
        {
            case null:
                return DebugText.SoundChannels(_sound);
            case "start":
                _sound.Start();
                return "recording every sound source; run or play, then sound stop NEW_DIRECTORY";
            case "stop":
                string directory = Path.GetFullPath(request.Text ?? throw new ArgumentException("sound stop needs a new directory."));
                return DebugText.SoundTracks(_sound.Stop(directory), directory);
            default:
                throw new ArgumentException($"Unknown sound command '{request.Action}'; try help.");
        }
    }

    private string Video(VideoInspector video, DebugRequest request)
    {
        switch (request.Action)
        {
            case null:
                return _text.VideoState(video);
            case "sprites":
                return DebugText.VideoSprites(video);
            case "pixel":
                return DebugText.VideoPixel(video.Pixel(request.Value, request.Count));
            case "dump":
                string directory = Path.GetFullPath(request.Text ?? throw new ArgumentException("video dump needs a new directory."));
                return $"wrote {string.Join(", ", VideoDump.Write(Debugger.Machine, video, directory))} to {directory}";
            default:
                throw new ArgumentException($"Unknown video command '{request.Action}'; try help.");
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
            case "profile":
                request.Count = fields.Length > 1 ? Integer(fields[1]) : 60;
                break;
            case "trace":
                request.Count = fields.Length > 1 ? Integer(fields[1]) : 100;
                break;
            case "hits":
                request.Count = fields.Length > 1 ? Integer(fields[1]) : throw new ArgumentException("hits needs a count.");
                if (request.Count is < 1 or > 10000)
                {
                    throw new ArgumentException("hits takes a count of watchpoint hits (1-10000), not an address: set watch ADDR first; "
                        + "to count how often code runs, watch ADDR 1 r.");
                }
                if (fields.Length > 2)
                {
                    request.Limit = checked((long)AssertionEvaluator.ParseNumber(fields[2]));
                }
                break;
            case "memory":
            case "disasm":
                request.Address = fields.Length > 1 ? fields[1] : null;
                request.Count = fields.Length > 2 ? Integer(fields[2]) : request.Command == "disasm" ? 16 : 1;
                break;
            case "xref":
            case "break":
            case "unbreak":
            case "unwatch":
            case "unlabel":
                request.Address = fields.Length > 1 ? fields[1] : null;
                break;
            case "watch":
                request.Address = fields.Length > 1 ? fields[1] : null;
                foreach (string field in fields.Skip(2))
                {
                    if (field is "r" or "w" or "rw")
                    {
                        request.Access = field;
                    }
                    else if (field.StartsWith('='))
                    {
                        request.Match = checked((ushort)AssertionEvaluator.ParseNumber(field[1..]));
                    }
                    else
                    {
                        request.Count = Integer(field);
                    }
                }
                break;
            case "interrupt":
                request.Text = fields.Length > 1 ? fields[1] : null;
                break;
            case "label":
                request.Address = fields.Length > 1 ? fields[1] : null;
                request.Text = fields.Length > 2 ? fields[2] : null;
                request.Note = string.Join(' ', fields.Skip(3));
                break;
            case "bookmark":
            case "back":
                request.Text = fields.Length > 1 ? fields[1] : null;
                if (fields.Length > 2)
                {
                    throw new ArgumentException("A bookmark's name has no spaces.");
                }
                break;
            case "input":
                request.Action = fields.Length > 1 ? fields[1] : null;
                request.Value = fields.Length > 2 ? SignedInteger(fields[2]) : 1;
                break;
            case "search":
                if (fields.Length > 1 && fields[1] == "start")
                {
                    request.Action = "start";
                    request.Address = fields.Length > 2 ? fields[2] : null;
                    request.Count = fields.Length switch
                    {
                        2 => 1,
                        4 => Integer(fields[3]),
                        _ => throw new ArgumentException("search start takes an address and a number of words, or nothing.")
                    };
                }
                else
                {
                    // "= 99" and "=99" alike.
                    request.Action = string.Concat(fields.Skip(1));
                }
                break;
            case "export":
            case "sound":
            case "video":
                request.Action = fields.Length > 1 ? fields[1] : null;
                if (request.Command == "video" && request.Action == "pixel")
                {
                    request.Value = fields.Length == 4 ? Integer(fields[2]) : throw new ArgumentException("video pixel needs a column and a line.");
                    request.Count = Integer(fields[3]);
                }
                else if (fields.Length > 2)
                {
                    request.Text = line[(line.IndexOf(fields[1], StringComparison.Ordinal) + fields[1].Length)..].Trim().Trim('"');
                }
                break;
            case "play":
            case "save":
            case "load":
            case "capture":
            case "card":
                request.Text = fields.Length > 1 ? line.Trim()[fields[0].Length..].Trim().Trim('"') : null;
                break;
        }
        return request;
    }

    /// <summary>A label name, or a number: 0x for hexadecimal, otherwise decimal.</summary>
    private uint ResolveAddress(string text)
    {
        return labels.TryFind(text, out uint address) ? address : checked((uint)AssertionEvaluator.ParseNumber(text));
    }

    // Tilts and turns have a direction.
    private static int SignedInteger(string text) => text.StartsWith('-') ? -Integer(text[1..]) : Integer(text);

    // A word of memory, also written as a negative number.
    private static ushort WordValue(string text)
    {
        int value = SignedInteger(text);
        return value is >= short.MinValue and <= ushort.MaxValue
            ? (ushort)value
            : throw new ArgumentException($"'{text}' does not fit in a word.");
    }

    // Counts, like addresses, are decimal or 0x hexadecimal.
    private static int Integer(string text)
    {
        try
        {
            return checked((int)AssertionEvaluator.ParseNumber(text));
        }
        catch (Exception exception) when (exception is FormatException or OverflowException)
        {
            throw new ArgumentException($"'{text}' is not a number: use decimal or 0x hexadecimal.", exception);
        }
    }

    private static string NewPath(string? path)
    {
        string full = Path.GetFullPath(path ?? throw new ArgumentException("This command needs a path."));
        if (File.Exists(full))
        {
            throw new IOException($"Output already exists: {full}");
        }
        return full;
    }
}
