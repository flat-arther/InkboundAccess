# Shared by the tag workflow and the local fallback. Both require the exact tagged checkout.
param([string]$Tag = $env:GITHUB_REF_NAME, [switch]$VerifyPublished)
$ErrorActionPreference = 'Stop'
function Invoke-ReleaseCommand {
    param([string]$Program)
    & $Program @args
    if ($LASTEXITCODE) { throw "$Program failed with exit code $LASTEXITCODE" }
}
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
if (!$commit -or (git rev-parse "refs/tags/$tag^{}") -ne $commit) { throw 'Wrong release checkout' }
Invoke-ReleaseCommand git merge-base --is-ancestor $commit "origin/$branch"
if (!(Select-String -Path src/Host/PluginHost.cs -SimpleMatch -Pattern "ModVersion = ""$version""")) { throw 'Plugin version mismatch' }
$expected = git for-each-ref '--format=%(contents:body)' "refs/tags/$tag" | Where-Object { $_ -cmatch '^SHA256 [0-9A-F]{64}$' }
if (!$expected) { throw 'Use script/start-release.ps1 to prepare the package and tag' }
$draft = Invoke-ReleaseCommand gh release view $tag --json 'isDraft,isPrerelease,targetCommitish,assets' | ConvertFrom-Json
if ($draft.isDraft -eq [bool]$VerifyPublished -or $draft.isPrerelease -ne [bool]$testTag -or $draft.targetCommitish -ne $branch) { throw 'Wrong draft or target' }
$name = "InkboundAccess-$version-win-x64.zip"
$out = (New-Item -ItemType Directory -Force tools/local/publish).FullName
$zip = Join-Path $out $name
Invoke-ReleaseCommand gh release download $tag --pattern $name --dir $out --clobber
$hash = (Get-FileHash $zip).Hash
if ("SHA256 $hash" -cne $expected) { throw 'Tag checksum mismatch' }
Invoke-ReleaseCommand dotnet run --project tests/InstallerTests -c Release '--' $zip $mode $commit $version
$exe = Join-Path $out 'InkboundAccessSetup.exe'
$sums = Join-Path $out 'SHA256SUMS.txt'
if (!$VerifyPublished) {
    Invoke-ReleaseCommand dotnet publish installer -c Release -r win-x64 --self-contained true '-p:PublishSingleFile=true' "-p:Version=$version" "-p:TestTag=$testTag" "-p:PackageHash=$hash" -o $out
    $exeHash = (Get-FileHash $exe).Hash
    Set-Content -Path $sums -Encoding ascii -Value @("$hash  $name","$exeHash  InkboundAccessSetup.exe")
    Invoke-ReleaseCommand gh release upload $tag $exe $sums --clobber
} else {
    Invoke-ReleaseCommand gh release download $tag --pattern InkboundAccessSetup.exe --pattern SHA256SUMS.txt --dir $out --clobber
}
$assets = (Invoke-ReleaseCommand gh release view $tag --json assets | ConvertFrom-Json).assets
foreach ($file in @($zip,$exe,$sums)) {
    $asset = $assets | Where-Object name -eq (Split-Path $file -Leaf)
    if ($asset.digest -ne "sha256:$((Get-FileHash $file).Hash)") { throw "Upload verification failed for $file" }
}
if ($assets.Count -ne 3) { throw 'Unexpected draft assets' }
if (!$VerifyPublished) { Invoke-ReleaseCommand gh release edit $tag --draft=false "--latest=$latest" }
