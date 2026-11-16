# Native audio bridge

Ported from Dos2Access's `ositools/Miniaudio/` and `Extender/Client/Access/AudioPlayer`.
The same miniaudio 0.11.25 and stb_vorbis sources are vendored here. `native/miniaudio/Bridge.c` provides an opaque C ABI;
managed callers never allocate or marshal miniaudio structures. The decoder owns a copy of encoded data
until sound destruction. Engine and decoder calls are serialized by the managed AudioPlayer worker.

The bridge stores caller volume and pan separately, translating them into equal-power channel gains
using miniaudio's default balance stage and a common gain. Newly loaded sounds start at center
with 0.707 gain per channel. Changing volume preserves pan and changing pan preserves caller volume;
the exported getters return the caller values. Source channel layouts remain unchanged.

Build with `scripts/build-miniaudio.ps1` from the repository root (MSVC x64 tools required).
The resulting DLL goes directly into `src/native/`; deploy with `scripts/deploy.ps1`.
Keep the included binary synchronized with `native/miniaudio/Bridge.c`. No network access is needed to rebuild.

Upstream source SHA-256 hashes, matching Dos2Access's setup-miniaudio.ps1:

| File | SHA-256 |
| --- | --- |
| native/miniaudio/vendor/miniaudio.h | e9e742f8c4d7cdd0fc81ba7f1c47b719d98d45e0138849aa0ec1e574d554a1ee |
| native/miniaudio/vendor/extras/stb_vorbis.c | c8daf8d9f0dad818a1cb6c9194eeb4503b63b8cbf8c744efc12942f3d679f686 |
| native/miniaudio/vendor/LICENSE | cf00884e3bae1ec7b49e96bc014079f5b4c803987586b894ac431779927c67b3 |

miniaudio and stb_vorbis are distributed under their public-domain license alternatives.
The complete license texts remain in `native/miniaudio/vendor/LICENSE` and `native/miniaudio/vendor/extras/stb_vorbis.c` and are also shipped
in the plugin's native/LICENSES directory.
