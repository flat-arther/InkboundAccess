# Engine-free checks of copied preview outcomes and change announcements. Does not launch the game.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    $dotnetRoot = Split-Path (Get-Command dotnet).Source -Parent
    $sdk = Get-ChildItem "$dotnetRoot/sdk" -Directory | Where-Object Name -Like '10.*' | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    $pack = Get-ChildItem "$dotnetRoot/packs/Microsoft.NETCore.App.Ref" -Directory | Where-Object Name -Like '10.*' | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    if (!$sdk -or !$pack) { throw '.NET 10 SDK and reference pack are required' }
    $output = Join-Path $root 'tests/Combat/bin/preview'
    [void][IO.Directory]::CreateDirectory($output)
    $response = @('/target:exe', ('/out:"' + $output + '/PreviewChecks.dll"'))
    $response += Get-ChildItem "$($pack.FullName)/ref/net10.0" -Filter '*.dll' | ForEach-Object { '/reference:"' + $_.FullName + '"' }
    $response += @('tests/Combat/PreviewChecks.cs', 'src/Combat/PreviewReadout.cs', 'src/Combat/PreviewOutcome.cs', 'src/Combat/HealthReadout.cs', 'src/Combat/CombatOutcome.cs', 'src/Buffers/BufferValues.cs', 'src/Localization/Message.cs', 'src/Localization/Loc.cs')
    $response | Set-Content -LiteralPath "$output/compile.rsp" -Encoding UTF8
    & dotnet "$($sdk.FullName)/Roslyn/bincore/csc.dll" /noconfig ('@' + $output + '/compile.rsp')
    if ($LASTEXITCODE -ne 0) { throw 'Preview check compilation failed' }
    '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}' |
        Set-Content -LiteralPath "$output/PreviewChecks.runtimeconfig.json" -Encoding UTF8
    & dotnet "$output/PreviewChecks.dll"
    if ($LASTEXITCODE -ne 0) { throw 'Preview checks failed' }
} finally { Pop-Location }
