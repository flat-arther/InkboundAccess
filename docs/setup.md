# Setup and deployment

Install the .NET SDK, install Inkbound through Steam, then close the game and run from the repository root:

```powershell
.\deploy.ps1
```

The root script installs BepInEx 5 x64 and the required unstripped Unity core libraries when missing,
configures Doorstop, then builds and installs the BepInEx host, reloadable mod, symbols, Prism, miniaudio, sound files,
licenses and localization assets to `<game>\BepInEx\plugins\InkboundAccess\`.
Initial runtime installation and NuGet restore require internet access. A complete runtime installation
is reused; repair preserves unrelated Doorstop settings and existing mod configuration.
The community package supplies only core libraries; its InkboundModEnabler plugin is not installed.
Full deployment requires Inkbound to be closed; module-only deployment reuses the installed host
and runtime while the game is running. The script does not launch the game.

For subsequent development builds, `.\deploy.ps1` reuses the installed runtime setup.
`dotnet build` also installs directly. The full build installs both
`InkboundAccess.Host.dll` and `InkboundAccess.dll`. To deploy managed changes with Inkbound
running, use `deploy.ps1 -ModuleOnly` and follow the [reload workflow](debugging.md). Decompilation with `.\script\decompile.ps1`
is optional for source inspection and is not required to build or play.

If the game isn't at the default Steam path, create `GamePath.user.props` next to `Directory.Build.props`:

```xml
<Project><PropertyGroup><GameDir>D:\SteamLibrary\steamapps\common\Inkbound</GameDir></PropertyGroup></Project>
```

Pass the same path to the scripts with `-GameDir`.
Deployment reads `GamePath.user.props` when `-GameDir` is omitted. Use `-Configuration Release` for a
Release build, or `-NoRestore` to reuse already restored dependencies. Deployment requires write access to the
installation folder; the script reports a failed installation rather than staging elsewhere.

The x64 `inkbound_miniaudio.dll` is included. To rebuild it after changing the native bridge, run
`.\script\build-miniaudio.ps1` with Visual Studio C++ x64 build tools installed, then deploy the mod.
Its static CRT avoids an additional runtime dependency. Vendored headers preserve the Dos2Access version;
ordinary managed builds need no download or C++ compiler.

Launch the game through Steam.

See [debugging.md](debugging.md) for live development and verification.
