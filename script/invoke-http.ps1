# Optional HTTP adapter for repository capture/check tools. The game starts its own server.
[CmdletBinding()]
param(
    [string]$Command = 'eval',
    [string]$Code, [string]$Source, [string]$GameDir,
    [string]$BaseUrl = 'http://127.0.0.1:8771',
    [string]$Key, [switch]$Shift, [switch]$Ctrl, [switch]$Alt, [switch]$Gui,
    [int]$HoldMilliseconds = 0, [string]$Text, [string]$Name,
    [int]$WaitMilliseconds = 5000, [long]$Since = 0
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if ($Source -and -not $GameDir) {
    $GameDir = (& dotnet msbuild (Join-Path $root 'src/InkboundAccess.csproj') -nologo -getProperty:GameDir).Trim()
    if ($LASTEXITCODE -ne 0) { throw 'Could not determine GameDir.' }
}
$parameters = @{ Uri = $BaseUrl + '/' + $Command; TimeoutSec = 20 }
if ($Command -in @('eval', 'wait')) {
    if ([bool]$Code -eq [bool]$Source) { throw 'Supply exactly one of -Code or -Source.' }
    if ($Command -eq 'wait' -and -not $Code) { throw 'Wait requires a boolean expression with -Code.' }
}
$temporaryFiles = @()
try {
    if ($Command -in @('eval', 'wait')) {
        if ($Code) {
            $body = @{ code = $Code; timeout = $WaitMilliseconds } | ConvertTo-Json -Compress
            $parameters.Method = 'Post'
            $parameters.ContentType = 'application/json; charset=utf-8'
            $parameters.Body = [Text.Encoding]::UTF8.GetBytes($body)
            $response = Invoke-RestMethod @parameters
            if (-not $response.ok) { throw $response.error }
            $response.data | ConvertTo-Json -Depth 64
            return
        }
        $process = Get-Process -Name Inkbound -ErrorAction Stop
        $debugRoot = Join-Path $GameDir 'BepInEx/config/InkboundAccess/debug'
        $session = (Get-ChildItem -LiteralPath $debugRoot -Directory -Filter "$($process.Id)-*" |
            Where-Object { Test-Path (Join-Path $_.FullName 'session.json') } |
            Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1).FullName
        if (-not $session) { throw 'No active diagnostic session metadata found.' }
        $activeModule = Get-Content -LiteralPath (Join-Path $session 'module.json') -Raw | ConvertFrom-Json
        $queryDir = Join-Path $session 'queries'
        [void][IO.Directory]::CreateDirectory($queryDir)
        $assembly = Join-Path $queryDir ('InkboundQuery_' + [Guid]::NewGuid().ToString('N') + '.dll')
        $temporaryFiles = @($assembly, ($assembly + '.rsp'))
        $Source = (Resolve-Path -LiteralPath $Source).ProviderPath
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
