param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $root 'scripts\compile-diagnostic.ps1')
$output = Join-Path $PSScriptRoot 'bin\native'
[void][IO.Directory]::CreateDirectory($output)
$exe = Join-Path $output 'NativeFootprintChecks.exe'
$bootstrap = Join-Path $output 'Bootstrap.cs'
[IO.File]::WriteAllText($bootstrap, 'internal static class Bootstrap {}')
Build-DiagnosticAssembly $GameDir $bootstrap $exe
$response = $exe + '.rsp'
$lines = [IO.File]::ReadAllLines($response) -replace '/target:library', '/target:exe'
$lines = @($lines | Where-Object { $_ -ne ('"' + $bootstrap + '"') })
$lines += '"' + (Join-Path $PSScriptRoot 'NativeFootprintChecks.cs') + '"'
foreach ($file in @('ZoneBoundary.cs', 'HazardField.cs', 'HazardFootprint.cs')) {
    $lines += '"' + (Join-Path $root ('src\Exploration\' + $file)) + '"'
}
[IO.File]::WriteAllLines($response, [string[]]$lines)
$dotnetRoot = Split-Path (Get-Command dotnet).Source -Parent
$sdk = Get-ChildItem (Join-Path $dotnetRoot 'sdk') -Directory |
    Where-Object Name -Match '^\d+\.\d+\.\d+$' | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
& dotnet (Join-Path $sdk.FullName 'Roslyn\bincore\csc.dll') /noconfig "@$response"
if ($LASTEXITCODE -ne 0) { throw 'Native footprint test compilation failed.' }
[IO.File]::WriteAllText((Join-Path $output 'NativeFootprintChecks.runtimeconfig.json'),
    '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
& dotnet $exe (Join-Path $GameDir 'Inkbound_Data\Managed')
if ($LASTEXITCODE -ne 0) { throw 'Native footprint checks failed.' }
