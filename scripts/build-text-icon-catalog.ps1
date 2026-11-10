# Regenerate native-key references from the audited installed localization, without copying translations.
[CmdletBinding()]
param([string]$AuditDir='.local-tools/icon-audit/results', [string]$Output='assets/text-icons.json')
$ErrorActionPreference='Stop'
$labels=Import-Csv "$AuditDir/native-labels.csv" | Where-Object Locale -eq 'en-US'
$allLabels=Import-Csv "$AuditDir/native-labels.csv"
$stats=Import-Csv "$AuditDir/stat-icon-meanings.csv"
$english=Get-Content "$AuditDir/english.json" -Raw | ConvertFrom-Json
$preferred=@{
    Resource_Mana='Will'; GoldCurrency='Glyphs'; Binding_Attack='Attack Binding'
    Stat_BurnDamage='Burn Damage'; Stat_FrostbiteDamage='Frostbite Damage'; Stat_PoisonDamage='Poison Damage'
    Stat_SpikedDamage='Spiked Damage'; Stat_Movement='Movement'; Stat_ManaPerOrb='Will Per Orb'
}
$fallback=@{RunCurrency='icon.kwillings';GoldCurrency='icon.glyphs';TrinketCurrency='icon.vault_dust';Resource_Mana='icon.will';Stat_Heal='icon.health';Stat_MaxHp='icon.max_hp';Stat_Shield='icon.shield';PotentialDamageSwords='icon.damage'}
$icons=[ordered]@{}
$names=@($labels.Icon)+@($stats.Icon)+@($fallback.Keys) | Sort-Object -Unique
foreach($name in $names) {
    $entries=@($labels|Where-Object Icon -eq $name)
    $key=$null
    if($preferred.ContainsKey($name)) { $key=($entries|Where-Object Label -eq $preferred[$name]|Select-Object -First 1).Key }
    elseif($entries.Count -eq 1) { $key=$entries[0].Key }
    $aliases=@(@($entries.Key)+@(($stats|Where-Object Icon -eq $name).NameKey) | Where-Object {$_} | Sort-Object -Unique)
    $ambiguous=@(($stats|Where-Object Icon -eq $name).Name | Sort-Object -Unique).Count -gt 1
    $amountKey=if($name -eq 'RunCurrency'){'UI_Currency_Kwillings'}elseif($name -eq 'GoldCurrency'){'UI_Currency_Glyphs'}else{$null}
    $icons[$name]=[ordered]@{nameKey=$key;fallbackKey=$fallback[$name];englishFallback=($name -eq 'Stat_Heal');requiresContext=$ambiguous;amountNameKey=$amountKey;labels=$aliases;literalLabels=[ordered]@{}}
}
$replacements=[ordered]@{}
foreach($file in Get-ChildItem decompiled/assets/unity/ExportedProject/Assets/MonoBehaviour -Filter '*ReplacementStringsData.asset') {
    foreach($m in [regex]::Matches([IO.File]::ReadAllText($file.FullName),'(?m)^  - _keyword: (.+)\r?\n    _replacement: (.+)')) {
        $replacements[$m.Groups[1].Value]=$m.Groups[2].Value
    }
}
# Preserve inflections authored outside a complete replacement token, e.g. [teleportactiontag]s.
# These are exact corpus forms, not guessed English suffixes or broad prefix matching.
$pairs=@{}
foreach($label in $allLabels){$pairs[$label.Locale+':'+$label.Key]=$label}
foreach($row in Import-Csv "$AuditDir/entries.csv") {
    $plain=[regex]::Replace([regex]::Replace($row.Raw,'(?i)<br\s*/?>',"`n"),'<[^>]+>','')
    foreach($m in [regex]::Matches($plain,'\[([\w.]+)\]([\p{L}]+)')) {
        if($m.Groups[2].Value -match '[\u2E80-\u9FFF]'){continue}
        $key=$replacements[$m.Groups[1].Value]
        $pair=$pairs[$row.Locale+':'+$key]
        if(!$pair){continue}
        $variants=$icons[$pair.Icon].literalLabels
        if(!$variants.Contains($row.Locale)){$variants[$row.Locale]=@()}
        $variants[$row.Locale]=@(@($variants[$row.Locale])+@($pair.Label+$m.Groups[2].Value) | Sort-Object -Unique)
    }
}
$keywords=[ordered]@{}
foreach($file in Get-ChildItem decompiled/assets/unity/ExportedProject/Assets/MonoBehaviour -Filter 'StatIconReplacementStringsData.asset') {
    foreach($m in [regex]::Matches([IO.File]::ReadAllText($file.FullName),'(?m)^  - _keyword: (.+)\r?\n    _replacement: (.+)')) {
        $token=$m.Groups[1].Value; $raw=$english.PSObject.Properties[$m.Groups[2].Value].Value
        if($raw -notmatch '<sprite\b[^>]*name="([^"]+)"') {throw "Unrecognized native icon token: $token"}
        $sprite=$Matches[1]; $meaning=$null
        if($token -eq 'orbchanceicon') {$meaning=($stats|Where-Object Name -eq 'Orb Chance'|Select-Object -First 1).NameKey}
        elseif($token -eq 'manaperorbicon') {$meaning=($stats|Where-Object Name -eq 'Will Per Orb'|Select-Object -First 1).NameKey}
        elseif($icons[$sprite].requiresContext) {$meaning=$icons[$sprite].nameKey}
        $keywords[$token]=[ordered]@{sprite=$sprite;nameKey=$meaning}
    }
}
[ordered]@{icons=$icons;keywords=$keywords;replacements=$replacements} | ConvertTo-Json -Depth 7 |
    Set-Content -LiteralPath $Output -Encoding UTF8
Write-Output "Wrote $($icons.Count) icon definitions and $($keywords.Count) semantic icon tokens to $Output"
