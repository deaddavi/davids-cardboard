# Contributing to David's Cardboard

Thanks for taking the time to contribute! Bug reports, documentation fixes and focused pull requests are all welcome.

## Getting started

1. Fork and clone the repository.
2. Install the prerequisites:
   - **Server:** Windows 10/11, [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). Optional: [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases) for the virtual gamepad.
   - **Android:** JDK 17 and the Android SDK (platform 35, build-tools 34.0.0). The Gradle wrapper (8.10.2) is included.
3. Build and test before changing anything:

```powershell
# server tests (core + server test projects)
dotnet build server\DavidsCardboard.sln -c Release --nologo
dotnet test server\DavidsCardboard.sln -c Release --no-build --nologo

# Android JVM tests + debug APK
cd android
.\gradlew.bat testDebugUnitTest assembleDebug --console=plain
```

## Project conventions

- **Language.** Code, identifiers and documentation are in English. Code comments follow the existing style of the file (most are in Italian); user-facing strings of the Android app and the web dashboard are in Italian, so keep new labels consistent with the existing ones.
- **Binding engine parity.** `BindingEngine` and `KeyCatalog` exist in both C# (`server/src/DavidsCardboard.Core`) and Kotlin (`android/app/src/main/java/com/davidscardboard/app/core`). A behaviour change must be applied to both and covered by tests on both sides.
- **Single source of truth.** The default profile lives only in `shared/default-profile.json`; do not duplicate it in the server or app projects.
- **Warnings are errors.** The .NET projects enable `TreatWarningsAsErrors`; keep the build warning-free.
- **Comments and docs.** Match the style of the surrounding code (concise comments explaining *why*). Update the relevant page in `docs/` and `CHANGELOG.md` when behaviour or configuration changes.
- **No personal data.** Do not commit real IP addresses, device serials, usernames, logs, APKs, keys or builds. Use documentation placeholders such as `192.168.1.20`.

## Pull requests

- Keep changes focused and explain the motivation in the PR description (what changed, why, how it was tested).
- Add or update tests for new behaviour and bug fixes.
- Make sure both test suites pass locally; CI runs them on every push and pull request.
- Reference related issues (`Fixes #12`).
- For UI changes, attach a screenshot or short clip if possible (no personal information in the frame).
- By contributing you agree that your contributions are licensed under the [MIT License](LICENSE).

## Reporting bugs

Open an issue using the bug report template and include:

- what you expected and what happened;
- steps to reproduce;
- server logs (`dotnet run` output or the console window);
- `GET /api/status` output if relevant;
- Windows version, .NET version, phone model and Android version;
- whether ViGEmBus is installed.

Please remove personal information (LAN IPs, usernames, device serials) from logs and screenshots.

## Security issues

Do **not** open a public issue for security problems. Follow [SECURITY.md](SECURITY.md).
