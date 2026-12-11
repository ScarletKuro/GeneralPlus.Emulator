// SPDX-License-Identifier: GPL-2.0-or-later
using Android.Views;
using Microsoft.Maui.Handlers;

namespace GeneralPlus.Mobile;

/// <summary>Creates the <see cref="GameView"/>'s native surface and hands it to the <see cref="GameSurface"/>.</summary>
internal sealed class GameViewHandler() : ViewHandler<GameView, SurfaceView>(ViewMapper)
{
    protected override SurfaceView CreatePlatformView()
    {
        var view = new SurfaceView(Context);
        Surface?.Attach(view);
        return view;
    }

    protected override void DisconnectHandler(SurfaceView platformView)
    {
        Surface?.Attach(null);
        base.DisconnectHandler(platformView);
    }

    private GameSurface? Surface => MauiContext?.Services.GetService<GameSurface>();
}
