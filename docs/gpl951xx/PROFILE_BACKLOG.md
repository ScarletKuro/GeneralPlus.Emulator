# GPL951xx profile verification backlog

Updated: 2026-12-23. This backlog lists missing profiles, unverified controls and known input gaps. Fully supported games belong in the [compatibility list](COMPATIBILITY.md) and are omitted here.

| State | Sets | Meaning |
| --- | ---: | --- |
| No profile | 4 | Controls or board configuration still need investigation |
| Shipped profile with input gaps | 7 | Five profiles with specific missing or experimental controls |

Counts refer to MAME ROM sets, including revisions of the same game.

## Sources and discrepancies

- [Current MAME driver](https://github.com/mamedev/mame/blob/master/src/mame/handheld/generalplus_gpl951xx.cpp): set names, SPI fingerprints, GPIO maps and board configuration. The audited source has SHA256 `1A6190BB3485F606D28F95FEE9BDE5AE2DB40D2E86A5C97D24828E546F356332`. The sibling C++ repository's `reference/generalplus_gpl951xx.cpp` contains the same 42 set IDs.
- [MDK's legacy driver listing](https://mdk.cab/driver/tvgames%252Fgeneralplus_gpl951xx.cpp) and [new driver listing](https://mdk.cab/driver/handheld%252Fgeneralplus_gpl951xx.cpp), plus individual pages such as [the 2018 Sega set](https://mdk.cab/game/segapet1): cross-check names and revisions. The old/new source paths split the results; neither listing alone is a complete census.
- [Arcade Italia's driver search](https://adb.arcadeitalia.net/lista_mame.php?arcade_only=0&current_version=0&game_sourcefile=generalplus_gpl951xx.cpp): includes historical entries. Its [pink DICE_V1 `punij1pk` record](https://adb.arcadeitalia.net/dettaglio_mame.php?game_name=punij1pk) ends at MAME 0.288 and is absent from the audited current source. Its dump is `punij1m` except for 168 bytes at 0x6E000–0x6FFFF, so it is not another revision; the Punirunes profile lists it, and it is excluded from the 42-set census.
- Planet Emulation's [2018](https://www.planetemu.net/en/rom/mame-roms-merged/segapet1), [2019](https://www.planetemu.net/en/rom/mame-roms-merged/segapet2) and [DX](https://www.planetemu.net/en/rom/mame-roms-merged/segaptdx) entries cross-check family names. Its 2019 CRCs (`e223eabf`, `25605da6`) differ from current MAME (`a5f2cd07`, `3776c81a`). The `mocchiri-pet-nyanko` profile lists current MAME's two fingerprints and those of two tested local dumps, which differ from them.

Database button counts describe MAME's configured inputs. A generic `base` map does not mean a toy has no controls, and a reused arcade map does not establish physical buttons or a joystick. MAME's preliminary status is separate from this emulator's compatibility.

## No profile yet

None of these exact dumps was available locally during this audit. Parent/clone relationships alone are insufficient to reuse accessory wiring.

| Game or revision | MAME sets | Next verification needed |
| --- | --- | --- |
| Pocket Room: Sanrio Characters | `pockrmsr` | Physical controls and accessory requirements; debug map only. |
| Mocchifuwa Pet, set 2 | `segapet3a` | Compare with tested set 1 before sharing its profile; the ears and face of set 1 are verified. |
| Mazemaze Mix! Puni Tapi-chan | `bubltea` | Three surface buttons plus the straw noted by MAME; identify straw signals and verify button roles. |
| Sumikko Friend | `smkfrnd` | Check original instructions and all interactive accessories against firmware. The shared `segapet2` map does not verify the device's controls. |

## Known gaps in shipped profiles

These entries have specific missing or experimental controls. Platform limitations apply only to the platforms named.

| Profile | MAME sets matched by SHA1 | Remaining verification or limitation |
| --- | --- | --- |
| `monster-ball-gachitto` | `pokgoget` | Monster Ball Go!'s linked mode is missing: it listens to a video to unlock courses. The first Gachitto game has no such mode. |
| `sumikko-dx` | `smkguras`, `smkgurasa` | Actual device is Water DX. Tilt, shake and upside-down controls are missing. |
| `tamagotchi-smart` | `tamasmrt`, `tamasmrta` | Device linking is missing in the browser. Touch, Home, simulated microphone, movement and removable TamaSma Cards are available. |
| `punirunes-punitomo` | `punifrnd` | Visitors from Takara Tomy's videos are missing: the microphone would have to receive a tone code around 12 kHz from the soundtrack, for example from an audio file the user opens; the codes and whether video compression keeps them intact are untested. Device linking is missing in the browser. |
| `scsa-d-ark` | `teriermn` | SCSA D-Ark. Boot and controls verified against firmware, replays and the official manual; card slashing is missing. |

## Local firmware checks

All contacts of the Mocchimaruzu pets are active-low GPIO B inputs. Roles were read from the samplers and checked by replay in setup, the menus, a minigame and the bath:

| Profile | Left cheek | Nose | Right cheek | Other |
| --- | --- | --- | --- | --- |
| `mocchiri-pet` | B1, B2 | B3 | B4, B5 | – |
| `mocchiri-pet-nyanko` | B2 | B3 | B4 | Paws B1, B5 |
| `mocchifuwa-pet` | B1 | B3 | B4 | Ears B2, B5 |

The hamsters accept either contact of a cheek. The firmware reacts to the ears only when both contacts close, so one button drives the pair. MAME's B2–B5 map does not match these roles.

## Refreshing the census

The audit script reads local reference source and compares only the main SPI ROM SHA1, excluding secondary EEPROMs. It reports `Shipped` or `Missing`; these are profile-presence states, not gameplay verdicts.

```powershell
./scripts/audit-profiles.ps1 | Where-Object Status -ne Shipped | Format-Table MameSet, Status
./scripts/audit-profiles.ps1 -ReferenceSource path/to/generalplus_gpl951xx.cpp -CsvPath artifacts/profile-audit.csv
```

To try a draft, copy `profiles/gpl951xx/*.json` into a separate directory, add the desired draft JSON and pass that directory with `--profiles`; it needs no family folder. Retain the single default profile. See [profile configuration](../INPUT_PROFILES.md). Promote a draft only after checking startup, physical control roles and required accessories with ROM replays and original instructions.

Validation includes device-input regression checks, profile catalog loading, automatic selection and setup replays. Draft profiles are excluded from application packaging.
