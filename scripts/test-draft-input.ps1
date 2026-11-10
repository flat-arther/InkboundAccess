# Verify draft/swap input transpilers against installed native IL; no game or input.
[CmdletBinding()]
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'compile-diagnostic.ps1')
$output = Join-Path $root 'tests\DraftSubmission\bin'
[void][IO.Directory]::CreateDirectory($output)
$assembly = Join-Path $output 'DraftInputChecks.dll'
Build-DiagnosticAssembly $GameDir (Join-Path $root 'scripts\probes\VerifyDraftInput.cs') $assembly
$search = @((Join-Path $GameDir 'BepInEx\plugins\InkboundAccess'),
    (Join-Path $GameDir 'Inkbound_Data\Managed'), (Join-Path $GameDir 'BepInEx\core'))
$resolver = [ResolveEventHandler] {
    param($sender, $eventArgs)
    $name = ([Reflection.AssemblyName]::new($eventArgs.Name)).Name + '.dll'
    foreach ($directory in $search) {
        $path = Join-Path $directory $name
        if (Test-Path -LiteralPath $path) { return [Reflection.Assembly]::LoadFrom($path) }
    }
    return $null
}
[AppDomain]::CurrentDomain.add_AssemblyResolve($resolver)
try {
    $fixture = [Reflection.Assembly]::LoadFrom($assembly)
    $fixture.GetType('InkboundQuery').GetMethod('Run').Invoke($null, @())
} finally { [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolver) }
