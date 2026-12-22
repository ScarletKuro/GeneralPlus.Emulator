# Save migration

The emulator reads only its own `.sav` containers ([format](../../docs/SAVE_FORMAT.md)). This tool converts other save files into them:

- a version 1 container, which compressed its payload with Brotli;
- a legacy full-flash `.sav` with optional `.sav.rtc`, `.sav.clock` and `.sav.resume` files;
- a raw 1 KiB dump of the serial EEPROM beside a NAND cartridge.

For SPI flash games it preserves flash changes, the running checkpoint, RTC and the original time-away timestamp. Source files are unchanged, and an existing destination is never overwritten. The emulator refuses to load any of these, so it cannot replace that progress by starting fresh.

Close the emulator before migrating. Use the exact original ROM that the old save belongs to.

From the repository root, for a version 1 container or an independent-boot legacy save:

```powershell
dotnet run --project tool/GeneralPlus.SaveMigration -c Release -- --rom "D:\Games\game.rom" --save "D:\OldSaves\game.sav" --output "D:\NewSaves\game.sav"
```

For a legacy save from a reference BIOS session, add the same BIOS used by that session:

```powershell
dotnet run --project tool/GeneralPlus.SaveMigration -c Release -- --rom "D:\Games\game.rom" --save "D:\OldSaves\game.sav" --output "D:\NewSaves\game.sav" --boot "D:\Firmware\bios.bin"
```

## Version 1 containers

A version 1 container records the SHA-256 of its original ROM, so conversion verifies the ROM, then re-encodes the same flash differences, RTC, timestamp and checkpoint. It does not need the BIOS; `--boot` is ignored.

## EEPROM dumps

With a NAND ROM, `--save` is the raw EEPROM dump and `--boot` is ignored. A dump does not name its cartridge, so the tool cannot prove that you selected the right ROM. **Import save** in the browser and Android accepts the result.

## Legacy saves

Keep the sidecars beside the old `.sav`. Missing optional sidecars are allowed. A save with no resume checkpoint migrates as flash/RTC progress and starts through the usual boot path. A missing timestamp remains unknown; migration does not replace it with the current time. Corrupt or mismatched checkpoints and clock records cause migration to fail.

A checkpoint can verify the ROM/BIOS identity. A flash-only legacy save has no original-ROM fingerprint, so the tool cannot prove that you selected its original ROM. Supply the correct unmodified dump. If older versions saved under `%LOCALAPPDATA%\GeneralPlus.Emulator\Saves`, those files can be used as migration inputs.

## Using the result

Put the result in the emulator's `Saves` folder using the filename the emulator assigns to that ROM and boot mode. For an explicit path, launch with:

```powershell
dotnet run --project src/GeneralPlus.Desktop -c Release -- --rom "D:\Games\game.rom" --save "D:\NewSaves\game.sav"
```

Use the corresponding reference boot mode and BIOS options when resuming a reference BIOS session. The container retains the native checkpoint payload; existing checkpoint identity rules still apply. After verifying the converted save, the old files can be archived.
