# List anything in a room that its captures may show but that can change. Run at the main menu of the offline test profile.
# check-room-scenery.ps1 -Rooms goF8C8Lu,pRPw3U8R
# MESH: a visible mesh outside ChunkRoot/Visuals (BlueprintRoot/Visuals in the Atheneum). Other lines: a script or animation on the room's scenery. Particles and lights are left out.
param([Parameter(Mandatory)][string[]]$Rooms)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$dev = "$root\script\invoke-http.ps1"
function Q([string]$c) { (& $dev -Command eval -Code $c) -join "`n" }
function W([string]$n, [string]$want) {
    $end = [DateTime]::UtcNow.AddSeconds(60)
    do { $s = Q "return UnityEngine.SceneManagement.SceneManager.GetSceneByName(`"$n`").isLoaded ? `"yes`" : `"no`";"; if ($s -match $want) { return } } while ([DateTime]::UtcNow -lt $end)
    throw "$n did not reach $want"
}
$chunks = Get-ChildItem "$root\decompiled\assets\definitions\Chunk" -Filter *.json | ForEach-Object { Get-Content -LiteralPath $_.FullName -Raw -Encoding UTF8 | ConvertFrom-Json }
foreach ($id in $Rooms) {
    $chunk = @($chunks | Where-Object { $_.dataId -ceq $id })
    if ($chunk.Count -ne 1) { throw "Unknown chunk $id" }
    $path = $chunk[0].fields.scenePath
    $name = [IO.Path]::GetFileNameWithoutExtension($path)
    [void](Q "App.EventSystemState.GetEventDB().AddEvent(ShinyShoe.EcsEventSystem.EventLoadScene.Create(`"$path`")); return `"sent`";")
    W $name 'yes'
    $code = 'var sb = new System.Text.StringBuilder(); var seen = new System.Collections.Generic.HashSet<string>(); var skip = new System.Collections.Generic.HashSet<string>(new string[] { "Light", "UniversalAdditionalLightData", "FootstepSound", "NavigationMeshModifier", "NavigationDisplay", "NavigationSurfaceController", "ArtemisShadowSettings" }); foreach (var r in UnityEngine.SceneManagement.SceneManager.GetSceneByName("NAME").GetRootGameObjects()) { foreach (var m in r.GetComponentsInChildren<UnityEngine.Renderer>(false)) { if (!m.enabled || m is UnityEngine.ParticleSystemRenderer) continue; var path = m.name; var p = m.transform.parent; while (p != null) { path = p.name + "/" + path; p = p.parent; } if (!(path + "/").StartsWith("ChunkRoot/Visuals/") && !(path + "/").StartsWith("BlueprintRoot/Visuals/") && seen.Add(path)) sb.Append("MESH ").Append(path).Append("\n"); } foreach (var m in r.GetComponentsInChildren<UnityEngine.Behaviour>(true)) { if (m == null || skip.Contains(m.GetType().Name)) continue; var path = m.name; var p = m.transform.parent; while (p != null) { path = p.name + "/" + path; p = p.parent; } if (((path + "/").StartsWith("ChunkRoot/Visuals/") || (path + "/").StartsWith("BlueprintRoot/Visuals/")) && seen.Add(m.GetType().Name + path)) sb.Append(m.GetType().Name).Append(" @ ").Append(path).Append("\n"); } } return sb.ToString();'
    "== $name"
    ((Q $code.Replace('NAME', $name)).Trim('"') -replace '\\n', "`n")
    [void](Q "App.EventSystemState.GetEventDB().AddEvent(ShinyShoe.EcsEventSystem.EventUnloadScene.Create(`"$path`")); return `"sent`";")
    W $name 'no'
}
