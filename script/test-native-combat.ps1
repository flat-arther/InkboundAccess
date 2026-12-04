# Run native managed combat fixtures without Unity, Steam, desktop input or speech.
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound',
    [ValidateSet('NativeCombat', 'Argolath')][string]$Fixture = 'NativeCombat')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'compile-diagnostic.ps1')
$output = Join-Path $root 'tests/Events/bin/native'
[void][IO.Directory]::CreateDirectory($output)
$exe = Join-Path $output ($Fixture + 'Checks.exe')
Build-DiagnosticAssembly $GameDir (Join-Path $root ('tests/Events/' + $Fixture + 'Checks.cs')) $exe
$response = $exe + '.rsp'
[IO.File]::WriteAllLines($response, [string[]]([IO.File]::ReadAllLines($response) -replace '/target:library', '/target:exe'))
$dotnetRoot = Split-Path (Get-Command dotnet).Source -Parent
$sdk = Get-ChildItem (Join-Path $dotnetRoot 'sdk') -Directory |
    Where-Object Name -Match '^\d+\.\d+\.\d+$' | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
& dotnet (Join-Path $sdk.FullName 'Roslyn/bincore/csc.dll') /noconfig "@$response"
if ($LASTEXITCODE -ne 0) { throw 'Native combat check compilation failed.' }
[IO.File]::WriteAllText((Join-Path $output ($Fixture + 'Checks.runtimeconfig.json')),
    '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
Push-Location $root
try {
    & dotnet $exe $GameDir
    if ($LASTEXITCODE -ne 0) { throw 'Native combat checks failed.' }
} finally { Pop-Location }
