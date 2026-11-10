# Audit consumable definitions and native Logbook lists; extract unmodified sprite crops.
[CmdletBinding()]
param([string]$OutputDir = '.local-tools/consumable-artwork',
    [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$assetRoot = (Resolve-Path 'decompiled/assets/unity/ExportedProject/Assets').Path
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$catalog = [IO.File]::ReadAllText((Join-Path $GameDir 'Inkbound_Data/StreamingAssets/aa/catalog.json')) | ConvertFrom-Json
$catalogKeys = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($catalog.m_KeyDataString))
function Export-ArtCrop($art) {
    $sprite = $spriteFiles[$art.m_SubObjectName]
    if (!$sprite) { return 'Referenced sprite not exported' }
    $yaml = Get-Content $sprite -Raw
    if ($yaml -notmatch ('m_RenderDataKey:\s+' + [regex]::Escape($art.m_AssetGUID) + ':')) { throw 'Sprite GUID mismatch' }
    $rect = [regex]::Match($yaml, 'm_Rect:\s+serializedVersion: \d+\s+x: ([\d.]+)\s+y: ([\d.]+)\s+width: ([\d.]+)\s+height: ([\d.]+)')
    $texture = Join-Path (Split-Path $sprite) (($art.m_SubObjectName -replace '_\d+$', '') + '.png')
    if (!$rect.Success -or !(Test-Path $texture)) { throw 'Texture or rectangle missing' }
    $textureGuid = [regex]::Match($yaml, 'texture: \{fileID: \d+, guid: ([a-f0-9]+),').Groups[1].Value
    if ((Get-Content ($texture + '.meta') -Raw) -notmatch ('(?m)^guid: ' + [regex]::Escape($textureGuid) + '\r?$')) { throw 'Texture GUID mismatch' }
    $values = @(1..4 | ForEach-Object { [double]::Parse($rect.Groups[$_].Value, [Globalization.CultureInfo]::InvariantCulture) })
    $image = [Drawing.Bitmap]::FromFile($texture)
    try {
        $x=[int][Math]::Floor($values[0]); $y=[int][Math]::Floor($image.Height-$values[1]-$values[3])
        $right=[int][Math]::Ceiling($values[0]+$values[2]); $bottom=[int][Math]::Ceiling($image.Height-$values[1])
        $crop = $image.Clone([Drawing.Rectangle]::new($x,$y,$right-$x,$bottom-$y), [Drawing.Imaging.PixelFormat]::Format32bppArgb)
        try { $crop.Save([IO.Path]::GetFullPath((Join-Path $OutputDir ($art.m_SubObjectName+'.png'))), [Drawing.Imaging.ImageFormat]::Png) } finally { $crop.Dispose() }
    } finally { $image.Dispose() }
    return 'Extracted enclosing rectangle; display mask unverified'
}
$spriteFiles = @{}
foreach ($file in Get-ChildItem $assetRoot -Recurse -Filter 'UI_Atlas_*.asset' | Sort-Object FullName) {
    if (!$spriteFiles.ContainsKey($file.BaseName)) { $spriteFiles[$file.BaseName] = $file.FullName }
}
$tableDir = Join-Path $assetRoot 'Data/Localization/Tables/ScriptableObjects'
$keys = @{}; $english = @{}
foreach ($match in [regex]::Matches((Get-Content (Join-Path $tableDir 'SoEquipmentDataStringTable Shared Data.asset') -Raw -Encoding UTF8), '  - m_Id: (\d+)\r?\n    m_Key: ([^\r\n]+)')) {
    $keys[$match.Groups[1].Value] = $match.Groups[2].Value
}
foreach ($match in [regex]::Matches((Get-Content (Join-Path $tableDir 'SoEquipmentDataStringTable_en-US.asset') -Raw -Encoding UTF8), '  - m_Id: (\d+)\r?\n    m_Localized: ([^\r\n]+)')) {
    $english[$keys[$match.Groups[1].Value]] = $match.Groups[2].Value.Trim("'").Replace("''", "'")
}
$definitions = @{}
foreach ($file in Get-ChildItem decompiled/assets/definitions/EquipmentData -Filter '*.json') {
    $data = Get-Content $file.FullName -Raw | ConvertFrom-Json
    $definitions[$data.assetKey.Split('-')[0]] = $data
}
$membership = @{}
$listIds = @{ O0OTMWII='Potion'; BhXuVmxK='Fish'; rxpyO1SQ='Key' }
$found = @{}
foreach ($file in Get-ChildItem decompiled/assets/definitions/LootListData -Filter '*.json') {
    $data = [IO.File]::ReadAllText($file.FullName) | ConvertFrom-Json
    if (!$listIds.ContainsKey($data.dataId)) { continue }
    $found[$data.dataId] = $true
    foreach ($ticket in $data.fields.lootTickets) {
        $guid = $ticket.lootData.equipmentData.guid
        if (!$guid -or !$definitions.ContainsKey($guid)) { throw "Missing equipment in Logbook list $($data.dataId)" }
        $membership[$guid] = $listIds[$data.dataId]
    }
}
if ($found.Count -ne 3) { throw 'Expected all three native consumable Logbook lists' }
$inventory = @(foreach ($data in $definitions.Values | Sort-Object dataId) {
    $guid = $data.assetKey.Split('-')[0]
    if ($data.fields.equipmentType.'$enum' -notin 6,7 -and !$membership.ContainsKey($guid)) { continue }
    [pscustomobject]@{ dataId=$data.dataId; name=$english[$data.fields.equipmentName]; nameKey=$data.fields.equipmentName
        definition=$data.name; equipmentType=$data.fields.equipmentType.'$enum'; logbook=$membership[$guid]
        normalSprite=$data.fields.assetAddressIcon.m_SubObjectName; largeSprite=$data.fields.assetAddressIconLarge.m_SubObjectName
        status=$(if ($data.fields.assetAddressIcon.m_SubObjectName -or $data.fields.assetAddressIconLarge.m_SubObjectName) {'Artwork mapped'} else {'No sprite references'}) }
})
$byId = @{}; foreach ($data in $definitions.Values) { $byId[$data.dataId] = $data }
$rows = @(foreach ($entry in $inventory) {
    $data = $byId[$entry.dataId]
    foreach ($kind in 'Normal','Large') {
        $art = if ($kind -eq 'Large') { $data.fields.assetAddressIconLarge } else { $data.fields.assetAddressIcon }
        $fallback = $false
        # The native getter falls back only for a null reference. An existing empty
        # AssetReference returns an empty RuntimeKey, not the normal image.
        if ($kind -eq 'Large' -and $null -eq $art) { $art = $data.fields.assetAddressIcon; $fallback = $true }
        if (!$art.m_SubObjectName) { continue }
        $status = Export-ArtCrop $art
        $path = Join-Path $OutputDir ($art.m_SubObjectName + '.png')
        [pscustomobject]@{ dataId=$data.dataId; name=$english[$data.fields.equipmentName]; definition=$data.name
            logbook=$entry.logbook; kind=$kind; normalFallback=$fallback; sprite=$art.m_SubObjectName
            originalAssetGuid=$art.m_AssetGUID; crop=$(if ($status -like 'Extracted*') {$path.Replace('\','/')} else {''})
            sha256=$(if ($status -like 'Extracted*') {(Get-FileHash $path -Algorithm SHA256).Hash} else {''})
            catalogGuidPresent=$catalogKeys.Contains($art.m_AssetGUID); status=$status }
    }
})
$rows = @($rows | Sort-Object name,dataId,kind)
foreach ($entry in $inventory) {
    $images = @($rows | Where-Object dataId -eq $entry.dataId)
    if (@($images | Where-Object { !$_.sha256 }).Count) {
        $entry.status = 'Referenced sprite not exported'
        if (!@($images | Where-Object catalogGuidPresent -eq $true).Count) {
            $entry.status += '; GUID absent from installed catalog key data'
        }
    }
}
$inventory | Export-Csv (Join-Path $OutputDir 'inventory.csv') -NoTypeInformation -Encoding UTF8
$rows | Export-Csv (Join-Path $OutputDir 'player-art.csv') -NoTypeInformation -Encoding UTF8
$large = @($rows | Where-Object { $_.kind -eq 'Large' -and $_.sha256 })
$font = [Drawing.Font]::new('Arial', 10)
try {
    for ($start=0; $start -lt $large.Count; $start+=24) {
        $sheet = [Drawing.Bitmap]::new(1536, 1184)
        $graphics = [Drawing.Graphics]::FromImage($sheet)
        try {
            $graphics.Clear([Drawing.Color]::FromArgb(35,35,35))
            for ($j=0; $j -lt 24 -and ($start+$j) -lt $large.Count; $j++) {
                $row=$large[$start+$j]; $x=($j%6)*256; $y=[int][Math]::Floor($j/6)*296
                $image=[Drawing.Bitmap]::FromFile([IO.Path]::GetFullPath($row.crop))
                try { $graphics.DrawImageUnscaled($image,$x,$y) } finally { $image.Dispose() }
                $graphics.DrawString(($start+$j+1).ToString()+'. '+$row.name, $font, [Drawing.Brushes]::White, [single]$x, [single]($y+256))
            }
            $sheet.Save([IO.Path]::GetFullPath((Join-Path $OutputDir ('review-'+($start+1)+'.png'))), [Drawing.Imaging.ImageFormat]::Png)
        } finally { $graphics.Dispose(); $sheet.Dispose() }
    }
    # Compare subjects across small/large resolutions without asserting crop equivalence.
    for ($start=0; $start -lt $large.Count; $start+=64) {
        $sheet = [Drawing.Bitmap]::new(1024, 704)
        $graphics = [Drawing.Graphics]::FromImage($sheet)
        try {
            $graphics.Clear([Drawing.Color]::FromArgb(35,35,35))
            for ($j=0; $j -lt 64 -and ($start+$j) -lt $large.Count; $j++) {
                $row=$large[$start+$j]; $x=($j%8)*128; $y=[int][Math]::Floor($j/8)*88
                $normal=$rows | Where-Object { $_.dataId -eq $row.dataId -and $_.kind -eq 'Normal' }
                $slot=0
                foreach ($entry in $normal,$row) {
                    $image=[Drawing.Bitmap]::FromFile([IO.Path]::GetFullPath($entry.crop))
                    try { $graphics.DrawImage($image,$x+$slot*64,$y,64,64) } finally { $image.Dispose() }
                    $slot++
                }
                $graphics.DrawString(($start+$j+1).ToString(),$font,[Drawing.Brushes]::White,[single]$x,[single]($y+64))
            }
            $sheet.Save([IO.Path]::GetFullPath((Join-Path $OutputDir ('pairs-'+($start+1)+'.png'))), [Drawing.Imaging.ImageFormat]::Png)
        } finally { $graphics.Dispose(); $sheet.Dispose() }
    }
} finally { $font.Dispose() }
Write-Output "Audited $($inventory.Count) consumable definitions; $($large.Count) illustrated items; $($rows.Count) image references, $(@($rows | Where-Object sha256).Count) extracted."
