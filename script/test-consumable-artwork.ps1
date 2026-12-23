# Reproduce the consumable audit and verify the installed localized readout without starting Unity.
[CmdletBinding()]
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
& "$PSScriptRoot/inventory-consumable-artwork.ps1" -GameDir $GameDir
foreach ($name in 'inventory','player-art') {
    if ([IO.File]::ReadAllText("$root/tools/local/consumable-artwork/$name.csv") -cne
        [IO.File]::ReadAllText("$root/docs/data/consumable-artwork-$name.csv")) { throw "Stale consumable $name" }
}
$inventory = @(Import-Csv "$root/docs/data/consumable-artwork-inventory.csv")
$mapping = @(Import-Csv "$root/docs/data/consumable-artwork-player-art.csv")
$catalog = @(Import-Csv "$root/docs/data/consumable-artwork-descriptions.csv")
$audit = @(Import-Csv "$root/docs/data/consumable-artwork-audit.csv")
if ($inventory.Count -ne 31 -or $mapping.Count -ne 49 -or $catalog.Count -ne 21 -or $audit.Count -ne 31) { throw 'Unexpected consumable audit coverage' }
if (@($inventory | Where-Object logbook).Count -ne 17 -or @($mapping | Where-Object sha256).Count -ne 42) { throw 'Unexpected Logbook or extracted-image coverage' }
$plugin = Join-Path $GameDir 'BepInEx/plugins/InkboundAccess'
$sourceLocale = [IO.File]::ReadAllText("$root/assets/locale/en-US/artwork.json") | ConvertFrom-Json
$locale = [IO.File]::ReadAllText("$plugin/assets/locale/en-US/artwork.json") | ConvertFrom-Json
$seen = @{}
foreach ($entry in $catalog) {
    if ($seen.ContainsKey($entry.dataId)) { throw "Duplicate description: $($entry.dataId)" }
    $seen[$entry.dataId] = $true
    $key = 'artwork.consumable.' + $entry.dataId
    if ($sourceLocale.$key -cne $entry.description -or $locale.$key -cne $entry.description) { throw "Localized description mismatch: $key" }
    $review = @($audit | Where-Object dataId -eq $entry.dataId)
    $images = @($mapping | Where-Object dataId -eq $entry.dataId)
    if ($review.Count -ne 1 -or $images.Count -ne 2 -or $review[0].description -cne $entry.description -or
        !$review[0].previousDescription -or !$review[0].reason -or !$review[0].reviewDate -or !$review[0].reviewNotes -or
        $review[0].method -notlike 'Second-pass*') { throw "Incomplete visual audit: $($entry.dataId)" }
    $expectedStatus = if ($review[0].previousDescription -ceq $entry.description) {'No correction identified'} else {'Revised'}
    if ($review[0].status -cne $expectedStatus) { throw "Incorrect correction record: $($entry.dataId)" }
    foreach ($image in $images) {
        if ($image.catalogGuidPresent -ne 'True' -or (Get-FileHash (Join-Path $root $image.crop)).Hash -cne $image.sha256 -or
            $review[0].($image.kind.ToLower()+'Sha256') -cne $image.sha256) { throw "Source hash mismatch: $($entry.dataId) $($image.kind)" }
    }
}
foreach ($entry in $inventory) {
    if ($seen.ContainsKey($entry.dataId)) { continue }
    $review = @($audit | Where-Object dataId -eq $entry.dataId)
    if ($entry.logbook -or $review.Count -ne 1 -or $review[0].description -or $review[0].status -cne $entry.status) { throw "Invalid artwork gap: $($entry.dataId)" }
    if (@($mapping | Where-Object { $_.dataId -eq $entry.dataId -and ($_.sha256 -or $_.catalogGuidPresent -eq 'True') }).Count) { throw "Unreviewed current sprite: $($entry.dataId)" }
}
if (@($locale.PSObject.Properties | Where-Object Name -like 'artwork.consumable.*').Count -ne 21) { throw 'Unexpected installed consumable keys' }
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
public static class ConsumablePayloadAudit {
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
$payloadIndex = @{}
Import-Csv "$root/decompiled/assets/shared-data/index.tsv" -Delimiter "`t" | ForEach-Object { $payloadIndex[$_.Name] = $_.File }
$expected = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
foreach ($kind in 'EquipmentData','LootListData') {
    foreach ($file in Get-ChildItem "$root/decompiled/assets/definitions/$kind" -Filter '*.json') {
        $data = [IO.File]::ReadAllText($file.FullName) | ConvertFrom-Json
        if (($kind -eq 'EquipmentData' -and $inventory.dataId -contains $data.dataId) -or
            ($kind -eq 'LootListData' -and $data.dataId -in 'O0OTMWII','BhXuVmxK','rxpyO1SQ')) {
            $expected.Add($data.assetKey,(Join-Path $root ('decompiled/assets/shared-data/'+$payloadIndex[$data.assetKey])))
        }
    }
}
$matched = [ConsumablePayloadAudit]::Run((Join-Path $GameDir 'Inkbound_Data/StreamingAssets/SharedScriptableObjects/SharedScriptableObjects.fb'),$expected)
if ($matched -ne 34 -or $matched -ne $expected.Count) { throw "Installed definition coverage mismatch: $matched/$($expected.Count)" }
Write-Output "$matched installed consumable/list definition payloads match the extraction."
. "$PSScriptRoot/compile-diagnostic.ps1"
$output = Join-Path $root 'tests/UI/bin'
[void][IO.Directory]::CreateDirectory($output)
$assembly = Join-Path $output 'ConsumableArtworkChecks.dll'
Build-DiagnosticAssembly $GameDir "$root/tests/UI/ConsumableArtworkChecks.cs" $assembly
$search = @($plugin, (Join-Path $GameDir 'Inkbound_Data/Managed'), (Join-Path $GameDir 'BepInEx/core'))
$resolver = [ResolveEventHandler] {
    param($sender,$eventArgs)
    $name = ([Reflection.AssemblyName]::new($eventArgs.Name)).Name + '.dll'
    foreach ($directory in $search) {
        $path = Join-Path $directory $name
        if (Test-Path -LiteralPath $path) { return [Reflection.Assembly]::LoadFrom($path) }
    }
    return $null
}
[AppDomain]::CurrentDomain.add_AssemblyResolve($resolver)
try {
    $fixture = [Reflection.Assembly]::LoadFrom($assembly)
    $fixture.GetType('ConsumableArtworkChecks').GetMethod('Run').Invoke($null,[object[]]@([string]$plugin))
} finally { [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolver) }
Write-Output '31 consumable definitions, 49 image references, 42 extracted images and 21 descriptions verified, including all 17 Logbook entries.'
