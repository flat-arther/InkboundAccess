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
    Set-Content -LiteralPath (Join-Path $target 'REVISION') -Value $commit -Encoding ascii
} finally {
    if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive }
}
