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
if (Get-Process -Name Inkbound -ErrorAction SilentlyContinue) {
    throw 'Close Inkbound before installing BepInEx.'
}
if (-not (Test-Path -LiteralPath (Join-Path $GameDir 'Inkbound.exe') -PathType Leaf)) {
    throw "Inkbound was not found at '$GameDir'. Specify -GameDir."
}
$bepinexUrl = "https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.5/BepInEx_win_x64_5.4.23.5.zip"
$communityUrl = "https://github.com/Inkbound-Modding-Community/InkboundModEnabler/releases/download/v1.3.0/InkboundBepInEx_v1.3.0.zip"
$unstripped = @("mscorlib.dll", "System.dll", "System.Core.dll", "Mono.Security.dll")

$tmp = Join-Path ([IO.Path]::GetTempPath()) "inkbound-bepinex-$([Guid]::NewGuid())"
New-Item -ItemType Directory $tmp | Out-Null
try {
    Invoke-WebRequest $bepinexUrl -OutFile "$tmp\bepinex.zip" -UseBasicParsing
    Expand-Archive "$tmp\bepinex.zip" -DestinationPath "$tmp\bepinex"
    Invoke-WebRequest $communityUrl -OutFile "$tmp\community.zip" -UseBasicParsing
    Expand-Archive "$tmp\community.zip" -DestinationPath "$tmp\community"
    foreach ($lib in $unstripped) {
        if (-not (Test-Path -LiteralPath "$tmp\community\BepInEx\UnstrippedLibs\$lib" -PathType Leaf)) {
            throw "Downloaded runtime package is missing $lib. No game files were changed."
        }
    }

    # Preserve existing Doorstop options (including opt-in debugging), changing only required settings.
    $cfg = Join-Path $GameDir 'doorstop_config.ini'
    $config = if (Test-Path -LiteralPath $cfg) { Get-Content -LiteralPath $cfg -Raw } else {
        Get-Content -LiteralPath "$tmp\bepinex\doorstop_config.ini" -Raw
    }
    foreach ($setting in @('enabled', 'target_assembly', 'dll_search_path_override')) {
        if ($config -notmatch "(?m)^\s*$setting\s*=") {
            throw "Doorstop configuration is missing '$setting'. No game files were changed."
        }
    }
    $config = $config -replace '(?m)^\s*enabled\s*=.*$', 'enabled = true'
    $config = $config -replace '(?m)^\s*target_assembly\s*=.*$', 'target_assembly = BepInEx\core\BepInEx.Preloader.dll'
    $config = $config -replace '(?m)^\s*dll_search_path_override\s*=.*$', 'dll_search_path_override = BepInEx\UnstrippedLibs'
    Get-ChildItem -LiteralPath "$tmp\bepinex" | Where-Object { $_.Name -ne 'doorstop_config.ini' } |
        Copy-Item -Destination $GameDir -Recurse -Force
    New-Item -ItemType Directory -Force "$GameDir\BepInEx\plugins" | Out-Null
    $libs = New-Item -ItemType Directory -Force "$GameDir\BepInEx\UnstrippedLibs"
    foreach ($lib in $unstripped) { Copy-Item "$tmp\community\BepInEx\UnstrippedLibs\$lib" $libs }

    Set-Content -LiteralPath $cfg -Value $config -Encoding ascii
    Write-Host "BepInEx installed to $GameDir"
} finally {
    # $tmp is the absolute, uniquely created child of the system temp directory above.
    Remove-Item -LiteralPath $tmp -Recurse -Force
}
