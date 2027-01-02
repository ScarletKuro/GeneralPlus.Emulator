// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text;
using GeneralPlus.Core.Chips;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Hosting;

// The device profiles the player imports.
public abstract partial class LocalEmulatorHost
{
    // Each change builds on the profiles the one before it left.
    private readonly Lock _profileChanges = new();

    /// <inheritdoc/>
    public Task<ProfileImport> ImportProfileAsync(string json, ChipFamily? game)
    {
        return ChangeProfilesAsync(() =>
        {
            DeviceProfileCatalog catalog = Catalog().WithImport(json, game, out HandheldControls imported);
            _importedProfiles.Store(imported.Id, json);
            _catalog = catalog;
            return new ProfileImport(catalog, imported);
        });
    }

    /// <inheritdoc/>
    public Task<DeviceProfileCatalog> RemoveProfileAsync(string id)
    {
        return ChangeProfilesAsync(() =>
        {
            _importedProfiles.Remove(id);
            return _catalog = Catalog().WithoutImport(id);
        });
    }

    /// <inheritdoc/>
    public Task ExportProfileAsync(string fileName, string json)
    {
        return ExportAsync("Save a copy of the profile", fileName, Encoding.UTF8.GetBytes(json));
    }

    private Task<T> ChangeProfilesAsync<T>(Func<T> change)
    {
        return Task.Run(() =>
        {
            try
            {
                lock (_profileChanges)
                {
                    return change();
                }
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                throw new EmulatorHostException(exception.Message, exception);
            }
        });
    }
}
