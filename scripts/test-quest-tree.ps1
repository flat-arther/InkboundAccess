# Requires a live, open logbook. Expands browsing branches without activating quests/rewards.
[CmdletBinding()]
param([string]$GameDir)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$arguments = @{}
if ($GameDir) { $arguments.GameDir = $GameDir }
$json = & (Join-Path $PSScriptRoot 'dev-game.ps1') -Command eval -Source (Join-Path $PSScriptRoot 'probes/InspectQuestTree.cs') @arguments
$audit = ($json -join "`n") | ConvertFrom-Json
$output = Join-Path $root '.local-tools/diagnostics'
[void][IO.Directory]::CreateDirectory($output)
$json | Set-Content -LiteralPath (Join-Path $output 'quests-tree-after.json') -Encoding UTF8
$checks = 0
function Assert-Tree([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw $Message }
    $script:checks++
}
$nodes = @($audit.nodes)
Assert-Tree ($nodes.Count -gt 0) 'Tree is empty.'
foreach ($node in $nodes) {
    Assert-Tree (![string]::IsNullOrWhiteSpace($node.label)) "Blank label: $($node.id)"
    Assert-Tree (!$node.hidden) "Expanded tree contains a hidden row: $($node.id)"
    Assert-Tree ($node.label -match '[\p{L}\p{N}]') "Punctuation-only row can be silent: $($node.id)"
}
$groups = @($nodes | Where-Object parent -EQ 'logbook:quests:tree')
foreach ($group in $groups) {
    Assert-Tree ($group.children -gt 0) "Empty group: $($group.label)"
    $native = @($audit.native | Where-Object groupId -EQ ($group.id -split ':')[-1])
    Assert-Tree ($native.Count -gt 0 -and $native[0].groupVisible) "Native-hidden group: $($group.label)"
    if ($native[0].category -ne 'Daily') {
        Assert-Tree ($group.description -notmatch '^\d\d:\d\d:\d\d$') "Inapplicable timer: $($group.label)"
    }
}
$questCount = 0
$bindingSections = 0
$expectedHidden = 0
foreach ($set in @($audit.native | Where-Object groupVisible)) {
    foreach ($section in $set.sections) {
        foreach ($quest in $section.quests) {
            $questRows = @($nodes | Where-Object { $_.id.EndsWith(':' + $quest.id) })
            Assert-Tree ($questRows.Count -eq 1) "Missing/duplicate quest: $($quest.id)"
            Assert-Tree ($questRows[0].description.StartsWith("Rewards:`n")) "Quest rewards tooltip missing: $($quest.id)"
            $children = @($nodes | Where-Object parent -EQ $questRows[0].id)
            Assert-Tree (@($children | Where-Object { $_.id -notmatch ':objective:\d+$' }).Count -eq 0) "Quest has non-objective children: $($quest.id)"
            if ($quest.singleCountedDaily) {
                Assert-Tree ($children.Count -eq 0) "Count-only daily quest should be a leaf: $($quest.id)"
                Assert-Tree ($questRows[0].label -match ', \d+/\d+') "Daily progress needs a comma separator: $($quest.id)"
            }
            $questCount++
            $expectedHidden += $quest.hiddenObjectiveCount
            if ([string]::IsNullOrWhiteSpace($section.title) -and $section.bindings.Count -eq 1) {
                $parent = $nodes | Where-Object id -EQ $questRows[0].parent
                Assert-Tree (($parent.label -split "`n")[0] -ceq $section.bindings[0]) "Binding section label wrong: $($quest.id)"
            }
        }
        if ([string]::IsNullOrWhiteSpace($section.title) -and $section.bindings.Count -eq 1) { $bindingSections++ }
    }
}
Assert-Tree (@($nodes | Where-Object label -EQ 'Hidden objective').Count -eq $expectedHidden) 'Hidden objectives were lost or revealed.'
foreach ($node in $nodes | Where-Object { $_.id -match ':section:\d+$' -or $_.id -match '^logbook:quests:tree:[^:]+:[^:]+$' }) {
    $parent = $nodes | Where-Object id -EQ $node.parent
    Assert-Tree ($parent.label -cne $node.label) "Consecutive duplicate headings: $($node.label)"
}
@{
    result = 'PASS'; checks = $checks; nodes = $nodes.Count; visibleGroups = $groups.Count
    nativeQuests = $questCount; namedBindingSections = $bindingSections
    obscuredRows = @($nodes | Where-Object label -EQ 'Hidden objective').Count
    snapshot = Join-Path $output 'quests-tree-after.json'
} | ConvertTo-Json
