# Check party HUD/menu Harmony targets and localization without launching the game.
[CmdletBinding()]
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Add-Type -Path (Join-Path $GameDir 'BepInEx\core\Mono.Cecil.dll')
$mod = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $root 'src\bin\Debug\net472\InkboundAccess.dll'))
$game = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GameDir 'Inkbound_Data\Managed\Assembly-CSharp.dll'))
try {
    $checks = 0
    foreach ($name in @('PartyHud', 'PartyMenus', 'EquipmentHud')) {
        $adapter = $mod.MainModule.GetType("InkboundAccess.Screens.$name")
        if (!$adapter) { throw "Missing adapter: $name" }
        foreach ($patch in $adapter.Methods) {
            foreach ($attribute in @($patch.CustomAttributes | Where-Object { $_.AttributeType.Name -eq 'HarmonyPatch' })) {
                $arguments = $attribute.ConstructorArguments
                $type = $game.MainModule.GetType($arguments[0].Value.FullName)
                $targets = @($type.Methods | Where-Object Name -CEQ $arguments[1].Value)
                if ($targets.Count -ne 1) { throw "Missing or ambiguous declared target: $name.$($patch.Name)" }
                $target = $targets[0]
                foreach ($parameter in $patch.Parameters) {
                    if ($parameter.Name -eq '__instance') {
                        if ($parameter.ParameterType.FullName -cne $target.DeclaringType.FullName) { throw "Wrong __instance: $name.$($patch.Name)" }
                    } else {
                        $native = @($target.Parameters | Where-Object Name -CEQ $parameter.Name)
                        if ($native.Count -ne 1 -or $native[0].ParameterType.FullName -cne $parameter.ParameterType.FullName) {
                            throw "Invalid parameter injection: $name.$($patch.Name): $($parameter.Name)"
                        }
                    }
                    $checks++
                }
                $checks++
            }
        }
    }
    $locale = @{}
    Get-ChildItem (Join-Path $root 'assets\locale\en-US') -Filter '*.json' | ForEach-Object {
        $table = Get-Content -Raw -LiteralPath $_.FullName | ConvertFrom-Json
        foreach ($property in $table.PSObject.Properties) { $locale[$property.Name] = $property.Value }
    }
    foreach ($file in @('Screens/PartyHud', 'Screens/PartyMenus', 'Screens/PartyInvites', 'Screens/LivePartyBuild', 'Screens/TrackedQuests', 'Screens/QuestProgress')) {
        $source = Get-Content -Raw -LiteralPath (Join-Path $root "src/$file.cs")
        foreach ($match in [regex]::Matches($source, '"((?:party|hud|buffers|endrun|swap|icon|value|action|logbook|quests)\.[a-z_]+)"')) {
            $key = $match.Groups[1].Value
            if (!$locale.ContainsKey($key)) { throw "Missing localization key: $key" }
            $checks++
        }
    }
    $installed = Join-Path $GameDir 'BepInEx\plugins\InkboundAccess\InkboundAccess.dll'
    if ((Get-FileHash -LiteralPath $installed).Hash -cne (Get-FileHash -LiteralPath (Join-Path $root 'src\bin\Debug\net472\InkboundAccess.dll')).Hash) {
        throw 'Installed DLL differs from the checked build.'
    }
    $checks++
    Write-Output "PASS: $checks Harmony target/injection, localization and direct-install checks. Runtime behavior remains untested."
} finally {
    $mod.Dispose()
    $game.Dispose()
}
