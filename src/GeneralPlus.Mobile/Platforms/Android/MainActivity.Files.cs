// SPDX-License-Identifier: GPL-2.0-or-later
using Android.App;
using Android.Content;
using Uri = Android.Net.Uri;

namespace GeneralPlus.Mobile;

public sealed partial class MainActivity
{
    private const int PickFileRequest = 0x4750;

    private TaskCompletionSource<Uri?>? _picked;

    /// <summary>Shows Android's file picker; null when the player goes back.</summary>
    public Task<Uri?> PickFileAsync()
    {
        _picked?.TrySetResult(null);
        var picked = new TaskCompletionSource<Uri?>();
        _picked = picked;
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        // ROM files have no MIME type to filter by.
        intent.SetType("*/*");
        StartActivityForResult(intent, PickFileRequest);
        return picked.Task;
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == PickFileRequest)
        {
            _picked?.TrySetResult(resultCode == Result.Ok ? data?.Data : null);
            _picked = null;
        }
    }
}
