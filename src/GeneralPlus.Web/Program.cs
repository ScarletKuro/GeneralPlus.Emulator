// SPDX-License-Identifier: GPL-2.0-or-later

using System.Runtime.InteropServices.JavaScript;
using GeneralPlus.Hosting;
using GeneralPlus.Interface;
using GeneralPlus.Web.Emulation;
using GeneralPlus.Web.Interop;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

namespace GeneralPlus.Web;

public class Program
{
    public static async Task Main(string[] args)
    {
        WebAssemblyHostBuilder builder = WebAssemblyHostBuilder.CreateDefault(args);
        builder.RootComponents.Add<EmulatorApp>("#app");
        builder.RootComponents.Add<HeadOutlet>("head::after");
        builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
        builder.Services.AddScoped<IEmulatorHost, WebEmulatorHost>();
        builder.Services.AddScoped<EmulatorClient>();
        await JSHost.ImportAsync(PageBridge.Module, PageBridge.ModulePath);
        await builder.Build().RunAsync();
    }
}
