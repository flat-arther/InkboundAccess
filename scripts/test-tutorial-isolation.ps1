[CmdletBinding()]
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Inkbound')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'compile-diagnostic.ps1')
$output = Join-Path $root 'tests\Tutorials\bin'
[void][IO.Directory]::CreateDirectory($output)
$assembly = Join-Path $output 'IsolationChecks.dll'
Build-DiagnosticAssembly $GameDir (Join-Path $root 'tests\Tutorials\IsolationChecks.cs') $assembly
$search = @((Join-Path $GameDir 'BepInEx\plugins\InkboundAccess'), (Join-Path $GameDir 'Inkbound_Data\Managed'), (Join-Path $GameDir 'BepInEx\core'))
$resolver = [ResolveEventHandler] {
    param($sender, $eventArgs)
    $name = ([Reflection.AssemblyName]::new($eventArgs.Name)).Name + '.dll'
    foreach ($directory in $search) {
        $path = Join-Path $directory $name
        if (Test-Path -LiteralPath $path) { return [Reflection.Assembly]::LoadFrom($path) }
    }
    return $null
}
[AppDomain]::CurrentDomain.add_AssemblyResolve($resolver)
try {
    $fixture = [Reflection.Assembly]::LoadFrom($assembly)
    try { $fixture.GetType('IsolationChecks').GetMethod('Run').Invoke($null, [object[]]@($root.ToString())) }
    catch { throw $_.Exception.InnerException.ToString() }
} finally { [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolver) }

# Exercise only a disposable installation fixture, never the real profile marker.
$fixture = Join-Path $root ('tests/Tutorials/bin/profile-cli-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($fixture)
$sentinel = Join-Path $fixture 'normal-progress.sav'
[IO.File]::WriteAllText($sentinel, 'existing progress')
$before = (Get-FileHash -LiteralPath $sentinel).Hash
$client = Join-Path $PSScriptRoot 'tutorial-profile.ps1'
& $client -Action New -Name first -GameDir $fixture | Out-Null
$marker = Join-Path $fixture 'BepInEx/config/InkboundAccess/tutorial-profile.txt'
if ([IO.File]::ReadAllText($marker) -ne 'first') { throw 'New did not select the named profile.' }
$rejected = $false
try { & $client -Action New -Name first -GameDir $fixture | Out-Null } catch { $rejected = $true }
if (!$rejected) { throw 'New overwrote an existing test profile.' }
$rejected = $false
try { & $client -Action Use -Name '../normal' -GameDir $fixture | Out-Null } catch { $rejected = $true }
if (!$rejected) { throw 'Unsafe profile name was accepted.' }
& $client -Action Normal -GameDir $fixture | Out-Null
if (Test-Path -LiteralPath $marker) { throw 'Normal mode left the profile marker enabled.' }
& $client -Action Use -Name first -GameDir $fixture | Out-Null
if ([IO.File]::ReadAllText($marker) -ne 'first') { throw 'Use did not resume the retained test profile.' }
& $client -Action Normal -GameDir $fixture | Out-Null
if ((Get-FileHash -LiteralPath $sentinel).Hash -ne $before) { throw 'Normal progress sentinel changed.' }
Write-Output 'PASS: 6 profile selection, retention and path rejection checks; real profile unchanged.'