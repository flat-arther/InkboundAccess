# Audit declared Harmony targets, injection signatures, localized labels and the installed assembly.
# Does not launch the game, focus a window or send input.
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
    $adapter = $mod.MainModule.GetType('InkboundAccess.Screens.LogbookScreen')
    if (!$adapter) { throw 'Build the Logbook handler first.' }
    $catalog = $mod.MainModule.GetType('InkboundAccess.Screens.KeywordCatalog')
    if (!$catalog) { throw 'Build the keyword catalogue first.' }
    foreach ($patch in @($adapter.Methods) + @($catalog.Methods)) {
        foreach ($attribute in @($patch.CustomAttributes | Where-Object { $_.AttributeType.Name -eq 'HarmonyPatch' })) {
            $arguments = $attribute.ConstructorArguments
            $type = $game.MainModule.GetType($arguments[0].Value.FullName)
            $targets = @($type.Methods | Where-Object Name -CEQ $arguments[1].Value)
            if ($targets.Count -ne 1) { throw "Declared target missing or ambiguous: $($patch.Name)" }
            $target = $targets[0]
            foreach ($parameter in $patch.Parameters) {
                if ($parameter.Name -eq '__instance') {
                    if ($parameter.ParameterType.FullName -ne $target.DeclaringType.FullName) { throw "Wrong __instance: $($patch.Name)" }
                } elseif ($parameter.Name -eq '__result') {
                    if (!$parameter.ParameterType.IsByReference -or $parameter.ParameterType.ElementType.FullName -cne $target.ReturnType.FullName) {
                        throw "Wrong result injection: $($patch.Name)"
                    }
                } else {
                    $native = @($target.Parameters | Where-Object Name -CEQ $parameter.Name)
                    if ($native.Count -ne 1 -or $native[0].ParameterType.FullName -ne $parameter.ParameterType.FullName) {
                        throw "Invalid injection: $($patch.Name), $($parameter.Name)"
                    }
                }
            }
            $checks++
        }
    }
    $locale = @{}
    foreach ($table in Get-ChildItem (Join-Path $root 'assets/locale/en-US') -Filter '*.json') {
        $data = Get-Content -Raw -LiteralPath $table.FullName | ConvertFrom-Json
        foreach ($property in $data.PSObject.Properties) { $locale[$property.Name] = $property.Value }
    }
    $source = (Get-ChildItem -LiteralPath (Join-Path $root 'src\Screens') -Filter 'Logbook*.cs' |
        ForEach-Object { [IO.File]::ReadAllText($_.FullName) }) -join "`n"
    $keys = @([regex]::Matches($source, '(?<![\w.])T\("([^"]+)"(?=\s*[,\)])') | ForEach-Object { 'logbook.' + $_.Groups[1].Value })
    $keys += @([regex]::Matches($source, 'Column\("[^"]+", "([^"]+)"') | ForEach-Object { 'logbook.' + $_.Groups[1].Value })
    $keys += @([regex]::Matches($source, '"(logbook\.[a-z_]+)"') | ForEach-Object { $_.Groups[1].Value })
    $labelMap = [regex]::Match([IO.File]::ReadAllText((Join-Path $root 'src/Screens/LogbookScreen.cs')), '(?s)NativeLabels = .*?\r?\n        };').Value
    $nativeLabels = @([regex]::Matches($labelMap, '\["([^"]+)"\] = "UI_') | ForEach-Object { 'logbook.' + $_.Groups[1].Value })
    $nativeLabels += 'logbook.close' # DialogStaticStringTable's native Close option.
    foreach ($key in $keys | Select-Object -Unique | Where-Object { $_ -notin $nativeLabels }) {
        if (!$locale.ContainsKey($key)) { throw "Missing locale key: $key" }
        $checks++
    }
    $tabType = $game.MainModule.GetType('ShinyShoe.LogbookScreenVisual').NestedTypes | Where-Object Name -CEQ 'Tab'
    $tabs = @($tabType.Fields | Where-Object { $_.HasConstant -and $_.Constant -gt 0 })
    if ($tabs.Count -ne 7 -or (@($tabs | ForEach-Object Constant) -join ',') -ne '1,2,3,4,5,6,7') {
        throw 'Native tab mapping changed.'
    }
    $checks++
    $installed = Join-Path $GameDir 'BepInEx\plugins\InkboundAccess\InkboundAccess.dll'
    if ((Get-FileHash -LiteralPath $dll).Hash -ne (Get-FileHash -LiteralPath $installed).Hash) { throw 'Installed DLL differs from build.' }
    $checks++
    Write-Output "PASS: $checks declared Harmony target/injection, localization, tab mapping and installed DLL checks. Live UI remains untested."
} finally {
    $mod.Dispose()
    $game.Dispose()
}
