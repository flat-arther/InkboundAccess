# Validate installed chat patches/localization, then exercise the real managed adapter without Unity.
[CmdletBinding()]
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Add-Type -Path (Join-Path $GameDir 'BepInEx\core\Mono.Cecil.dll')
$modPath = Join-Path $root 'src\bin\Debug\net472\InkboundAccess.dll'
$resolver = New-Object Mono.Cecil.DefaultAssemblyResolver
$resolver.AddSearchDirectory((Join-Path $GameDir 'BepInEx\core'))
$reader = New-Object Mono.Cecil.ReaderParameters
$reader.AssemblyResolver = $resolver
$mod = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($modPath, $reader)
$game = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GameDir 'Inkbound_Data\Managed\Assembly-CSharp.dll'))
try {
    $adapter = $mod.MainModule.GetType('InkboundAccess.Screens.ChatScreen')
    $checks = 0
    foreach ($patch in $adapter.Methods) {
        foreach ($attribute in @($patch.CustomAttributes | Where-Object { $_.AttributeType.Name -eq 'HarmonyPatch' })) {
            $arguments = $attribute.ConstructorArguments
            $type = $game.MainModule.GetType($arguments[0].Value.FullName)
            $methodName = if ($arguments[1].Type.FullName -eq 'HarmonyLib.MethodType') { '.ctor' } else { $arguments[1].Value }
            $targets = @($type.Methods | Where-Object Name -CEQ $methodName)
            if ($targets.Count -ne 1) { throw "Missing or ambiguous declared target: $($patch.Name)" }
            $target = $targets[0]
            foreach ($parameter in $patch.Parameters) {
                if ($parameter.Name -eq '__instance') {
                    if ($parameter.ParameterType.FullName -cne $target.DeclaringType.FullName) { throw "Wrong __instance: $($patch.Name)" }
                } elseif ($parameter.Name -eq '__result') {
                    if ($parameter.ParameterType.FullName -cne $target.ReturnType.FullName) { throw "Wrong __result: $($patch.Name)" }
                } else {
                    $native = @($target.Parameters | Where-Object Name -CEQ $parameter.Name)
                    $patchType = $parameter.ParameterType
                    if ($patchType.IsByReference) { $patchType = $patchType.ElementType }
                    if ($native.Count -ne 1 -or $native[0].ParameterType.FullName -cne $patchType.FullName) {
                        throw "Invalid parameter injection: $($patch.Name): $($parameter.Name)"
                    }
                }
                $checks++
            }
            $checks++
        }
    }
    $localeKeys = Get-ChildItem -LiteralPath (Join-Path $root 'assets\locale\en-US') -Filter '*.json' |
        ForEach-Object {
            $table = Get-Content -Encoding UTF8 -Raw -LiteralPath $_.FullName | ConvertFrom-Json
            $table.PSObject.Properties.Name
        }
    $source = (Get-ChildItem -LiteralPath (Join-Path $root 'src\Screens') -Filter 'Chat*.cs' |
        ForEach-Object { Get-Content -Raw -LiteralPath $_.FullName }) -join "`n"
    $keys = @([regex]::Matches($source, '"(chat\.[a-z_]+)"') | ForEach-Object { $_.Groups[1].Value })
    $keys += @('Disabled', 'HistoryOnly', 'HistoryAndSpeech') | ForEach-Object { "chat.output.$_" }
    $keys += @('chat.output.voiced_npc', 'chat.output.unvoiced_npc')
    $keys += @('emotes.character', 'emotes.action', 'emotes.start', 'emotes.ongoing', 'emotes.unknown', 'emotes.reveal')
    $motions = Import-Csv (Join-Path $root 'docs/data/emote-animations.csv')
    $emotes = Import-Csv (Join-Path $root 'docs/data/cosmetic-artwork-player-art.csv') |
        Where-Object { $_.slot -eq '10' -and $_.kind -eq 'Normal' }
    if (Compare-Object $emotes.dataId $motions.id -CaseSensitive) { throw 'Emote catalogue and animation coverage differ.' }
    foreach ($motion in $motions) {
        $kind = $motion.playback
        if ($kind -notin 'once','emoji','loop','hold' -or ($kind -in 'loop','hold') -ne ($motion.looping -eq 'True') -or
            ($kind -eq 'emoji') -ne ($motion.style -eq 'Emoji') -or $motion.localeKey -cne "emotes.$kind.$($motion.id)") {
            throw "Invalid emote playback classification for $($motion.name)"
        }
        if ($kind -eq 'hold') { $keys += "emotes.pose.$($motion.id)" }
        $keys += @($motion.localeKey, "emotes.playback.$kind")
    }
    $motionKeys = $keys | Where-Object { $_ -like 'emotes.*' } | Select-Object -Unique
    foreach ($folder in Get-ChildItem (Join-Path $root 'assets/locale') -Directory) {
        $strings = Get-Content (Join-Path $folder.FullName 'ui.json') -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($folder.Name -eq 'en-US') {
            $wave = $strings.'emotes.action'.Replace('{player}', 'Alex').Replace('{text}', $strings.'emotes.once.oRbmuuaL')
            if ($wave -cne 'Alex raises an open hand high above the shoulder, waves it from side to side several times and lowers it.') {
                throw "Unexpected Wave wording: $wave"
            }
            foreach ($phase in @('start', 'ongoing')) {
                $verb = if ($phase -eq 'start') { 'starts' } else { 'is' }
                $waiting = $strings."emotes.$phase".Replace('{player}', 'Alex').Replace('{text}', $strings.'emotes.loop.zNRKeobq')
                if ($waiting -cne "Alex $verb checking one wrist, throwing both hands out in a questioning shrug, then planting both hands on the hips and looking around.") {
                    throw "Unexpected Waiting wording: $waiting"
                }
            }
            $checks += 3
        }
        foreach ($key in $motionKeys) {
            if ([string]::IsNullOrWhiteSpace($strings.$key)) { throw "Missing $key in $($folder.Name)" }
            if ($key -like 'emotes.playback.*' -and $strings.$key.Contains('{text}')) {
                throw "Playback label requires animation text: $key in $($folder.Name)"
            }
            $checks++
        }
    }
    $keys += @('chat.output_settings', 'modsettings.category.chat', 'modsettings.category.events', 'modsettings.chat', 'modsettings.events')
    $keys += @('ping.ground', 'ping.equipment', 'ping.no_equipment', 'ping.action.PingCharacter', 'ping.action.PingCursor', 'ping.action.PingScanner')
    foreach ($key in $keys | Select-Object -Unique) {
        if ($localeKeys -cnotcontains $key) { throw "Missing localization: $key" }
        $checks++
    }
    $installed = Join-Path $GameDir 'BepInEx\plugins\InkboundAccess\InkboundAccess.dll'
    if ((Get-FileHash -LiteralPath $installed).Hash -cne (Get-FileHash -LiteralPath $modPath).Hash) { throw 'Installed DLL differs from checked build.' }
    Write-Output "PASS: $checks declared Harmony target/injection and localization checks; installed DLL matches."
} finally { $mod.Dispose(); $game.Dispose() }

. (Join-Path $PSScriptRoot 'compile-diagnostic.ps1')
$output = Join-Path $root 'tests\UI\bin'
[void][IO.Directory]::CreateDirectory($output)
$assembly = Join-Path $output 'ChatChecks.dll'
Build-DiagnosticAssembly $GameDir (Join-Path $root 'tests\UI\ChatChecks.cs') $assembly
$search = @((Join-Path $GameDir 'BepInEx\plugins\InkboundAccess'), (Join-Path $GameDir 'Inkbound_Data\Managed'), (Join-Path $GameDir 'BepInEx\core'))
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
    $fixture.GetType('ChatChecks').GetMethod('Run').Invoke($null, @())
} finally { [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolver) }
