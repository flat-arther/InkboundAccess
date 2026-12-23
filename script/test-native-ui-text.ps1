# Validate native UI caption references against the extracted game tables, without launching Unity.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$tables = Join-Path $root 'decompiled/assets/unity/ExportedProject/Assets/Data/Localization'
$shared = [IO.File]::ReadAllText((Join-Path $tables 'UIStaticStringTable Shared Data.asset'))
$english = [IO.File]::ReadAllText((Join-Path $tables 'UIStaticStringTable_en-US.asset'))
$entries = @{}
foreach ($match in [regex]::Matches($shared, '(?m)^  - m_Id: (\d+)\r?\n    m_Key: ([^\r\n]+)')) {
    $entries[$match.Groups[2].Value] = $match.Groups[1].Value
}
$values = @{}
foreach ($match in [regex]::Matches($english, '(?m)^  - m_Id: (\d+)\r?\n    m_Localized: ([^\r\n]+)')) {
    $values[$match.Groups[1].Value] = $match.Groups[2].Value
}
$captions = [Collections.Generic.HashSet[string]]::new()
foreach ($file in Get-ChildItem (Join-Path $root 'src/Screens') -Filter '*.cs') {
    $source = [IO.File]::ReadAllText($file.FullName)
    # Literal and conditional UI calls, plus shared native-caption maps.
    foreach ($part in [regex]::Matches($source, '(?s)GameText\.UI\([^;]*?\)|NativeLabels = .*?\r?\n        };')) {
        foreach ($key in [regex]::Matches($part.Value, '"(UI_[A-Za-z0-9_]+)"')) {
            if (!$key.Groups[1].Value.EndsWith('_')) { [void]$captions.Add($key.Groups[1].Value) }
        }
    }
}
foreach ($name in @('StatDetails','Logbook','Cosmetics','LevelPassStore','Emote','Escape')) {
    [void]$captions.Add("UI_MenuBar_${name}Title")
    [void]$captions.Add("UI_MenuBar_${name}Description")
}
foreach ($key in $captions) {
    if (!$entries.ContainsKey($key)) { throw "Missing native UI key: $key" }
    $text = $values[$entries[$key]]
    if ([string]::IsNullOrWhiteSpace($text)) { throw "Empty native UI caption: $key" }
    if ($text.Contains('[')) { throw "Parameterized native string used as an unformatted caption: $key = $text" }
}
# The source settings labels must cover every actual setting; only unlabeled close and the
# accessibility-only connection-mode grouping may retain mod labels.
$settings = [IO.File]::ReadAllText((Join-Path $root 'src/Screens/SettingsControls.cs'))
foreach ($id in @('title','mode','resolution','vsync','framerate','msaa','master','music','effects','voice',
    'mute_background','screen_shake','combat_details','proximity','stats_overlay','mana_warning','online_mode','language','region')) {
    if ($settings -notmatch ('\["' + $id + '"\] = "UI_')) { throw "Setting lacks a native caption: $id" }
}
# These fields have no serialized field-title reference. Their native screen captions must
# remain available before the first focus announcement (not only after a native update).
foreach ($name in @('NameChange','CodeRedeem')) {
    $prefab = [IO.File]::ReadAllText((Join-Path $root "decompiled/assets/unity/ExportedProject/Assets/GameObject/${name}Screen.prefab"))
    if ($prefab -notmatch 'titleLocEvent: \{fileID: 0\}') { throw "Recheck native field caption assumptions for $name" }
}
function Read-NativeTable([string]$name) {
    $keyIds = @{}
    foreach ($match in [regex]::Matches([IO.File]::ReadAllText((Join-Path $tables "$name Shared Data.asset")), '(?m)^  - m_Id: (\d+)\r?\n    m_Key: ([^\r\n]+)')) {
        $keyIds[$match.Groups[1].Value] = $match.Groups[2].Value
    }
    $textByKey = @{}
    foreach ($match in [regex]::Matches([IO.File]::ReadAllText((Join-Path $tables "${name}_en-US.asset")), '(?m)^  - m_Id: (\d+)\r?\n    m_Localized: ([^\r\n]+)')) {
        $textByKey[$keyIds[$match.Groups[1].Value]] = $match.Groups[2].Value
    }
    return @{ Keys = $keyIds; Text = $textByKey }
}
$dialog = Read-NativeTable 'DialogStaticStringTable'
$options = [Collections.Generic.HashSet[string]]::new()
foreach ($file in Get-ChildItem (Join-Path $root 'src/Screens') -Filter '*.cs') {
    foreach ($match in [regex]::Matches([IO.File]::ReadAllText($file.FullName), 'GameText\.DialogOption\("([^"]+)"\)')) {
        [void]$options.Add($match.Groups[1].Value)
    }
}
foreach ($option in $options) {
    $text = $dialog.Text["Dialog_Option_$option"]
    if (!$text -or $text.Contains('[')) { throw "Missing or parameterized dialog option: $option" }
}
$cosmetics = Read-NativeTable 'CosmeticSlotStaticStringTable'
$enumNames = @{}
foreach ($match in [regex]::Matches([IO.File]::ReadAllText((Join-Path $root 'decompiled/Assembly-CSharp/ShinyShoe/Ares/CosmeticSlotType.cs')), '(\w+) = (\d+)')) {
    $enumNames[$match.Groups[2].Value] = $match.Groups[1].Value
}
$asset = [IO.File]::ReadAllText((Join-Path $root 'decompiled/assets/unity/ExportedProject/Assets/MonoBehaviour/CosmeticSlotTypeVisualData.asset'))
$slotCount = 0
foreach ($match in [regex]::Matches($asset, '(?s)- cosmeticSlotTypeRaw: (\d+).*?m_KeyId: (\d+)')) {
    $expected = 'CosmeticSlot_' + $enumNames[$match.Groups[1].Value]
    if ($cosmetics.Keys[$match.Groups[2].Value] -cne $expected -or !$cosmetics.Text[$expected]) { throw "Native slot caption mapping changed: $expected" }
    $slotCount++
}
foreach ($key in @('CosmeticSlot_Emote','CosmeticSlot_CosmeticBundle')) {
    if (!$cosmetics.Text[$key]) { throw "Missing native cosmetic caption: $key" }; $slotCount++
}
"PASS: $($captions.Count) native UI captions, $($options.Count) dialog options and $slotCount serialized cosmetic captions; all settings map to native text; unlabeled field fallbacks verified."
