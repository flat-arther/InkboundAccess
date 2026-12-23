# Run only in an authorized hidden development game, at Game View, with default menu hotkeys.
# Sends input through the game-thread bridge; does not use desktop input or save preferences.
[CmdletBinding()]
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference = 'Stop'
$dev = Join-Path $PSScriptRoot 'invoke-http.ps1'
$debug = Join-Path $PSScriptRoot 'debug-game.ps1'
function State { & $dev -GameDir $GameDir -Command state | ConvertFrom-Json }
function Cursor { (& $dev -GameDir $GameDir -Command speech | ConvertFrom-Json).lastSequence }
function SpeechSince([long]$sequence) {
    @((& $dev -GameDir $GameDir -Command speech -Since $sequence | ConvertFrom-Json).entries.text)
}
function Key([string]$keyName, [string]$root, [string]$focus, [switch]$Control) {
    $args = @{ GameDir=$GameDir; Command='key'; Key=$keyName; TimeoutSeconds=20 }
    if ($root) { $args.WaitForRoot=$root }
    if ($focus) { $args.WaitForFocus=$focus }
    if ($Control) { $args.Ctrl=$true }
    & $debug @args | ConvertFrom-Json
}
$initial = State
if ($initial.windowVisibility -ne 'hidden' -or $initial.focused.id -ne 'gameview:view') {
    throw 'Start from Game View in a hidden development game.'
}
Write-Output "Initial game state: visibility=$($initial.windowVisibility), Unity windowFocused=$($initial.windowFocused)."
$null = Key M modmenu -Control
$null = Key Enter modsettings
$parentLabel = & $dev -GameDir $GameDir -Command eval -Code @'
var m=InkboundAccess.UI.UIManager.Instance;
var tree=(InkboundAccess.UI.Widgets.Tree)m.Get("modsettings:tree");
tree.SimplifyNavigation=true;
m.SetFocus("modsettings:tree:controls",exact:true);
return m.FocusedWidget.Label.Get();
'@ | ConvertFrom-Json
$null = Key RightArrow
$before = Cursor
$s = Key LeftArrow '' 'modsettings:tree:controls'
$speech = SpeechSince $before
if (@($speech | Where-Object { $_.Contains($parentLabel) }).Count -ne 1) { throw 'Simplified Left must announce the parent exactly once.' }
$popups = @(
    @{name='confirmation';code='t.GetMethod("Confirm",f).Invoke(null,new object[]{"reset_controls_title","reset_controls_confirm",new Action(()=>{})});'},
    @{name='binding capture';code='var actions=(IEnumerable<InkboundAccess.Input.InputBinding>)typeof(InkboundAccess.Input.ModInput).GetMethod("GetActionDefinitions",f).Invoke(null,null); t.GetMethod("CaptureBinding",f).Invoke(null,new object[]{actions.First(),0});'}
)
foreach ($popup in $popups) {
    $code = 'var t=typeof(InkboundAccess.Plugin).Assembly.GetType("InkboundAccess.Screens.ModSettingsScreen"); var f=System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic; ' + $popup.code + ' return true;'
    $null = & $dev -GameDir $GameDir -Command eval -Code $code
    $before = Cursor
    $null = Key Escape '' 'modsettings:tree:controls'
    $speech = SpeechSince $before
    if (@($speech | Where-Object { $_.Contains($parentLabel) }).Count -ne 1) {
        throw "$($popup.name) must return to the remembered Controls row and announce it once."
    }
    Write-Output "PASS: $($popup.name) returned to the remembered settings row with one announcement."
}
$null = Key Escape '' 'modmenu:settings'
$null = Key Escape '' 'gameview:view'
foreach ($menu in @(
    @{key='F3';root='emotes'}, @{key='M';root='modmenu';control=$true},
    @{key='Backslash';root='chat'}, @{key='L';root='events';control=$true},
    @{key='F4';root='store'})) {
    for ($cycle=1; $cycle -le 3; $cycle++) {
        $s = Key $menu.key $menu.root -Control:([bool]$menu.control)
        if ($s.path[0] -ne $menu.root) { throw "Wrong active root on $($menu.root) opening $cycle." }
        $before = Cursor
        $s = Key Escape '' 'gameview:view'
        $speech = SpeechSince $before
        if (-not $s.focused.enabled -or @($speech | Where-Object { $_ -eq 'Game view' }).Count -ne 1 -or ($speech | Where-Object { $_ -match 'disabled' })) {
            throw "$($menu.root) closing $cycle failed: $($speech -join ' / ')"
        }
        Write-Output "PASS: $($menu.root) cycle $cycle returned to enabled, announced Game View."
    }
}
$final = State
if ($final.windowVisibility -ne 'hidden' -or $final.windowFocused -ne $initial.windowFocused) { throw 'The test changed reported focus or game visibility.' }
Write-Output 'PASS: simplified tree parent speech, 3 popup returns and 15 menu transitions; game stayed hidden with unchanged reported focus.'
