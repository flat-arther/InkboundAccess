# Compile Tutorial progression checks against the installed .NET reference pack without NuGet or a game launch.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'run-combat-checks.ps1') -Assembly TutorialChecks -OutputDir 'tests/Tutorials/bin/direct' -Sources @('tests/Tutorials/Program.cs', 'src/Tutorials/LessonProgress.cs', 'src/Tutorials/TutorialCatalog.cs')
