# Shared client-side compiler for saved diagnostic probes; ordinary /eval source uses the host REPL.
function Build-DiagnosticAssembly([string]$GameDir, [string]$Source, [string]$Assembly,
    [string]$ModuleReference = (Join-Path $GameDir 'BepInEx\plugins\InkboundAccess\InkboundAccess.dll')) {
    $framework = Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.7.2'
    if (-not (Test-Path -LiteralPath $framework)) { throw 'The .NET Framework 4.7.2 targeting pack is required.' }
    $dotnetRoot = Split-Path (Get-Command dotnet).Source -Parent
    $sdk = Get-ChildItem -LiteralPath (Join-Path $dotnetRoot 'sdk') -Directory |
        Where-Object { $_.Name -match '^\d+\.\d+\.\d+$' } |
        Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    if (-not $sdk) { throw 'A .NET SDK is required to compile diagnostic code.' }
    $references = @(
        (Join-Path $framework 'mscorlib.dll'),
        (Join-Path $framework 'System.dll'),
        (Join-Path $framework 'System.Core.dll'),
        $ModuleReference,
        (Join-Path $GameDir 'BepInEx\plugins\InkboundAccess\NodeUI.dll'),
        (Join-Path $framework 'Facades\netstandard.dll'),
        (Join-Path $framework 'Facades\System.ValueTuple.dll'),
        (Join-Path $GameDir 'BepInEx\plugins\InkboundAccess\InkboundAccess.Host.dll')
    )
    foreach ($dll in Get-ChildItem -LiteralPath (Join-Path $GameDir 'Inkbound_Data\Managed') -Filter '*.dll') {
        $replacement = Join-Path $framework $dll.Name
        $facade = Join-Path $framework ('Facades\' + $dll.Name)
        if (Test-Path -LiteralPath $replacement) { $references += $replacement }
        elseif (Test-Path -LiteralPath $facade) { $references += $facade }
        else { $references += $dll.FullName }
    }
    $references += @(Get-ChildItem -LiteralPath (Join-Path $GameDir 'BepInEx\core') -Filter '*.dll' |
        ForEach-Object { $_.FullName })
    $lines = @('/nologo', '/target:library', '/nostdlib+', '/langversion:latest', ('/out:"' + $Assembly + '"'))
    $lines += @($references | Select-Object -Unique | ForEach-Object { '/reference:"' + $_ + '"' })
    $lines += '"' + $Source + '"'
    $responseFile = $Assembly + '.rsp'
    [IO.File]::WriteAllLines($responseFile, [string[]]$lines, [Text.UTF8Encoding]::new($false))
    $compilerOutput = & dotnet (Join-Path $sdk.FullName 'Roslyn\bincore\csc.dll') /noconfig "@$responseFile" 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Diagnostic compilation failed:`n$($compilerOutput -join "`n")" }
}
