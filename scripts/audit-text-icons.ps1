# Read-only audit of extracted native localization. Outputs are diagnostic artifacts, never game assets.
[CmdletBinding()]
param(
    [string]$LocalizationDir = 'decompiled/assets/unity/ExportedProject/Assets/Data/Localization',
    [string]$ReplacementDir = 'decompiled/assets/unity/ExportedProject/Assets/MonoBehaviour',
    [string]$StatDefinitionsDir = 'decompiled/assets/definitions/StatData',
    [string]$OutputDir = '.local-tools/icon-audit/results'
)
$ErrorActionPreference = 'Stop'
$localizationRoot = (Resolve-Path -LiteralPath $LocalizationDir).Path
$replacementRoot = (Resolve-Path -LiteralPath $ReplacementDir).Path
$outputRoot = [IO.Path]::GetFullPath((Join-Path (Get-Location) $OutputDir))
[void][IO.Directory]::CreateDirectory($outputRoot)

function Read-Scalar([string]$value) {
    $value = $value.Trim()
    # AssetRipper uses ordinary, single-quoted and JSON-compatible double-quoted YAML scalars.
    # Fold wrapped YAML lines without changing explicit escaped line breaks.
    $value = [regex]::Replace($value, '\r?\n[ ]+', ' ')
    if ($value.StartsWith("'")) { return $value.Substring(1, $value.Length - 2).Replace("''", "'") }
    if ($value.StartsWith('"')) { return (ConvertFrom-Json -InputObject $value) }
    if ($value.StartsWith('|') -or $value.StartsWith('>')) { throw 'Unsupported YAML block scalar; extend the parser before trusting coverage.' }
    return $value
}

$keyPattern = [regex]'(?m)^  - m_Id: (\d+)\r?\n    m_Key: (.+)'
$valuePattern = [regex]'(?ms)^  - m_Id: (\d+)\r?\n    m_Localized:(.*?)(?=\r?\n    m_Metadata:)'
$spritePattern = [regex]'(?i)<sprite\b[^>]*>'
$spriteNamePattern = [regex]'(?i)\bname\s*=\s*["'']?([^\s"''>]+)'
$simpleTokenPattern = [regex]'\[([\w.]+)\]'
$tagPattern = [regex]'<[^>]+>'
$tokenKeys = @{}
foreach ($file in Get-ChildItem -LiteralPath $replacementRoot -Filter '*ReplacementStringsData.asset') {
    $raw = [IO.File]::ReadAllText($file.FullName)
    foreach ($match in [regex]::Matches($raw, '(?m)^  - _keyword: (.+)\r?\n    _replacement: (.+)')) {
        $tokenKeys[$match.Groups[1].Value] = Read-Scalar $match.Groups[2].Value
    }
}

$tables = @{}
$sharedCount = 0
foreach ($shared in Get-ChildItem -LiteralPath $localizationRoot -Recurse -Filter '* Shared Data.asset') {
    $sharedCount++
    $baseName = $shared.BaseName -replace ' Shared Data$', ''
    $keys = @{}
    foreach ($match in $keyPattern.Matches([IO.File]::ReadAllText($shared.FullName))) {
        $keys[$match.Groups[1].Value] = Read-Scalar $match.Groups[2].Value
    }
    foreach ($table in Get-ChildItem -LiteralPath $shared.DirectoryName -Filter ($baseName + '_*.asset')) {
        $locale = $table.BaseName.Substring($baseName.Length + 1)
        if (!$tables.ContainsKey($locale)) { $tables[$locale] = @{} }
        $tableRaw = [IO.File]::ReadAllText($table.FullName)
        $values = $valuePattern.Matches($tableRaw)
        if ($values.Count -ne [regex]::Matches($tableRaw, '(?m)^    m_Localized:').Count) {
            throw "Not all localized values parsed in $($table.FullName)"
        }
        foreach ($match in $values) {
            $id = $match.Groups[1].Value
            if (!$keys.ContainsKey($id)) { throw "Missing native key for $($table.Name): $id" }
            $key = $keys[$id]
            if ($tables[$locale].ContainsKey($key)) { throw "Duplicate localization key: $locale / $key" }
            $tables[$locale][$key] = [pscustomobject]@{
                Table = $baseName; Key = $key; Text = (Read-Scalar $match.Groups[2].Value)
            }
        }
    }
}

$rows = [Collections.Generic.List[object]]::new()
$occurrences = [Collections.Generic.List[object]]::new()
$summaries = [Collections.Generic.List[object]]::new()
foreach ($locale in ($tables.Keys | Sort-Object)) {
    $lookup = $tables[$locale]
    $iconEntries = 0
    foreach ($entry in $lookup.Values) {
        $expanded = $entry.Text
        # Expand only known replacement tokens; leave dynamic numeric/plural/context parameters intact.
        for ($depth = 0; $depth -lt 8; $depth++) {
            $next = $simpleTokenPattern.Replace($expanded, [Text.RegularExpressions.MatchEvaluator]{ param($match)
                $keyword = $match.Groups[1].Value
                if (!$tokenKeys.ContainsKey($keyword)) { return $match.Value }
                $target = $tokenKeys[$keyword]
                if ($lookup.ContainsKey($target)) { return $lookup[$target].Text }
                if ($tables['en-US'].ContainsKey($target)) { return $tables['en-US'][$target].Text }
                return $match.Value
            })
            if ($next -eq $expanded) { break }
            $expanded = $next
        }
        $sprites = $spritePattern.Matches($expanded)
        if ($sprites.Count -eq 0) { continue }
        $iconEntries++
        $names = [Collections.Generic.List[string]]::new()
        foreach ($sprite in $sprites) {
            $nameMatch = $spriteNamePattern.Match($sprite.Value)
            $name = if ($nameMatch.Success) { $nameMatch.Groups[1].Value } else { $sprite.Value }
            $names.Add($name)
            # Keep authored line boundaries: words on another line are not an adjacent icon label.
            $before = $tagPattern.Replace([regex]::Replace($expanded.Substring(0, $sprite.Index), '(?i)<br\s*/?>', "`n"), '')
            $after = $tagPattern.Replace([regex]::Replace($expanded.Substring($sprite.Index + $sprite.Length), '(?i)<br\s*/?>', "`n"), '')
            $occurrences.Add([pscustomobject]@{
                Locale = $locale; Table = $entry.Table; Key = $entry.Key; Icon = $name
                Before = $before; After = $after; Raw = $entry.Text; Expanded = $expanded
            })
        }
        $rows.Add([pscustomobject]@{
            Locale = $locale; Table = $entry.Table; Key = $entry.Key
            Icons = (($names | Select-Object -Unique) -join ', '); Raw = $entry.Text; Expanded = $expanded
        })
    }
    $summaries.Add([pscustomobject]@{ Locale = $locale; Entries = $lookup.Count; EntriesWithIcons = $iconEntries })
}
$rows | Sort-Object Locale,Table,Key | Export-Csv -LiteralPath "$outputRoot/entries.csv" -NoTypeInformation -Encoding UTF8
$occurrences | Sort-Object Locale,Icon,Table,Key | Export-Csv -LiteralPath "$outputRoot/occurrences.csv" -NoTypeInformation -Encoding UTF8
$inventory = $occurrences | Group-Object Locale,Icon | ForEach-Object {
    [pscustomobject]@{ Locale = $_.Group[0].Locale; Icon = $_.Group[0].Icon; Occurrences = $_.Count }
}
$inventory | Sort-Object Locale,Icon | Export-Csv -LiteralPath "$outputRoot/inventory.csv" -NoTypeInformation -Encoding UTF8
$nativeLabels = $occurrences | Where-Object {
    $_.Table -eq 'SoReplacementStringsDataStringTable' -and [string]::IsNullOrWhiteSpace($_.Before) -and
        $_.After -match '^\s*[\p{L}][\p{L}\p{N}\s%-]{0,59}\s*$'
} | ForEach-Object {
    [pscustomobject]@{ Locale = $_.Locale; Icon = $_.Icon; Label = $_.After.Trim(); Key = $_.Key }
} | Sort-Object Locale,Icon,Label -Unique
$nativeLabels | Export-Csv -LiteralPath "$outputRoot/native-labels.csv" -NoTypeInformation -Encoding UTF8
$englishIconEntries = @{}
foreach ($row in $rows) { if ($row.Locale -eq 'en-US') { $englishIconEntries[$row.Key] = $row } }
$statMeanings = [Collections.Generic.List[object]]::new()
if (Test-Path -LiteralPath $StatDefinitionsDir) {
    foreach ($file in Get-ChildItem -LiteralPath $StatDefinitionsDir -Filter '*.json') {
        $definition = ConvertFrom-Json -InputObject ([IO.File]::ReadAllText($file.FullName))
        $fields = $definition.fields
        if (!$fields.replacementString -or !$englishIconEntries.ContainsKey($fields.replacementString)) { continue }
        foreach ($sprite in $spritePattern.Matches($englishIconEntries[$fields.replacementString].Expanded)) {
            $nameMatch = $spriteNamePattern.Match($sprite.Value)
            $statMeanings.Add([pscustomobject]@{
                DataId = $definition.dataId; Icon = $nameMatch.Groups[1].Value
                Name = $tables['en-US'][$fields.statName].Text; NameKey = $fields.statName
                ReplacementKey = $fields.replacementString; Primary = $fields.isPrimaryStat
            })
        }
    }
}
$statMeanings | Sort-Object Icon,Name | Export-Csv -LiteralPath "$outputRoot/stat-icon-meanings.csv" -NoTypeInformation -Encoding UTF8
$summary = [pscustomobject]@{
    SharedTables = $sharedCount; ReplacementTokens = $tokenKeys.Count
    Locales = @($summaries); IconOccurrences = $occurrences.Count
    EnglishIconOccurrences = @($occurrences | Where-Object Locale -eq 'en-US').Count
    EnglishSpriteNames = @($occurrences | Where-Object Locale -eq 'en-US' | Select-Object -ExpandProperty Icon -Unique).Count
    EnglishNativeLabelPairs = @($nativeLabels | Where-Object Locale -eq 'en-US').Count
    StatIconMeanings = $statMeanings.Count
    Output = $outputRoot
}
$summary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$outputRoot/summary.json" -Encoding UTF8
# A key-to-text lookup is useful for investigating a definition's description without parsing YAML again.
$english = @{}
foreach ($entry in $tables['en-US'].Values) { $english[$entry.Key] = $entry.Text }
$english | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath "$outputRoot/english.json" -Encoding UTF8
$nativeText = @{}
foreach ($locale in $tables.Keys) {
    $nativeText[$locale] = @{}
    foreach ($entry in $tables[$locale].Values) { $nativeText[$locale][$entry.Key] = $entry.Text }
}
$nativeText | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$outputRoot/native-text.json" -Encoding UTF8
$summary | ConvertTo-Json -Depth 5
