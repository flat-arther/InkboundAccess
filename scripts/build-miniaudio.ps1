[CmdletBinding()]
param([string]$VcVars)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $VcVars) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $installation = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (-not $installation) { throw 'Install Visual Studio C++ x64 build tools, or pass -VcVars.' }
    $VcVars = Join-Path $installation 'VC\Auxiliary\Build\vcvars64.bat'
}
$output = Join-Path $root 'src\InkboundAccess\native\inkbound_miniaudio.dll'
$source = Join-Path $root 'native\miniaudio\Bridge.c'
$obj = Join-Path $root 'native\miniaudio\obj'
New-Item -ItemType Directory -Path $obj -Force | Out-Null
# Use the static CRT so the distributed x64 DLL needs no Visual C++ runtime install.
$command = "call `"$VcVars`" >nul && cl /nologo /O2 /MT /LD /TC /W3 `"$source`" /Fo`"$obj\Bridge.obj`" /link /OUT:`"$output`" /IMPLIB:`"$obj\inkbound_miniaudio.lib`""
& $env:ComSpec /d /s /c $command
if ($LASTEXITCODE -ne 0) { throw "miniaudio build failed ($LASTEXITCODE)." }
