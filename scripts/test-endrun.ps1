# Audit Harmony targets and injected parameters against installed game metadata, without launching Unity.
[CmdletBinding()]
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Add-Type -Path (Join-Path $GameDir 'BepInEx\core\Mono.Cecil.dll')
$mod = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $root 'src\bin\Debug\net472\InkboundAccess.dll'))
$game = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GameDir 'Inkbound_Data\Managed\Assembly-CSharp.dll'))
try {
    $adapter = $mod.MainModule.GetType('InkboundAccess.Screens.EndRunScreen')
    if (!$adapter) { throw 'Build the run results adapter first.' }
    $checks = 0
    function Assert-Patch($patch, $target) {
        foreach ($parameter in $patch.Parameters) {
            if ($parameter.Name -eq '__instance') {
                if ($parameter.ParameterType.FullName -ne $target.DeclaringType.FullName) { throw "Wrong __instance: $($patch.Name)" }
            } elseif ($parameter.Name -eq '__result') {
                if ($parameter.ParameterType.FullName -ne $target.ReturnType.FullName) { throw "Wrong __result: $($patch.Name)" }
            } elseif ($parameter.Name -ne '__args') {
                $native = @($target.Parameters | Where-Object Name -CEQ $parameter.Name)
                if ($native.Count -ne 1 -or $native[0].ParameterType.FullName -ne $parameter.ParameterType.FullName) {
                    throw "Invalid injection $($patch.Name): $($parameter.Name) into $($target.FullName)"
                }
            }
        }
    }
    foreach ($patch in $adapter.Methods) {
        foreach ($attribute in @($patch.CustomAttributes | Where-Object { $_.AttributeType.Name -eq 'HarmonyPatch' })) {
            $arguments = $attribute.ConstructorArguments
            $type = $game.MainModule.GetType($arguments[0].Value.FullName)
            $targets = @($type.Methods | Where-Object Name -CEQ $arguments[1].Value)
            if ($arguments.Count -eq 3) {
                $signature = @($arguments[2].Value | ForEach-Object { $_.Value.FullName }) -join '|'
                $targets = @($targets | Where-Object { (@($_.Parameters | ForEach-Object { $_.ParameterType.FullName }) -join '|') -ceq $signature })
            }
            if ($targets.Count -ne 1) { throw "Declared target missing or ambiguous: $($patch.Name)" }
            Assert-Patch $patch $targets[0]
            $checks++
        }
    }
    $cardPatch = ($adapter.NestedTypes | Where-Object Name -EQ 'CardDetails').Methods | Where-Object Name -EQ 'Set'
    foreach ($target in $game.MainModule.GetType('ShinyShoe.CardScreenVisual').Methods | Where-Object Name -EQ 'Set') {
        Assert-Patch $cardPatch $target
        if (!@($target.Parameters | Where-Object { $_.ParameterType.Name -eq 'ILocalizationParameterContext' }).Count) {
            throw 'Card Set overload lacks a localization context.'
        }
        $checks++
    }
    $locale = Get-Content -Raw -LiteralPath (Join-Path $root 'assets\locale\en-US\ui.json') | ConvertFrom-Json
    $source = Get-Content -Raw -LiteralPath (Join-Path $root 'src\Screens\EndRunScreen.cs')
    $keys = @([regex]::Matches($source, 'Loc\.T\("([^"]+)"') | ForEach-Object { $_.Groups[1].Value })
    $keys += @([regex]::Matches($source, '"(endrun\.[a-z_]+)"') | ForEach-Object { $_.Groups[1].Value })
    foreach ($key in $keys | Select-Object -Unique) {
        if ($locale.PSObject.Properties.Name -cnotcontains $key) { throw "Missing locale key: $key" }
        $checks++
    }
    Write-Output "PASS: $checks native Harmony target/injection and localization checks. Runtime UI remains untested."
} finally {
    $mod.Dispose()
    $game.Dispose()
}
