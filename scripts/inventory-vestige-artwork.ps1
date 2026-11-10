# Map the native Logbook vestige list to unmodified exported sprite crops.
[CmdletBinding()]
param([string]$OutputDir = '.local-tools/vestige-artwork')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$assetRoot = (Resolve-Path 'decompiled/assets/unity/ExportedProject/Assets').Path
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
function Export-ArtCrop($art) {
    $sprite = $spriteFiles[$art.m_SubObjectName]
    if (!$sprite) { throw "Sprite missing: $($art.m_SubObjectName)" }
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
foreach ($file in Get-ChildItem $assetRoot -Recurse -Filter 'UI_Atlas_AccesIcons*.asset' | Sort-Object FullName) {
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
$list = @(Get-ChildItem decompiled/assets/definitions/LootListData -Filter '*.json' | ForEach-Object {
    $data = Get-Content $_.FullName -Raw | ConvertFrom-Json
    if ($data.dataId -eq 'QAgrXo76') { $data }
})
if ($list.Count -ne 1) { throw 'Expected native Logbook vestige list QAgrXo76.' }
$rows = @(foreach ($ticket in $list[0].fields.lootTickets) {
    $guid = $ticket.lootData.equipmentData.guid
    if (!$definitions.ContainsKey($guid)) { throw "Missing vestige definition: $guid" }
    $data = $definitions[$guid]
    foreach ($kind in 'Normal','Large') {
        $art = if ($kind -eq 'Large') { $data.fields.assetAddressIconLarge } else { $data.fields.assetAddressIcon }
        $status = Export-ArtCrop $art
        if ($status -notlike 'Extracted*') { throw "$($data.dataId): $status" }
        $path = Join-Path $OutputDir ($art.m_SubObjectName + '.png')
        [pscustomobject]@{ dataId=$data.dataId; name=$english[$data.fields.equipmentName]; definition=$data.name; kind=$kind; sprite=$art.m_SubObjectName; originalAssetGuid=$art.m_AssetGUID; crop=$path.Replace('\','/'); sha256=(Get-FileHash $path -Algorithm SHA256).Hash; status=$status }
    }
})
$rows = @($rows | Sort-Object name,dataId,kind)
$rows | Export-Csv (Join-Path $OutputDir 'player-art.csv') -NoTypeInformation -Encoding UTF8
$large = @($rows | Where-Object kind -eq Large)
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
Write-Output "Mapped $($large.Count) native vestiges and $($rows.Count) image references."
