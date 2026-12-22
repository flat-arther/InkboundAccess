# Tests the installed settings, widgets and muted native audio without launching the game.
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'compile-diagnostic.ps1')
$output = Join-Path $root 'tests/UI/bin/settings'
[void][IO.Directory]::CreateDirectory($output)
$exe = Join-Path $output 'SettingsChecks.exe'
Build-DiagnosticAssembly $GameDir (Join-Path $root 'tests/UI/SettingsChecks.cs') $exe
$response = $exe + '.rsp'
[IO.File]::WriteAllLines($response, [string[]]([IO.File]::ReadAllLines($response) -replace '/target:library', '/target:exe'))
$dotnetRoot = Split-Path (Get-Command dotnet).Source -Parent
$sdk = Get-ChildItem (Join-Path $dotnetRoot 'sdk') -Directory |
    Where-Object Name -Match '^\d+\.\d+\.\d+$' | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
& dotnet (Join-Path $sdk.FullName 'Roslyn/bincore/csc.dll') /noconfig "@$response"
if ($LASTEXITCODE -ne 0) { throw 'Settings check compilation failed.' }
[IO.File]::WriteAllText((Join-Path $output 'SettingsChecks.runtimeconfig.json'),
    '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
foreach ($library in 'loadstar.dll', 'Loadstar.Net.dll') {
    Copy-Item -LiteralPath (Join-Path $GameDir "BepInEx/plugins/InkboundAccess/$library") -Destination $output -Force
}
Push-Location $root
try {
    & dotnet $exe $GameDir $root
    if ($LASTEXITCODE -ne 0) { throw 'Settings checks failed.' }
} finally { Pop-Location }
