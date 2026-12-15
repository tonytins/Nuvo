#!/bin/sh
# Packages Nuvo for this machine, macOS or Linux, with Velopack's vpk: an installer and a portable zip on macOS, an
# AppImage on Linux. The version is the one GitInfo gives this commit. Packages land in artifacts/packages, in a
# folder named for the system, such as osx-arm64, which each run replaces.
#
# Arguments go to "vpk pack", so signing for macOS is:
#
#   deploy/package.sh --signAppIdentity "Developer ID Application: …" \
#       --signInstallIdentity "Developer ID Installer: …" --notaryProfile <profile>
#
# Set PGMK_SCRATCH_PATH to build pgmk, the Design view's renderer, somewhere other than PageMake/.build.
set -eu

fail() {
    echo "package.sh: $1" >&2
    exit 1
}

for tool in dotnet swift; do
    command -v "$tool" >/dev/null 2>&1 || fail "$tool wasn't found."
done

# pgmk is built only for the machine it's built on, so Nuvo is too.
case "$(uname -m)" in
    x86_64 | amd64) arch=x64 ;;
    aarch64 | arm64) arch=arm64 ;;
    *) fail "$(uname -m) isn't supported." ;;
esac
system=$(uname -s)
case "$system" in
    Darwin) rid=osx-$arch ;;
    Linux) rid=linux-$arch ;;
    *) fail "$system isn't supported. On Windows, run package.ps1." ;;
esac

root=$(cd "$(dirname "$0")/.." && pwd)
cd "$root"

# Reverse DNS, and never to change: installed copies are known by it. It also names the install folder on Windows,
# where a plain "Nuvo" would be the folder Nuvo's logs are in.
id=io.github.tonytins.Nuvo
icons=Nuvo.Gui/Assets/icons
staging=artifacts/staging/$rid
app=$staging/app
packages=artifacts/packages/$rid

dotnet tool restore >/dev/null
version=$(dotnet msbuild Nuvo.Gui/Nuvo.Gui.csproj -nologo -restore -t:GitVersion \
        -getProperty:GitSemVerMajor -getProperty:GitSemVerMinor -getProperty:GitSemVerPatch |
    tr -d ' \t\r\n"' |
    sed -n 's/.*GitSemVerMajor:\([0-9]*\),GitSemVerMinor:\([0-9]*\),GitSemVerPatch:\([0-9]*\).*/\1.\2.\3/p')
case "$version" in
    [0-9]*.[0-9]*.[0-9]*) ;;
    *) fail "GitInfo gave no version. Package from a Git clone." ;;
esac
echo "package.sh: packaging Nuvo $version for $rid."

rm -rf "$staging" "$packages"
mkdir -p "$app"

# No -p:Version: GitInfo stamps the same version itself.
dotnet publish Nuvo.Gui/Nuvo.Gui.csproj -c Release -r "$rid" --self-contained true \
    -p:DebugType=None -p:DebugSymbols=false -o "$app"

# Apart from the development builds, and per system, since a Mac and a Linux container can share a checkout.
set -- "$@" --packId "$id" --packVersion "$version" --packTitle Nuvo --packAuthors "Tony Bark" --mainExe Nuvo \
    --runtime "$rid" --channel "$rid" --delta None --outputDir "$packages"
scratch=${PGMK_SCRATCH_PATH:-PageMake/.build/package-$system}

# On Linux, Swift's standard library is linked in, so nobody needs Swift installed; macOS comes with it.
build_pgmk() {
    swift build --package-path PageMake --scratch-path "$scratch" -c release --product pgmk "$@"
    bin=$(swift build --package-path PageMake --scratch-path "$scratch" -c release --product pgmk "$@" --show-bin-path)
    cp "$bin/pgmk" "$app/pgmk"
}

if [ "$system" = Darwin ]; then
    build_pgmk
    dotnet vpk bundle --packId "$id" --bundleId "$id" --packVersion "$version" --packTitle Nuvo --mainExe Nuvo \
        --icon "$icons/nuvo.icns" --packDir "$app" --outputDir "$staging"
    bundle=$staging/Nuvo.app
    mv "$staging/$id.app" "$bundle"
    # In an app, Swift looks for pgmk's fonts in Resources, not beside pgmk.
    cp -R "$bin/PageMake_PageMake.bundle" "$bundle/Contents/Resources/"
    # codesign takes a folder beside the program with a dot in its name, as uitext/english.dir has, for a bundle,
    # and refuses it. The words go in Resources too, with a link where Nuvo reads them.
    mv "$bundle/Contents/MacOS/uitext" "$bundle/Contents/Resources/uitext"
    ln -s ../Resources/uitext "$bundle/Contents/MacOS/uitext"
    # pgmk's floor, from PageMake/Package.swift.
    plutil -insert LSMinimumSystemVersion -string 15.0 "$bundle/Contents/Info.plist"
    # Signed for nobody in particular unless it's given an identity: without any signature, macOS calls a downloaded
    # app damaged, where with this one it can still be allowed in System Settings.
    case " $* " in
        *" --signAppIdentity"*) ;;
        *) set -- "$@" --signAppIdentity - ;;
    esac
    dotnet vpk pack "$@" --packDir "$bundle"
else
    build_pgmk --static-swift-stdlib
    cp -R "$bin/PageMake_PageMake.resources" "$app/"
    dotnet vpk pack "$@" --packDir "$app" --icon "$icons/nuvo.256x256.png" --categories "Development;WebDevelopment"
fi
echo "package.sh: Nuvo $version is in $packages."
