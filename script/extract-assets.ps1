param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound', [string]$OutputDir = (Join-Path $PSScriptRoot '..\decompiled\assets'))
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($OutputDir)
[void][IO.Directory]::CreateDirectory($root)
& (Join-Path $PSScriptRoot 'export-shared-data.ps1') -GameDir $GameDir -OutputDir (Join-Path $root 'shared-data')
dotnet run --project (Join-Path $PSScriptRoot '../tools/SharedDataDecoder/SharedDataDecoder.csproj') -- $root
if ($LASTEXITCODE -ne 0) { throw 'Shared data decoding failed; see decode-errors.txt' }
$port = 53741
$exe = Join-Path $PSScriptRoot '../tools/AssetRipper/AssetRipper.GUI.Free.exe'
$proc = Start-Process -FilePath $exe -ArgumentList @('--headless','--port',"$port",'--log-path',"$root\assetripper.log") -WorkingDirectory (Split-Path $exe) -WindowStyle Hidden -PassThru -RedirectStandardOutput "$root\assetripper-stdout.log" -RedirectStandardError "$root\assetripper-stderr.log"
try {
    $ready = $false
    for ($i = 0; $i -lt 60; $i++) {
        if ($proc.HasExited) { throw 'AssetRipper exited before startup' }
        try { Invoke-WebRequest -UseBasicParsing "http://127.0.0.1:$port/" -TimeoutSec 2 | Out-Null; $ready = $true; break } catch { Start-Sleep -Seconds 1 }
    }
    if (!$ready) { throw 'AssetRipper startup timed out' }
    Invoke-WebRequest -UseBasicParsing -Method Post "http://127.0.0.1:$port/LoadFolder" -Body @{Path=(Join-Path $GameDir 'Inkbound_Data')} -TimeoutSec 7200 | Out-Null
    Invoke-WebRequest -UseBasicParsing -Method Post "http://127.0.0.1:$port/Export/UnityProject" -Body @{Path=(Join-Path $root 'unity');CreateSubfolder='false'} -TimeoutSec 7200 | Out-Null
} finally {
    if (!$proc.HasExited) { Stop-Process -Id $proc.Id }
}
