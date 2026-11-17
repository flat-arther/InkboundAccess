# Audio backend checks

Run commands from the repository root.


Run on Windows x64 with an available output device:

```powershell
dotnet run --project tests/Audio/AudioChecks.csproj
```

The checks use the shipped native DLL and every catalog cue file, with master volume muted.
They cover decoding failures, property round trips, playback/resume/end/restart, native 3D controls,
concurrent calls, tag controls, queued playback/cancellation, positional pan/pitch/distance mixing,
listener loss, partial catalog failures and disposal with live sounds. Only Unity value math is stubbed.

For pan-curve changes, run the offline renderer from an x64 Visual Studio Developer PowerShell:

```powershell
cl /nologo /O2 /MT /TC /W3 tests/Audio/Panning.c /Fonative/miniaudio/obj/Panning.obj /Fenative/miniaudio/obj/Panning.exe
./native/miniaudio/obj/Panning.exe
```

Run `scripts/build-miniaudio.ps1` first to create the object directory and rebuild the shipped DLL,
then deploy with `scripts/deploy.ps1`. The renderer includes the production bridge and checks actual
stereo output at five pan positions, two volumes and both property-setting orders, using mono and
unequal stereo sources. It uses an engine without an output device, so it cannot produce audible sound.

An in-game startup check is also required after changing interop: launch Inkbound through Steam,
confirm `[audio] miniaudio initialized` and absence of audio errors in BepInEx/LogOutput.log,
then close the test game. The standalone checks cannot establish Unity/Mono native DLL resolution.
