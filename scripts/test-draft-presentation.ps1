# Run the production readiness/lifecycle helper without Unity, desktop input or speech.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$framework = 'C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.7.2'
$dotnetRoot = Split-Path (Get-Command dotnet).Source -Parent
$sdk = Get-ChildItem -LiteralPath (Join-Path $dotnetRoot 'sdk') -Directory |
    Where-Object { $_.Name -match '^\d+\.\d+\.\d+$' } |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
$output = Join-Path $root 'tests/DraftPresentation/bin'
[void][IO.Directory]::CreateDirectory($output)
$exe = Join-Path $output 'DraftPresentationChecks.exe'
$arguments = @('/nologo', '/target:exe', '/nostdlib+', '/langversion:latest', ('/out:"' + $exe + '"'))
foreach ($name in @('mscorlib', 'System', 'System.Core')) {
    $arguments += '/reference:"' + (Join-Path $framework ($name + '.dll')) + '"'
}
$arguments += @('"' + (Join-Path $root 'tests/DraftPresentation/Program.cs') + '"',
    '"' + (Join-Path $root 'src/Screens/DraftPresentation.cs') + '"')
$response = Join-Path $output 'compile.rsp'
[IO.File]::WriteAllLines($response, [string[]]$arguments)
& dotnet (Join-Path $sdk.FullName 'Roslyn/bincore/csc.dll') /noconfig "@$response"
if ($LASTEXITCODE -ne 0) { throw 'Draft presentation checks failed to compile.' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'Draft presentation checks failed.' }
