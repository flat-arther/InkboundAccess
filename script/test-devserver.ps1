# Standalone transport checks: no game launch, focus changes, input or speech.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'run-combat-checks.ps1') -Assembly DevServerChecks -OutputDir 'tests/Diagnostics/bin/direct' -Sources @('tests/Diagnostics/Program.cs', 'src/Diagnostics/DevHttpServer.cs', 'src/Diagnostics/DevJson.cs')
