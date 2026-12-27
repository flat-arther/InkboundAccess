# Exercise the real module-only deployment guard against the installed host.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'src\InkboundAccess.csproj'

function Invoke-CompatibilityBuild([string[]]$Properties, [string]$ExpectedError = '') {
    $output = @(& dotnet build $project --configuration Debug '-p:ModuleOnly=true' @Properties 2>&1)
    $code = $LASTEXITCODE
    if ($ExpectedError) {
        if ($code -eq 0 -or ($output -join "`n") -notmatch [regex]::Escape($ExpectedError)) {
            throw "Expected deployment rejection '$ExpectedError'.`n$($output -join "`n")"
        }
    } elseif ($code -ne 0) {
        throw "Module-only deployment failed.`n$($output -join "`n")"
    }
}

Push-Location $root
try {
    # First establish that this checkout matches the installed host.
    Invoke-CompatibilityBuild @()
    try {
        # Simulate a different repository commit without changing host inputs.
        Invoke-CompatibilityBuild @('-p:SourceRevisionId=0000000000000000000000000000000000000000')
        # A genuine host assembly identity change must still prevent deployment.
        Invoke-CompatibilityBuild @('-p:AssemblyVersion=1.0.0.1') 'The host changed.'
        Invoke-CompatibilityBuild @('-p:NodeUIRevision=0000000000000000000000000000000000000000') 'NodeUI or a runtime dependency changed.'
    } finally {
        # Restore and install the ordinary build even if a regression was found.
        Invoke-CompatibilityBuild @()
    }
    Write-Output 'PASS: module-only deployment survives commit metadata changes and rejects host and NodeUI changes.'
} finally { Pop-Location }
