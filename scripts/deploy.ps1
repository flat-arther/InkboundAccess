# Builds Inkbound Access and installs it directly through the project's DeployToGame target.
# Usage: .\scripts\deploy.ps1 [-GameDir <path>] [-Configuration Debug|Release] [-NoRestore] [-ModuleOnly]
# Without -GameDir, uses Directory.Build.props (including GamePath.user.props).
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
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'src\InkboundAccess.csproj'

Push-Location $root
try {
    $properties = @()
    if ($PSBoundParameters.ContainsKey('GameDir')) {
        $resolvedGameDir = (Resolve-Path -LiteralPath $GameDir).ProviderPath
        $properties += "-p:GameDir=$resolvedGameDir"
    }

    # Ask MSBuild for the effective path so script defaults and machine-specific props cannot disagree.
    $gamePathOutput = & dotnet msbuild $project -nologo -getProperty:GameDir @properties
    if ($LASTEXITCODE -ne 0) { throw "Could not determine GameDir (MSBuild exit code $LASTEXITCODE)." }
    $effectiveGameDir = ($gamePathOutput -join "`n").Trim()
    if ([string]::IsNullOrWhiteSpace($effectiveGameDir)) { throw 'MSBuild returned an empty GameDir.' }

    $gameAssembly = Join-Path $effectiveGameDir 'Inkbound_Data\Managed\Assembly-CSharp.dll'
    if (-not (Test-Path -LiteralPath $gameAssembly -PathType Leaf)) {
        throw "Inkbound assemblies not found at '$effectiveGameDir'. Specify -GameDir or set GamePath.user.props."
    }
    if (-not (Test-Path -LiteralPath (Join-Path $effectiveGameDir 'BepInEx') -PathType Container)) {
        throw "BepInEx is not installed at '$effectiveGameDir'. Run scripts\install-bepinex.ps1 first."
    }
    if (-not $ModuleOnly -and (Get-Process -Name Inkbound -ErrorAction SilentlyContinue)) {
        throw 'Close Inkbound before deploying; the running game locks the plugin DLL.'
    }

    # MSBuild may remove an old destination before failing to replace it. Check creation rights first,
    # so a sandbox/access denial cannot turn a working installation into a missing plugin.
    $pluginDir = Join-Path $effectiveGameDir 'BepInEx\plugins\InkboundAccess'
    $probe = Join-Path $pluginDir ('.deploy-write-check-' + [Guid]::NewGuid().ToString('N'))
    try {
        [void][IO.Directory]::CreateDirectory($pluginDir)
        $probeStream = [IO.File]::Open($probe, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        $probeStream.Dispose()
        Remove-Item -LiteralPath $probe -Force
    } catch {
        throw "Cannot write to '$pluginDir'. Deployment stopped before building or replacing installed files. $($_.Exception.Message)"
    }

    if ($ModuleOnly) { $properties += '-p:ModuleOnly=true' }
    $buildArgs = @('build', $project, '--configuration', $Configuration) + $properties
    if ($NoRestore) { $buildArgs += '--no-restore' }
    & dotnet @buildArgs
    if ($LASTEXITCODE -ne 0) {
        throw "Build or installation failed (exit code $LASTEXITCODE). Check the output above; copying requires write access to the game's BepInEx\plugins folder."
    }
    Write-Host "Installed Inkbound Access to $(Join-Path $effectiveGameDir 'BepInEx\plugins\InkboundAccess')"
} finally {
    Pop-Location
}
