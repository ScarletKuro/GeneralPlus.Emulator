// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Diagnostics;
using GeneralPlus.Diagnostics.Debugging;
using GeneralPlus.Diagnostics.Sound;

namespace GeneralPlus.Debug;

internal sealed partial class DebugProtocol
{
    private readonly SortedDictionary<string, SessionBookmark> _bookmarks = new(StringComparer.Ordinal);
    private string? _lastBookmark;

    private string Bookmark(string? name)
    {
        if (name is null)
        {
            throw new ArgumentException("bookmark needs a name.");
        }
        _bookmarks[name] = _session.CreateBookmark(Debugger.Inputs);
        _lastBookmark = name;
        return _text.Bookmark(name, _bookmarks[name]);
    }

    /// <summary>Continues from a bookmark, the last one used without a name; breakpoints, watchpoints, interrupt stops and the memory search stay.</summary>
    private string Back(string? name)
    {
        name ??= _lastBookmark ?? throw new InvalidOperationException("There is no bookmark; bookmark NAME makes one.");
        if (!_bookmarks.TryGetValue(name, out SessionBookmark? bookmark))
        {
            throw new ArgumentException($"There is no bookmark '{name}'; bookmarks lists them.");
        }
        if (_sound.Recording)
        {
            throw new InvalidOperationException("A sound recording runs; end it with sound stop first.");
        }
        DiagnosticSession session = _session.Reopen(bookmark);
        IMachine machine = session.Device.Machine;
        var debugger = new DebugSession(machine, bookmark.Resume(machine));
        debugger.Breakpoints.UnionWith(Debugger.Breakpoints);
        debugger.Watchpoints.AddRange(Debugger.Watchpoints);
        debugger.Interrupts.UnionWith(Debugger.Interrupts);
        debugger.Recorder = Debugger.Recorder;
        debugger.Recorder?.Break();
        _coverage.Dispose();
        _coverage = new RegisterCoverage(debugger.Machine);
        _sound = new SoundInspector(debugger.Machine);
        _search.ContinueOn(debugger.Machine);
        _session = session;
        Debugger = debugger;
        _lastBookmark = name;
        return $"back at {_text.Bookmark(name, bookmark)}";
    }

    private string Bookmarks() => _bookmarks.Count == 0
        ? "no bookmarks"
        : string.Join('\n', _bookmarks.Select(entry => _text.Bookmark(entry.Key, entry.Value)));
}
