# Engine-free checks of copied preview outcomes and change announcements. Does not launch the game.
& (Join-Path $PSScriptRoot 'run-combat-checks.ps1') -Assembly PreviewChecks -OutputDir 'tests/Combat/bin/preview' -Sources @('tests/Combat/PreviewChecks.cs',
    'src/Combat/PreviewReadout.cs',
    'src/Combat/PreviewOutcome.cs',
    'src/Combat/HealthReadout.cs',
    'src/Combat/CombatOutcome.cs',
    'src/Buffers/BufferValues.cs',
    'src/Localization/Message.cs',
    'src/Localization/Loc.cs')
