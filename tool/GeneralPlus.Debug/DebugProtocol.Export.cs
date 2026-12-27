// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using GeneralPlus.Diagnostics.Code;

namespace GeneralPlus.Debug;

internal sealed partial class DebugProtocol
{
    private string Export(DebugRequest request)
    {
        switch (request.Action)
        {
            case null:
                return Debugger.Recorder is { } running
                    ? string.Create(CultureInfo.InvariantCulture, $"recording code: {running.Instructions} instructions so far")
                    : "not recording code; export start begins";
            case "start":
                if (Debugger.Recorder is not null)
                {
                    throw new InvalidOperationException("Code is being recorded already.");
                }
                Debugger.Recorder = new CodeRecorder();
                return "recording the code that runs; run or play, then export stop NEW_DIRECTORY";
            case "stop":
                CodeRecorder recorder = Debugger.Recorder
                    ?? throw new InvalidOperationException("No code is being recorded; export start begins.");
                string directory = Path.GetFullPath(request.Text ?? throw new ArgumentException("export stop needs a new directory."));
                CodeExportSummary summary = CodeExport.Write(directory, recorder, Debugger.Machine, labels.Names, labels.RegisterNames);
                Debugger.Recorder = null;
                return string.Create(CultureInfo.InvariantCulture,
                    $"wrote {summary.Instructions} instructions, {summary.Functions} functions and {summary.Overlays} overlays (replaced code) to {directory}");
            default:
                throw new ArgumentException($"Unknown export command '{request.Action}'; try help.");
        }
    }
}
