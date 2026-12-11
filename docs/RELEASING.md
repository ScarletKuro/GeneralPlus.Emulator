# Releasing

Releases are made by the **Release** workflow (`.github/workflows/release.yml`),
started by hand from the Actions tab with a version such as `1.2.0` or
`1.3.0-beta.1` (SemVer 2.0.0). It:

1. checks the version and that its tag (the version itself, such as `1.2.0`) does not exist yet;
2. runs the CI workflow (`ci.yml`): every check that needs no game images;
3. builds the Android app with that version (`ApplicationDisplayVersion`) and a
   version code that grows with every release run (`ApplicationVersion`), signed
   with the release key;
4. tags the commit and publishes a GitHub release with the APK and the commits
   since the previous version tag. A version with a pre-release part is
   published as a pre-release.

## Signing key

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
