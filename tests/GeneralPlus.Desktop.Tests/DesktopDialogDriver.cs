// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Text;

namespace GeneralPlus.Desktop.Tests;

internal static partial class DesktopDialogDriver
{
    public static Task CompleteFileDialog(string title, string? path)
    {
        return Task.Run(() =>
        {
            IntPtr dialog = WaitForDialog(title);
            // The shell can clear the file name when its initial folder loads.
            Thread.Sleep(300);
            if (path is not null)
            {
                IntPtr edit = IntPtr.Zero;
                var deadline = Stopwatch.StartNew();
                while (edit == IntPtr.Zero && deadline.Elapsed < TimeSpan.FromSeconds(10))
                {
                    EnumChildWindows(dialog, (child, _) =>
                    {
                        var className = new StringBuilder(256);
                        GetClassName(child, className, className.Capacity);
                        if (GetDlgCtrlID(child) == 1148 && className.ToString() == "Edit")
                        {
                            edit = child;
                        }
                        return true;
                    }, IntPtr.Zero);
                    Thread.Sleep(20);
                }
                if (edit == IntPtr.Zero)
                {
                    PostMessage(dialog, 0x10, IntPtr.Zero, IntPtr.Zero);
                    throw new Exception("File-name editor did not appear.");
                }
                SendMessage(edit, 0x0c, IntPtr.Zero, path);
            }
            int button = path is null ? 2 : 1;
            PostMessage(GetDlgItem(dialog, button), 0xf5, IntPtr.Zero, IntPtr.Zero);
        });
    }

    public static Task DismissMessage(string title)
    {
        return Task.Run(() =>
        {
            IntPtr dialog = WaitForDialog(title);
            // Windows can assign IDCANCEL to the sole button in an OK-only box.
            IntPtr ok = GetDlgItem(dialog, 1);
            PostMessage(ok != IntPtr.Zero ? ok : GetDlgItem(dialog, 2), 0xf5, IntPtr.Zero, IntPtr.Zero);
        });
    }

    private static IntPtr WaitForDialog(string title)
    {
        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < TimeSpan.FromSeconds(10))
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows((window, _) =>
            {
                GetWindowThreadProcessId(window, out uint process);
                if (process == Environment.ProcessId)
                {
                    var name = new StringBuilder(512);
                    GetWindowText(window, name, name.Capacity);
                    // The title is set before the dialog has created its buttons.
                    if (name.ToString() == title && IsWindowVisible(window))
                    {
                        found = window;
                    }
                }
                return true;
            }, IntPtr.Zero);
            if (found != IntPtr.Zero)
            {
                return found;
            }
            Thread.Sleep(20);
        }
        // Unblock the test's own modal loop if an unexpected dialog appeared.
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out uint process);
            var name = new StringBuilder(256);
            GetClassName(window, name, name.Capacity);
            if (process == Environment.ProcessId && name.ToString() == "#32770")
            {
                PostMessage(window, 0x10, IntPtr.Zero, IntPtr.Zero);
            }
            return true;
        }, IntPtr.Zero);
        throw new Exception($"Dialog did not appear: {title}");
    }
}
