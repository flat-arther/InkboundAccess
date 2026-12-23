# Validate every native refresh endpoint against the installed game without launching Unity.
[CmdletBinding()]
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Add-Type -Path (Join-Path $GameDir 'BepInEx\core\Mono.Cecil.dll')
$game = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GameDir 'Inkbound_Data\Managed\Assembly-CSharp.dll'))
$mod = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $root 'src\bin\Debug\net472\InkboundAccess.dll'))
try {
    $checks = 0
    $targets = [Collections.Generic.HashSet[string]]::new()
    $source = Get-Content (Join-Path $root 'src\Screens\ScreenUpdates.cs') -Raw
    $rules = [regex]::Matches($source, 'new Rule\(typeof\((\w+)\), (\w+)\.(\w+), ([^\n]+)\),')
    if ($rules.Count -lt 20) { throw 'The native UI refresh rules were not found.' }
    foreach ($rule in $rules) {
        $type = $game.MainModule.GetType('ShinyShoe.' + $rule.Groups[1].Value)
        if (!$type) { throw "Missing native type: $($rule.Groups[1].Value)" }
        $adapter = $mod.MainModule.GetType('InkboundAccess.Screens.' + $rule.Groups[2].Value)
        if (!$adapter -or !@($adapter.Methods | Where-Object Name -EQ $rule.Groups[3].Value).Count) {
            throw "Missing installed update callback: $($rule.Groups[2].Value).$($rule.Groups[3].Value)"
        }
        $checks++
        foreach ($name in [regex]::Matches($rule.Groups[4].Value, '"(\w+)"')) {
            $methods = @($type.Methods | Where-Object Name -EQ $name.Groups[1].Value)
            if (!$methods.Count) { throw "Target is not declared: $($type.FullName).$($name.Groups[1].Value)" }
            foreach ($method in $methods) {
                if ($method.IsStatic -or !$method.HasBody) { throw "Unsupported native refresh endpoint: $($method.FullName)" }
                [void]$targets.Add($method.FullName)
                $checks++
            }
        }
    }
    foreach ($entry in @(
        @('ShinyShoe.BaseScreenVisual', 'Start'),
        @('ShinyShoe.BaseScreenVisual', 'SetVisible'),
        @('ShinyShoe.BaseScreenVisual', 'SetInteractable'),
        @('ShinyShoe.InputSystem/State', 'set_IsInSkippableCutscene'),
        @('ShinyShoe.VisualEffectsSystem', 'HandleEventCinematicPlaying')
    )) {
        $type = $game.MainModule.GetType($entry[0])
        if (!$type -or !@($type.Methods | Where-Object Name -EQ $entry[1]).Count) {
            throw "Missing native lifecycle endpoint: $($entry -join '.')"
        }
        $checks++
    }
    $installed = Join-Path $GameDir 'BepInEx\plugins\InkboundAccess\InkboundAccess.dll'
    if ((Get-FileHash $installed).Hash -ne (Get-FileHash (Join-Path $root 'src\bin\Debug\net472\InkboundAccess.dll')).Hash) {
        throw 'Installed DLL does not match the checked build.'
    }
    $checks++
    "PASS: $checks native UI refresh/lifecycle target and installation checks ($($targets.Count) distinct data methods); no game launch."
} finally { $game.Dispose(); $mod.Dispose() }
