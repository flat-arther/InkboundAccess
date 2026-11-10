# Audit related HUD adapters and exercise installed managed widgets without launching Unity.
[CmdletBinding()]
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Add-Type -Path (Join-Path $GameDir 'BepInEx\core\Mono.Cecil.dll')
$modPath = Join-Path $root 'src\bin\Debug\net472\InkboundAccess.dll'
$mod = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($modPath)
$game = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GameDir 'Inkbound_Data\Managed\Assembly-CSharp.dll'))
try {
    $checks = 0
    foreach ($name in @('HudMenu', 'EmoteScreen', 'CosmeticsScreen', 'StoreScreen', 'StoreCatalog', 'ScreenOpening', 'ScreenFades', 'ScreenSceneCleanup', 'DraftPresentation', 'UpgradeDraftScreen', 'BindingSwapScreen', 'EquipmentSwapScreen')) {
        $adapter = $mod.MainModule.GetType("InkboundAccess.Screens.$name")
        if (!$adapter) { throw "Missing adapter: $name" }
        foreach ($patch in $adapter.Methods) {
            foreach ($attribute in @($patch.CustomAttributes | Where-Object { $_.AttributeType.Name -eq 'HarmonyPatch' })) {
                $arguments = $attribute.ConstructorArguments
                $type = $game.MainModule.GetType($arguments[0].Value.FullName)
                $targets = @($type.Methods | Where-Object Name -CEQ $arguments[1].Value)
                if ($arguments.Count -ge 3) {
                    $expectedTypes = @($arguments[2].Value | ForEach-Object { $_.Value.FullName }) -join '|'
                    $targets = @($targets | Where-Object { (@($_.Parameters | ForEach-Object { $_.ParameterType.FullName }) -join '|') -ceq $expectedTypes })
                }
                if ($targets.Count -ne 1) { throw "Missing or ambiguous declared target: $name.$($patch.Name)" }
                $target = $targets[0]
                foreach ($parameter in $patch.Parameters) {
                    if ($parameter.Name -eq '__instance') {
                        if ($parameter.ParameterType.FullName -cne $target.DeclaringType.FullName) { throw "Wrong __instance: $name.$($patch.Name)" }
                    } elseif ($parameter.Name -eq '__result') {
                        if (!$parameter.ParameterType.IsByReference -or $parameter.ParameterType.ElementType.FullName -cne $target.ReturnType.FullName) {
                            throw "Wrong result injection: $name.$($patch.Name)"
                        }
                    } else {
                        $native = @($target.Parameters | Where-Object Name -CEQ $parameter.Name)
                        if ($native.Count -ne 1 -or $native[0].ParameterType.FullName -cne $parameter.ParameterType.FullName) { throw "Invalid injection: $name.$($patch.Name): $($parameter.Name)" }
                    }
                    $checks++
                }
                $checks++
            }
        }
    }
    $hud = $mod.MainModule.GetType('InkboundAccess.Screens.HudMenu')
    if (($hud.Fields | Where-Object Name -EQ '_list').FieldType.FullName -cne 'InkboundAccess.UI.Widgets.ListWidget') { throw 'HUD menu must be a list.' }
    $emotes = $mod.MainModule.GetType('InkboundAccess.Screens.EmoteScreen')
    if (($emotes.Fields | Where-Object Name -EQ '_root').FieldType.FullName -cne 'InkboundAccess.UI.Widgets.ListWidget') { throw 'Emotes must mount a list root.' }
    $strings = @(($hud.Methods | Where-Object Name -EQ 'Initialize').Body.Instructions | Where-Object { $_.OpCode.Name -eq 'ldstr' } | ForEach-Object Operand)
    $expected = @('stats','logbook','cosmetics','store','emotes','pause','hudmenu:chat','hudmenu:events','hudmenu:endturn')
    $order = @($strings | Where-Object { $expected -ccontains $_ }) -join '|'
    if ($order -cne ($expected -join '|')) { throw "Incorrect HUD action order: $order" }
    $gameView = $mod.MainModule.GetType('InkboundAccess.Screens.GameViewScreen')
    $calls = @(($gameView.Methods | Where-Object Name -EQ 'Initialize').Body.Instructions | Where-Object { $_.OpCode.Name -eq 'call' } | ForEach-Object { $_.Operand.ToString() })
    $partyIndex = [Array]::FindIndex([string[]]$calls, [Predicate[string]]{ param($call) $call -like '*PartyHud::Initialize*' })
    $menuIndex = [Array]::FindIndex([string[]]$calls, [Predicate[string]]{ param($call) $call -like '*HudMenu::Initialize*' })
    if ($partyIndex -lt 0 -or $menuIndex -le $partyIndex) { throw 'HUD list must initialize after Party.' }
    $checks += 4
    $navigation = $mod.MainModule.GetType('InkboundAccess.Exploration.NavigationCursor')
    $navigationCalls = @((@($navigation) + @($navigation.NestedTypes)) | ForEach-Object { $_.Methods } |
        Where-Object HasBody | ForEach-Object { $_.Body.Instructions } |
        Where-Object { $_.Operand } | ForEach-Object { $_.Operand.ToString() })
    if ($navigationCalls -like '*EventEndCombatTurn::Create*') { throw 'Gameplay shortcut bypasses native end-turn flow.' }
    if (!($navigationCalls -like '*HudMenu::ToggleTurn*')) { throw 'Gameplay shortcut does not share HUD native toggle.' }
    $toggle = $mod.MainModule.GetType('InkboundAccess.Screens.HudMenu').Methods | Where-Object Name -CEQ 'ToggleTurn'
    $toggleCalls = @($toggle.Body.Instructions | Where-Object { $_.Operand } | ForEach-Object { $_.Operand.ToString() })
    if (!($toggleCalls -like '*GameButtons::Click*')) { throw 'End/resume action must activate the native button.' }
    $forecast = $mod.MainModule.GetType('InkboundAccess.Combat.IncomingThreats').Methods | Where-Object Name -CEQ 'Format'
    if ($forecast.Body.Instructions | Where-Object { $_.OpCode.Name -eq 'ldstr' -and $_.Operand -ceq 'incoming.turn' }) {
        throw 'Incoming forecast still embeds the turn number.'
    }
    $checks += 4
    $store = $mod.MainModule.GetType('InkboundAccess.Screens.StoreScreen')
    if (($store.Fields | Where-Object Name -EQ '_tree').FieldType.FullName -cne 'InkboundAccess.UI.Widgets.Tree') { throw 'Store catalogue must be a tree.' }
    if (@($store.Fields | Where-Object Name -EQ '_detail').Count) { throw 'Focus must not mount a store-details root.' }
    $checks += 2
    $close = $store.Methods | Where-Object Name -CEQ 'Close'
    if (@($close.Body.Instructions | Where-Object { $_.Operand -and $_.Operand.ToString() -like '*StoreBuyItemScreenVisual*' }).Count) {
        throw 'Closing the store must not separately queue preview closure; the parent owns preview teardown.'
    }
    $checks++
    $locale = Get-Content -Raw -LiteralPath (Join-Path $root 'assets\locale\en-US\ui.json') | ConvertFrom-Json
    $keys = @()
    foreach ($name in @('HudMenu', 'EmoteScreen', 'CosmeticsScreen', 'StoreScreen', 'StoreCatalog')) {
        $source = Get-Content -Raw -LiteralPath (Join-Path $root "src/Screens/$name.cs")
        $keys += @([regex]::Matches($source, '"((?:hudmenu|emotes|cosmetics|store)\.[a-z_]+)"') | ForEach-Object { $_.Groups[1].Value })
    }
    # Native HUD tooltip captions are audited against the game tables by test-native-ui-text.ps1.
    # Cosmetic type/slot names come from CosmeticSlotStaticStringTable, audited with native assets.
    foreach ($key in $keys | Select-Object -Unique) {
        if ($locale.PSObject.Properties.Name -cnotcontains $key) { throw "Missing localization: $key" }
        $checks++
    }
    $installed = Join-Path $GameDir 'BepInEx\plugins\InkboundAccess\InkboundAccess.dll'
    if ((Get-FileHash -LiteralPath $installed).Hash -cne (Get-FileHash -LiteralPath $modPath).Hash) { throw 'Installed DLL differs from checked build.' }
    if ((Get-FileHash -LiteralPath (Join-Path $GameDir 'BepInEx/plugins/InkboundAccess/assets/locale/en-US/ui.json')).Hash -cne
        (Get-FileHash -LiteralPath (Join-Path $root 'assets/locale/en-US/ui.json')).Hash) { throw 'Installed localization differs from source.' }
    Write-Output "PASS: $checks declared Harmony target/injection and localization checks; installed DLL and locale match."
} finally { $mod.Dispose(); $game.Dispose() }
. (Join-Path $PSScriptRoot 'compile-diagnostic.ps1')
$output = Join-Path $root 'tests\UI\bin'
[void][IO.Directory]::CreateDirectory($output)
$assembly = Join-Path $output 'HudChecks.dll'
Build-DiagnosticAssembly $GameDir (Join-Path $root 'tests/UI/HudChecks.cs') $assembly
$search = @((Join-Path $GameDir 'BepInEx\plugins\InkboundAccess'), (Join-Path $GameDir 'Inkbound_Data\Managed'), (Join-Path $GameDir 'BepInEx\core'))
$resolver = [ResolveEventHandler] {
    param($sender, $eventArgs)
    $name = ([Reflection.AssemblyName]::new($eventArgs.Name)).Name + '.dll'
    foreach ($directory in $search) { $path = Join-Path $directory $name; if (Test-Path -LiteralPath $path) { return [Reflection.Assembly]::LoadFrom($path) } }
    return $null
}
[AppDomain]::CurrentDomain.add_AssemblyResolve($resolver)
try {
    [Reflection.Assembly]::LoadFrom($assembly).GetType('HudChecks').GetMethod('Run').Invoke($null, @())
    $storeAssembly = Join-Path $output 'StoreChecks.dll'
    Build-DiagnosticAssembly $GameDir (Join-Path $root 'tests/UI/StoreChecks.cs') $storeAssembly
    [Reflection.Assembly]::LoadFrom($storeAssembly).GetType('StoreChecks').GetMethod('Run').Invoke($null, @())
}
finally { [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolver) }
