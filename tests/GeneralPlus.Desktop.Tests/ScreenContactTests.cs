// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;

namespace GeneralPlus.Desktop.Tests;

internal static class ScreenContactTests
{
    public static void Run()
    {
        Type type = Assembly.Load("GeneralPlus.Desktop").GetType("GeneralPlus.Desktop.GameDisplay", throwOnError: true)!;
        using var display = (Control)Activator.CreateInstance(type, nonPublic: true)!;
        display.Size = new Size(600, 400);
        type.GetProperty("TouchEnabled")!.SetValue(display, true);
        var regions = new List<int>();
        type.GetEvent("TouchRegionChanged")!.AddEventHandler(display, (Action<int>)regions.Add);
        void Mouse(string name, int x, int y) => type.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(display, [new MouseEventArgs(MouseButtons.Left, 1, x, y, 0)]);
        Mouse("OnMouseDown", 50, 50);
        Mouse("OnMouseDown", 150, 50);
        Mouse("OnMouseMove", 400, 50);
        Mouse("OnMouseMove", 400, 300);
        Mouse("OnMouseMove", 150, 300);
        Mouse("OnMouseUp", 150, 300);
        if (!regions.SequenceEqual([1, 2, 4, 3, 0]))
        {
            throw new InvalidOperationException("Display touch regions or letterboxing do not match the image.");
        }
        Mouse("OnMouseDown", 150, 50);
        display.Width = 620;
        if (regions[^1] != 0)
        {
            throw new InvalidOperationException("Resizing must release the screen contact.");
        }
        Console.WriteLine("PASS: display contact, four quadrants, letterboxing and resize release.");
    }
}
