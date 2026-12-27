# Compile review navigation checks against the installed .NET reference pack without NuGet or a game launch.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    $dotnetRoot = Split-Path (Get-Command dotnet).Source -Parent
    $sdk = Get-ChildItem "$dotnetRoot/sdk" -Directory | Where-Object { $_.Name -as [version] -and ([version]$_.Name).Major -ge 10 } | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    $pack = Get-ChildItem "$dotnetRoot/packs/Microsoft.NETCore.App.Ref" -Directory | Where-Object Name -Like '10.*' | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    if (!$sdk -or !$pack) { throw '.NET SDK 10 or newer and the .NET 10 reference pack are required' }
    $output = Join-Path $root 'tests/Buffers/bin/direct'
    [void][IO.Directory]::CreateDirectory($output)
    $response = @('/target:exe', ('/out:"' + $output + '/BufferChecks.dll"'))
    $response += Get-ChildItem "$($pack.FullName)/ref/net10.0" -Filter '*.dll' | ForEach-Object { '/reference:"' + $_.FullName + '"' }
    $response += @('tests/Buffers/Program.cs', 'src/Buffers/BufferCollection.cs', 'src/Buffers/ReviewBuffer.cs', 'src/Buffers/BufferValues.cs')
    $response | Set-Content -LiteralPath "$output/compile.rsp" -Encoding UTF8
    & dotnet "$($sdk.FullName)/Roslyn/bincore/csc.dll" /noconfig ('@' + $output + '/compile.rsp')
    if ($LASTEXITCODE -ne 0) { throw 'Buffer check compilation failed' }
    '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}' |
        Set-Content -LiteralPath "$output/BufferChecks.runtimeconfig.json" -Encoding UTF8
    & dotnet "$output/BufferChecks.dll"
    if ($LASTEXITCODE -ne 0) { throw 'Buffer checks failed' }
} finally { Pop-Location }
