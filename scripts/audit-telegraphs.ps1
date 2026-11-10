# Inventory native AI ability references, including spawn/phase/opportunity branches.
# Read-only: no game launch, input, speech or live-state changes.
[CmdletBinding()]
param([switch]$AsJson)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$definitions = Join-Path $root 'decompiled/assets/definitions'
$abilities = @{}
foreach ($file in Get-ChildItem (Join-Path $definitions 'AbilityData') -Filter '*.json') {
    $data = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
    $abilities[$data.assetKey.Split('-')[0]] = $data
}
$rows = [Collections.Generic.List[object]]::new()
function Visit($node, [string]$behavior, [string]$path) {
    if ($null -eq $node) { return }
    if ($node -is [pscustomobject]) {
        $ai = $node.aiAbilityData
        if ($ai -and $ai.abilityData.guid -and $abilities.ContainsKey($ai.abilityData.guid)) {
            $data = $abilities[$ai.abilityData.guid]
            $rows.Add([pscustomobject]@{
                Behavior = $behavior
                Branch = $path
                Ability = $data.fields.m_Name
                Mode = [int]$data.fields.targetInfo.rangeMode.'$enum'
                Intent = [int]$ai.intent.'$enum'
                Timing = [int]$ai.timing.'$enum'
            })
        }
        foreach ($property in $node.psobject.Properties) {
            Visit $property.Value $behavior ($path + '/' + $property.Name)
        }
    } elseif ($node -is [array]) {
        for ($i = 0; $i -lt $node.Count; $i++) { Visit $node[$i] $behavior ($path + '/' + $i) }
    }
}
foreach ($file in Get-ChildItem (Join-Path $definitions 'AIBehaviorData') -Filter '*.json') {
    $data = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
    Visit $data.fields $data.fields.m_Name ''
}
if ($AsJson) { ConvertTo-Json -InputObject @($rows.ToArray()) -Depth 5; return }
$rows | Group-Object Mode | Sort-Object { [int]$_.Name } | Select-Object Name, Count | Format-Table
$rows | Where-Object { $_.Mode -eq 20 -or ($_.Intent -eq 0 -and $_.Mode -in @(1,5,6,9,12,13,15,16,17,18,19,21,24,25)) } |
    Sort-Object Behavior, Ability, Intent, Timing -Unique |
    Format-Table Behavior, Ability, Mode, Intent, Timing -AutoSize
