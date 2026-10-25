# Setup and deployment

1. `.\scripts\install-bepinex.ps1`
2. `.\scripts\decompile.ps1`
3. Close the game, then run `.\scripts\deploy.ps1`. It builds and installs the plugin, symbols, Prism and
   miniaudio, sound files, licenses and localization assets to `<game>\BepInEx\plugins\InkboundAccess\`.
   `dotnet build` also installs directly.

If the game isn't at the default Steam path, create `GamePath.user.props` next to `Directory.Build.props`:

```xml
<Project><PropertyGroup><GameDir>D:\SteamLibrary\steamapps\common\Inkbound</GameDir></PropertyGroup></Project>
```

Pass the same path to the scripts with `-GameDir`.
`deploy.ps1` also reads `GamePath.user.props` when `-GameDir` is omitted. Use `-Configuration Release` for a
Release build, or `-NoRestore` to reuse already restored dependencies. Deployment requires write access to the
installation folder; the script reports a failed installation rather than staging elsewhere.

The x64 `inkbound_miniaudio.dll` is included. To rebuild it after changing the native bridge, run
`.\scripts\build-miniaudio.ps1` with Visual Studio C++ x64 build tools installed, then deploy the mod.
Its static CRT avoids an additional runtime dependency. Vendored headers preserve the Dos2Access version;
ordinary managed builds need no download or C++ compiler.

Launch the game with `<game>\steamclient_loader.exe`, with the working directory set to the game directory.

See [debugging.md](debugging.md) for live development and verification.
