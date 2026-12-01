# Exercise the installed input binding help and focus return without starting Unity or a screen reader.
[CmdletBinding()]
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'compile-diagnostic.ps1')
$output = Join-Path $root 'tests\UI\bin'
[void][IO.Directory]::CreateDirectory($output)
$assembly = Join-Path $output 'InputHelpChecks.dll'
Build-DiagnosticAssembly $GameDir (Join-Path $root 'tests\UI\InputHelpChecks.cs') $assembly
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
    try { $fixture.GetType('InputHelpChecks').GetMethod('Run').Invoke($null, [object[]]@($root.ToString())) }
    catch { throw $_.Exception.InnerException.ToString() }
} finally { [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolver) }
