# Installs stock BepInEx 5 into the game, plus the unstripped core libs Inkbound needs.
# Usage: .\scripts\install-bepinex.ps1 [-GameDir <path>]
#
# Inkbound ships stripped mscorlib/System/System.Core/Mono.Security, which BepInEx's preloader can't run on
# (missing Module.GetPEKind, ILookup, Trace.Listeners, ...). We take the unstripped Unity 2021.3.29 builds from the
# Inkbound Modding Community package and point Doorstop at them. Their InkboundModEnabler plugin is NOT installed.
param(
    [string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Inkbound"
)

$ErrorActionPreference = "Stop"
$bepinexUrl = "https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.5/BepInEx_win_x64_5.4.23.5.zip"
$communityUrl = "https://github.com/Inkbound-Modding-Community/InkboundModEnabler/releases/download/v1.3.0/InkboundBepInEx_v1.3.0.zip"
$unstripped = @("mscorlib.dll", "System.dll", "System.Core.dll", "Mono.Security.dll")

$tmp = Join-Path ([IO.Path]::GetTempPath()) "inkbound-bepinex-$([Guid]::NewGuid())"
New-Item -ItemType Directory $tmp | Out-Null
try {
    Invoke-WebRequest $bepinexUrl -OutFile "$tmp\bepinex.zip"
    Expand-Archive "$tmp\bepinex.zip" -DestinationPath $GameDir -Force
    New-Item -ItemType Directory -Force "$GameDir\BepInEx\plugins" | Out-Null

    Invoke-WebRequest $communityUrl -OutFile "$tmp\community.zip"
    Expand-Archive "$tmp\community.zip" -DestinationPath "$tmp\community"
    $libs = New-Item -ItemType Directory -Force "$GameDir\BepInEx\UnstrippedLibs"
    foreach ($lib in $unstripped) { Copy-Item "$tmp\community\BepInEx\UnstrippedLibs\$lib" $libs }

    $cfg = "$GameDir\doorstop_config.ini"
    (Get-Content $cfg) -replace '^dll_search_path_override =.*$', 'dll_search_path_override = BepInEx\UnstrippedLibs' |
        Set-Content $cfg -Encoding ascii
    Write-Host "BepInEx installed to $GameDir"
} finally {
    Remove-Item $tmp -Recurse -Force
}
