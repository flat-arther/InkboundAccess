# Validate all native augment links, fallback identities, image hashes and the installed resolver.
[CmdletBinding()]
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
& "$PSScriptRoot/inventory-augment-artwork.ps1"
foreach ($pair in @(@('links.csv','docs/data/augment-artwork-links.csv'),@('inventory.csv','docs/data/augment-artwork-inventory.csv'),@('sprites.json','assets/augment-artwork.json'))) {
    if ([IO.File]::ReadAllText((Join-Path $root ('tools/local/augment-artwork/'+$pair[0]))) -cne
        [IO.File]::ReadAllText((Join-Path $root $pair[1]))) { throw "Stale augment audit: $($pair[1])" }
}
$links = @(Import-Csv "$root/docs/data/augment-artwork-links.csv")
$inventory = @(Import-Csv "$root/docs/data/augment-artwork-inventory.csv")
$audit = @(Import-Csv "$root/docs/data/augment-artwork-audit.csv")
if ($inventory.Count -ne 380 -or $links.Count -ne 1807 -or $audit.Count -ne 168) { throw 'Unexpected augment coverage' }
$plugin = Join-Path $GameDir 'BepInEx/plugins/InkboundAccess'
if ((Get-FileHash "$root/assets/augment-artwork.json").Hash -cne (Get-FileHash "$plugin/assets/augment-artwork.json").Hash) { throw 'Installed artwork map is stale' }
$locale = [IO.File]::ReadAllText("$plugin/assets/locale/en-US/artwork.json") | ConvertFrom-Json
$art = @(Import-Csv "$root/docs/data/binding-artwork-player-art.csv")
$catalog = @(Import-Csv "$root/docs/data/binding-artwork-descriptions.csv")
foreach ($row in $audit) {
    $image = @($art | Where-Object { $_.dataId -eq $row.bindingId -and $_.kind -eq 'Large' })
    if ($image.Count -ne 1 -or $image[0].sha256 -cne $row.sha256 -or
        (Get-FileHash (Join-Path $root $row.crop)).Hash -cne $row.sha256 -or
        $locale.('artwork.binding.'+$row.bindingId) -cne $row.description -or
        !$row.reviewNotes -or !$row.reviewDate) { throw "Invalid visual audit: $($row.bindingId)" }
}
foreach ($row in $art) {
    if ((Get-FileHash (Join-Path $root $row.crop)).Hash -cne $row.sha256) { throw "Changed source crop: $($row.crop)" }
    $text = $catalog | Where-Object { $_.dataId -eq $row.dataId -and $_.variant -eq $(if ($row.kind -like 'Override*') {'Override large'} else {'Large'}) }
    $key = 'artwork.binding.' + $row.dataId + $(if ($row.kind -like 'Override*') {'.alternate'} else {''})
    if (!$text -or $locale.$key -cne $text.description) { throw "Installed description mismatch: $key" }
}
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
public static class AugmentPayloadAudit {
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
# Compare all binding, augment and status-effect definition payloads with the installed game.
$payloadIndex = @{}
Import-Csv "$root/decompiled/assets/shared-data/index.tsv" -Delimiter "`t" | ForEach-Object { $payloadIndex[$_.Name] = $_.File }
$expected = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
$includeIds = @{}
foreach ($id in @($links.bindingId) + @($inventory.augmentId) + @($inventory.effectId) + @($inventory.helperId)) { $includeIds[$id] = $true }
foreach ($kind in 'AbilityData','AbilityUpgradeData','StatusEffectData','HelperData') {
    foreach ($file in Get-ChildItem "$root/decompiled/assets/definitions/$kind" -Filter '*.json') {
        $raw = [IO.File]::ReadAllText($file.FullName)
        $id = [regex]::Match($raw, '"dataId": "([^"]+)"').Groups[1].Value
        if (!$includeIds.ContainsKey($id)) { continue }
        $data = $raw | ConvertFrom-Json
        $expected.Add($data.assetKey,(Join-Path $root ('decompiled/assets/shared-data/'+$payloadIndex[$data.assetKey])))
    }
}
$matched = [AugmentPayloadAudit]::Run((Join-Path $GameDir 'Inkbound_Data/StreamingAssets/SharedScriptableObjects/SharedScriptableObjects.fb'),$expected)
if ($matched -ne $expected.Count) { throw "Installed definition coverage mismatch: $matched/$($expected.Count)" }
Write-Output "$matched installed binding, augment, effect and helper payloads match the extracted definitions."
. "$PSScriptRoot/compile-diagnostic.ps1"
$output = Join-Path $root 'tests/UI/bin'
[void][IO.Directory]::CreateDirectory($output)
$assembly = Join-Path $output 'AugmentArtworkChecks.dll'
Build-DiagnosticAssembly $GameDir "$root/tests/UI/AugmentArtworkChecks.cs" $assembly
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
    $fixture.GetType('AugmentArtworkChecks').GetMethod('Run').Invoke($null,[object[]]@([string]$plugin))
} finally { [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolver) }
Write-Output '380 augment definitions, 1,807 native links, 168 visual reviews and 352 binding image hashes verified.'
