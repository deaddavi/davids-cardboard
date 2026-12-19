## Summary

<!-- What does this pull request change, and why? -->

## Related issues

<!-- e.g. Fixes #12 -->

## Type of change

- [ ] Bug fix
- [ ] New feature
- [ ] Documentation
- [ ] Refactoring / tooling / CI

## How it was tested

<!-- Commands run, devices used, screenshots for UI changes. -->

- [ ] `dotnet test server\DavidsCardboard.sln -c Release` (core + server tests)
- [ ] `cd android; .\gradlew.bat testDebugUnitTest assembleDebug`
- [ ] Smoke test (`scripts\smoke-test.ps1`), if the server or protocol changed
- [ ] Tested on a physical Android device, if the app or viewer changed

## Checklist

- [ ] The change is focused and consistent with the project conventions in `CONTRIBUTING.md`.
- [ ] Binding engine changes are applied to both the C# and Kotlin implementations, with tests.
- [ ] `shared/default-profile.json` is the only copy of the default profile.
- [ ] Documentation (`README.md` / `docs/`) and `CHANGELOG.md` are updated when behaviour or configuration changes.
- [ ] No personal data (real IPs, device serials, paths with usernames), logs, APKs or build outputs are included.
- [ ] The build has no warnings (the .NET projects treat warnings as errors).
