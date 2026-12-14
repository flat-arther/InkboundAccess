# Compile Events log aggregation checks against the installed .NET reference pack without NuGet or a game launch.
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
    $output = Join-Path $root 'tests/Events/bin/direct'
    [void][IO.Directory]::CreateDirectory($output)
    $response = @('/target:exe', ('/out:"' + $output + '/EventChecks.dll"'))
    $response += Get-ChildItem "$($pack.FullName)/ref/net10.0" -Filter '*.dll' | ForEach-Object { '/reference:"' + $_.FullName + '"' }
    $response += @('tests/Events/Program.cs', 'src/Events/EventJournal.cs', 'src/Events/DamageSummary.cs', 'src/Events/EventTypes.cs', 'src/Events/EventOrder.cs', 'src/Events/CurrencyBurst.cs', 'src/Events/EventOutput.cs', 'src/Combat/TurnAnnouncementState.cs', 'src/Combat/CombatOutcome.cs', 'src/Buffers/BufferValues.cs', 'src/Localization/Message.cs', 'src/Localization/Loc.cs')
    $response | Set-Content -LiteralPath "$output/compile.rsp" -Encoding UTF8
    & dotnet "$($sdk.FullName)/Roslyn/bincore/csc.dll" /noconfig ('@' + $output + '/compile.rsp')
    if ($LASTEXITCODE -ne 0) { throw 'Event check compilation failed' }
    '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}' |
        Set-Content -LiteralPath "$output/EventChecks.runtimeconfig.json" -Encoding UTF8
    & dotnet "$output/EventChecks.dll"
    if ($LASTEXITCODE -ne 0) { throw 'Event checks failed' }
} finally { Pop-Location }

