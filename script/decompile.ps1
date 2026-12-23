# Decompiles the game's assemblies into ./decompiled/<AssemblyName>/ as browsable C# projects.
# Re-run after a game update. Usage: .\script\decompile.ps1 [-GameDir <path>]
param(
    [string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Inkbound"
)

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$GameDir = (Resolve-Path -LiteralPath $GameDir).ProviderPath
$managed = Join-Path $GameDir "Inkbound_Data\Managed"
$out = Join-Path $root "decompiled"

$assemblies = @(
    "Assembly-CSharp",          # game code
    "Ink-Libraries",
    "UnityEngine.UI",           # uGUI: Selectable, Button, EventSystem navigation
    "Unity.TextMeshPro",        # TMP_Text, where most on-screen text lives
    "Unity.InputSystem",
    "Unity.Localization"
)

Push-Location (Join-Path $root 'tools')
try {
    dotnet tool restore --tool-manifest (Join-Path $root 'tools/.config/dotnet-tools.json') | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Could not restore ilspycmd.' }
    foreach ($name in $assemblies) {
        $dll = Join-Path $managed "$name.dll"
        $dest = Join-Path $out $name
        if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
        New-Item -ItemType Directory -Force $dest | Out-Null
        Write-Host "Decompiling $name..."
        dotnet ilspycmd -p -o $dest -r $managed --nested-directories $dll
        if ($LASTEXITCODE -ne 0) { throw "ilspycmd failed for $name" }
    }
    $inputs = foreach ($name in $assemblies) {
        [pscustomobject]@{
            assembly = $name
            sha256 = (Get-FileHash -LiteralPath (Join-Path $managed "$name.dll") -Algorithm SHA256).Hash
        }
    }
    [pscustomobject]@{
        generatedUtc = [DateTime]::UtcNow.ToString('o')
        gameDirectory = (Resolve-Path -LiteralPath $GameDir).ProviderPath
        assemblies = @($inputs)
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'source-inputs.json') -Encoding UTF8
} finally {
    Pop-Location
}
