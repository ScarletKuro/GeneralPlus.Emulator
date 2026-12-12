# Profile verification backlog

Updated: 2026-12-12. This backlog lists missing profiles, unverified controls and known input gaps. Fully supported games belong in the [compatibility list](COMPATIBILITY.md) and are omitted here.

| State | Sets | Meaning |
| --- | ---: | --- |
| Draft profile only | 6 | Four opt-in profiles, excluded from application builds |
| No profile | 16 | Controls or board configuration still need investigation |
| Shipped profile with input gaps | 9 | Seven profiles with specific missing or experimental controls |

Counts refer to MAME ROM sets, including revisions of the same game.

## Sources and discrepancies

- [Current MAME driver](https://github.com/mamedev/mame/blob/master/src/mame/handheld/generalplus_gpl951xx.cpp): set names, SPI fingerprints, GPIO maps and board configuration. The audited source has SHA256 `1A6190BB3485F606D28F95FEE9BDE5AE2DB40D2E86A5C97D24828E546F356332`. The sibling C++ repository's `reference/generalplus_gpl951xx.cpp` contains the same 42 set IDs.
- [MDK's legacy driver listing](https://mdk.cab/driver/tvgames%252Fgeneralplus_gpl951xx.cpp) and [new driver listing](https://mdk.cab/driver/handheld%252Fgeneralplus_gpl951xx.cpp), plus individual pages such as [the 2018 Sega set](https://mdk.cab/game/segapet1): cross-check names and revisions. The old/new source paths split the results; neither listing alone is a complete census.
- [Arcade Italia's driver search](https://adb.arcadeitalia.net/lista_mame.php?arcade_only=0&current_version=0&game_sourcefile=generalplus_gpl951xx.cpp): includes historical entries. Its [pink DICE_V1 `punij1pk` record](https://adb.arcadeitalia.net/dettaglio_mame.php?game_name=punij1pk) ends at MAME 0.288 and is absent from the audited current source. Reconcile its dump fingerprint before counting it as another revision; it is excluded from the 42-set census.
- Planet Emulation's [2018](https://www.planetemu.net/en/rom/mame-roms-merged/segapet1), [2019](https://www.planetemu.net/en/rom/mame-roms-merged/segapet2) and [DX](https://www.planetemu.net/en/rom/mame-roms-merged/segaptdx) entries cross-check family names. Its 2019 CRCs (`e223eabf`, `25605da6`) differ from current MAME (`a5f2cd07`, `3776c81a`). Draft fingerprints use current MAME, not those older images.

Database button counts describe MAME's configured inputs. A generic `base` map does not mean a toy has no controls, and a reused arcade map does not establish physical buttons or a joystick. MAME's preliminary status is separate from this emulator's compatibility.

## Draft profiles: gameplay remains unverified

These are under `profiles/drafts/`, outside the top-level profile glob loaded and packaged by the applications. They have no effect on automatic selection unless explicitly copied into a custom profile directory. All pins below are active-low GPIO B.

| Game | MAME sets | Draft profile | Evidence and remaining work |
| --- | --- | --- | --- |
| Mocchiri Pet Mocchimaruzu, 2018 | `segapet1`, `segapet1a` | `mocchiri-pet-draft` | MAME maps B2/B3/B4/B5. Verify physical roles, startup and all activities; ADC5 is unspecified. No matching local ROM was available for this audit. |
| Mocchiri Pet Mocchimaruzu DX | `segaptdx` | `mocchiri-pet-dx-draft` | Same MAME digital map, separate revision fingerprint. Physical roles and ADC5 need verification. No matching local ROM available. |
| Mocchiri Pet Mocchimaruzu, 2019 | `segapet2`, `segapet2a` | `mocchiri-pet-2019-draft` | MAME labels B2/B3/B4/B5 Left/OK/Right/Cancel. Verify against the device and ROM; ADC5 is unspecified. No matching local ROM available. |
| Fuwatcho Uncho, lavender | `flufflav` | `fuwatcho-uncho-draft` | Local ROM boots. Its ordinary sampler reads B5/B6, not all four buttons in MAME's reused map. Physical button roles, toilet lever and microphone wiring remain unverified. |

The [official 2018 product announcement](https://www.sega.jp/topics/detail/180926_goods_1/) confirms cheek/nose squeeze controls, but does not establish a role for every MAME pin. Do not copy the newer model's wiring into these drafts. Happinet's [product announcement](https://prtimes.jp/main/html/rd/p/000000590.000031422.html) confirms a small/large flush lever and microphone interaction; two digital inputs alone are incomplete.

## No profile yet

None of these exact dumps was available locally during this audit. Parent/clone relationships alone are insufficient to reuse accessory wiring.

| Game or revision | MAME sets | Next verification needed |
| --- | --- | --- |
| Punirunes, HXR-1 board | `punirunea` | Physical board and finger sensor wiring. Its assigned arcade input map is a placeholder. |
| Punirunes, Japanese DICE_V1 and MAIN_V2 boards | `punij1m`, `punij1pu`, `punij2pk` | Confirm three face buttons and finger contact/directions on each board before adding these fingerprints to the European profile. |
| Punirunes Punitomo Tsuushin | `punifrnd` | Finger controls plus the link feature noted in MAME. |
| Punirunes Punistarz | `punistar` | Device instructions and firmware input handlers; MAME has only a debug map. |
| Pixel Stars Dreamhouse | `pixlstar` | Button wiring and display/board configuration; debug input map only. |
| Tamagotchi Smart | `tamasmrt`, `tamasmrta` | Identify all physical inputs and accessory interfaces from instructions/firmware; debug map only. |
| Terriermon | `teriermn` | Establish the exact retail device, physical controls and firmware handlers. The database title alone is insufficient. |
| Pocket Room: Sanrio Characters | `pockrmsr` | Physical controls and accessory requirements; debug map only. |
| Kiratto Pri-Chan Design Palette | `dsgnpal` | Verify MAME's six B0–B5 buttons, ADC5 and `ROT270` presentation. The current profile schema permits only four primary buttons. |
| Mocchifuwa Pet, set 2 | `segapet3a` | Compare with tested set 1 before sharing its profile; complete ear-input verification. |
| Mazemaze Mix! Puni Tapi-chan | `bubltea` | Three surface buttons plus the straw noted by MAME; identify straw signals and verify button roles. |
| 218-in-1 handheld, pink | `pink218` | ROM loading needs MAME's separate `init_pink218` transform. Then verify display and controls; a JSON profile alone cannot add the missing loader behavior. |
| Sumikko Friend | `smkfrnd` | Check original instructions and all interactive accessories against firmware. The shared `segapet2` map does not verify the device's controls. |

## Known gaps in shipped profiles

These entries have specific missing or experimental controls. Platform limitations apply only to the platforms named.

| Profile | MAME sets matched by SHA1 | Remaining verification or limitation |
| --- | --- | --- |
| `monster-ball` | `pokeissh` | Browser and Android lack microphone input. |
| `monster-ball-gachitto` | `pokgoget`, `pokebala` | Browser and Android lack microphone input. |
| `monster-ball-mecha-nage` | `pokemech` | Desktop motion/capture remains experimental; other frontends lack these inputs. |
| `kenshi-no-michi` | `kenshino` | Sword controls are desktop-only. |
| `sumikko-dx` | `smkguras`, `smkgurasa` | Actual device is Water DX. Tilt, shake and upside-down controls are missing. |
| `sumikko-catch` | `smkcatch` | Desktop stick identity/movement remains experimental; other frontends lack it. |
| `mocchifuwa-pet` | `segapet3` | New partial profile: three face inputs; ear controls missing. Boot/setup checked, gameplay remains unverified. |

## Local firmware checks

Mocchifuwa Pet set 1 (`3487C7B42E1B818AC1FE3A9429320519574CA4AC`): sampler `0x07fa79` reads B3 for the nose/OK; `0x07fb71` separately reads B1 and B4. Replays exercised all three pins, confirmed B4 changes the month and B3 advances to the day. B1's role beyond the left-cheek input remains to be checked in gameplay, so its label does not promise a generic decrement action. Another debounced input routine at `0x07fc6d` reads B2/B5; their individual physical roles are unconfirmed and neither is exposed yet. The [official Sega description](https://www.sega.jp/topics/detail/200825_2/) establishes nose, cheeks and ear opening/closing controls. It does not justify treating ear movement as a generic joystick or assuming a motor interface.

Fuwatcho Uncho (`5FFB140BF8E4608B5420A649AEDE3946923F6DAC`): sampler `0x03f5c8` reads GPIO B at `0x03f5d0`, XORs and masks `0x0060`, establishing active-low B5/B6 ordinary inputs. Boot/title screenshots do not prove physical roles or lever operation; its profile remains a draft.

## Refreshing the census

The audit script reads local reference source and compares only the main SPI ROM SHA1, excluding secondary EEPROMs. It reports `Shipped`, `Draft` or `Missing`; these are profile-presence states, not gameplay verdicts.

```powershell
./scripts/audit-profiles.ps1 | Where-Object Status -ne Shipped | Format-Table MameSet, Status, DraftProfile
./scripts/audit-profiles.ps1 -ReferenceSource path/to/generalplus_gpl951xx.cpp -CsvPath artifacts/profile-audit.csv
```

To try a draft, copy the top-level shipped profiles into a separate directory, then add the desired draft JSON and pass that directory with `--profiles`. Retain the single default profile. See [profile configuration](INPUT_PROFILES.md). Promote a draft only after checking startup, physical control roles and required accessories with ROM replays and original instructions.

Audit validation: the existing device-input regression suite passed; the actual profile catalog accepted all 18 shipped and four draft JSON definitions together; automatic profile selection and setup input were replayed with the local Mocchifuwa ROM; the web profile-copy target included the new shipped profile and excluded drafts. These checks do not certify gameplay or untested ROM revisions.
