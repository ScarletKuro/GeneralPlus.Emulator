// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;

namespace GeneralPlus.Desktop;

internal readonly record struct ReplayInput(int Frame, int Button, bool Down)
{
    public static Queue<ReplayInput> Load(string? path)
    {
        var events = new List<ReplayInput>();
        if (path is null)
        {
            return new Queue<ReplayInput>();
        }
        foreach (string source in File.ReadLines(path))
        {
            string line = source.Split('#')[0].Trim();
            if (line.Length == 0)
            {
                continue;
            }
            string[] fields = line.Split(',');
            if (fields.Length != 3)
            {
                throw new InvalidDataException("Input rows must be frame,button,down.");
            }
            int frame = int.Parse(fields[0], CultureInfo.InvariantCulture);
            int button = int.Parse(fields[1], CultureInfo.InvariantCulture);
            int down = int.Parse(fields[2], CultureInfo.InvariantCulture);
            if (frame < 0 || button is < 0 or > 8 || down is < 0 or > 1)
            {
                throw new InvalidDataException("Input frame must be nonnegative, button 0..8 and down 0/1.");
            }
            events.Add(new ReplayInput(frame, button, down != 0));
        }
        return new Queue<ReplayInput>(events.OrderBy(input => input.Frame));
    }
}
