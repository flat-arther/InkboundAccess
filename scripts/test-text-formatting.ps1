# Compile the pure formatter against the installed .NET reference pack; no NuGet/network/game process.
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    if (!(Test-Path '.local-tools/icon-audit/results/native-text.json')) { & "$PSScriptRoot/audit-text-icons.ps1" }
    $dotnetRoot=Split-Path (Get-Command dotnet).Source -Parent
    $sdk=Get-ChildItem "$dotnetRoot/sdk" -Directory | Where-Object Name -Like '10.*' | Sort-Object {[version]$_.Name} -Descending | Select-Object -First 1
    $pack=Get-ChildItem "$dotnetRoot/packs/Microsoft.NETCore.App.Ref" -Directory | Where-Object Name -Like '10.*' | Sort-Object {[version]$_.Name} -Descending | Select-Object -First 1
    if(!$sdk -or !$pack){throw '.NET 10 SDK and reference pack are required'}
    $output=Join-Path $root 'tests/Text/bin/direct'
    [void][IO.Directory]::CreateDirectory($output)
    $response=@('/target:exe',('/out:"'+$output+'/TextChecks.dll"'))
    $response+=Get-ChildItem "$($pack.FullName)/ref/net10.0" -Filter '*.dll' | ForEach-Object {'/reference:"'+$_.FullName+'"'}
    $response+=@('tests/Text/Program.cs','src/Core/Json.cs','src/Core/TextUtil.cs','src/Localization/Message.cs','src/Localization/Loc.cs','src/Localization/GameIcons.cs')
    $response | Set-Content -LiteralPath "$output/compile.rsp" -Encoding UTF8
    & dotnet "$($sdk.FullName)/Roslyn/bincore/csc.dll" /noconfig ('@'+$output+'/compile.rsp')
    if($LASTEXITCODE -ne 0){throw 'Text check compilation failed'}
    '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}' |
        Set-Content -LiteralPath "$output/TextChecks.runtimeconfig.json" -Encoding UTF8
    & dotnet "$output/TextChecks.dll" $root
    if($LASTEXITCODE -ne 0){throw 'Text formatting checks failed'}
} finally { Pop-Location }
