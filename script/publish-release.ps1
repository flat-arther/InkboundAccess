# GitHub Actions only. No game assemblies or developer machine credentials are needed.
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$tag = $env:GITHUB_REF_NAME
$version = ([xml](Get-Content src/InkboundAccess.csproj -Raw)).Project.PropertyGroup.Version
$commit = git rev-parse HEAD
$mode = 'stable'
$branch = 'main'
$testTag = ''
$latest = 'true'
if ($tag -cmatch '^setup-test-[0-9]+$') {
    $branch = 'beta'
    $testTag = $mode = $tag
    $latest = 'false'
} elseif ($tag -cne "v$version" -or $tag -cnotmatch '^v(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$' -or
          !(Select-String -Path changelog.md -Pattern "^## \[$([regex]::Escape($version))\] - \d{4}-\d\d-\d\d$")) {
    throw 'Tag, changelog and project version must agree'
}
git merge-base --is-ancestor $commit "origin/$branch"
if (!(Select-String -Path src/Host/PluginHost.cs -SimpleMatch -Pattern "ModVersion = ""$version""")) { throw 'Plugin version mismatch' }
$expected = git for-each-ref '--format=%(contents:body)' "refs/tags/$tag" | Where-Object { $_ -cmatch '^SHA256 [0-9A-F]{64}$' }
if (!$expected) { throw 'Use script/start-release.ps1 to prepare the package and tag' }
$draft = gh release view $tag --json isDraft,isPrerelease,targetCommitish,assets | ConvertFrom-Json
if (!$draft.isDraft -or $draft.isPrerelease -ne [bool]$testTag -or $draft.targetCommitish -ne $commit) { throw 'Wrong draft or target' }
$zip = "InkboundAccess-$version-win-x64.zip"
gh release download $tag --pattern $zip
$hash = (Get-FileHash $zip).Hash
if ("SHA256 $hash" -cne $expected) { throw 'Tag checksum mismatch' }
dotnet run --project tests/InstallerTests -c Release -- $zip $mode $commit $version
dotnet publish installer -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true "-p:Version=$version" "-p:TestTag=$testTag" "-p:PackageHash=$hash" -o tools/local/publish
$exe = 'tools/local/publish/InkboundAccessSetup.exe'
$exeHash = (Get-FileHash $exe).Hash
Set-Content -Path SHA256SUMS.txt -Encoding ascii -Value @("$hash  $zip","$exeHash  InkboundAccessSetup.exe")
gh release upload $tag $exe SHA256SUMS.txt --clobber
$assets = (gh release view $tag --json assets | ConvertFrom-Json).assets
foreach ($file in @($zip,$exe,'SHA256SUMS.txt')) {
    $asset = $assets | Where-Object name -eq (Split-Path $file -Leaf)
    if ($asset.digest -ne "sha256:$((Get-FileHash $file).Hash)") { throw "Upload verification failed for $file" }
}
if ($assets.Count -ne 3) { throw 'Unexpected draft assets' }
gh release edit $tag --draft=false "--latest=$latest"
