# Select an isolated, forced-offline tutorial profile for the NEXT Steam launch.
[CmdletBinding()]
param(
    [ValidateSet('New','Use','Normal','Status')][string]$Action = 'Status',
    [ValidatePattern('^[a-zA-Z0-9_-]{1,64}$')][string]$Name,
    [string]$GameDir
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
if (!$GameDir) {
    $GameDir = (& dotnet msbuild (Join-Path $repo 'src/InkboundAccess.csproj') -nologo -getProperty:GameDir | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or !$GameDir) { throw 'Could not resolve the installed game directory.' }
}
$resolvedGame = (Resolve-Path -LiteralPath $GameDir).ProviderPath
$configDir = Join-Path $resolvedGame 'BepInEx/config/InkboundAccess'
$profiles = Join-Path $configDir 'tutorial-profiles'
$marker = Join-Path $configDir 'tutorial-profile.txt'
if ($Action -eq 'Status') {
    if (Test-Path -LiteralPath $marker) {
        $selected = [IO.File]::ReadAllText($marker).Trim()
        Write-Output "Next launch: isolated offline tutorial profile '$selected'."
    } else { Write-Output 'Next launch: normal progress (no tutorial test profile selected).' }
    if (Get-Process Inkbound -ErrorAction SilentlyContinue) { Write-Output 'The running game keeps the profile it started with.' }
    return
}
if (Get-Process Inkbound -ErrorAction SilentlyContinue) { throw 'Close Inkbound before changing tutorial test profiles.' }
if ($Action -eq 'Normal') {
    if (Test-Path -LiteralPath $marker) { Remove-Item -LiteralPath $marker }
    Write-Output 'Normal progress selected for the next Steam launch. Test saves were retained.'
    return
}
if (!$Name) {
    if ($Action -eq 'Use') { throw 'Specify -Name for an existing test profile.' }
    $Name = 'prologue-' + [DateTime]::Now.ToString('yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0,6)
}
$target = [IO.Path]::GetFullPath((Join-Path $profiles $Name))
$expectedParent = [IO.Path]::GetFullPath($profiles).TrimEnd('\') + '\'
if (!$target.StartsWith($expectedParent, [StringComparison]::OrdinalIgnoreCase)) { throw 'Profile path is outside the test profile directory.' }
if ($Action -eq 'New') {
    if (Test-Path -LiteralPath $target) { throw 'That profile already exists. Use -Action Use to resume it, or choose a new name.' }
    [void][IO.Directory]::CreateDirectory($target)
} elseif (!(Test-Path -LiteralPath $target -PathType Container)) { throw 'Test profile does not exist.' }
[void][IO.Directory]::CreateDirectory($configDir)
[IO.File]::WriteAllText($marker, $Name, [Text.UTF8Encoding]::new($false))
Write-Output "Isolated offline tutorial profile '$Name' selected for the next Steam launch."
Write-Output "Test save directory: $target"
Write-Output 'Launch through Steam. The main menu identifies test mode. To return, close the game and run this script with -Action Normal.'
