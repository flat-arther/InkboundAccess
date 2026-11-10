# Runtime compatibility

Inkbound ships stripped `mscorlib`, `System`, `System.Core` and `Mono.Security`. Stock BepInEx fails in the
preloader without the unstripped versions in `BepInEx\UnstrippedLibs`, which Doorstop loads via
`dll_search_path_override`.

The installed unstripped `System.dll` defaults to Mono BTLS, which is unavailable in this Unity runtime.
Without a compatibility patch, managed TLS throws `TLS Support not available` and the game stalls before
the main menu waiting for its WebSocket connection, even though authentication has succeeded.
`Core/TlsCompatibility.cs` patches `MonoTlsProviderFactory.CreateDefaultProviderImpl` to select UnityTLS
when supported. Explicit requests for other providers retain the original behavior. This follows the
community [InkboundModEnabler compatibility fix](https://github.com/Inkbound-Modding-Community/InkboundModEnabler/blob/main/InkboundModEnabler/InkboundModEnabler.cs);
the community plugin itself is not installed. Reflection is necessary for internal Mono BCL types absent
from the .NET Framework reference assemblies.

For a startup stall, use the debug bridge with `scripts/probes/InspectStartup.cs` to inspect authentication,
WebSocket availability and the actual TLS provider. Also read the game's `logfile.log` next to `Player.log`;
its loading waits and WebSocket errors are not all forwarded to BepInEx.

Prism picks its backend at startup. If the screen reader quits mid-game, the next `Say` re-selects a
backend. A screen reader started after the game is only picked up by calling `ScreenReader.SelectBackend()`.
