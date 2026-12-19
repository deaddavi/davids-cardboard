# AGENTS.md

Guidance for AI coding agents working on **David's Cardboard**.

## Use subagents

- **Delegate independent work to subagents.** Split tasks that do not share files or state: codebase exploration, Android vs. server changes, test coverage expansion, documentation lookups and independent code review.
- **Run independent subagents in parallel** (for example: one reviewing server changes while another runs Android tests), then verify and integrate their results yourself.
- **Keep dependent work in the main session:** edits to the same files, builds that lock the same output directory, and git/release operations.
- Give every subagent enough context to work standalone: relevant paths, the requirement, the exact commands to run, and the expected deliverable.
- Treat subagent output as a report to verify, not as proof: rerun the relevant build/tests before claiming work is complete.

## Project conventions

- Layout: `server/` (.NET 8 Windows companion), `android/` (Kotlin + Compose viewer), `shared/` (shared default profile), `docs/` (English documentation), `scripts/` (smoke test).
- Documentation (README, `docs/`, CHANGELOG, etc.) is in English. Code comments follow the existing style of the surrounding code (most current comments are in Italian), while the Android app UI and the web dashboard UI stay in Italian.
- Commands:
  - Server build: `dotnet build server\DavidsCardboard.sln -c Release --nologo`
  - Server tests: `dotnet test server\DavidsCardboard.sln -c Release --no-build --nologo`
  - Android tests + APK (from `android/`): `.\gradlew.bat testDebugUnitTest assembleDebug --console=plain --no-daemon`
- Never commit build outputs, local settings files or real IP addresses/secrets.
