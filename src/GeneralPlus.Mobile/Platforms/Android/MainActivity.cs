// SPDX-License-Identifier: GPL-2.0-or-later
using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using AndroidX.Core.View;

namespace GeneralPlus.Mobile;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode
        | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public sealed partial class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        if (savedInstanceState is null && Intent?.GetStringExtra("linktest") is { } role)
        {
            LinkTest.Start(this, role == "host", Intent.GetIntExtra("rate", 60), Intent.GetIntExtra("size", 100));
        }
        else if (savedInstanceState is null && GetExternalFilesDir(null)?.AbsolutePath is { } directory
            && IPlatformApplication.Current?.Services.GetService<Hosting.IEmulatorHost>() is AndroidEmulatorHost host)
        {
            host.RequestLaunch(Intent, directory);
        }
        StartControllers();
        EnterImmersiveMode();
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (IPlatformApplication.Current?.Services.GetService<Hosting.IEmulatorHost>() is AndroidEmulatorHost host)
        {
            host.SetMotionForeground(hasFocus);
        }
        if (hasFocus)
        {
            // Dialogs such as the file picker bring the system bars back.
            EnterImmersiveMode();
        }
        else
        {
            _controllers?.Release();
        }
    }

    /// <summary>
    /// The game fills the screen: the status and navigation bars are hidden
    /// until the player swipes from an edge, and the page reaches into a
    /// display cutout.
    /// </summary>
    private void EnterImmersiveMode()
    {
        Android.Views.Window? window = Window;
        if (window is null)
        {
            return;
        }
        WindowCompat.SetDecorFitsSystemWindows(window, false);
        if (WindowCompat.GetInsetsController(window, window.DecorView) is { } controller)
        {
            controller.Hide(WindowInsetsCompat.Type.SystemBars());
            controller.SystemBarsBehavior = WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe;
        }
        if (OperatingSystem.IsAndroidVersionAtLeast(28) && window.Attributes is { } attributes)
        {
            attributes.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.ShortEdges;
            window.Attributes = attributes;
        }
    }
}
