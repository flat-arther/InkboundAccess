# Capture rooms one at a time from the main menu of the offline test profile, with the window hidden.
# capture-rooms.ps1 -Lighting Lighting_Vengewood -Rooms goF8C8Lu,pRPw3U8R
# Each room gets a wide view and a grid of gameplay views over its chunk bounds, as <scene>_wide and <scene>_<row><column>.
# -HideAnimated hides every renderer under an Animator in the loaded room, so only static scenery is left. Those go in rooms-static.
param([Parameter(Mandatory)][string]$Lighting, [Parameter(Mandatory)][string[]]$Rooms, [string]$OutDir, [float]$Height = 0, [switch]$HideAnimated)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (!$OutDir) { $OutDir = Join-Path $root "tools/local/world-captures/$(if ($HideAnimated) { 'rooms-static' } else { 'rooms' })/$Lighting" }
$dev = Join-Path $PSScriptRoot 'invoke-http.ps1'
$ci = [Globalization.CultureInfo]::InvariantCulture

function Invoke-Query([string]$Code) { (& $dev -Command eval -Code $Code) -join "`n" }

# Waits for the scene to finish loading or unloading. Never repeats the request that started it.
function Wait-Scene([string]$Name, [bool]$Loaded) {
    $deadline = [DateTime]::UtcNow.AddSeconds(60)
    do {
        $state = Invoke-Query "return UnityEngine.SceneManagement.SceneManager.GetSceneByName(`"$Name`").isLoaded ? `"yes`" : `"no`";"
        if (($state -match 'yes') -eq $Loaded) { return }
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "$Name did not reach loaded=$Loaded"
}

function Send-SceneEvent([string]$Type, [string]$Path) {
    [void](Invoke-Query "App.EventSystemState.GetEventDB().AddEvent(ShinyShoe.EcsEventSystem.$Type.Create(`"$Path`")); return `"sent`";")
}

$chunks = @{}
Get-ChildItem (Join-Path $root 'decompiled/assets/definitions/Chunk') -Filter *.json | ForEach-Object {
    $chunk = Get-Content -LiteralPath $_.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
    $chunks[[string]$chunk.dataId] = $chunk
}
# Data IDs are case-sensitive, but a PowerShell hashtable isn't, so check the exact ID.
foreach ($id in $Rooms) { if (!$chunks.ContainsKey($id) -or $chunks[$id].dataId -cne $id) { throw "Unknown chunk $id" } }

if ((Invoke-Query "return UnityEngine.SceneManagement.SceneManager.GetSceneByName(`"$Lighting`").isLoaded ? `"yes`" : `"no`";") -notmatch 'yes') {
    Send-SceneEvent 'EventLoadScene' "Assets/Scenes/Chunks/_Lighting/$Lighting.unity"
    Wait-Scene $Lighting $true
}
foreach ($id in $Rooms) {
    $fields = $chunks[$id].fields
    $name = [IO.Path]::GetFileNameWithoutExtension($fields.scenePath)
    $x0 = $fields.aabbMin.fixedXRaw / 4096; $x1 = $fields.aabbMax.fixedXRaw / 4096
    $z0 = $fields.aabbMin.fixedYRaw / 4096; $z1 = $fields.aabbMax.fixedYRaw / 4096
    $shots = [Collections.Generic.List[string]]::new()
    $add = { param($suffix, $x, $z, $pitch, $distance, $fov)
        $shots.Add([string]::Format($ci, '{0}_{1},{2:F1},{3:F1},{4:F1},45,{5},{6:F1},{7}', $name, $suffix, $x, $Height, $z, $pitch, $distance, $fov)) }
    & $add 'wide' (($x0 + $x1) / 2) (($z0 + $z1) / 2) 55 ([Math]::Max($x1 - $x0, $z1 - $z0) * 0.9) 60
    $columns = [Math]::Max(1, [Math]::Min(3, [Math]::Round(($x1 - $x0) / 15)))
    $rows = [Math]::Max(1, [Math]::Min(3, [Math]::Round(($z1 - $z0) / 15)))
    for ($r = 0; $r -lt $rows; $r++) { for ($c = 0; $c -lt $columns; $c++) {
        & $add "$r$c" ($x0 + ($x1 - $x0) * ($c + 0.5) / $columns) ($z0 + ($z1 - $z0) * ($r + 0.5) / $rows) 45 37 20
    } }
    Send-SceneEvent 'EventLoadScene' $fields.scenePath
    Wait-Scene $name $true
    try {
        if ($HideAnimated) {
            $hidden = Invoke-Query ('int n = 0; foreach (var r in UnityEngine.Object.FindObjectsOfType<UnityEngine.Renderer>()) { if (r.gameObject.scene.name == "NAME" && r.GetComponentInParent<UnityEngine.Animator>() != null) { r.enabled = false; n++; } } return "hidden " + n;'.Replace('NAME', $name))
            if ($hidden -notmatch 'hidden \d') { throw "Could not hide animated renderers in ${name}: $hidden" }
        }
        [void](& (Join-Path $PSScriptRoot 'capture-world.ps1') -Shots ($shots -join ';') -OutDir $OutDir)
    } finally {
        Send-SceneEvent 'EventUnloadScene' $fields.scenePath
    }
    Wait-Scene $name $false
    [pscustomobject]@{ Id = $id; Room = $name; Shots = $shots.Count; Size = [string]::Format($ci, '{0:F0} x {1:F0}', $x1 - $x0, $z1 - $z0) }
}
