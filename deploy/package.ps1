# Packages Nuvo for this machine, Windows, with Velopack's vpk: an installer and a portable zip. The version is the
# one GitInfo gives this commit. Packages land in artifacts\packages, in a folder named for the system, such as
# win-x64, which each run replaces. package.sh does the same on macOS and Linux.
#
# Arguments go to "vpk pack", such as --signParams to sign. Set PGMK_SCRATCH_PATH to build pgmk, the Design view's
# renderer, somewhere other than PageMake\.build.
$ErrorActionPreference = 'Stop'

# A program that fails doesn't stop Windows PowerShell by itself.
function Assert-Succeeded([string] $what) {
    if ($LASTEXITCODE -ne 0) { throw "package.ps1: $what failed." }
}

foreach ($tool in 'dotnet', 'swift') {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { throw "package.ps1: $tool wasn't found." }
}

# pgmk is built only for the machine it's built on, so Nuvo is too.
$rid = switch ($env:PROCESSOR_ARCHITECTURE) {
    'AMD64' { 'win-x64' }
    'ARM64' { 'win-arm64' }
    default { throw "package.ps1: this machine isn't supported. On macOS or Linux, run package.sh." }
}

Set-Location (Split-Path -Parent $PSScriptRoot)

# The same as package.sh's, which says why it must not change.
$id = 'io.github.tonytins.Nuvo'
$staging = "artifacts/staging/$rid"
$app = "$staging/app"
$packages = "artifacts/packages/$rid"

dotnet tool restore | Out-Null
Assert-Succeeded 'dotnet tool restore'
$found = dotnet msbuild Nuvo.Gui/Nuvo.Gui.csproj -nologo -restore -t:GitVersion `
    -getProperty:GitSemVerMajor -getProperty:GitSemVerMinor -getProperty:GitSemVerPatch | Out-String
Assert-Succeeded 'reading the version'
$git = ($found | ConvertFrom-Json).Properties
$version = "$($git.GitSemVerMajor).$($git.GitSemVerMinor).$($git.GitSemVerPatch)"
if ($version -notmatch '^\d+\.\d+\.\d+$') {
    throw 'package.ps1: GitInfo gave no version. Package from a Git clone.'
}
Write-Host "package.ps1: packaging Nuvo $version for $rid."

foreach ($folder in $staging, $packages) {
    if (Test-Path $folder) { Remove-Item -Recurse -Force $folder }
}

# No -p:Version: GitInfo stamps the same version itself.
dotnet publish Nuvo.Gui/Nuvo.Gui.csproj -c Release -r $rid --self-contained true `
    -p:DebugType=None -p:DebugSymbols=false -o $app
Assert-Succeeded 'dotnet publish'

$scratch = if ($env:PGMK_SCRATCH_PATH) { $env:PGMK_SCRATCH_PATH } else { 'PageMake/.build/package-Windows' }
$build = '--package-path', 'PageMake', '--scratch-path', $scratch, '-c', 'release', '--product', 'pgmk'
swift build @build
Assert-Succeeded 'building pgmk'
$bin = swift build @build --show-bin-path
Assert-Succeeded 'finding pgmk'
Copy-Item "$bin/pgmk.exe" $app
Copy-Item -Recurse "$bin/PageMake_PageMake.resources" $app

dotnet vpk pack @args --packId $id --packVersion $version --packTitle Nuvo --packAuthors 'Tony Bark' `
    --mainExe Nuvo.exe --icon Nuvo.Gui/Assets/icons/nuvo.ico --packDir $app `
    --runtime $rid --channel $rid --delta None --outputDir $packages
Assert-Succeeded 'vpk pack'
Write-Host "package.ps1: Nuvo $version is in $packages."
