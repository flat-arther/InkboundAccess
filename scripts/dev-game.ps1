# Steam-compatible HTTP dev client. -Code is an arbitrary C# method body returning JSON-compatible data.
[CmdletBinding()]
param(
    [ValidateSet('health', 'state', 'tree', 'speech', 'logs', 'eval', 'module', 'reload', 'wait', 'input', 'type', 'focus', 'nav', 'gui', 'typeinfo', 'screenshot')][string]$Command = 'state',
    [string]$Code,
    [string]$Source,
    [string]$Key,
    [switch]$Shift,
    [switch]$Ctrl,
    [switch]$Alt,
    [switch]$Gui,
    [ValidateRange(0, 2000)][int]$HoldMilliseconds = 0,
    [string]$Text,
    [string]$Name,
    [ValidateRange(1, 10000)][int]$WaitMilliseconds = 5000,
    [string]$GameDir,
    [switch]$Enable,
    [switch]$Disable,
    [switch]$Start,
    [switch]$Background,
    [switch]$Mute,
    [int]$GameProcessId,
    [long]$Since = 0
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if ($Enable -and $Disable) { throw 'Choose -Enable or -Disable.' }
if ($Disable -and $Start) { throw '-Start enables a dev session; it cannot be combined with -Disable.' }
if ($Background -and -not ($Start -or $Enable)) { throw '-Background requires -Start or -Enable.' }
if ($Mute -and -not ($Start -or $Enable)) { throw '-Mute requires -Start or -Enable.' }
if (-not $GameDir) {
    $output = & dotnet msbuild (Join-Path $root 'src/InkboundAccess.csproj') -nologo -getProperty:GameDir
    if ($LASTEXITCODE -ne 0) { throw 'Could not determine GameDir.' }
    $GameDir = ($output -join "`n").Trim()
}
$GameDir = (Resolve-Path -LiteralPath $GameDir).ProviderPath
$config = Join-Path $GameDir 'BepInEx/config/InkboundAccess'
$marker = Join-Path $config 'devserver.enabled'
$hiddenMarker = Join-Path $config 'devserver.hidden'
$muteMarker = Join-Path $config 'devserver.muted'
if ($Enable -or $Disable -or $Start) {
    if (Get-Process -Name Inkbound -ErrorAction SilentlyContinue) {
        throw 'Close Inkbound before changing dev-session startup settings or launching it.'
    }
    [void][IO.Directory]::CreateDirectory($config)
    if ($Disable) {
        if (Test-Path -LiteralPath $marker) { Remove-Item -LiteralPath $marker }
    } else { [IO.File]::WriteAllText($marker, 'Opt-in HTTP development session; remove this file to disable.') }
    if ($Background -and -not $Disable) { [IO.File]::WriteAllText($hiddenMarker, 'Hide the game window after mod startup.') }
    elseif (Test-Path -LiteralPath $hiddenMarker) { Remove-Item -LiteralPath $hiddenMarker }
    if ($Mute -and -not $Disable) { [IO.File]::WriteAllText($muteMarker, 'Mute native audio, mod cues and speech for this development session.') }
    elseif (Test-Path -LiteralPath $muteMarker) { Remove-Item -LiteralPath $muteMarker }
    if (-not $Start) {
        Write-Output $(if ($Disable) { 'Dev server disabled for the next launch.' } else { 'Dev server enabled. Launch Inkbound from Steam.' })
        return
    }
    Start-Process -FilePath 'steam://rungameid/1062810' -WindowStyle Hidden
}
$deadline = [DateTime]::UtcNow.AddSeconds($(if ($Start) { 60 } else { 3 }))
$session = $null
do {
    $processes = @(Get-Process -Name Inkbound -ErrorAction SilentlyContinue | Where-Object {
        (-not $GameProcessId -or $_.Id -eq $GameProcessId) -and
        ([string]::IsNullOrEmpty($_.Path) -or [string]::Equals((Split-Path $_.Path -Parent), $GameDir, [StringComparison]::OrdinalIgnoreCase))
    })
    if ($processes.Count -gt 1) { throw 'Multiple game processes found. Supply -GameProcessId.' }
    if ($processes.Count -eq 1) {
        $debugRoot = Join-Path $config 'debug'
        if (Test-Path -LiteralPath $debugRoot) {
            foreach ($candidate in Get-ChildItem -LiteralPath $debugRoot -Directory -Filter "$($processes[0].Id)-*" | Sort-Object LastWriteTimeUtc -Descending) {
                $metadata = Join-Path $candidate.FullName 'session.json'
                $http = Join-Path $candidate.FullName 'http.json'
                if ((Test-Path -LiteralPath $metadata) -and (Test-Path -LiteralPath $http)) {
                    $info = Get-Content -LiteralPath $metadata -Raw -Encoding UTF8 | ConvertFrom-Json
                    if ($info.protocol -eq 1 -and $info.pid -eq $processes[0].Id -and
                        [DateTime]::Parse($info.startedUtc).ToUniversalTime() -ge $processes[0].StartTime.ToUniversalTime()) {
                        $session = $candidate.FullName
                        break
                    }
                }
            }
        }
    }
    if (-not $session) { Start-Sleep -Milliseconds 100 }
} while (-not $session -and [DateTime]::UtcNow -lt $deadline)
if (-not $session) { throw 'No live dev server found. Run scripts/dev-game.ps1 -Enable while closed, then launch from Steam.' }
$connection = Get-Content -LiteralPath (Join-Path $session 'http.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if ($connection.protocol -ne 1 -or $connection.pid -ne $processes[0].Id -or
    $connection.url -notmatch '^http://127\.0\.0\.1:\d+$') { throw 'Invalid dev-server session metadata.' }
$headers = @{ Authorization = 'Bearer ' + $connection.token }
$parameters = @{ Uri = $connection.url + '/' + $Command; Headers = $headers; TimeoutSec = 20 }
$temporaryFiles = @()
try {
    if ($Command -in @('eval', 'wait')) {
        $activeModule = Get-Content -LiteralPath (Join-Path $session 'module.json') -Raw | ConvertFrom-Json
        if ($Command -eq 'wait' -and -not $Code) { throw 'Supply a C# boolean expression with -Code.' }
        if ([bool]$Code -eq [bool]$Source) { throw 'Supply exactly one of -Code (C# method body) or -Source (full InkboundQuery class).' }
        $queryDir = Join-Path $session 'queries'
        [void][IO.Directory]::CreateDirectory($queryDir)
        $assembly = Join-Path $queryDir ('InkboundQuery_' + [Guid]::NewGuid().ToString('N') + '.dll')
        $temporaryFiles = @($assembly, ($assembly + '.rsp'))
        if ($Code) {
            $Source = $assembly + '.cs'
            $temporaryFiles += $Source
            $queryBody = if ($Command -eq 'wait') { "return ($Code);" } else { $Code }
            $query = @'
using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using ShinyShoe;
using InkboundAccess.Diagnostics;
using static InkboundAccess.Diagnostics.DevContext;
public static class InkboundQuery {
    public static object Run() {
'@ + "`n" + $queryBody + "`n    }`n}"
            [IO.File]::WriteAllText($Source, $query, [Text.UTF8Encoding]::new($false))
        } else { $Source = (Resolve-Path -LiteralPath $Source).ProviderPath }
        . (Join-Path $PSScriptRoot 'compile-diagnostic.ps1')
        Build-DiagnosticAssembly $GameDir $Source $assembly (Join-Path $session $activeModule.assembly)
        $body = @{ assembly = [Convert]::ToBase64String([IO.File]::ReadAllBytes($assembly))
            generation = $activeModule.generation
            timeout = $WaitMilliseconds
        } | ConvertTo-Json -Compress
        if ([Text.Encoding]::UTF8.GetByteCount($body) -gt 2097152) { throw 'Query exceeds 2 MiB.' }
        $parameters.Method = 'Post'
        $parameters.ContentType = 'application/json; charset=utf-8'
        $parameters.Body = [Text.Encoding]::UTF8.GetBytes($body)
    } elseif ($Command -in @('reload', 'input', 'type')) {
        if ($Command -eq 'input' -and -not $Key) { throw 'Supply a Unity Input System key with -Key.' }
        $parameters.Method = 'Post'
        $parameters.ContentType = 'application/json; charset=utf-8'
        $parameters.Body = [Text.Encoding]::UTF8.GetBytes((@{
            key = $Key; shift = [bool]$Shift; ctrl = [bool]$Ctrl; alt = [bool]$Alt; gui = [bool]$Gui
            holdMilliseconds = $HoldMilliseconds; text = $Text
        } | ConvertTo-Json -Compress))
    } elseif ($Command -eq 'typeinfo') {
        if (-not $Name) { throw 'Supply a type name with -Name.' }
        $parameters.Uri += '?name=' + [Uri]::EscapeDataString($Name)
    } elseif ($Command -in @('speech', 'logs')) { $parameters.Uri += '?since=' + $Since }
    # Never automatically retry: a timed-out query may already have run.
    $response = Invoke-RestMethod @parameters
    if (-not $response.ok) { throw $response.error }
    $response.data | ConvertTo-Json -Depth 64
} finally {
    foreach ($path in $temporaryFiles) {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
}
