# Check native Harmony targets/injections and localization without launching the game.
[CmdletBinding()]
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Add-Type -Path (Join-Path $GameDir 'BepInEx\core\Mono.Cecil.dll')
$dll = Join-Path $root 'src\bin\Debug\net472\InkboundAccess.dll'
$mod = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($dll)
$game = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GameDir 'Inkbound_Data\Managed\Assembly-CSharp.dll'))
try {
    $checks = 0
    $locale = @{}
    foreach ($table in Get-ChildItem (Join-Path $root 'assets/locale/en-US') -Filter '*.json') {
        $data = Get-Content -Raw -LiteralPath $table.FullName | ConvertFrom-Json
        foreach ($property in $data.PSObject.Properties) { $locale[$property.Name] = $property.Value }
    }
    foreach ($name in @('PauseScreen', 'CodeRedeemScreen', 'GameViewScreen', 'StatDetailsScreen', 'DesyncDialogScreen', 'SimpleDialogScreen', 'LoginQueueScreen', 'FeedbackScreen')) {
        $adapter = $mod.MainModule.GetType("InkboundAccess.Screens.$name")
        if (!$adapter) { throw "Missing adapter: $name" }
        foreach ($patch in $adapter.Methods) {
            foreach ($attribute in @($patch.CustomAttributes | Where-Object { $_.AttributeType.Name -eq 'HarmonyPatch' })) {
                $arguments = $attribute.ConstructorArguments
                $type = $game.MainModule.GetType($arguments[0].Value.FullName)
                $targets = @($type.Methods | Where-Object Name -CEQ $arguments[1].Value)
                if ($targets.Count -ne 1) { throw "Declared target missing or ambiguous: $name.$($patch.Name)" }
                $target = $targets[0]
                foreach ($parameter in $patch.Parameters) {
                    if ($parameter.Name -eq '__instance') {
                        if ($parameter.ParameterType.FullName -ne $target.DeclaringType.FullName) { throw "Wrong __instance: $($patch.Name)" }
                    } else {
                        $native = @($target.Parameters | Where-Object Name -CEQ $parameter.Name)
                        if ($native.Count -ne 1 -or $native[0].ParameterType.FullName -ne $parameter.ParameterType.FullName) {
                            throw "Invalid injection: $name.$($patch.Name), $($parameter.Name)"
                        }
                    }
                }
                $checks++
            }
        }
        $source = Get-Content -Raw -LiteralPath (Join-Path $root "src\Screens\$name.cs")
        foreach ($match in [regex]::Matches($source, '(?:Loc\.T\(|Description\s*=\s*)"([^"]+)"')) {
            $key = $match.Groups[1].Value
            if (!$locale.ContainsKey($key)) { throw "Missing locale key: $key" }
            $checks++
        }
    }
    $installed = Join-Path $GameDir 'BepInEx\plugins\InkboundAccess\InkboundAccess.dll'
    if ((Get-FileHash -LiteralPath $dll).Hash -ne (Get-FileHash -LiteralPath $installed).Hash) {
        throw 'Installed DLL differs from build.'
    }
    $checks++
    Write-Output "PASS: $checks Harmony target/injection, localization and installed DLL checks. Live UI remains untested."
} finally {
    $mod.Dispose()
    $game.Dispose()
}
