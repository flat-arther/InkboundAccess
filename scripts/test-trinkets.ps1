# Audit native Harmony targets and localization against the installed build.
[CmdletBinding()]
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Add-Type -Path (Join-Path $GameDir 'BepInEx/core/Mono.Cecil.dll')
$dll = Join-Path $root 'src/bin/Debug/net472/InkboundAccess.dll'
$mod = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($dll)
$game = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GameDir 'Inkbound_Data/Managed/Assembly-CSharp.dll'))
try {
    $checks = 0
    $adapter = $mod.MainModule.GetType('InkboundAccess.Screens.TrinketsScreen')
    if (!$adapter) { throw 'Build the Trinkets handler first.' }
    foreach ($patch in $adapter.Methods) {
        foreach ($attribute in @($patch.CustomAttributes | Where-Object { $_.AttributeType.Name -eq 'HarmonyPatch' })) {
            $arguments = $attribute.ConstructorArguments
            $type = $game.MainModule.GetType($arguments[0].Value.FullName)
            $targets = @($type.Methods | Where-Object Name -CEQ $arguments[1].Value)
            if ($targets.Count -ne 1) { throw "Declared target missing/ambiguous: $($patch.Name)" }
            foreach ($parameter in $patch.Parameters) {
                if ($parameter.Name -eq '__instance') {
                    if ($parameter.ParameterType.FullName -ne $type.FullName) { throw "Wrong instance: $($patch.Name)" }
                } else {
                    $native = @($targets[0].Parameters | Where-Object Name -CEQ $parameter.Name)
                    if ($native.Count -ne 1 -or $native[0].ParameterType.FullName -ne $parameter.ParameterType.FullName) {
                        throw "Invalid injection: $($patch.Name), $($parameter.Name)"
                    }
                }
                $checks++
            }
            $checks++
        }
    }
    $locale = Get-Content (Join-Path $root 'assets/locale/en-US/ui.json') -Raw | ConvertFrom-Json
    foreach ($key in @('unlock_cost','unlock_cost_one','locked','equipped','unequipped','empty','no_favorites','toggle_favorite')) {
        if ($locale.PSObject.Properties.Name -cnotcontains "trinkets.$key") { throw "Missing trinkets.$key" }
        $checks++
    }
    $installed = Join-Path $GameDir 'BepInEx/plugins/InkboundAccess'
    foreach ($relative in @('InkboundAccess.dll','assets/locale/en-US/ui.json')) {
        $built = Join-Path (Split-Path $dll -Parent) $relative
        if ((Get-FileHash $built).Hash -ne (Get-FileHash (Join-Path $installed $relative)).Hash) { throw "Installed file differs: $relative" }
        $checks++
    }
    "PASS: $checks declared target/injection, localization and installation checks."
} finally { $mod.Dispose(); $game.Dispose() }
