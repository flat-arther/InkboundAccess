param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$testRoot = Join-Path $root "tests/Hazards"
. (Join-Path $root 'script/compile-diagnostic.ps1')
$output = Join-Path $testRoot 'bin/navigation'
[void][IO.Directory]::CreateDirectory($output)
$exe = Join-Path $output 'HazardNavigationChecks.exe'
Build-DiagnosticAssembly $GameDir (Join-Path $testRoot 'HazardNavigationChecks.cs') $exe
$response = $exe + '.rsp'
[IO.File]::WriteAllLines($response, ([IO.File]::ReadAllLines($response) -replace '/target:library', '/target:exe'))
$dotnetRoot = Split-Path (Get-Command dotnet).Source -Parent
$sdk = Get-ChildItem (Join-Path $dotnetRoot 'sdk') -Directory |
    Where-Object Name -Match '^\d+\.\d+\.\d+$' | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
& dotnet (Join-Path $sdk.FullName 'Roslyn/bincore/csc.dll') /noconfig "@$response"
if ($LASTEXITCODE -ne 0) { throw 'Hazard navigation check compilation failed.' }
[IO.File]::WriteAllText((Join-Path $output 'HazardNavigationChecks.runtimeconfig.json'),
    '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
& dotnet $exe $GameDir
if ($LASTEXITCODE -ne 0) { throw 'Hazard navigation checks failed.' }
