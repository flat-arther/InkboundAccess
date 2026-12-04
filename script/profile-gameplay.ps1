[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$OutputPath,
    [ValidateSet('movement','cursor','aiming','aimingMovement','review')]
    [string[]]$Phases = @('movement','cursor','aiming','aimingMovement','review')
)
$ErrorActionPreference = 'Stop'
$dev = Join-Path $PSScriptRoot 'invoke-http.ps1'
$debug = Join-Path $PSScriptRoot 'debug-game.ps1'
function Query([string]$Code) { (& $dev -Command eval -Code $Code | ConvertFrom-Json) }
function Key([string]$Name, [int]$Hold = 0, [bool]$Alt = $false) {
    $s = & $debug -Command key -Key $Name -HoldMilliseconds $Hold -Alt:$Alt | ConvertFrom-Json
    [pscustomobject]@{key=$Name;holdMs=$Hold;alt=$Alt;frame=$s.frame;focus=$s.focused.id}
}
function Snapshot {
    Query 'var w=App.GetWorldClientRo().GetPredictedWorldStateRo();var p=App.Network.LocalEntityHandleInWorld;var u=w.GetUnitCombatDBRo();return Object("position",w.GetWorldBoardDBRo().GetEntityPosition(p).ToString(),"anchor",u.GetLastWorldPositionInCombat(p).ToString(),"stats",ShinyShoe.Ares.UnitCombatDBHelper.GetHpEnergyShieldStats(p,u).ToString(),"targeting",App.Targeting.IsTargeting,"inCombat",u.GetCombatZoneEntityHandle(p).IsValid,"state",App.GetGameFsmRo().GetGameState().ToString());'
}
$before = Snapshot
if ($before.state -ne 'World' -or !$before.inCombat) { throw 'Resume a combat before profiling.' }
# Warm-up/install cost is excluded from the timed scenarios.
& $dev -Command eval -Source (Join-Path $PSScriptRoot 'probes/ProfileFrameWork.cs') | Out-Null
& $dev -Command eval -Source (Join-Path $PSScriptRoot 'probes/ProfileCombatUi.cs') | Out-Null
Query 'var t=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("CombatUiBreakdown")).First(t=>t!=null);return t.GetMethod("Snapshot").Invoke(null,null);' | Out-Null
Query 'var t=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("FrameWorkMetrics")).First(t=>t!=null);t.GetMethod("Remove").Invoke(null,null);t.GetMethod("Install").Invoke(null,null);return true;' | Out-Null
$results = [ordered]@{before=$before}
foreach ($phase in $Phases) {
    Query 'var t=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("CombatUiBreakdown")).First(t=>t!=null);t.GetMethod("Install").Invoke(null,null);return true;' | Out-Null
    Query 'var t=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("FrameWorkMetrics")).First(t=>t!=null);return t.GetMethod("Start").Invoke(null,null);' | Out-Null
    $keys = switch ($phase) {
        movement { Key W 500; Key S 500; Key A 500; Key D 500; Key R 0 $true }
        cursor { Key UpArrow 800; Key RightArrow 800; Key DownArrow 800; Key LeftArrow 800; Key C }
        aiming { Key Digit1; Key UpArrow 800; Key RightArrow 800; Key DownArrow 800; Key LeftArrow 800; Key Escape; Key C }
        aimingMovement {
            Key Digit1
            $aimingBeforeWalk = Snapshot
            Key W 500
            $aimingAfterWalk = Snapshot
            Key S 500; Key A 500; Key D 500; Key R 0 $true; Key Escape; Key C
        }
        review {
            Key PageDown; Key PageDown; Key PageUp; Key Home
            Key Digit1 0 $true; Key DownArrow 0 $true
            Key Digit2 0 $true; Key DownArrow 0 $true
            Key Digit3 0 $true; Key DownArrow 0 $true
            Key Digit4 0 $true; Key DownArrow 0 $true
            Key RightArrow 0 $true; Key LeftArrow 0 $true; Key End 0 $true; Key C
        }
    }
    $frames = & $dev -Command eval -Source (Join-Path $PSScriptRoot 'probes/ProfileFrameWork.cs') | ConvertFrom-Json
    $methods = & $dev -Command eval -Source (Join-Path $PSScriptRoot 'probes/ProfileCombatUi.cs') | ConvertFrom-Json
    $results[$phase] = [ordered]@{keys=@($keys);frames=$frames;methods=$methods;after=(Snapshot)}
    if ($phase -eq 'aimingMovement') {
        $results[$phase].beforeWalk = $aimingBeforeWalk
        $results[$phase].afterWalk = $aimingAfterWalk
    }
    $results | ConvertTo-Json -Depth 30 | Set-Content -Encoding UTF8 -LiteralPath $OutputPath
    Write-Output ($phase + ': ' + ($frames.frameIntervalMs | ConvertTo-Json -Compress))
}
Query 'var t=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("FrameWorkMetrics")).First(t=>t!=null);return t.GetMethod("Remove").Invoke(null,null);' | Out-Null
