# Audio backend checks

Run commands from the repository root.


Run on Windows x64 with an available output device:

```powershell
dotnet run --project tests/Audio/AudioChecks.csproj
```

The checks use the shipped native DLL and all 33 real cue files, with master volume muted.
They cover decoding failures, property round trips, playback/resume/end/restart, native 3D controls,
concurrent calls, tag controls, queued playback/cancellation, positional pan/pitch/distance mixing,
listener loss, partial catalog failures and disposal with live sounds. Only Unity value math is stubbed.

An in-game startup check is also required after changing interop: launch with steamclient_loader.exe,
confirm `[audio] miniaudio initialized` and absence of audio errors in BepInEx/LogOutput.log,
then close the test game. The standalone checks cannot establish Unity/Mono native DLL resolution.
