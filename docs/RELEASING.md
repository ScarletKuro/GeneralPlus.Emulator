# Releasing

Pushing a version tag releases it:

```console
git tag 1.2.0
git push origin 1.2.0
```

The tag must be a SemVer 2.0.0 version with no prefix, such as `1.2.0` or
`1.3.0-beta.1`. The **Release** workflow (`.github/workflows/release.yml`)
then:

1. checks the tag is a version that has no release yet;
2. runs the CI workflow (`ci.yml`) on the tagged commit: every check that needs no game images. It also builds the desktop archives with
   that version (`scripts/publish-player.ps1`, two each for Windows, Linux and macOS)
   and starts each packed app, the tools archive (`scripts/publish-tools.ps1`)
   and the Ghidra extension (`scripts/publish-ghidra.ps1`);
3. builds the Android app with that version (`ApplicationDisplayVersion`) and a
   version code that grows with every release run (`ApplicationVersion`), signed
   with the release key;
4. publishes a GitHub release for the tag with the APK, the desktop, tools and Ghidra archives and the commits since
   the nearest earlier version tag. A version with a pre-release part is
   published as a pre-release.

A tag pushed before the workflow existed, or whose release failed (a missing
secret, say), can be released from the Actions tab: **Release** → **Run
workflow**, with the tag. A tag push runs the workflow file of the tagged
commit; this runs the one on the default branch, against the tag's code.

## Desktop archives

Each system builds its own, as Native AOT cannot compile for another one. The
JIT and Native AOT builds are separate downloads, `GeneralPlus-jit-*` and
`GeneralPlus-nativeaot-*`. To make one locally (`-NativeAot` for the second):

```powershell
./scripts/publish-player.ps1 -Output artifacts/player -Version 1.2.0 -SmokeTest
```

The JIT build is one self-contained file, precompiled (ReadyToRun): it is larger, but
the first seconds of a game have fewer gaps in the sound. The macOS app is
signed ad hoc, which Apple silicon requires; without a paid Apple developer account
it cannot be notarized, so macOS asks users to allow it. The Windows executables are
unsigned.

## Tools archive

`GeneralPlus-tools-*.zip` holds save migration, the debugger and Replay. They are ordinary .NET
programs, so one archive serves every system; users install the .NET runtime themselves. The
archive's guide is [`tool/README.md`](../tool/README.md). To make it locally:

```powershell
./scripts/publish-tools.ps1 -Output artifacts/tools -Version 1.2.0
```

## Ghidra extension

`GeneralPlus-ghidra12.2-*.zip` holds only our module, for users to install into their own Ghidra. An
extension belongs to one Ghidra version, which is part of its name. CI packs it without Ghidra, so after
changing the module, compare it with the CPU and try the archive in a real Ghidra:

```powershell
./scripts/check-ghidra.ps1 -Ghidra C:/path/to/ghidra -JavaHome C:/path/to/jdk
./scripts/publish-ghidra.ps1 -Output artifacts/tools -Version 1.2.0 -Ghidra C:/path/to/ghidra -JavaHome C:/path/to/jdk
```

When a new Ghidra is released, run both with it (the second with `-GhidraVersion`), then change that
parameter's default and the version in the [module's guide](../tool/GeneralPlus.Ghidra/README.md).

## Android signing key

Android installs an update only over an app signed with the same key, and
uninstalling first deletes the app's saves. Every release is therefore signed
with one long-lived key, kept as repository secrets (Settings → Secrets and
variables → Actions):

| Secret | Value |
|---|---|
| `ANDROID_KEYSTORE_BASE64` | the keystore file, base64-encoded |
| `ANDROID_KEYSTORE_PASSWORD` | the keystore password |
| `ANDROID_KEY_ALIAS` | the key's alias |
| `ANDROID_KEY_PASSWORD` | the key's password |

Create the key once with the JDK's `keytool`, and keep the file and its
passwords backed up outside the repository; a lost key means users must
uninstall to update:

```console
keytool -genkeypair -v -keystore generalplus-release.keystore -alias generalplus -keyalg RSA -keysize 4096 -validity 10000
```

Encode it for the secret (PowerShell):

```powershell
[Convert]::ToBase64String([IO.File]::ReadAllBytes("generalplus-release.keystore")) | Set-Clipboard
```

Builds outside the release workflow (CI, local builds) are signed with the
machine's debug key; they install side by side only after uninstalling a
release build.
