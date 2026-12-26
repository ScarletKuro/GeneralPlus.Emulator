// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;
using Microsoft.AspNetCore.Hosting.StaticWebAssets;

namespace GeneralPlus.InterfacePreview;

/// <summary>
/// Serves the shared interface without an emulator behind it, for looking at the controls of
/// every device profile: <c>--profiles DIRECTORY [--pictures DIRECTORY] [--urls URL]</c>.
/// </summary>
internal static class Program
{
    public static async Task Main(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        StaticWebAssetsLoader.UseStaticWebAssets(builder.Environment, builder.Configuration);
        string profiles = builder.Configuration["profiles"] ?? "profiles";
        string? pictures = builder.Configuration["pictures"];
        var options = new PreviewOptions(Path.GetFullPath(profiles), pictures is null ? null : Path.GetFullPath(pictures));
        PreviewProfile[] list = [.. PreviewCatalog.Load(options.Profiles).Profiles
            .Select(profile => new PreviewProfile(profile.Id, profile.Name, profile.Family.ToString(), options.PictureOf(profile.Id) is not null))];
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.Services.AddSingleton(options);
        builder.Services.AddScoped<IEmulatorHost, PreviewEmulatorHost>();
        builder.Services.AddScoped<EmulatorClient>();
        builder.Services.AddRazorComponents().AddInteractiveServerComponents();

        WebApplication app = builder.Build();
        app.UseAntiforgery();
        app.MapStaticAssets();
        app.MapGet("/profiles", () => Results.Json(list, PreviewJsonContext.Default.PreviewProfileArray));
        app.MapGet("/pictures/{profile}", (string profile) =>
            list.Any(item => item.Id == profile) && options.PictureOf(profile) is { } path ? Results.File(path, "image/png") : Results.NotFound());
        app.MapRazorComponents<PreviewPage>().AddInteractiveServerRenderMode();
        await app.RunAsync();
    }
}
