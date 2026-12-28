[CmdletBinding()]
param([string]$Repository, [string]$Revision = 'HEAD')
$ErrorActionPreference = 'Stop'
if (!$Repository) { $Repository = Join-Path $PSScriptRoot "..\..\NodeUI" }
$commit = git -C $Repository rev-parse --verify "$Revision^{commit}"
if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve NodeUI commit.' }
$target = Join-Path (Split-Path $PSScriptRoot -Parent) 'third_party\NodeUI'
$archive = Join-Path ([IO.Path]::GetTempPath()) ("NodeUI-" + [guid]::NewGuid() + ".zip")
try {
    git -C $Repository archive --format=zip -o $archive "${commit}:src"
    if ($LASTEXITCODE -ne 0) { throw 'NodeUI export failed.' }
    Expand-Archive -LiteralPath $archive -DestinationPath $target -Force
    $profile = git -C $Repository show "$($commit):examples/KeyboardProfile.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Cannot export NodeUI keyboard reference.' }
    [IO.File]::WriteAllLines((Join-Path $target 'KeyboardProfile.cs'), [string[]]$profile, [Text.UTF8Encoding]::new($false))
    $license = git -C $Repository show "${commit}:LICENSE"
    if ($LASTEXITCODE -ne 0) { throw 'Cannot export NodeUI license.' }
    Set-Content -LiteralPath (Join-Path $target 'NodeUI.txt') -Value $license -Encoding ascii
    Set-Content -LiteralPath (Join-Path $target 'REVISION') -Value $commit -Encoding ascii
} finally {
    if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive }
}
