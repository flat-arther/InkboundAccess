# Map extracted binding definitions to native sprite crops for description authoring.
[CmdletBinding()]
param([string]$OutputDir = '.local-tools/binding-artwork')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$assetRoot = (Resolve-Path 'decompiled/assets/unity/ExportedProject/Assets').Path
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$english = @{}
$tableDir = Join-Path $assetRoot 'Data/Localization/Tables/ScriptableObjects'
foreach ($table in 'SoAbilityDataStringTable','SoMiscStringTable') {
    $keys = @{}
    $shared = Get-Content (Join-Path $tableDir ($table + ' Shared Data.asset')) -Raw
    foreach ($match in [regex]::Matches($shared, '  - m_Id: (\d+)\r?\n    m_Key: ([^\r\n]+)')) {
        $keys[$match.Groups[1].Value] = $match.Groups[2].Value
    }
    $localized = Get-Content (Join-Path $tableDir ($table + '_en-US.asset')) -Raw
    # Only single-line names are consumed, not folded/multiline descriptions.
    foreach ($match in [regex]::Matches($localized, '  - m_Id: (\d+)\r?\n    m_Localized: ([^\r\n]+)')) {
        $key = $keys[$match.Groups[1].Value]
        if ($key -match '_(abilityName|abilityNameOverride|className)-') {
            $english[$key] = $match.Groups[2].Value.Trim("'").Replace("''", "'")
        }
    }
}
$starters = @{}
foreach ($file in Get-ChildItem 'decompiled/assets/definitions/CharacterClassData' -Filter '*.json') {
    $class = Get-Content $file.FullName -Raw | ConvertFrom-Json
    foreach ($ability in $class.fields.starterAbilities) {
        $starters[$ability.guid] = $english[$class.fields.className]
    }
}
$spriteFiles = @{}
foreach ($file in Get-ChildItem $assetRoot -Recurse -Filter 'UI_Atlas_AbilityIcons*.asset' | Sort-Object FullName) {
    if (!$spriteFiles.ContainsKey($file.BaseName)) { $spriteFiles[$file.BaseName] = $file.FullName }
}
# Follow the same base collection used by LogbookScreen, then its ascension links.
$definitions = @{}
foreach ($file in Get-ChildItem 'decompiled/assets/definitions/AbilityData' -Filter '*.json') {
    $data = Get-Content $file.FullName -Raw | ConvertFrom-Json
    $definitions[$data.assetKey.Split('-')[0]] = $data
}
$player = @{}
foreach ($guid in $starters.Keys) { $player[$guid] = 'Starter' }
$collectionFound = $false
foreach ($file in Get-ChildItem 'decompiled/assets/definitions/AbilityListData' -Filter '*.json') {
    $list = Get-Content $file.FullName -Raw | ConvertFrom-Json
    if ($list.dataId -eq '6hsNhmUC') {
        $collectionFound = $true
        foreach ($ability in $list.fields.abilities) { $player[$ability.guid] = 'Logbook draft list' }
    }
}
if (!$collectionFound) { throw 'Logbook binding list 6hsNhmUC was not found' }
$pending = [Collections.Generic.Queue[string]]::new()
foreach ($guid in @($player.Keys)) { $pending.Enqueue($guid) }
while ($pending.Count) {
    $guid = $pending.Dequeue()
    if (!$definitions.ContainsKey($guid)) { throw "Missing player definition: $guid" }
    foreach ($ascension in $definitions[$guid].fields.ascensions) {
        if (!$player.ContainsKey($ascension.guid)) {
            $player[$ascension.guid] = 'Ascension'
            $pending.Enqueue($ascension.guid)
        }
    }
}
function Export-ArtCrop($art) {
    if (!$art.m_SubObjectName) { return 'No sprite reference' }
    $sprite = $spriteFiles[$art.m_SubObjectName]
    if (!$sprite) { return 'Sprite missing' }
    $yaml = Get-Content $sprite -Raw
    if ($yaml -notmatch ('m_RenderDataKey:\s+' + [regex]::Escape($art.m_AssetGUID) + ':')) {
        return 'Sprite asset GUID mismatch'
    }
    $rect = [regex]::Match($yaml, 'm_Rect:\s+serializedVersion: \d+\s+x: (\d+)\s+y: (\d+)\s+width: (\d+)\s+height: (\d+)')
    $texture = Join-Path (Split-Path $sprite) (($art.m_SubObjectName -replace '_\d+$', '') + '.png')
    if (!$rect.Success -or !(Test-Path $texture)) { return 'Texture or rectangle missing' }
    $textureGuid = [regex]::Match($yaml, 'texture: \{fileID: \d+, guid: ([a-f0-9]+),').Groups[1].Value
    if (!(Test-Path ($texture + '.meta')) -or
        (Get-Content ($texture + '.meta') -Raw) -notmatch ('(?m)^guid: ' + [regex]::Escape($textureGuid) + '\r?$')) {
        return 'Texture asset GUID mismatch'
    }
    $cropPath = Join-Path $OutputDir ($art.m_SubObjectName + '.png')
    $image = [Drawing.Bitmap]::FromFile($texture)
    try {
        $bounds = [Drawing.Rectangle]::new([int]$rect.Groups[1].Value, $image.Height - [int]$rect.Groups[2].Value - [int]$rect.Groups[4].Value, [int]$rect.Groups[3].Value, [int]$rect.Groups[4].Value)
        $crop = $image.Clone($bounds, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
        try { $crop.Save([IO.Path]::GetFullPath($cropPath), [Drawing.Imaging.ImageFormat]::Png) } finally { $crop.Dispose() }
    } finally { $image.Dispose() }
    return 'Extracted rectangle; display mask unverified'
}
$rows = @(foreach ($file in Get-ChildItem 'decompiled/assets/definitions/AbilityData' -Filter '*.json') {
    $data = Get-Content $file.FullName -Raw | ConvertFrom-Json
    $art = $data.fields.assetAddressArtLarge
    if (!$art.m_SubObjectName) { $art = $data.fields.assetAddressArt }
    if ($art.m_SubObjectName -notlike 'UI_Atlas_AbilityIcons*') { continue }
    $guid = $data.assetKey.Split('-')[0]
    $name = $english[$data.fields.abilityName]
    $cropPath = Join-Path $OutputDir ($art.m_SubObjectName + '.png')
    $status = Export-ArtCrop $art
    [pscustomobject]@{ dataId=$data.dataId; guid=$guid; name=$name; starterAspect=$starters[$guid]; playerSource=$player[$guid]; definition=$data.name; nameKey=$data.fields.abilityName; sprite=$art.m_SubObjectName; originalAssetGuid=$art.m_AssetGUID; visualOverride=$data.fields.useVisualStateOverride; crop=$cropPath.Replace('\','/'); status=$status }
})
$rows | Sort-Object starterAspect,name,dataId | Export-Csv (Join-Path $OutputDir 'bindings.csv') -NoTypeInformation -Encoding UTF8
$artRows = @(foreach ($guid in $player.Keys) {
    $data = $definitions[$guid]
    $variants = @(
        @{ kind='Normal'; art=$data.fields.assetAddressArt; name=$english[$data.fields.abilityName]; condition='' },
        @{ kind='Large'; art=$data.fields.assetAddressArtLarge; name=$english[$data.fields.abilityName]; condition='' }
    )
    if ($data.fields.useVisualStateOverride) {
        $override = $data.fields.abilityDataVisualStateOverride
        $variants += @{ kind='Override normal'; art=$override.assetAddressArtOverride; name=$english[$override.abilityNameOverride]; condition=$override.overrideRequiredStatusEffect }
        $variants += @{ kind='Override large'; art=$override.assetAddressArtLargeOverride; name=$english[$override.abilityNameOverride]; condition=$override.overrideRequiredStatusEffect }
    }
    foreach ($variant in $variants) {
        $art = $variant.art
        $status = Export-ArtCrop $art
        $path = Join-Path $OutputDir ($art.m_SubObjectName + '.png')
        $hash = if ($status -like 'Extracted*') { (Get-FileHash $path -Algorithm SHA256).Hash } else { '' }
        [pscustomobject]@{ dataId=$data.dataId; name=$variant.name; playerSource=$player[$guid]; kind=$variant.kind; requiredStatusEffect=$variant.condition; sprite=$art.m_SubObjectName; originalAssetGuid=$art.m_AssetGUID; crop=$path.Replace('\','/'); sha256=$hash; status=$status }
    }
})
$artRows | Sort-Object playerSource,name,dataId,kind | Export-Csv (Join-Path $OutputDir 'player-art.csv') -NoTypeInformation -Encoding UTF8
$starterRows = @($rows | Where-Object starterAspect | Sort-Object starterAspect,name)
$sheet = [Drawing.Bitmap]::new(1000, [int]([Math]::Ceiling($starterRows.Count / 5.0) * 225))
$graphics = [Drawing.Graphics]::FromImage($sheet)
$font = [Drawing.Font]::new('Arial', 10)
try {
    $graphics.Clear([Drawing.Color]::FromArgb(35,35,35))
    for ($i=0; $i -lt $starterRows.Count; $i++) {
        $row=$starterRows[$i]; $left=($i % 5)*200; $top=[int][Math]::Floor($i/5)*225
        if (Test-Path $row.crop) {
            $image=[Drawing.Bitmap]::FromFile([IO.Path]::GetFullPath($row.crop))
            try { $graphics.DrawImage($image, $left+10, $top, 180, 180) } finally { $image.Dispose() }
        }
        $graphics.DrawString(($i+1).ToString()+'. '+$row.name+"`n"+$row.starterAspect, $font, [Drawing.Brushes]::White, [single]($left+5), [single]($top+182))
    }
    $sheet.Save([IO.Path]::GetFullPath((Join-Path $OutputDir 'starters.png')), [Drawing.Imaging.ImageFormat]::Png)
} finally { $font.Dispose(); $graphics.Dispose(); $sheet.Dispose() }
Write-Output "Mapped $($rows.Count) icon-bearing definitions; $($starterRows.Count) starter bindings; $(@($rows.sprite | Sort-Object -Unique).Count) unique sprite references."

