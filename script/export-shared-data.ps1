param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound', [string]$OutputDir = (Join-Path $PSScriptRoot '..\decompiled\assets\shared-data'))
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @"
using System;
using System.IO;
using System.Text;
public static class InkboundFlatExport {
 static byte[] b;
 static int I(int p) { return BitConverter.ToInt32(b,p); }
 static int Field(int t,int f) { int v=t-I(t), slot=4+f*2; return slot<BitConverter.ToUInt16(b,v) ? BitConverter.ToUInt16(b,v+slot) : 0; }
 static int Ptr(int p) { return p+I(p); }
 static string Str(int p) { p=Ptr(p); return Encoding.UTF8.GetString(b,p+4,I(p)); }
 public static int Run(string input,string output) {
 b=File.ReadAllBytes(input); Directory.CreateDirectory(output);
 int root=I(0), vector=Ptr(root+Field(root,0)), count=I(vector);
 using(var index=new StreamWriter(Path.Combine(output,"index.tsv"),false,new UTF8Encoding(false))) {
 index.WriteLine("Index\tName\tType\tFile");
 for(int i=0;i<count;i++) {
 int t=Ptr(vector+4+i*4), nf=Field(t,0), tf=Field(t,1), af=Field(t,2);
 string name=nf==0 ? "unnamed" : Str(t+nf); int type=tf==0 ? 0 : b[t+tf];
 string safe=name; foreach(char c in Path.GetInvalidFileNameChars()) safe=safe.Replace(c,'_');
 if(safe.Length>150) safe=safe.Substring(0,150);
 string file=i.ToString("D6")+"_"+safe;
 if(af==0) throw new InvalidDataException("Missing asset payload: "+name);
 int payload=Ptr(t+af), dataField=Field(payload,0);
 if(type==1) {
 string text=dataField==0 ? "" : Str(payload+dataField);
 file+=text.TrimStart().StartsWith("{") || text.TrimStart().StartsWith("[") ? ".json" : ".txt";
 File.WriteAllText(Path.Combine(output,file),text,new UTF8Encoding(false));
 } else if(type==2) {
 file+=".bin"; int a=Ptr(payload+dataField), n=I(a); byte[] data=new byte[n]; Buffer.BlockCopy(b,a+4,data,0,n); File.WriteAllBytes(Path.Combine(output,file),data);
 } else throw new InvalidDataException("Unknown asset type "+type);
 index.WriteLine(i+"\t"+name.Replace("\t"," ").Replace("\n"," ")+"\t"+type+"\t"+file);
 }
 }
 b=null; return count;
 }
}
"@
$out = $OutputDir
$count = [InkboundFlatExport]::Run((Join-Path $GameDir 'Inkbound_Data\StreamingAssets\SharedScriptableObjects\SharedScriptableObjects.fb'), [IO.Path]::GetFullPath($out))
Write-Output "Extracted $count gameplay assets to $out"
