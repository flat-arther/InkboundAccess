# Rebuild the checked-in Windows x64 pair. Run with Inkbound closed, then deploy.
param([switch]$TestRecovery)
$ErrorActionPreference = 'Stop'
$revision = '4127dc54f6f5146aea299a47a48f3b43b6376ff4'
$vendor = Join-Path $PSScriptRoot '../third_party'
$source = Join-Path $vendor 'loadstar-build'
$dest = Join-Path $vendor 'loadstar'
if (!(Test-Path $source)) {
    git clone https://github.com/bradjrenshaw/loadstar.git $source
    if ($LASTEXITCODE) { throw 'Loadstar clone failed.' }
}
Push-Location $source
try {
    if (git status --porcelain) { throw 'Loadstar checkout contains local changes.' }
    git checkout --detach $revision
    if ($LASTEXITCODE) { throw 'Cannot check out the pinned Loadstar revision.' }
    $cargo = (Get-Command cargo -ErrorAction SilentlyContinue).Source
    if (!$cargo) { $cargo = "$HOME\.cargo\bin\cargo.exe" }
    $patches = @('continuous-loops.patch', 'device-recovery.patch') | ForEach-Object { Join-Path $dest $_ }
    git apply @patches
    if ($LASTEXITCODE) { throw 'Cannot apply the Loadstar audio fixes.' }
    try {
        if ($TestRecovery) {
            & $cargo test --locked --release -p loadstar-audio --target x86_64-pc-windows-msvc --lib recover_muted_output -- --ignored
            if ($LASTEXITCODE) { throw 'Loadstar muted output recovery check failed.' }
        }
        & $cargo build --release --locked --target x86_64-pc-windows-msvc
        if ($LASTEXITCODE) { throw 'Loadstar native build failed.' }
    } finally {
        git apply --reverse @patches
        if ($LASTEXITCODE) { throw 'Cannot remove the Loadstar patches from the checkout.' }
    }
    dotnet build bindings/csharp/Loadstar.Net -c Release
    if ($LASTEXITCODE) { throw 'Loadstar managed build failed.' }
    Copy-Item target/x86_64-pc-windows-msvc/release/loadstar.dll $dest
    Copy-Item bindings/csharp/Loadstar.Net/bin/Release/netstandard2.0/Loadstar.Net.dll $dest
    Copy-Item LICENSE "$dest/loadstar.txt"
} finally { Pop-Location }
