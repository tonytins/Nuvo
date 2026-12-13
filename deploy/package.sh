#!/bin/sh
# Packages Nuvo with PupNet Deploy at the version GitInfo gives this commit. Arguments go to pupnet, so name the
# kind of package with -k (appimage, deb, rpm, flatpak, zip, or gz) and, if it isn't this machine's, the runtime
# with -r. Packages land in artifacts/packages.
#
#   deploy/package.sh -k deb
#   deploy/package.sh -k appimage -r linux-arm64
set -eu

root=$(cd "$(dirname "$0")/.." && pwd)
cd "$root"
command -v dotnet >/dev/null 2>&1 || { echo "package.sh: dotnet wasn't found." >&2; exit 1; }

dotnet tool restore >/dev/null
version=$(dotnet msbuild Nuvo.Gui/Nuvo.Gui.csproj -nologo -restore -t:GitVersion \
        -getProperty:GitSemVerMajor -getProperty:GitSemVerMinor -getProperty:GitSemVerPatch |
    tr -d ' \t\r\n"' |
    sed -n 's/.*GitSemVerMajor:\([0-9]*\),GitSemVerMinor:\([0-9]*\),GitSemVerPatch:\([0-9]*\).*/\1.\2.\3/p')
case "$version" in
    [0-9]*.[0-9]*.[0-9]*) ;;
    *) echo "package.sh: GitInfo gave no version. Package from a Git clone." >&2; exit 1 ;;
esac

echo "package.sh: packaging Nuvo $version."
exec dotnet pupnet deploy/nuvo.pupnet.conf --app-version "$version" -y "$@"
