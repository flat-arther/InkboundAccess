# Check world description mappings, text and coverage records without starting the game.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$failures = [Collections.Generic.List[string]]::new()
$script:checks = 0
function Check([bool]$Condition, [string]$Message) {
    $script:checks++
    if (!$Condition) { $failures.Add($Message) }
}
# Identities differ only by case, so collect them in case-sensitive sets. ConvertFrom-Json would merge or reject them.
function New-Set { , [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal) }
function Read-Pairs([string]$Path) {
    $text = [IO.File]::ReadAllText((Join-Path $root $Path))
    foreach ($m in [regex]::Matches($text, '(?m)^\s*"((?:[^"\\]|\\.)*)"\s*:\s*"((?:[^"\\]|\\.)*)"')) {
        , @($m.Groups[1].Value, [regex]::Unescape($m.Groups[2].Value))
    }
}

$texts = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
foreach ($pair in Read-Pairs 'assets/locale/en-US/world.json') {
    if (!$pair[0].StartsWith('world_description.') -or $pair[0] -ceq 'world_description.none') { continue }
    Check (!$texts.ContainsKey($pair[0])) "Duplicate text key $($pair[0])"
    $texts[$pair[0]] = $pair[1]
}
$map = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
foreach ($pair in Read-Pairs 'assets/world-descriptions.json') {
    Check (!$map.ContainsKey($pair[0])) "Duplicate identity $($pair[0])"
    $map[$pair[0]] = $pair[1]
}
Check ($map.Count -gt 0) 'The identity map is empty'

# Every mapping has text, and every text is used.
$used = New-Set
foreach ($entry in $map.GetEnumerator()) {
    Check ($entry.Key -cmatch '^(room:[A-Za-z0-9]{8}(:narrative)?|data:\S+|model:[0-9a-f]{32})$') "Badly formed identity $($entry.Key)"
    Check ($texts.ContainsKey($entry.Value)) "$($entry.Key) has no text for $($entry.Value)"
    [void]$used.Add($entry.Value)
}
foreach ($entry in $texts.GetEnumerator()) {
    Check ($used.Contains($entry.Key)) "Unused text $($entry.Key)"
    # Punctuation the authoring rules leave out: parentheses, semicolons, slashes, dashes and ellipses.
    Check ($entry.Value -notmatch '[();/–—…]|\.\.\.| - ') "Punctuation the rules leave out in $($entry.Key)"
    Check ($entry.Value -cmatch '^[A-Z].*\.$') "Not a complete sentence in $($entry.Key)"
    Check ($entry.Value -notmatch '\b(camera|image|screenshot|capture)\b') "Mentions the capture in $($entry.Key)"
}

# The review record covers every mapping, and only reviewed entries are mapped.
$recorded = New-Set
foreach ($row in Import-Csv -LiteralPath (Join-Path $root 'docs/data/world-descriptions.csv') -Encoding UTF8) {
    Check ($recorded.Add($row.identity)) "Duplicate record $($row.identity)"
    Check ($row.status -cin 'described', 'pending', 'held', 'none') "Unknown status '$($row.status)' for $($row.identity)"
    if ($row.status -ceq 'described') {
        Check ($map.ContainsKey($row.identity) -and $map[$row.identity] -ceq $row.key) "Record and map differ for $($row.identity)"
        Check ($row.second_pass -ceq 'passed') "No second pass for $($row.identity)"
        Check (![string]::IsNullOrWhiteSpace($row.images)) "No evidence for $($row.identity)"
    } else {
        Check (!$map.ContainsKey($row.identity)) "$($row.status) entry $($row.identity) is mapped"
        Check ([string]::IsNullOrEmpty($row.key)) "$($row.status) entry $($row.identity) has a text key"
        if ($row.status -cne 'pending') { Check (![string]::IsNullOrWhiteSpace($row.notes)) "No reason for $($row.identity)" }
    }
}
foreach ($identity in $map.Keys) { Check ($recorded.Contains($identity)) "No record for $identity" }

# Every identity exists in the game's definitions, which are only available after decompiling.
$definitions = Join-Path $root 'decompiled/assets/definitions'
if (Test-Path -LiteralPath $definitions) {
    $chunkIds = New-Set; $dataIds = New-Set; $addresses = New-Set
    # The kinds of definition that WorldDescriptions.cs looks up.
    $files = foreach ($kind in 'Chunk', 'UnitData', 'InteractableData', 'EquipmentData', 'PickupData', 'TotemData') {
        [IO.Directory]::GetFiles((Join-Path $definitions $kind), '*.json')
    }
    foreach ($file in $files) {
        $content = [IO.File]::ReadAllText($file)
        $id = [regex]::Match($content, '"dataId"\s*:\s*"([^"]+)"').Groups[1].Value
        if ($id) {
            if ([IO.Path]::GetFileName([IO.Path]::GetDirectoryName($file)) -ceq 'Chunk') { [void]$chunkIds.Add($id) }
            else { [void]$dataIds.Add($id) }
        }
        foreach ($m in [regex]::Matches($content, '"m_AssetGUID"\s*:\s*"([0-9a-f]{32})"')) { [void]$addresses.Add($m.Groups[1].Value) }
    }
    foreach ($identity in $map.Keys) {
        $parts = $identity.Split(':')
        $known = switch ($parts[0]) {
            'room' { $chunkIds.Contains($parts[1]) }
            'data' { $dataIds.Contains($parts[1]) }
            'model' { $addresses.Contains($parts[1]) }
        }
        Check ([bool]$known) "$identity isn't in the game's definitions"
    }
} else { Write-Warning 'Skipped the game data checks because the decompiled definitions are missing.' }

if ($failures.Count) { throw ("World description checks failed:`n" + ($failures -join "`n")) }
"Passed $script:checks world description checks: $($texts.Count) texts, $($map.Count) identities, $($recorded.Count) records."
