# Builds and installs Inkbound Access, including BepInEx and its required runtime libraries.
# Usage: .\deploy.ps1 [-GameDir <path>] [-Configuration Debug|Release] [-NoRestore] [-ModuleOnly]
[CmdletBinding()]
param(
    [ValidateNotNullOrEmpty()]
    [string]$GameDir,

    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',

    [switch]$NoRestore,

    [switch]$ModuleOnly
)

$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    if (-not $ModuleOnly -and (Get-Process -Name Inkbound -ErrorAction SilentlyContinue)) {
        throw 'Close Inkbound before deploying; installation replaces files used by the game.'
    }
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        throw 'Install the .NET SDK, then run deploy.ps1 again. See https://dotnet.microsoft.com/download.'
    }

    # Resolve the same project property used by the build, including GamePath.user.props.
    $properties = @()
    if ($PSBoundParameters.ContainsKey('GameDir')) {
        $properties += "-p:GameDir=$((Resolve-Path -LiteralPath $GameDir).ProviderPath)"
    }
    $output = & dotnet msbuild (Join-Path $PSScriptRoot 'src\InkboundAccess.csproj') -nologo -getProperty:GameDir @properties
    if ($LASTEXITCODE -ne 0) { throw "Could not determine GameDir (MSBuild exit code $LASTEXITCODE)." }
    $effectiveGameDir = ($output -join "`n").Trim()
    if ([string]::IsNullOrWhiteSpace($effectiveGameDir)) { throw 'MSBuild returned an empty GameDir.' }
    foreach ($file in @('Inkbound.exe', 'Inkbound_Data\Managed\Assembly-CSharp.dll')) {
        if (-not (Test-Path -LiteralPath (Join-Path $effectiveGameDir $file) -PathType Leaf)) {
            throw "Inkbound was not found at '$effectiveGameDir'. Specify -GameDir or set GamePath.user.props."
        }
    }

    $runtimeFiles = @(
        'winhttp.dll', 'doorstop_config.ini',
        'BepInEx\core\BepInEx.dll', 'BepInEx\core\BepInEx.Preloader.dll',
        'BepInEx\core\0Harmony.dll', 'BepInEx\core\BepInEx.Harmony.dll',
        'BepInEx\core\HarmonyXInterop.dll', 'BepInEx\core\Mono.Cecil.dll',
        'BepInEx\core\Mono.Cecil.Mdb.dll', 'BepInEx\core\Mono.Cecil.Pdb.dll',
        'BepInEx\core\Mono.Cecil.Rocks.dll', 'BepInEx\core\MonoMod.RuntimeDetour.dll',
        'BepInEx\core\MonoMod.Utils.dll',
        'BepInEx\UnstrippedLibs\mscorlib.dll', 'BepInEx\UnstrippedLibs\System.dll',
        'BepInEx\UnstrippedLibs\System.Core.dll', 'BepInEx\UnstrippedLibs\Mono.Security.dll'
    )
    $missing = @($runtimeFiles | Where-Object {
        -not (Test-Path -LiteralPath (Join-Path $effectiveGameDir $_) -PathType Leaf)
    })
    $configPath = Join-Path $effectiveGameDir 'doorstop_config.ini'
    $config = if (Test-Path -LiteralPath $configPath -PathType Leaf) { Get-Content -LiteralPath $configPath -Raw } else { '' }
    $configured = $config -match '(?im)^\s*enabled\s*=\s*true\s*$' -and
        $config -match '(?im)^\s*target_assembly\s*=\s*BepInEx[\\/]core[\\/]BepInEx\.Preloader\.dll\s*$' -and
        $config -match '(?im)^\s*dll_search_path_override\s*=\s*BepInEx[\\/]UnstrippedLibs\s*$'
    if ($missing.Count -gt 0 -or -not $configured) {
        Write-Host 'Installing BepInEx and the required unstripped Unity libraries...'
        & (Join-Path $PSScriptRoot 'script\install-bepinex.ps1') -GameDir $effectiveGameDir
    } else {
        Write-Host 'BepInEx and the required runtime libraries are already installed.'
    }

    & (Join-Path $PSScriptRoot 'script\build.ps1') -GameDir $effectiveGameDir -Configuration $Configuration -NoRestore:$NoRestore -ModuleOnly:$ModuleOnly
    Write-Host 'Deployment complete. Launch Inkbound through Steam.'
} finally {
    Pop-Location
}
