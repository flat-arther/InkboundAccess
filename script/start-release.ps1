# Stage the game-dependent package privately, then push the branch and annotated tag together.
[CmdletBinding()]
param([string]$TestTag)
$ErrorActionPreference = 'Stop'
Push-Location "$PSScriptRoot\.."
try {
    $version = ([xml](Get-Content src/InkboundAccess.csproj -Raw)).Project.PropertyGroup.Version
    $branch = 'main'
    $tag = "v$version"
    $heading = $version
    $flags = @()
    if ($TestTag) {
        if ($TestTag -cnotmatch '^setup-test-[0-9]+$') { throw 'Expected setup-test-N' }
        $branch = 'beta'
        $tag = $TestTag
        $heading = 'Unreleased'
        $flags = @('--prerelease','--latest=false')
    }
    if ((git branch --show-current) -ne $branch -or (git status --porcelain)) { throw "Use a clean $branch checkout" }
    $commit = git rev-parse HEAD
    if ((git tag --list $tag) -or (git ls-remote --tags origin "refs/tags/$tag")) { throw "Tag $tag already exists" }
    if ($LASTEXITCODE) { throw 'Could not check remote tags' }
    $notes = [regex]::Match((Get-Content -Encoding UTF8 -Raw changelog.md), "(?ms)^## \[$([regex]::Escape($heading))\][^\n]*\n(.*?)(?=^## |\z)").Groups[1].Value.Trim()
    if (!$notes) { throw "Missing notes for $heading" }
    if ($TestTag) { $notes = "Temporary installer test from beta. Not a stable release." + [Environment]::NewLine + [Environment]::NewLine + $notes }
    & .\script\build-release.ps1 -TestTag $TestTag
    $zip = "tools/local/release/InkboundAccess-$version-win-x64.zip"
    $hash = (Get-FileHash $zip).Hash
    $mode = if ($TestTag) { $tag } else { 'stable' }
    dotnet run --project tests/InstallerTests -c Release -- $zip $mode $commit $version
    if ($LASTEXITCODE -or (git status --porcelain) -or (git rev-parse HEAD) -ne $commit) { throw 'Failed checks or checkout changed' }
    [IO.File]::WriteAllText((Join-Path $PWD 'tools/local/release/notes.md'),$notes)
    gh release create $tag $zip --draft --target $commit --title "Inkbound Access $tag" --notes-file tools/local/release/notes.md @flags
    if ($LASTEXITCODE) { throw 'Draft upload failed' }
    git tag -a $tag $commit -m "Inkbound Access $tag" -m "SHA256 $hash"
    if ($LASTEXITCODE) { throw 'Tag creation failed' }
    git push --atomic origin "refs/heads/$branch" "refs/tags/$tag"
    if ($LASTEXITCODE) { throw 'Push failed. The draft and local tag remain for inspection.' }
} finally { Pop-Location }
