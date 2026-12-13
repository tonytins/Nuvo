# Packages Nuvo with PupNet Deploy at the version GitInfo gives this commit. Arguments go to pupnet, so name the
# kind of package with -k (setup or zip on Windows) and, if it isn't this machine's, the runtime with -r. Packages
# land in artifacts\packages.
#
#   deploy\package.ps1 -k setup
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Error 'package.ps1: dotnet wasn''t found.'
}

dotnet tool restore | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Error 'package.ps1: dotnet tool restore failed.' }

$found = dotnet msbuild Nuvo.Gui/Nuvo.Gui.csproj -nologo -restore -t:GitVersion `
    -getProperty:GitSemVerMajor -getProperty:GitSemVerMinor -getProperty:GitSemVerPatch | Out-String
$git = try { ($found | ConvertFrom-Json).Properties } catch { $null }
$version = if ($git) { "$($git.GitSemVerMajor).$($git.GitSemVerMinor).$($git.GitSemVerPatch)" } else { '' }
if ($version -notmatch '^\d+\.\d+\.\d+$') {
    Write-Error 'package.ps1: GitInfo gave no version. Package from a Git clone.'
}

Write-Host "package.ps1: packaging Nuvo $version."
dotnet pupnet deploy/nuvo.pupnet.conf --app-version $version -y @args
exit $LASTEXITCODE
