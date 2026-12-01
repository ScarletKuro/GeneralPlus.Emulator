# Implementation provenance

The managed core was ported against a standalone C++ implementation derived from MAME. Source headers retain the original component attribution; full applicable notices are in `THIRD_PARTY_NOTICES.md`. Original C++ filenames in source comments record provenance and are not build dependencies. MAME reference revision: `ef4b85092f1b3709ddca0ee74ce5cc5de5d2793e`.

Reference-derived helpers and arguments that were inactive in C++ are retained where appropriate. Future removals should check their original contracts rather than assuming an unused managed argument is a missing port.

The independent SPI/XIP bootstrap is separately written host code. It reads a documented image header and enters the cartridge's startup routine. It embeds neither a vendor BIOS implementation nor a captured machine-state handoff. A boot-image fingerprint is retained solely for native checkpoint identity compatibility.

GMMan's [punitapichan-notes](https://github.com/GMMan/punitapichan-notes) was consulted as a research reference for GPL951xx hardware, SPI/XIP header structure and pointers to programming documentation. Its files are not redistributed in this repository. The upstream repository does not currently declare a license; this acknowledgement does not assign one to its contents. Licenses for incorporated third-party implementations remain listed separately in `THIRD_PARTY_NOTICES.md`.

Default tests construct synthetic instruction sequences, memory patterns and archive records in code. Optional differential and software-level runners consume paths explicitly supplied by the caller. No external fixtures, proprietary images, generated captures or historical investigation logs are distributed.

The ADPCM36 predictor table comes from the attributed MIT-licensed research listed in the notices. Some coefficients remain provisional. Correct integer behavior relative to the reference does not establish exact physical-hardware fidelity for every mode.

John-K's [a1800_codec](https://github.com/John-K/a1800_codec) and its [technical reference](https://github.com/John-K/a1800_codec/blob/main/Codec.md) are additional research resources for GeneralPlus A1800 audio. The project provides a Rust encoder/decoder and documents a fixed-point subband codec, distinct from the IMA ADPCM and ADPCM36 paths currently implemented here. Its Cargo manifest declares Apache-2.0. No implementation or test assets from that project are incorporated here; its relevance to particular GPL951xx software remains to be established.

The desktop frontend owns board wiring and external host controls. The core exposes generic GPIO, ADC, interrupt, timing and persistence behavior. GUI/audio scheduling and buffering are frontend concerns. No game RAM patches are used to force progress.

Managed save storage now uses the independently implemented [compact container](SAVE_FORMAT.md), containing flash differences and the existing native RTC/checkpoint payloads. Disk layout intentionally differs from the C++ full-flash and sidecar layout. Legacy input remains supported; native export for differential checks is confined to synthetic test helpers. CPU, peripheral and checkpoint state semantics are unchanged.

The Basic Fun board profiles and SPI descrambling derive from MAME's `src/mame/handheld/generalplus_gpl951xx.cpp`. The I80 interface and external LCD behavior derive from `src/devices/machine/generalplus_gpl951xx_soc.cpp` and `src/mame/handheld/unknown_bftetris_lcdc.cpp`, BSD-3-Clause, copyright David Haywood. Firmware execution supplies screen contents and gameplay; no game RAM patches or copied boot snapshots are used. GPIO straps, flash identities and screen wiring are profile data. The original C++ port did not expose this external LCD path, so wide/I80 sessions use the documented managed checkpoint extension while existing native sessions keep their format.

Internal MADC channels 6/7 model the bandgap and LDOV50 supply monitor identified in MAME's register descriptions. The 12-bit left-aligned conversion and selectable 1.50–1.65 V reference scaling were cross-checked against firmware battery measurement arithmetic. Supply defaults to 3 V; this is a bounded electrical model, without battery discharge. Display synchronization GPIO wiring is inferred from firmware polling sequences. These additions are independently implemented and apply in both BIOS modes.
