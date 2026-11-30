# Legacy save migration

Converts an old full-flash `.sav` and its optional `.sav.rtc`, `.sav.clock` and `.sav.resume` files into one compact `.sav`. It preserves flash changes, the running checkpoint, RTC and the original time-away timestamp. Source files are unchanged, and an existing destination is never overwritten.

Close the emulator before migrating. Use the exact original ROM that the old save belongs to, and keep the sidecars beside the old `.sav`.

From the repository root, for independent boot:

```powershell
dotnet run --project tool/GeneralPlus.SaveMigration -c Release -- --rom "D:\Games\game.rom" --save "D:\OldSaves\game.sav" --output "D:\NewSaves\game.sav"
```

For a reference BIOS session, add the same BIOS used by that session:

```powershell
dotnet run --project tool/GeneralPlus.SaveMigration -c Release -- --rom "D:\Games\game.rom" --save "D:\OldSaves\game.sav" --output "D:\NewSaves\game.sav" --boot "D:\Firmware\bios.bin"
```

Missing optional sidecars are allowed. A save with no resume checkpoint migrates as flash/RTC progress and starts through the usual boot path. A missing timestamp remains unknown; migration does not replace it with the current time. Corrupt or mismatched checkpoints and clock records cause migration to fail.

A checkpoint can verify the ROM/BIOS identity. A flash-only legacy save has no original-ROM fingerprint, so the tool cannot prove that you selected its original ROM. Supply the correct unmodified dump.

To use the result, put it in the emulator's `Saves` folder using the filename the emulator assigns to that ROM and boot mode. For an explicit path, launch with:

```powershell
dotnet run --project src/GeneralPlus.Desktop -c Release -- --rom "D:\Games\game.rom" --save "D:\NewSaves\game.sav"
```

Use the corresponding reference boot mode and BIOS options when resuming a reference BIOS session. The container retains the native checkpoint payload; existing checkpoint identity rules still apply.

The emulator also reads legacy saves directly. Saving that session upgrades its `.sav` in place while leaving the old sidecars untouched. After verifying the upgraded save, those sidecars can be archived; compact saves ignore them. If older versions saved under `%LOCALAPPDATA%\GeneralPlus.Emulator\Saves`, those files can be used as migration inputs.
