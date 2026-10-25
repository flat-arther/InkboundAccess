# Local game-thread diagnostics. Use -Start once, then issue commands while Inkbound stays open.
[CmdletBinding()]
param(
    [ValidateSet('ping', 'state', 'tree', 'key', 'text', 'speech', 'logs', 'probe', 'wait', 'window')]
    [string]$Command = 'state',
    [string]$GameDir,
    [switch]$Start,
    [int]$GameProcessId,
    [string]$Key,
    [switch]$Shift, [switch]$Ctrl, [switch]$Alt, [switch]$Gui,
    [ValidateRange(0, 2000)][int]$HoldMilliseconds = 0,
    [string]$Text = '',
    [long]$Since = 0,
    [string]$ProbeSource,
    [string]$ProbeType = 'InkboundProbe',
    [string]$WaitForRoot,
    [string]$WaitForFocus,
    [string]$WaitForScene,
    [ValidateSet('hidden', 'visible')][string]$Visibility = 'hidden',
    [ValidateRange(3, 120)][int]$TimeoutSeconds = 15
)

$ErrorActionPreference = 'Stop'
$hasWait = $WaitForRoot -or $WaitForFocus -or $WaitForScene
if ($Command -eq 'wait' -and -not $hasWait) { throw 'Supply -WaitForRoot, -WaitForFocus or -WaitForScene.' }
if ($hasWait -and $Command -notin @('wait', 'state', 'key')) {
    throw 'Wait conditions are supported with state, key and wait commands.'
}
$root = Split-Path $PSScriptRoot -Parent
if (-not $GameDir) {
    $project = Join-Path $root 'src\InkboundAccess\InkboundAccess.csproj'
    $output = & dotnet msbuild $project -nologo -getProperty:GameDir
    if ($LASTEXITCODE -ne 0) { throw 'Could not determine GameDir.' }
    $GameDir = ($output -join "`n").Trim()
}
$GameDir = (Resolve-Path -LiteralPath $GameDir).ProviderPath
if ($Start) {
    if (Get-Process -Name Inkbound -ErrorAction SilentlyContinue) {
        throw 'Inkbound is already running. Close it before starting a debug session.'
    }
    $previous = $env:INKBOUND_ACCESS_DEBUG
    try {
        $env:INKBOUND_ACCESS_DEBUG = '1'
        Start-Process -FilePath (Join-Path $GameDir 'steamclient_loader.exe') -WorkingDirectory $GameDir -WindowStyle Hidden
    } finally {
        $env:INKBOUND_ACCESS_DEBUG = $previous
    }
}

$debugRoot = Join-Path $GameDir 'BepInEx\config\InkboundAccess\debug'
$deadline = [DateTime]::UtcNow.AddSeconds($(if ($Start) { 60 } else { 3 }))
$session = $null
do {
    $processes = @(Get-Process -Name Inkbound -ErrorAction SilentlyContinue | Where-Object {
        (-not $GameProcessId -or $_.Id -eq $GameProcessId) -and
        [string]::Equals((Split-Path $_.Path -Parent), $GameDir, [StringComparison]::OrdinalIgnoreCase)
    })
    if ($processes.Count -gt 1) { throw 'Multiple game processes found. Supply -GameProcessId.' }
    if ($processes.Count -eq 1 -and (Test-Path -LiteralPath $debugRoot)) {
        $gameProcess = $processes[0]
        $candidates = @(Get-ChildItem -LiteralPath $debugRoot -Directory -Filter "$($gameProcess.Id)-*" |
            Sort-Object LastWriteTimeUtc -Descending)
        foreach ($candidate in $candidates) {
            $metadata = Join-Path $candidate.FullName 'session.json'
            if (Test-Path -LiteralPath $metadata) {
                $info = Get-Content -LiteralPath $metadata -Raw -Encoding UTF8 | ConvertFrom-Json
                if ($info.protocol -eq 1 -and $info.pid -eq $gameProcess.Id -and
                    [DateTime]::Parse($info.startedUtc).ToUniversalTime() -ge $gameProcess.StartTime.ToUniversalTime()) {
                    $session = $candidate.FullName
                    break
                }
            }
        }
    }
    if (-not $session) { Start-Sleep -Milliseconds 100 }
} while (-not $session -and [DateTime]::UtcNow -lt $deadline)
if (-not $session) { throw 'No live debug bridge found. Launch with scripts\debug-game.ps1 -Start.' }

$request = @{
    command = $(if ($Command -eq 'wait') { 'state' } else { $Command })
    key = $Key
    shift = [bool]$Shift; ctrl = [bool]$Ctrl; alt = [bool]$Alt; gui = [bool]$Gui
    holdMilliseconds = $HoldMilliseconds
    text = $Text
    since = $Since
    visibility = $Visibility
}
if ($Command -eq 'probe') {
    if (-not $ProbeSource) { throw 'Supply -ProbeSource pointing to a C# file with public static string Run().' }
    $source = (Resolve-Path -LiteralPath $ProbeSource).ProviderPath
    $framework = Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.7.2'
    if (-not (Test-Path -LiteralPath $framework)) { throw 'The .NET Framework 4.7.2 targeting pack is required.' }
    $dotnetRoot = Split-Path (Get-Command dotnet).Source -Parent
    $sdk = Get-ChildItem -LiteralPath (Join-Path $dotnetRoot 'sdk') -Directory |
        Where-Object { $_.Name -match '^\d+\.\d+\.\d+$' } |
        Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    if (-not $sdk) { throw 'A .NET SDK is required to compile probes.' }
    $probeDir = Join-Path $session 'probes'
    [void][IO.Directory]::CreateDirectory($probeDir)
    $assembly = Join-Path $probeDir ('InkboundProbe_' + [Guid]::NewGuid().ToString('N') + '.dll')
    $responseFile = $assembly + '.rsp'
    $references = @(
        (Join-Path $framework 'mscorlib.dll'),
        (Join-Path $framework 'System.dll'),
        (Join-Path $framework 'System.Core.dll'),
        (Join-Path $GameDir 'BepInEx\plugins\InkboundAccess\InkboundAccess.dll')
    )
    foreach ($dll in Get-ChildItem -LiteralPath (Join-Path $GameDir 'Inkbound_Data\Managed') -Filter '*.dll') {
        $replacement = Join-Path $framework $dll.Name
        $facade = Join-Path $framework ('Facades\' + $dll.Name)
        if (Test-Path -LiteralPath $replacement) { $references += $replacement }
        elseif (Test-Path -LiteralPath $facade) { $references += $facade }
        else { $references += $dll.FullName }
    }
    $references += @(Get-ChildItem -LiteralPath (Join-Path $GameDir 'BepInEx\core') -Filter '*.dll' |
        ForEach-Object { $_.FullName })
    $lines = @('/nologo', '/target:library', '/nostdlib+', '/langversion:latest', ('/out:"' + $assembly + '"'))
    $lines += @($references | Select-Object -Unique | ForEach-Object { '/reference:"' + $_ + '"' })
    $lines += '"' + $source + '"'
    [IO.File]::WriteAllLines($responseFile, [string[]]$lines, [Text.UTF8Encoding]::new($false))
    $compilerOutput = & dotnet (Join-Path $sdk.FullName 'Roslyn\bincore\csc.dll') /noconfig "@$responseFile" 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Probe compilation failed:`n$($compilerOutput -join "`n")" }
    $request.assembly = $assembly
    $request.type = $ProbeType
}

function Invoke-DebugRequest([hashtable]$Payload, [DateTime]$Deadline) {
    $Payload.expiresUtc = $Deadline.ToString('o')
    $id = [Guid]::NewGuid().ToString('N')
    $requestPath = Join-Path $session "$id.request.json"
    $temporary = "$requestPath.tmp"
    $responsePath = Join-Path $session "$id.response.json"
    try {
        $json = $Payload | ConvertTo-Json -Depth 8 -Compress
        if ([Text.Encoding]::UTF8.GetByteCount($json) -gt 65536) { throw 'Request exceeds 64 KiB.' }
        [IO.File]::WriteAllText($temporary, $json, [Text.UTF8Encoding]::new($false))
        [IO.File]::Move($temporary, $requestPath)
        while (-not (Test-Path -LiteralPath $responsePath)) {
            if ([DateTime]::UtcNow -ge $Deadline) {
                throw 'Debug command timed out. A command already executing cannot be cancelled; inspect state before retrying.'
            }
            Start-Sleep -Milliseconds 50
        }
        $response = Get-Content -LiteralPath $responsePath -Raw -Encoding UTF8 | ConvertFrom-Json
        if (-not $response.ok) { throw $response.error }
        return $response.data
    } finally {
        foreach ($path in @($temporary, $requestPath, $responsePath)) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
        }
    }
}

$deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
$result = Invoke-DebugRequest $request $deadline
while ($hasWait) {
    $matches = (-not $WaitForRoot -or ($result.path.Count -gt 0 -and $result.path[0] -ceq $WaitForRoot)) -and
        (-not $WaitForFocus -or $result.focused.id -ceq $WaitForFocus) -and
        (-not $WaitForScene -or $result.scene -ceq $WaitForScene)
    if ($matches) { break }
    if ([DateTime]::UtcNow -ge $deadline) {
        throw "State wait timed out. Last scene: $($result.scene); focus path: $($result.path -join ' / ')."
    }
    Start-Sleep -Milliseconds 100
    $result = Invoke-DebugRequest @{ command = 'state' } $deadline
}
$result | ConvertTo-Json -Depth 30
