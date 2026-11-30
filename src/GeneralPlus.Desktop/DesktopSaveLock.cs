// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;
using System.Text;

namespace GeneralPlus.Desktop;

internal sealed class DesktopSaveLock : IDisposable
{
    private Mutex? _mutex;

    public DesktopSaveLock(string? savePath)
    {
        if (savePath is null)
        {
            return;
        }
        string identity = Path.GetFullPath(savePath).ToUpperInvariant();
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        var mutex = new Mutex(false, "Local\\GeneralPlus.Managed." + hash);
        bool owned;
        try
        {
            owned = mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            owned = true;
        }
        if (!owned)
        {
            mutex.Dispose();
            throw new IOException("This managed save is already open in another window.");
        }
        _mutex = mutex;
    }

    public void Dispose()
    {
        Mutex? mutex = _mutex;
        _mutex = null;
        if (mutex is not null)
        {
            try
            {
                mutex.ReleaseMutex();
            }
            finally
            {
                mutex.Dispose();
            }
        }
    }
}
