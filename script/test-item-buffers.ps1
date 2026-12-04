# Exercise the installed managed widgets without starting Unity or a screen reader.
[CmdletBinding()]
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$locale = @{}
Get-ChildItem (Join-Path $GameDir 'BepInEx\plugins\InkboundAccess\assets\locale\en-US') -Filter '*.json' | ForEach-Object {
    $table = Get-Content $_.FullName -Raw | ConvertFrom-Json
    foreach ($property in $table.PSObject.Properties) { $locale[$property.Name] = $property.Value }
}
$catalog = @(Import-Csv (Join-Path $root 'docs\data\binding-artwork-descriptions.csv'))
if ($catalog.Count -ne 176) { throw 'Expected 176 reviewed binding artwork descriptions.' }
foreach ($entry in $catalog) {
    $key = 'artwork.binding.' + $entry.dataId
    if ($entry.variant -eq 'Override large') { $key += '.alternate' }
    if ($locale.$key -cne $entry.description) { throw "Installed artwork text mismatch: $key" }
}
. (Join-Path $PSScriptRoot 'compile-diagnostic.ps1')
$output = Join-Path $root 'tests\UI\bin'
[void][IO.Directory]::CreateDirectory($output)
$assembly = Join-Path $output 'ItemBufferChecks.dll'
Build-DiagnosticAssembly $GameDir (Join-Path $root 'tests\UI\ItemBufferChecks.cs') $assembly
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
    $fixture.GetType('ItemBufferChecks').GetMethod('Run').Invoke($null, [object[]]@([string](Join-Path $GameDir 'BepInEx\plugins\InkboundAccess')))
} finally { [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolver) }
