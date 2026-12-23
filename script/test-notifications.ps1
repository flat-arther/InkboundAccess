# Inspect notification bindings against the installed native assembly; SourceOnly needs no build.
[CmdletBinding()]
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound', [switch]$SourceOnly)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Add-Type -Path (Join-Path $GameDir 'BepInEx\core\Mono.Cecil.dll')
$build = Join-Path $root 'src\bin\Debug\net472\InkboundAccess.dll'
$mod = $null
if (!$SourceOnly) { $mod = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($build) }
$game = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GameDir 'Inkbound_Data\Managed\Assembly-CSharp.dll'))
try {
    $checks = 0
    $source = Get-Content -Raw -LiteralPath (Join-Path $root 'src\Screens\NotificationScreens.cs')
    $pattern = 'HarmonyPatch\(typeof\((\w+)\), (?:nameof\(\w+\.(\w+)\)|"(\w+)")\)'
    foreach ($binding in [regex]::Matches($source, $pattern)) {
        $type = $game.MainModule.GetType('ShinyShoe.' + $binding.Groups[1].Value)
        $name = $binding.Groups[2].Value + $binding.Groups[3].Value
        if (!$type -or @($type.Methods | Where-Object Name -CEQ $name).Count -ne 1) { throw "Missing or ambiguous declared target: $name" }
        $checks++
    }
    foreach ($name in @('NotificationScreenVisual', 'UnlockNotificationScreenVisual')) {
        $type = $game.MainModule.GetType('ShinyShoe.' + $name)
        $fields = if ($name -eq 'NotificationScreenVisual') {
            @('notifInfosTop', 'notifInfosBottom', 'videoPlayerHelperTop', 'videoPlayerHelperBottom', 'xpLabelLocEvent',
              'toastPrimaryLabel', 'toastSecondaryLabel', 'unlockTypeLabel', 'unlockItemNameLabel',
              'notifCoroutineTop', 'notifCoroutineBottom', 'isVideoPlayingOrPausedTop', 'isVideoPlayingOrPausedBottom')
        } else {
            @('videoPlayerHelper', 'canSkipCurrentNotification', 'skipCurrentNotification', 'confirmButton', 'titleLocEvent', 'descriptionLocEvent',
              'notifQueue', 'notifCoroutine')
        }
        foreach ($field in $fields) {
            if (@($type.Fields | Where-Object Name -CEQ $field).Count -ne 1) { throw "Missing native field: $name.$field" }
            $checks++
        }
    }
    if (!$SourceOnly) {
    $adapter = $mod.MainModule.GetType('InkboundAccess.Screens.NotificationScreens')
    if (!$adapter) { throw 'Notification adapter is missing from the build.' }
    foreach ($patch in $adapter.Methods) {
        foreach ($attribute in @($patch.CustomAttributes | Where-Object { $_.AttributeType.Name -eq 'HarmonyPatch' })) {
            $arguments = $attribute.ConstructorArguments
            $type = $game.MainModule.GetType($arguments[0].Value.FullName)
            $targets = @($type.Methods | Where-Object Name -CEQ $arguments[1].Value)
            if ($targets.Count -ne 1) { throw "Missing or ambiguous declared target: $($patch.Name)" }
            $target = $targets[0]
            foreach ($parameter in $patch.Parameters) {
                if ($parameter.Name -eq '__instance') {
                    if ($parameter.ParameterType.FullName -cne $type.FullName) { throw "Wrong instance: $($patch.Name)" }
                } elseif ($parameter.Name -eq '__result') {
                    if ($parameter.ParameterType.FullName -cne ($target.ReturnType.FullName + '&')) { throw "Wrong result: $($patch.Name)" }
                } else {
                    $native = @($target.Parameters | Where-Object Name -CEQ $parameter.Name)
                    if ($native.Count -ne 1 -or $native[0].ParameterType.FullName -cne $parameter.ParameterType.FullName) {
                        throw "Invalid parameter injection: $($patch.Name): $($parameter.Name)"
                    }
                }
                $checks++
            }
            $checks++
        }
    }
    }
    $locale = @{}
    foreach ($table in Get-ChildItem (Join-Path $root 'assets/locale/en-US') -Filter '*.json') {
        $data = Get-Content -Raw -LiteralPath $table.FullName | ConvertFrom-Json
        foreach ($property in $data.PSObject.Properties) { $locale[$property.Name] = $property.Value }
    }
    $source = Get-Content -Raw -LiteralPath (Join-Path $root 'src\Screens\NotificationScreens.cs')
    $keys = @([regex]::Matches($source, 'Loc.T\("([^"]+)"(?=\s*[,\)])') | ForEach-Object { $_.Groups[1].Value })
    $keys += 'log.filter.Progression'
    foreach ($key in $keys) {
        if (!$locale.ContainsKey($key)) { throw "Missing localization: $key" }
        $checks++
    }
    if (!$SourceOnly) {
    $installed = Join-Path $GameDir 'BepInEx\plugins\InkboundAccess\InkboundAccess.dll'
    if ((Get-FileHash -LiteralPath $installed).Hash -cne (Get-FileHash -LiteralPath $build).Hash) { throw 'Installed DLL differs from the checked build.' }
    $checks++
    }
    if ($SourceOnly) { Write-Output "PASS: $checks source/native target, field and localization checks. Build, injected parameter types and installation were not checked." }
    else { Write-Output "PASS: $checks notification Harmony target/injection, localization and direct-install checks." }
} finally {
    if ($mod) { $mod.Dispose() }
    $game.Dispose()
}
