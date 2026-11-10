# Resolve native trinket image references to original exported sprites.
[CmdletBinding()]
param([string]$OutputDir = '.local-tools/trinket-artwork')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = (Resolve-Path 'decompiled/assets/unity/ExportedProject/Assets').Path
New-Item -ItemType Directory -Force $OutputDir | Out-Null
$sprites = @{}; $textures = @{}
# Index original sprite identities, not AssetRipper's regenerated .asset.meta GUIDs.
$imageRoots = @('Art/UI/Trinkets') | ForEach-Object { Join-Path $root $_ }
foreach ($file in Get-ChildItem $imageRoots -Recurse -File -Filter '*.asset') {
    $yaml = [IO.File]::ReadAllText($file.FullName)
    $match = [regex]::Match($yaml, 'm_RenderDataKey:\s+([a-f0-9]{32}):')
    if ($match.Success) {
        $key = $match.Groups[1].Value
        if (!$sprites.ContainsKey($key)) { $sprites[$key] = $file.FullName }
        $spriteName = [regex]::Match($yaml, '(?m)^  m_Name: ([^\r\n]+)').Groups[1].Value
        $sprites[$key+':'+$spriteName] = $file.FullName
    }
}
foreach ($file in Get-ChildItem $imageRoots -Recurse -File -Filter '*.png.meta') {
    $guid = [regex]::Match([IO.File]::ReadAllText($file.FullName), '(?m)^guid: ([a-f0-9]{32})').Groups[1].Value
    $textures[$guid] = $file.FullName.Substring(0, $file.FullName.Length - 5)
}
$tableDir = Join-Path $root 'Data/Localization/Tables/ScriptableObjects'
$names = @{}
foreach ($table in 'SoMiscStringTable') {
    $keys = @{}
    foreach ($m in [regex]::Matches([IO.File]::ReadAllText((Join-Path $tableDir "$table Shared Data.asset")), '  - m_Id: (\d+)\r?\n    m_Key: ([^\r\n]+)')) { $keys[$m.Groups[1].Value] = $m.Groups[2].Value }
    foreach ($m in [regex]::Matches([IO.File]::ReadAllText((Join-Path $tableDir ($table+'_en-US.asset'))), '  - m_Id: (\d+)\r?\n    m_Localized: ([^\r\n]+)')) { $names[$keys[$m.Groups[1].Value]] = $m.Groups[2].Value.Trim("'").Replace("''", "'") }
}
$rows = @(foreach ($type in 'TrinketData') {
    foreach ($file in Get-ChildItem "decompiled/assets/definitions/$type" -Filter '*.json' | Sort-Object Name) {
        $data = Get-Content $file.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
        $f = $data.fields
        $nameKey = $f.trinketName
        if ($f.isWorkInProgress) { throw "Unexpected unfinished trinket: $($data.dataId)" }
        $refs = [ordered]@{ Small=$f.assetAddressIcon64; Medium=$f.assetAddressIcon128; Large=$f.assetAddressIcon256 }
        foreach ($kind in $refs.Keys) {
            $art = $refs[$kind]

            $status = 'Missing reference'; $cropPath=''; $hash=''; $sprite=''; $rectText=''; $width=0; $height=0; $source=''
            if ($art.m_AssetGUID -and $sprites.ContainsKey($art.m_AssetGUID)) {
                $spriteKey = $art.m_AssetGUID
                if ($art.m_SubObjectName) { $spriteKey += ':'+$art.m_SubObjectName }
                if (!$sprites.ContainsKey($spriteKey)) { throw "Named sprite missing: $spriteKey" }
                $source = $sprites[$spriteKey]; $yaml = [IO.File]::ReadAllText($source)
                $sprite = [regex]::Match($yaml, '(?m)^  m_Name: ([^\r\n]+)').Groups[1].Value
                if ($art.m_SubObjectName -and $sprite -ne $art.m_SubObjectName) { throw "Sprite name mismatch: $($data.dataId)" }
                $rect = [regex]::Match($yaml, 'm_Rect:\s+serializedVersion: \d+\s+x: ([\d.]+)\s+y: ([\d.]+)\s+width: ([\d.]+)\s+height: ([\d.]+)')
                $texGuid = [regex]::Match($yaml, 'texture: \{fileID: \d+, guid: ([a-f0-9]+),').Groups[1].Value
                if (!$rect.Success -or !$textures.ContainsKey($texGuid)) { throw "Texture or rect missing: $source" }
                $v = @(1..4 | ForEach-Object { [double]::Parse($rect.Groups[$_].Value, [Globalization.CultureInfo]::InvariantCulture) })
                $rectText = $v -join ','
                $cropPath = (Join-Path $OutputDir ($art.m_AssetGUID+'_'+$sprite+'.png')).Replace('\','/')
                $bitmap = [Drawing.Bitmap]::FromFile($textures[$texGuid])
                try {
                    if ($v[0] -lt -0.001 -or $v[1] -lt -0.001 -or $v[0]+$v[2] -gt $bitmap.Width+0.001 -or $v[1]+$v[3] -gt $bitmap.Height+0.001) { throw "Invalid source bounds: $source" }
                    # Exported float rectangles can exceed an edge by a few millionths of a pixel.
                    $x=[int][Math]::Max(0,[Math]::Floor($v[0])); $y=[int][Math]::Max(0,[Math]::Floor($bitmap.Height-$v[1]-$v[3])); $width=[int][Math]::Min($bitmap.Width,[Math]::Ceiling($v[0]+$v[2]))-$x; $height=[int][Math]::Min($bitmap.Height,[Math]::Ceiling($bitmap.Height-$v[1]))-$y
                    if ($x -lt 0 -or $y -lt 0 -or $x+$width -gt $bitmap.Width -or $y+$height -gt $bitmap.Height) { throw "Out of bounds: $($data.dataId) $kind $source rect $rectText texture $($bitmap.Width)x$($bitmap.Height)" }
                    $crop=$bitmap.Clone([Drawing.Rectangle]::new($x,$y,$width,$height), [Drawing.Imaging.PixelFormat]::Format32bppArgb)
                    try { $crop.Save([IO.Path]::GetFullPath($cropPath), [Drawing.Imaging.ImageFormat]::Png) } finally { $crop.Dispose() }
                } finally { $bitmap.Dispose() }
                $hash=(Get-FileHash $cropPath -Algorithm SHA256).Hash; $status='Extracted enclosing rectangle; runtime mask unverified'
            } elseif ($art.m_AssetGUID) { $status='Unresolved original sprite GUID' }
            if ($status -notlike 'Extracted*') { throw "$($data.dataId) $kind`: $status" }
            if (!$names[$nameKey]) { throw "Missing native name: $nameKey" }
            [pscustomobject]@{ dataId=$data.dataId; name=$names[$nameKey]; nameKey=$nameKey; type=$type; definition=$data.name; kind=$kind; originalAssetGuid=$art.m_AssetGUID; sprite=$sprite; rect=$rectText; width=$width; height=$height; source=$source.Replace($root+'\','').Replace('\','/'); crop=$cropPath; sha256=$hash; status=$status }
        }
    }
})
$rows = @($rows | Sort-Object name,dataId,kind)
$rows | Export-Csv (Join-Path $OutputDir 'player-art.csv') -NoTypeInformation -Encoding UTF8
# Compare the unscaled 256-pixel icon with both smaller resolutions.
$groups = @($rows | Group-Object dataId)
$font=[Drawing.Font]::new('Arial',9)
try {
    for ($start=0; $start -lt $groups.Count; $start+=16) {
        $sheet=[Drawing.Bitmap]::new(1600, 1280); $g=[Drawing.Graphics]::FromImage($sheet)
        try {
            $g.Clear([Drawing.Color]::FromArgb(35,35,35))
            for ($j=0; $j -lt 16 -and $start+$j -lt $groups.Count; $j++) {
                $entries=$groups[$start+$j].Group; $x=($j%4)*400; $y=[int][Math]::Floor($j/4)*320
                $offset=0
                foreach ($kind in 'Large','Medium','Small') {
                    $r=$entries | Where-Object kind -eq $kind
                    if (!$r -or !$r.crop) { continue }
                    $im=[Drawing.Bitmap]::FromFile([IO.Path]::GetFullPath($r.crop))
                    try {
                        if ($kind -eq 'Large') {
                            $g.DrawImageUnscaled($im,$x,$y)
                        } else {
                            $scale=[Math]::Min(64/$im.Width,64/$im.Height)
                            $g.DrawImage($im, [int]($x+$offset),$y,[int]($im.Width*$scale),[int]($im.Height*$scale))
                        }
                    } finally { $im.Dispose() }
                    if ($kind -eq 'Large') { $offset=256 } else { $y+=70 }
                }
                $y=[int][Math]::Floor($j/4)*320
                $g.DrawString(($start+$j+1).ToString()+'. '+$entries[0].name, $font,[Drawing.Brushes]::White,[single]$x,[single]($y+260))
                $g.DrawString($entries[0].dataId+' '+$entries[0].type, $font,[Drawing.Brushes]::White,[single]$x,[single]($y+280))
            }
            $sheet.Save([IO.Path]::GetFullPath((Join-Path $OutputDir ('review-'+($start+1)+'.png'))),[Drawing.Imaging.ImageFormat]::Png)
        } finally { $g.Dispose(); $sheet.Dispose() }
    }
} finally { $font.Dispose() }
Write-Output ($rows | Group-Object status | Select-Object Count,Name | Format-Table | Out-String)
Write-Output "Entries: $($groups.Count)"
