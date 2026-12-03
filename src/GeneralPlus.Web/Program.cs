// SPDX-License-Identifier: GPL-2.0-or-later

using System.Runtime.InteropServices.JavaScript;
using GeneralPlus.Web.Interop;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

namespace GeneralPlus.Web;

public class Program
{
    public static async Task Main(string[] args)
    {
        WebAssemblyHostBuilder builder = WebAssemblyHostBuilder.CreateDefault(args);
        builder.RootComponents.Add<App>("#app");
        builder.RootComponents.Add<HeadOutlet>("head::after");
        builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
        await JSHost.ImportAsync(BrowserBridge.Module, BrowserBridge.ModulePath);
        await builder.Build().RunAsync();
    }
}
