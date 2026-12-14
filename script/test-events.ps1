# Compile Events log aggregation checks against the installed .NET reference pack without NuGet or a game launch.
& (Join-Path $PSScriptRoot 'run-combat-checks.ps1') -Assembly EventChecks -OutputDir 'tests/Events/bin/direct' -Sources @('tests/Events/Program.cs',
    'src/Events/EventJournal.cs',
    'src/Events/DamageSummary.cs',
    'src/Events/EventTypes.cs',
    'src/Events/EventOrder.cs',
    'src/Events/CurrencyBurst.cs',
    'src/Events/EventOutput.cs',
    'src/Combat/TurnAnnouncementState.cs',
    'src/Combat/CombatOutcome.cs',
    'src/Buffers/BufferValues.cs',
    'src/Localization/Message.cs',
    'src/Localization/Loc.cs')
