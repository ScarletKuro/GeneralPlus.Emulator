// SPDX-License-Identifier: GPL-2.0-or-later
using Android.Content;
using Android.OS;
using Android.Provider;
using GeneralPlus.Hosting;
using Microsoft.Win32.SafeHandles;
using Uri = Android.Net.Uri;

namespace GeneralPlus.Mobile;

internal sealed partial class AndroidEmulatorHost
{
    /// <summary>A file input would pass the whole ROM through the WebView in small pieces, which takes many seconds.</summary>
    public override bool PicksFiles => true;

    public override async Task<HostFile?> PickFileAsync()
    {
        if (Platform.CurrentActivity is not MainActivity activity)
        {
            return null;
        }
        try
        {
            return await activity.PickFileAsync() is { } uri && activity.ContentResolver is { } files
                ? await Task.Run(() => Open(files, uri))
                : null;
        }
        // Java's exceptions, such as for a missing picker or a file that has gone, are not .NET's.
        catch (Java.Lang.Exception exception)
        {
            throw new EmulatorHostException(exception.Message ?? "The file could not be read.", exception);
        }
    }

    private static HostFile Open(ContentResolver files, Uri uri)
    {
        string name = uri.LastPathSegment ?? "ROM";
        long? size = null;
        using (Android.Database.ICursor? details = files.Query(uri, [IOpenableColumns.DisplayName, IOpenableColumns.Size], null, null, null))
        {
            if (details is not null && details.MoveToFirst())
            {
                name = details.GetString(0) ?? name;
                size = details.IsNull(1) ? null : details.GetLong(1);
            }
        }
        // Java's stream copies the whole destination array on every read, so a large ROM is read from the descriptor.
        using ParcelFileDescriptor descriptor = files.OpenFileDescriptor(uri, "r")
            ?? throw new EmulatorHostException("The file could not be read.");
        var handle = new SafeFileHandle(descriptor.DetachFd(), ownsHandle: true);
        return new HostFile(name, size, new FileStream(handle, FileAccess.Read, bufferSize: 0));
    }
}
