# Managed source organization

- Put each class, struct, record and interface in its own matching file.
- Put partial implementations in `Type.Subsystem.cs`, following `Gpl951xx.Dma.cs`.
- Keep private nested helper types in an owning partial file such as `SpgSoundProcessor.AudioTimer.cs`; preserve their visibility.
- Keep methods and control flow readable and multiline.
- Before removing unused reference-derived members or arguments, check the production C++ implementation. Preserve members unused there too, and record the reason in `REFERENCE_AUDIT.md`. Fix missing managed call paths when C++ actively uses them.
