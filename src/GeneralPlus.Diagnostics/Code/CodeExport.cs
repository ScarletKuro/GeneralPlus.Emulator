// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Machine;
using GeneralPlus.Diagnostics.Disassembly;

namespace GeneralPlus.Diagnostics.Code;

/// <summary>
/// Writes recorded code for other tools: memory.bin is the whole memory at the end, with code that
/// was replaced put back where no other code ran. Each overlay is replaced code that shares its place
/// with other code, and code.txt says what is where. LoadExport.java of the
/// Ghidra module reads it.
/// </summary>
public sealed class CodeExport
{
    /// <summary>The whole memory, as little-endian words.</summary>
    public const string MemoryFile = "memory.bin";

    /// <summary>The list of overlays, code, functions, calls and names.</summary>
    public const string ListFile = "code.txt";

    // The name of what is in memory.bin.
    private const string Memory = "memory";

    private readonly CodeRecorder _recorder;
    private readonly CodeContext[] _contexts;
    private readonly Func<uint, ushort> _peek;
    private readonly HashSet<CodePage> _remaining;
    private readonly Dictionary<uint, CodePage> _restored = [];
    private readonly List<CodeOverlay> _overlays;

    private CodeExport(CodeRecorder recorder, IMachine machine)
    {
        _recorder = recorder;
        _peek = address => _restored.TryGetValue(address - (address % CodePage.Size), out CodePage? page)
            ? page.Words[address % CodePage.Size]
            : machine.Peek(address);
        recorder.Finish();
        _contexts = [.. recorder.Contexts];
        _remaining = [.. recorder.Pages.Where(page => page.Ran && page.Matches(_peek))];
        Restore();
        _overlays = CodeOverlay.Find(recorder.Neighbours, _contexts, _remaining, _peek);
    }

    /// <summary>Writes the export to a new directory.</summary>
    /// <param name="directory">The new directory.</param>
    /// <param name="recorder">What ran.</param>
    /// <param name="machine">The machine it ran on, as it is now.</param>
    /// <param name="labels">Names for addresses of memory.bin.</param>
    /// <param name="registers">Names of hardware registers.</param>
    /// <exception cref="IOException">The directory exists.</exception>
    /// <returns>What was written.</returns>
    public static CodeExportSummary Write(string directory, CodeRecorder recorder, IMachine machine,
        IEnumerable<CodeName> labels, IEnumerable<CodeName> registers)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(registers);
        if (Path.Exists(directory))
        {
            throw new IOException($"{directory} exists; name a new directory.");
        }
        Directory.CreateDirectory(directory);
        return new CodeExport(recorder, machine).Write(directory, labels, registers);
    }

    /// <summary>Puts replaced code back where no other code ran, the latest first: calls then lead to it.</summary>
    private void Restore()
    {
        HashSet<uint> taken = [.. _remaining.Select(page => page.Start)];
        foreach (CodePage[] run in _recorder.Neighbours.SelectMany(run => CodeOverlay.Split(run, _contexts, _remaining)).ToArray())
        {
            CodePage[] replaced = [.. run.Where(page => page.Ran && !_remaining.Contains(page))];
            if (replaced.Any(page => taken.Contains(page.Start)))
            {
                continue;
            }
            foreach (CodePage page in run.Where(page => !taken.Contains(page.Start)))
            {
                if (page.Ran)
                {
                    _restored[page.Start] = page;
                    _remaining.Add(page);
                    taken.Add(page.Start);
                }
                else
                {
                    _restored.TryAdd(page.Start, page);
                }
            }
        }
    }

    private CodeExportSummary Write(string directory, IEnumerable<CodeName> labels, IEnumerable<CodeName> registers)
    {
        WriteWords(Path.Combine(directory, MemoryFile), Words(0, UnspArchitecture.ProgramCounterMask + 1));
        using var list = new StreamWriter(Path.Combine(directory, ListFile)) { NewLine = "\n" };
        list.WriteLine("# Code that ran. Fields are separated by tabs; addresses are hexadecimal word addresses.");
        foreach (CodeOverlay overlay in _overlays)
        {
            string file = overlay.Name + ".bin";
            WriteWords(Path.Combine(directory, file), overlay.Pages.SelectMany(
                page => page.Words.Where((_, offset) => overlay.Contains(page, offset))));
            Line(list, "overlay", overlay.Name, Hex(overlay.Start), Hex(overlay.End - overlay.Start), file);
        }

        int functions = 0;
        foreach (CodePage page in _recorder.Pages.OrderBy(page => page.Start).ThenBy(page => page.Id))
        {
            functions += page.Entries.Count;
            for (int offset = 0; offset < CodePage.Size; offset++)
            {
                if (page.LengthAt(offset) == 0)
                {
                    continue;
                }
                foreach (string place in Places(page, offset))
                {
                    Line(list, "code", place, Hex(page.Start + (uint)offset));
                    if (page.Entries.TryGetValue(offset, out string? name))
                    {
                        Line(list, "function", place, Hex(page.Start + (uint)offset), name ?? "-");
                    }
                }
            }
            WriteFlows(list, page);
        }
        foreach (CodeName register in registers)
        {
            Line(list, "register", Hex(register.Address), register.Name);
        }
        foreach (CodeName label in labels)
        {
            Line(list, "label", Hex(label.Address), label.Name, label.Note);
        }
        return new CodeExportSummary(_recorder.Instructions, functions, _overlays.Count);
    }

    private void WriteFlows(StreamWriter list, CodePage page)
    {
        foreach (IGrouping<int, CodeFlow> flows in page.Flows.GroupBy(flow => flow.From).OrderBy(group => group.Key))
        {
            InstructionFlow kind = page.FlowAt(flows.Key);
            foreach (string from in Places(page, flows.Key))
            {
                (string Place, uint Address)[] targets =
                [
                    .. flows.Select(flow => (Place: TargetOf(flow, from), flow.Address))
                        .Where(target => target.Place is not null)
                        .Select(target => (target.Place!, target.Address))
                        .Distinct()
                        .OrderBy(target => target.Address)
                        .ThenBy(target => target.Item1, StringComparer.Ordinal)
                ];
                // The address in an instruction already says where it goes, unless that code was replaced.
                bool isDirect = kind is InstructionFlow.Call or InstructionFlow.FarJump;
                if (isDirect && Array.TrueForAll(targets, target => target.Place == DefaultPlace(from, target.Address)))
                {
                    continue;
                }
                foreach ((string place, uint address) in targets)
                {
                    Line(list, kind is InstructionFlow.FarJump or InstructionFlow.CalculatedJump ? "jump" : "call",
                        from, Hex(page.Start + (uint)flows.Key), place, Hex(address));
                }
            }
        }
    }

    /// <summary>Where the version is that a call or jump went to; null when the export does not have it.</summary>
    private string? TargetOf(CodeFlow flow, string from)
    {
        CodeOverlay? overlay = _overlays
            .Where(overlay => overlay.Contains(flow.Target, flow.To) && SharedPages(overlay, flow) > 0)
            .OrderByDescending(overlay => SharedPages(overlay, flow))
            .ThenByDescending(overlay => overlay.Name == from)
            .FirstOrDefault();
        return overlay is not null ? overlay.Name : Places(flow.Target, flow.To).FirstOrDefault();
    }

    /// <summary>How much of what ran after a call or jump is in the overlay; 0 when none of that was replaced.</summary>
    private int SharedPages(CodeOverlay overlay, CodeFlow flow)
    {
        CodePage[] shared = [.. overlay.Pages.Where(flow.Context.Contains)];
        return Array.Exists(shared, page => !_remaining.Contains(page)) ? shared.Length : 0;
    }

    /// <summary>What an address means to an instruction: the code around it first, then memory.bin.</summary>
    private string DefaultPlace(string from, uint address)
    {
        return _overlays.Exists(overlay => overlay.Name == from && overlay.Contains(address)) ? from : Memory;
    }

    /// <summary>Where the export has a word that ran: memory.bin first, then overlays.</summary>
    private IEnumerable<string> Places(CodePage page, int offset)
    {
        IEnumerable<string> overlays = _overlays.Where(overlay => overlay.Contains(page, offset)).Select(overlay => overlay.Name);
        return _remaining.Contains(page) ? overlays.Prepend(Memory) : overlays;
    }

    private IEnumerable<ushort> Words(uint start, uint count)
    {
        for (uint address = start; address < start + count; address++)
        {
            yield return _peek(address);
        }
    }

    private static void WriteWords(string path, IEnumerable<ushort> words)
    {
        using var writer = new BinaryWriter(File.Create(path));
        foreach (ushort word in words)
        {
            writer.Write(word);
        }
    }

    private static void Line(StreamWriter list, params string[] fields)
    {
        list.WriteLine(string.Join('\t', fields));
    }

    private static string Hex(uint value) => value.ToString("x6", CultureInfo.InvariantCulture);
}
