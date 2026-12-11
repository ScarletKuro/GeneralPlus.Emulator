// SPDX-License-Identifier: GPL-2.0-or-later
using Android.App;
using Android.Runtime;

namespace GeneralPlus.Mobile;

[Application]
public sealed class MainApplication(IntPtr handle, JniHandleOwnership ownership) : MauiApplication(handle, ownership)
{
    protected override MauiApp CreateMauiApp()
    {
        return MauiProgram.CreateMauiApp();
    }
}
