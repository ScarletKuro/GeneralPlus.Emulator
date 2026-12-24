// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Mobile;

/// <summary>One window showing the emulator page.</summary>
public sealed class App : Application
{
    protected override Window CreateWindow(IActivationState? activationState)
    {
        return new Window(new MainPage()) { Title = "GeneralPlus Emulator (unofficial)" };
    }
}
