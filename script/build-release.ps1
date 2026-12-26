# Run from a clean release commit. Build into the game and package only declared deployment files.
param([string]$TestTag)
$ErrorActionPreference = 'Stop'
Push-Location "$PSScriptRoot\.."
try {
    $version = ([xml](Get-Content src/InkboundAccess.csproj -Raw)).Project.PropertyGroup.Version
    if ($TestTag -and $TestTag -notmatch '^setup-test-[0-9]+$') { throw 'Invalid test tag' }
    if (!(Select-String -Path src/Host/PluginHost.cs -SimpleMatch -Pattern "ModVersion = ""$version""")) { throw 'Version mismatch' }
    & .\deploy.ps1 -Configuration Release
    $game = (dotnet msbuild src/InkboundAccess.csproj -nologo -getProperty:GameDir).Trim()
    $root = (New-Item -Force -Type Directory tools/local/release).FullName
    $temp = New-Item -Type Directory "$root\$([guid]::NewGuid())"
    $plugin = 'BepInEx/plugins/InkboundAccess'
    $files = [ordered]@{}
    function Add-PackageFile($source, [string]$path) {
        $path = $path.Replace('\','/')
        $dest = Join-Path $temp.FullName $path
        New-Item -Force -Type Directory (Split-Path $dest) | Out-Null
        Copy-Item -LiteralPath $source -Destination $dest
        $files.Add($path, (Get-FileHash -LiteralPath $dest).Hash)
    }
    foreach ($name in Get-Content src/obj/Release/net472/release-files.txt) {
        Add-PackageFile "$game/$plugin/$name" "$plugin/$name"
    }
    foreach ($name in 'loadstar.dll','Loadstar.Net.dll','netstandard.dll') {
        if (!$files.Contains("$plugin/$name")) { throw "Missing Loadstar dependency in release package: $name" }
    }
    foreach ($file in Get-ChildItem third_party/runtime/*.txt) {
        Add-PackageFile $file.FullName "$plugin/native/LICENSES/$($file.Name)"
    }
    function Get-RuntimeArchive($url,$hash) {
        $zip = "$root/$($url.Split('/')[-1])"
        if (!(Test-Path $zip)) { Invoke-WebRequest -UseBasicParsing $url -OutFile $zip }
        if ((Get-FileHash $zip).Hash -ne $hash) { throw "Checksum mismatch for $zip" }
        Expand-Archive $zip "$zip.files" -Force
        return "$zip.files"
    }
    $stock = Get-RuntimeArchive 'https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.5/BepInEx_win_x64_5.4.23.5.zip' '82F9878551030F54657792C0740D9D51A09500EEAE1FBA21106B0C441E6732C4'
    $community = Get-RuntimeArchive 'https://github.com/Inkbound-Modding-Community/InkboundModEnabler/releases/download/v1.3.0/InkboundBepInEx_v1.3.0.zip' '7A599150C8BCF4360415B56981505B736CF610E6C4C1C341FA5B26FBD8CB125E'
    foreach ($name in 'doorstop_config.ini','winhttp.dll','.doorstop_version') { Add-PackageFile "$stock/$name" $name }
    foreach ($file in Get-ChildItem "$stock/BepInEx/core/*.dll") { Add-PackageFile $file.FullName "BepInEx/core/$($file.Name)" }
    foreach ($name in 'mscorlib','System','System.Core','Mono.Security') {
        $path = "BepInEx/UnstrippedLibs/$name.dll"
        Add-PackageFile "$community/$path" $path
    }
    $manifest = [ordered]@{Schema=1;Version=$version;TestTag=[string]$TestTag;Commit=(git rev-parse HEAD);Files=$files}
    [IO.File]::WriteAllText("$temp/manifest.json",($manifest | ConvertTo-Json -Depth 4))
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = "$root/InkboundAccess-$version-win-x64.zip"
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip }
    [IO.Compression.ZipFile]::CreateFromDirectory($temp.FullName,$zip)
    Get-FileHash $zip
} finally {
    if ($temp -and $temp.Parent.FullName -eq $root -and $temp.Name -match '^[0-9a-f-]{36}$') {
        Remove-Item -LiteralPath $temp.FullName -Recurse -Force
    }
    Pop-Location
}
