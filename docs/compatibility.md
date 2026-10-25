# Runtime compatibility

Inkbound ships stripped `mscorlib`, `System`, `System.Core` and `Mono.Security`. Stock BepInEx fails in the
preloader without the unstripped versions in `BepInEx\UnstrippedLibs`, which Doorstop loads via
`dll_search_path_override`.

The community InkboundModEnabler plugin also patches `MonoTlsProviderFactory.CreateDefaultProviderImpl` so
HTTPS keeps working with the unstripped libs. Testing showed no TLS errors without that patch. If online
features break, port that patch first.

Prism picks its backend at startup. If the screen reader quits mid-game, the next `Say` re-selects a
backend. A screen reader started after the game is only picked up by calling `ScreenReader.SelectBackend()`.
