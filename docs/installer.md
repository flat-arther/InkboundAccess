# Windows installer and release process

Download InkboundAccessSetup.exe from [Releases](https://github.com/flat-arther/InkboundAccess/releases).
Close the game first. Setup looks for Steam app 1062810 in every configured library.
If needed, browse to the folder containing Inkbound.exe. Launch the game through Steam afterward.

Setup follows the Windows display language (English, French, German, Japanese or Simplified Chinese)
and falls back to English. Release notes retain their published wording. Use Tab or Shift+Tab to
navigate, Space or Enter to activate buttons, and Escape to close. The status and changes boxes
support selection and copying. Setup uses Windows accessibility and has no speech engine.

| Control | English shortcut |
| --- | --- |
| Installation directory | Alt+D |
| Browse | Alt+B |
| Status | Alt+S |
| Changes since your installed version | Alt+C |
| Install / Update / Repair or Recover | Alt+I / Alt+U / Alt+R |
| Uninstall | Alt+N |
| Visit Patreon | Alt+P |
| Close | Alt+L |

Uninstall opens a confirmation dialog with **Also remove my mod settings and custom key bindings**
unchecked. Press Space on the checkbox to toggle it. Choose Uninstall to confirm or press
Escape to cancel. Cancel is the default button. Each new confirmation starts unchecked.

For offline use put the matching release ZIP beside the EXE. Keep both filenames unchanged.
The installer checks the local archive against the hash built into the EXE, or checks an online
download against the release asset digest. Stable builds skip prereleases. A test build only
queries its own tag. Download a matching new installer if a package schema changes.

## File ownership

The package contains the Release deployment, stock BepInEx, Doorstop and four unstripped libraries.
Setup merges the three required Doorstop settings and records ownership in
`BepInEx/plugins/InkboundAccess/installed.json`. It rejects conflicting shared runtime binaries.
Manual installations can be adopted by installing over them. Back up local mod edits first.
Repair reinstalls package files. Updates remove obsolete owned files whose hashes still match.
Removal keeps player settings by default. Opting in deletes only `BepInEx/config/inkbound.access.cfg`,
`BepInEx/config/InkboundAccess/InputBindings.json` and their `.bak` copies in the same transaction.
Game saves, tutorial profiles and other mods stay intact. Shared runtime files remain when
another plugin or patcher is present. If setup is interrupted, use Recover before continuing.
The undo file in the game folder is removed after a successful operation.

## Publishing

Use Windows with Inkbound installed, the game closed, a .NET 10 or newer SDK and authenticated
GitHub CLI with repository write access. Run from the repository root.

1. For a stable release, finalize the changelog and matching plugin and project versions on the
   main merge commit. For a temporary test, stay on beta and keep versions unchanged.
2. Run `./script/start-release.ps1` on clean main, or `./script/start-release.ps1 -TestTag setup-test-1`
   on clean beta using a unique number. The script builds and installs Release, packages the
   declared files, runs installer tests, uploads a draft, and pushes the branch and annotated tag
   atomically. Use `./deploy.ps1` afterward to restore a development host.
3. The tag workflow checks ancestry, version, source commit and the ZIP checksum in the tag.
   It runs the tests on GitHub Windows, publishes the self-contained x64 EXE, verifies all three
   assets, then makes the draft public. Only stable versions become latest. A bare tag without
   its prepared draft cannot publish. If GitHub registers no tag run within one minute,
   the initiating script runs the same publisher locally. A queued or failed run prevents
   that fallback. Inspect the draft and workflow logs before retrying failures.
   To retry an unpublished draft, run **Publish Inkbound Access** from main in GitHub Actions
   and supply the existing annotated tag. The workflow checks out the tagged commit and
   verifies the original package checksum. Keep the original tag and ZIP unchanged.
   On the exact release commit, `./script/publish-release.ps1 -Tag setup-test-1 -VerifyPublished`
   downloads and verifies an existing release without publishing anything.
4. To retire a temporary release, delete its GitHub release and corresponding test tag.
   Never reuse a published version tag.

The game-dependent build stays local because compilation needs proprietary game assemblies.
No runner needs access to a developer workstation. The ZIP takes its plugin file list from
the Release deployment target in `src/InkboundAccess.csproj`. Keep pinned archive hashes,
runtime sources and notices current when changing dependencies.

## Checks

Run `./script/build-release.ps1` and then
`dotnet run --project tests/InstallerTests -c Release -- tools/local/release/InkboundAccess-0.5.0-win-x64.zip stable (git rev-parse HEAD) 0.5.0`
with the current version. Tests use a temporary Steam library and game directory. They cover
translation keys and placeholders, release identity, package contents, updates, recovery, rollback,
repair, conflicts and removal. For a published test, replace stable with its test tag and pass
`-p:TestTag=setup-test-1` before the argument separator and `--live` at the end. This checks
local Steam detection and downloads the public package without modifying the detected game.
