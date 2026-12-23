param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$testRoot = Join-Path $root "tests/Navigation"
. (Join-Path $root 'script/compile-diagnostic.ps1')
$output = Join-Path $testRoot 'bin'
[void][IO.Directory]::CreateDirectory($output)
$exe = Join-Path $output 'TravelChecks.exe'
$bootstrap = Join-Path $output 'Bootstrap.cs'
[IO.File]::WriteAllText($bootstrap, 'internal static class Bootstrap {}')
Build-DiagnosticAssembly $GameDir $bootstrap $exe
$response = $exe + '.rsp'
$lines = @([IO.File]::ReadAllLines($response) -replace '/target:library', '/target:exe')
$lines = @($lines | Where-Object { $_ -ne ('"' + $bootstrap + '"') })
$lines += '"' + (Join-Path $testRoot 'TravelChecks.cs') + '"'
$lines += '"' + (Join-Path $testRoot 'NativeTravelChecks.cs') + '"'
$lines += '"' + (Join-Path $testRoot 'PickupRangeChecks.cs') + '"'
[IO.File]::WriteAllLines($response, [string[]]$lines)
$dotnetRoot = Split-Path (Get-Command dotnet).Source -Parent
$sdk = Get-ChildItem (Join-Path $dotnetRoot 'sdk') -Directory |
    Where-Object Name -Match '^\d+\.\d+\.\d+$' | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
& dotnet (Join-Path $sdk.FullName 'Roslyn/bincore/csc.dll') /noconfig "@$response"
if ($LASTEXITCODE -ne 0) { throw 'Travel check compilation failed.' }
[IO.File]::WriteAllText((Join-Path $output 'TravelChecks.runtimeconfig.json'),
    '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
& dotnet $exe $GameDir
if ($LASTEXITCODE -ne 0) { throw 'Travel checks failed.' }
