# Audit every augment definition and every binding-to-augment link. Reuses native binding crops.
[CmdletBinding()]
param([string]$OutputDir = 'tools/local/augment-artwork')
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $OutputDir | Out-Null
$defs = @{}
foreach ($kind in 'AbilityData','AbilityUpgradeData','StatusEffectData','HelperData') {
    $defs[$kind] = @{}
    foreach ($file in Get-ChildItem "decompiled/assets/definitions/$kind" -Filter '*.json') {
        $data = [IO.File]::ReadAllText($file.FullName) | ConvertFrom-Json
        $defs[$kind][$data.assetKey.Split('-')[0]] = $data
    }
}
$art = @(Import-Csv docs/data/binding-artwork-player-art.csv)
$english = @{}
$tableDir = 'decompiled/assets/unity/ExportedProject/Assets/Data/Localization/Tables/ScriptableObjects'
$keys = @{}
$shared = [IO.File]::ReadAllText((Join-Path $PWD "$tableDir/SoHelperDataStringTable Shared Data.asset"))
foreach ($match in [regex]::Matches($shared, '  - m_Id: (\d+)\r?\n    m_Key: ([^\r\n]+)')) {
    $keys[$match.Groups[1].Value] = $match.Groups[2].Value
}
$localized = [IO.File]::ReadAllText((Join-Path $PWD "$tableDir/SoHelperDataStringTable_en-US.asset"))
foreach ($match in [regex]::Matches($localized, '  - m_Id: (\d+)\r?\n    m_Localized: ([^\r\n]+)')) {
    $english[$keys[$match.Groups[1].Value]] = $match.Groups[2].Value.Trim("'").Replace("''", "'")
}
$spriteKeys = [ordered]@{}
foreach ($row in $art) {
    $key = 'artwork.binding.' + $row.dataId
    if ($row.kind -like 'Override*') { $key += '.alternate' }
    $spriteKeys[$row.originalAssetGuid + '[' + $row.sprite + ']'] = $key
}
$player = @{}; foreach ($row in $art) { $player[$row.dataId] = $true }
$links = @(foreach ($binding in $defs.AbilityData.Values | Sort-Object dataId) {
    foreach ($list in 'mainUpgrades','bonusUpgrades') {
        foreach ($reference in $binding.fields.$list) {
            $upgrade = $defs.AbilityUpgradeData[$reference.guid]
            if (!$upgrade) { throw "Missing upgrade $($reference.guid)" }
            $effect = $defs.StatusEffectData[$upgrade.fields.statusEffect.guid]
            if (!$effect) { throw "Missing effect for $($upgrade.dataId)" }
            $image = $binding.fields.assetAddressArtLarge
            $address = $image.m_AssetGUID + '[' + $image.m_SubObjectName + ']'
            [pscustomobject]@{ bindingId=$binding.dataId; augmentId=$upgrade.dataId; effectId=$effect.dataId
                list=$list; playerBinding=$player.ContainsKey($binding.dataId); sprite=$image.m_SubObjectName
                address=$address; localeKey=$spriteKeys[$address]; definition=$upgrade.name }
        }
    }
})
$inventory = @(foreach ($upgrade in $defs.AbilityUpgradeData.Values | Sort-Object dataId) {
    $effect = $defs.StatusEffectData[$upgrade.fields.statusEffect.guid]
    $helper = $defs.HelperData[$effect.fields.helperData.guid]
    $image = $effect.fields.assetAddressLarge
    $address = $image.m_AssetGUID + '[' + $image.m_SubObjectName + ']'
    $matching = @($links | Where-Object augmentId -eq $upgrade.dataId)
    $small = $helper.fields.assetAddressSmall
    $smallAddress = $small.m_AssetGUID + '[' + $small.m_SubObjectName + ']'
    [pscustomobject]@{ augmentId=$upgrade.dataId; name=$english[$helper.fields.titleKey]; nameKey=$helper.fields.titleKey
        effectId=$effect.dataId; helperId=$helper.dataId; helperSprite=$small.m_SubObjectName
        helperAddress=$smallAddress; helperLocaleKey=$spriteKeys[$smallAddress]; definition=$upgrade.name
        bindingLinks=$matching.Count; playerLinks=@($matching | Where-Object playerBinding).Count
        fallbackSprite=$image.m_SubObjectName; fallbackAddress=$address; localeKey=$spriteKeys[$address] }
})
$links | Export-Csv "$OutputDir/links.csv" -NoTypeInformation -Encoding UTF8
$inventory | Export-Csv "$OutputDir/inventory.csv" -NoTypeInformation -Encoding UTF8
$spriteKeys | ConvertTo-Json -Depth 3 | Set-Content "$OutputDir/sprites.json" -Encoding UTF8
$missing = @($links | Where-Object { $_.playerBinding -and !$_.localeKey })
if ($missing.Count) { throw "$($missing.Count) player augment links lack descriptions" }
if (@($inventory | Where-Object { !$_.name -or !$_.helperLocaleKey -or !$_.localeKey }).Count) {
    throw 'An augment lacks a native name, helper image or fallback image description'
}
Write-Output "$($inventory.Count) augment definitions; $($links.Count) links; $(@($links | Where-Object playerBinding).Count) player links; $(@($inventory | Where-Object { !$_.localeKey }).Count) unmapped fallback references."
