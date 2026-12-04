# Verify catalogue/source integrity and installed read-only widget behavior without launching the game.
[CmdletBinding()]
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$catalog=@(Import-Csv (Join-Path $root 'docs/data/cosmetic-artwork-descriptions.csv'))
$mapping=@(Import-Csv (Join-Path $root 'docs/data/cosmetic-artwork-player-art.csv'))
$audit=@(Import-Csv (Join-Path $root 'docs/data/cosmetic-artwork-audit.csv'))
$locale=Get-Content (Join-Path $GameDir 'BepInEx/plugins/InkboundAccess/assets/locale/en-US/artwork.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if ($catalog.Count -ne 542 -or $mapping.Count -ne 1582 -or $audit.Count -ne 542) { throw 'Unexpected catalogue, mapping or audit coverage.' }
$texts=@{}; $audits=@{}; $hashes=@{}
foreach ($entry in $catalog) {
    $key=$entry.dataId+':'+$entry.variant
    if ($texts.ContainsKey($key) -or !$entry.name -or !$entry.description.EndsWith('.')) { throw "Invalid catalogue entry: $key" }
    $texts[$key]=$entry.description
}
foreach ($entry in $audit) {
    $key=$entry.dataId+':'+$entry.variant
    if ($audits.ContainsKey($key) -or $entry.description -cne $texts[$key]) { throw "Audit mismatch: $key" }
    $audits[$key]=$entry
}
$assetRoot=Join-Path $root 'decompiled/assets/unity/ExportedProject/Assets'
foreach ($row in $mapping) {
    $variant=if ($row.kind -eq 'Nameplate') {'nameplate'} else {'icon'}
    $key='artwork.cosmetic.'+$row.dataId+'.'+$row.kind.ToLowerInvariant()
    if ($locale.$key -cne $texts[$row.dataId+':'+$variant]) { throw "Installed text mismatch: $key" }
    $crop=Join-Path $root $row.crop
    if (!$hashes.ContainsKey($crop)) { $hashes[$crop]=(Get-FileHash $crop -Algorithm SHA256).Hash }
    if ($hashes[$crop] -cne $row.sha256) { throw "Crop changed: $crop" }
    $source=Get-Content (Join-Path $assetRoot $row.source) -Raw
    if ($source -notmatch ('m_RenderDataKey:\s+'+[regex]::Escape($row.originalAssetGuid)+':') -or
        $source -notmatch ('(?m)^  m_Name: '+[regex]::Escape($row.sprite)+'\r?$')) { throw "Original sprite identity mismatch: $key" }
    if ($audits[$row.dataId+':'+$variant].sourceHashes.Split('|') -cnotcontains $row.sha256) { throw "Audit source mismatch: $key" }
}
$definitions=@(foreach ($type in 'CosmeticData','CosmeticBundleData') {
    Get-ChildItem (Join-Path $root "decompiled/assets/definitions/$type") -Filter '*.json' | ForEach-Object { Get-Content $_.FullName -Raw -Encoding UTF8 | ConvertFrom-Json }
})
if ($definitions.Count -ne 520) { throw 'Native definition coverage changed.' }
foreach ($data in $definitions) {
    if (@($mapping | Where-Object dataId -eq $data.dataId).Count -lt 3 -or !$texts.ContainsKey($data.dataId+':icon')) { throw "Uncovered definition: $($data.dataId)" }
    $f=$data.fields
    $normal=if ($data.className.EndsWith('CosmeticBundleData')) {$f.assetAddressIconLarge} else {$f.assetAddressIcon}
    $large=if ($f.assetAddressIconLarge.m_AssetGUID) {$f.assetAddressIconLarge} else {$normal}
    $store=if ($f.assetAddressIconStore.m_AssetGUID) {$f.assetAddressIconStore} else {$large}
    $expectedRefs=@{ Normal=$normal; Large=$large; Store=$store; Nameplate=$f.assetAddressNameplate }
    foreach ($row in $mapping | Where-Object dataId -eq $data.dataId) {
        $reference=$expectedRefs[$row.kind]
        if ($row.originalAssetGuid -cne $reference.m_AssetGUID -or
            ($reference.m_SubObjectName -and $row.sprite -cne $reference.m_SubObjectName)) { throw "Native reference changed: $($data.dataId) $($row.kind)" }
    }
}
# Compare current installed FlatBuffer payloads with the exact extracted payloads backing these definitions.
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
public static class CosmeticPayloadAudit {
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
$matched=[CosmeticPayloadAudit]::Run((Join-Path $GameDir 'Inkbound_Data/StreamingAssets/SharedScriptableObjects/SharedScriptableObjects.fb'),$expected)
if ($matched -ne 520) { throw "Expected 520 matching installed payloads, got $matched" }
Write-Output '542 authored descriptions, 1582 localized image mappings/hashes and 520 installed definition payloads verified.'
. (Join-Path $PSScriptRoot 'compile-diagnostic.ps1')
$output=Join-Path $root 'tests/UI/bin'
[void][IO.Directory]::CreateDirectory($output)
$assembly=Join-Path $output 'CosmeticArtworkChecks.dll'
Build-DiagnosticAssembly $GameDir (Join-Path $root 'tests/UI/CosmeticArtworkChecks.cs') $assembly
$search=@((Join-Path $GameDir 'BepInEx/plugins/InkboundAccess'),(Join-Path $GameDir 'Inkbound_Data/Managed'),(Join-Path $GameDir 'BepInEx/core'))
$resolver=[ResolveEventHandler] { param($sender,$eventArgs)
    $name=([Reflection.AssemblyName]::new($eventArgs.Name)).Name+'.dll'
    foreach ($directory in $search) { $path=Join-Path $directory $name; if (Test-Path -LiteralPath $path) { return [Reflection.Assembly]::LoadFrom($path) } }
    return $null
}
[AppDomain]::CurrentDomain.add_AssemblyResolve($resolver)
try {
    $fixture=[Reflection.Assembly]::LoadFrom($assembly)
    $fixture.GetType('CosmeticArtworkChecks').GetMethod('Run').Invoke($null,[object[]]@([string](Join-Path $GameDir 'BepInEx/plugins/InkboundAccess')))
} finally { [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolver) }
