// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using GeneralPlus.Core.Chips;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;
using GeneralPlus.Web.Interop;

namespace GeneralPlus.Web.Emulation;

// The device profiles the player imports. The browser's storage keeps them; the page and the
// worker each have a catalog with them.
internal sealed partial class WebEmulatorHost
{
    private DeviceProfileCatalog? _catalog;

    private DeviceProfileCatalog Catalog => _catalog ?? throw new EmulatorHostException("The emulator has not started.");

    public async Task<ProfileImport> ImportProfileAsync(string json, ChipFamily? game)
    {
        DeviceProfileCatalog catalog;
        HandheldControls imported;
        try
        {
            catalog = Catalog.WithImport(json, game, out imported);
        }
        catch (InvalidDataException exception)
        {
            throw new EmulatorHostException(exception.Message, exception);
        }
        Store(DeviceProfileCatalog.ImportName(imported.Id), json);
        await UseAsync(catalog);
        return new ProfileImport(catalog, imported);
    }

    public async Task<DeviceProfileCatalog> RemoveProfileAsync(string id)
    {
        Store(DeviceProfileCatalog.ImportName(id), null);
        DeviceProfileCatalog catalog = Catalog.WithoutImport(id);
        await UseAsync(catalog);
        return catalog;
    }

    public Task ExportProfileAsync(string fileName, string json)
    {
        PageBridge.ExportProfile(fileName, json);
        return Task.CompletedTask;
    }

    private static IEnumerable<(string Name, string Json)> StoredImports()
    {
        string[] entries = JsonSerializer.Deserialize(PageBridge.LoadImportedProfiles(), ImportedProfilesJsonContext.Default.StringArray) ?? [];
        return entries.Chunk(2).Select(entry => (entry[0], entry[1]));
    }

    private static void Store(string name, string? json)
    {
        try
        {
            PageBridge.StoreImportedProfile(name, json);
        }
        catch (JSException exception)
        {
            throw new EmulatorHostException($"The browser did not store the change: {MessageOf(exception)}", exception);
        }
    }

    private async Task UseAsync(DeviceProfileCatalog catalog)
    {
        // Before the worker answers: a change made meanwhile builds on this one.
        _catalog = catalog;
        (string Name, string Json)[] imports = [.. catalog.Imports()];
        await Translate(PageBridge.UseImportedProfiles([.. imports.Select(import => import.Name)], [.. imports.Select(import => import.Json)]));
    }
}
