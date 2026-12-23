# Verify authored text, native identities, extracted crops and installed definition payloads offline.
[CmdletBinding()]
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$catalog=@(Import-Csv (Join-Path $root 'docs/data/trinket-artwork-descriptions.csv'))
$mapping=@(Import-Csv (Join-Path $root 'docs/data/trinket-artwork-player-art.csv'))
$audit=@(Import-Csv (Join-Path $root 'docs/data/trinket-artwork-audit.csv'))
$locale=Get-Content (Join-Path $GameDir 'BepInEx/plugins/InkboundAccess/assets/locale/en-US/artwork.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$sourceLocale=Get-Content (Join-Path $root 'assets/locale/en-US/artwork.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if ($catalog.Count -ne 21 -or $mapping.Count -ne 63 -or $audit.Count -ne 21) { throw 'Unexpected trinket catalog coverage.' }
$texts=@{}; $audits=@{}
foreach ($entry in $catalog) {
    if ($texts.ContainsKey($entry.dataId) -or !$entry.name -or !$entry.description.EndsWith('.')) { throw "Invalid catalog entry: $($entry.dataId)" }
    $texts[$entry.dataId]=$entry.description
    $key='artwork.trinket.'+$entry.dataId
    if ($locale.$key -cne $entry.description -or $sourceLocale.$key -cne $entry.description) { throw "Localized description mismatch: $key" }
}
if (@($locale.PSObject.Properties | Where-Object Name -like 'artwork.trinket.*').Count -ne 21) { throw 'Unexpected installed trinket keys.' }
foreach ($entry in $audit) {
    if ($audits.ContainsKey($entry.dataId) -or $entry.description -cne $texts[$entry.dataId]) { throw "Audit mismatch: $($entry.dataId)" }
    if (!$entry.previousDescription -or !$entry.reason -or !$entry.reviewNotes -or !$entry.initialReviewDate -or
        $entry.method -notlike 'Second-pass*') { throw "Incomplete second-pass record: $($entry.dataId)" }
    $expectedStatus=if ($entry.previousDescription -cne $entry.description) { 'Revised' } else { 'No correction identified' }
    if ($entry.status -cne $expectedStatus) { throw "Audit status mismatch: $($entry.dataId)" }
    $audits[$entry.dataId]=$entry
}
$assetRoot=Join-Path $root 'decompiled/assets/unity/ExportedProject/Assets'
$scene=Get-Content (Join-Path $assetRoot 'Scenes/Trinkets.unity') -Raw
$order=[regex]::Match($scene, '  trinketDataOrder:\r?\n((?:  - [^\r\n]+\r?\n)+)')
$sceneGuids=@([regex]::Matches($order.Groups[1].Value,'guid: ([a-f0-9]{32})') | ForEach-Object { $_.Groups[1].Value })
if ($sceneGuids.Count -ne 21 -or @($sceneGuids | Select-Object -Unique).Count -ne 21) { throw 'Native scene catalog changed.' }
$definitions=@(Get-ChildItem (Join-Path $root 'decompiled/assets/definitions/TrinketData') -Filter '*.json' | ForEach-Object { Get-Content $_.FullName -Raw -Encoding UTF8 | ConvertFrom-Json })
if ($definitions.Count -ne 21) { throw 'Native definition coverage changed.' }
foreach ($data in $definitions) {
    $rows=@($mapping | Where-Object dataId -eq $data.dataId)
    if ($data.fields.isWorkInProgress -or !$texts.ContainsKey($data.dataId) -or $rows.Count -ne 3 -or @($rows.kind | Select-Object -Unique).Count -ne 3) { throw "Uncovered definition: $($data.dataId)" }
    $export=Join-Path $assetRoot ('MonoBehaviour/'+$data.fields.m_Name+'.asset')
    $exportGuid=[regex]::Match((Get-Content ($export+'.meta') -Raw),'(?m)^guid: ([a-f0-9]{32})').Groups[1].Value
    if ($sceneGuids -cnotcontains $exportGuid -or (Get-Content $export -Raw) -notmatch ('(?m)^  id: '+[regex]::Escape($data.dataId)+'\r?$')) { throw "Native scene identity mismatch: $($data.dataId)" }
    $refs=@{Small=$data.fields.assetAddressIcon64;Medium=$data.fields.assetAddressIcon128;Large=$data.fields.assetAddressIcon256}
    foreach ($row in $rows) {
        $reference=$refs[$row.kind]
        if ($row.originalAssetGuid -cne $reference.m_AssetGUID -or $row.nameKey -cne $data.fields.trinketName) { throw "Native reference changed: $($data.dataId) $($row.kind)" }
        $source=Get-Content (Join-Path $assetRoot $row.source) -Raw
        if ($source -notmatch ('m_RenderDataKey:\s+'+[regex]::Escape($row.originalAssetGuid)+':') -or $source -notmatch ('(?m)^  m_Name: '+[regex]::Escape($row.sprite)+'\r?$')) { throw "Original sprite identity mismatch: $($data.dataId)" }
        $crop=Join-Path $root $row.crop
        if ((Get-FileHash $crop -Algorithm SHA256).Hash -cne $row.sha256 -or $audits[$data.dataId].sourceHashes.Split('|') -cnotcontains $row.sha256) { throw "Crop/audit mismatch: $crop" }
        if ($row.kind -eq 'Large' -and $audits[$data.dataId].largeCropSha256 -cne $row.sha256) { throw "Audited large source mismatch: $($data.dataId)" }
    }
}
# Compare current installed FlatBuffer payloads with the exact extracted payloads backing these definitions.
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
public static class TrinketPayloadAudit {
 static byte[] b;
 static int I(int p) { return BitConverter.ToInt32(b,p); }
 static int Field(int t,int f) { int v=t-I(t),slot=4+f*2; return slot<BitConverter.ToUInt16(b,v)?BitConverter.ToUInt16(b,v+slot):0; }
 static int Ptr(int p) { return p+I(p); }
 static string Str(int p) { p=Ptr(p); return Encoding.UTF8.GetString(b,p+4,I(p)); }
 public static int Run(string input,Dictionary<string,string> expected) {
  b=File.ReadAllBytes(input); int root=I(0),vector=Ptr(root+Field(root,0)),count=I(vector),matched=0;
  try { for(int i=0;i<count;i++) {
   int t=Ptr(vector+4+i*4),nf=Field(t,0); if(nf==0) continue;
   string path; if(!expected.TryGetValue(Str(t+nf),out path)) continue;
   int af=Field(t,2),payload=Ptr(t+af),a=Ptr(payload+Field(payload,0)),n=I(a);
   byte[] extracted=File.ReadAllBytes(path); if(n!=extracted.Length) throw new InvalidDataException(path);
   for(int j=0;j<n;j++) if(b[a+4+j]!=extracted[j]) throw new InvalidDataException("Installed payload changed: "+path);
   matched++;
  } return matched; } finally { b=null; }
 }
}
'@
$payloadIndex=@{}
Import-Csv (Join-Path $root 'decompiled/assets/shared-data/index.tsv') -Delimiter "`t" | ForEach-Object { $payloadIndex[$_.Name]=$_.File }
$expected=[Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
foreach ($data in $definitions) { $expected.Add($data.assetKey,(Join-Path $root ('decompiled/assets/shared-data/'+$payloadIndex[$data.assetKey]))) }
$matched=[TrinketPayloadAudit]::Run((Join-Path $GameDir 'Inkbound_Data/StreamingAssets/SharedScriptableObjects/SharedScriptableObjects.fb'),$expected)
if ($matched -ne 21) { throw "Expected 21 matching installed payloads, got $matched" }
Write-Output '21 trinket descriptions, 63 image mappings/hashes, native scene coverage and 21 installed definition payloads verified.'
