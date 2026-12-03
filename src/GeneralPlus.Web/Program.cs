// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using GeneralPlus.Web;
using GeneralPlus.Web.Interop;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

// The app runs only in a browser, where JSImport and JSExport are available.
[assembly: SupportedOSPlatform("browser")]

WebAssemblyHostBuilder builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
await JSHost.ImportAsync(BrowserBridge.Module, BrowserBridge.ModulePath);
await builder.Build().RunAsync();
