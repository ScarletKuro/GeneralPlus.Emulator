# Managed source organization

- Put each class, struct, record and interface in its own matching file.
- Put partial implementations in `Type.Subsystem.cs`, following `Gpl951xx.Dma.cs`.
- Keep private nested helper types in an owning partial file such as `SpgSoundProcessor.AudioTimer.cs`; preserve their visibility.
- Keep methods and control flow readable and multiline.
- Before removing unused reference-derived members or arguments, check the production C++ implementation. Preserve members unused there too, and record the reason in `docs/REFERENCE_AUDIT.md`. Fix missing managed call paths when C++ actively uses them.

## Repository layout

- `global.json` may select Microsoft.Testing.Platform as the test runner. Do not add SDK-version pins or SDK-selection settings unless explicitly requested by the user.
- Production projects belong under `src/`; test projects belong under `tests/`.
- Standalone command-line utilities belong under `tool/`.
- Build and repository-maintenance scripts belong under `scripts/`; implementation documentation belongs under `docs/`.
- Declare needed build settings directly in each `.csproj`; omit redundant SDK defaults. Do not add `Directory.Build.props` or `Directory.Build.targets`.
- Use normal project `bin/` and `obj/` outputs; verification scripts may select `artifacts/` explicitly.
