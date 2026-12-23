# Compile the pure formatter against the installed .NET reference pack; no NuGet/network/game process.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (!(Test-Path (Join-Path $root 'tools/local/icon-audit/results/native-text.json'))) {
    & "$PSScriptRoot/audit-text-icons.ps1"
}
& (Join-Path $PSScriptRoot 'run-combat-checks.ps1') -Assembly TextChecks -OutputDir 'tests/Text/bin/direct' -CheckArguments $root -Sources @('tests/Text/Program.cs','src/Core/Json.cs','src/Core/TextUtil.cs','src/Localization/Message.cs','src/Localization/Loc.cs','src/Localization/GameIcons.cs')
