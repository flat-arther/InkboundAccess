# Compile engine-free fixtures with an installed SDK and matching reference pack.
param(
    [Parameter(Mandatory)][string]$Assembly,
    [Parameter(Mandatory)][string]$OutputDir,
    [Parameter(Mandatory)][string[]]$Sources,
    [string[]]$CheckArguments = @()
)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    $root = Split-Path (Get-Command dotnet).Source -Parent
    foreach ($major in 11, 10) {
        $sdk = Get-ChildItem "$root/sdk" -Directory -Filter "$major.*" |
            Where-Object Name -Match '^\d+\.\d+\.\d+$' | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
        $pack = Get-ChildItem "$root/packs/Microsoft.NETCore.App.Ref" -Directory -Filter "$major.*" |
            Where-Object Name -Match '^\d+\.\d+\.\d+$' | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
        if ($sdk -and $pack) { break }
    }
    if (!$sdk -or !$pack) { throw 'Install the .NET 10 or 11 SDK and matching reference pack.' }
    $tfm = "net$major.0"
    [void][IO.Directory]::CreateDirectory((Join-Path $PWD $OutputDir))
    $response = @('/target:exe', "/out:$OutputDir/$Assembly.dll")
    $response += Get-ChildItem "$($pack.FullName)/ref/$tfm" -Filter '*.dll' |
        ForEach-Object { '/reference:"' + $_.FullName + '"' }
    ($response + $Sources) | Set-Content -LiteralPath "$OutputDir/compile.rsp" -Encoding UTF8
    & dotnet "$($sdk.FullName)/Roslyn/bincore/csc.dll" /noconfig "@$OutputDir/compile.rsp"
    if ($LASTEXITCODE -ne 0) { throw "$Assembly compilation failed" }
    @{ runtimeOptions = @{ tfm = $tfm; framework = @{ name = 'Microsoft.NETCore.App'; version = "$major.0.0" } } } |
        ConvertTo-Json -Depth 3 | Set-Content -LiteralPath "$OutputDir/$Assembly.runtimeconfig.json" -Encoding UTF8
    & dotnet "$OutputDir/$Assembly.dll" @CheckArguments
    if ($LASTEXITCODE -ne 0) { throw "$Assembly failed" }
} finally { Pop-Location }
