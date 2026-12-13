#!/bin/sh
# Builds pgmk, the Design view's renderer, and puts it beside Nuvo in the folder dotnet published, with the bundle of
# fonts it draws with. PupNet runs this after publishing (DotnetPostPublish), with BUILD_APP_BIN set to that folder
# and BUILD_ARCH to the architecture being packaged.
#
# pgmk is built for this machine's architecture only, with Swift's standard library linked in on Linux, so the
# package doesn't need a Swift runtime. Set PGMK_SCRATCH_PATH to build somewhere other than PageMake/.build.
set -eu

if [ -z "${BUILD_APP_BIN:-}" ] || [ ! -d "$BUILD_APP_BIN" ]; then
    echo "pgmk-publish.sh: BUILD_APP_BIN isn't a folder. PupNet sets it to the published app." >&2
    exit 1
fi
command -v swift >/dev/null 2>&1 || { echo "pgmk-publish.sh: swift wasn't found." >&2; exit 1; }

case "$(uname -m)" in
    x86_64 | amd64) host=x64 ;;
    aarch64 | arm64) host=arm64 ;;
    *) host=$(uname -m) ;;
esac
if [ -n "${BUILD_ARCH:-}" ] && [ "$BUILD_ARCH" != "$host" ]; then
    echo "pgmk-publish.sh: pgmk can't be built for $BUILD_ARCH on this $host machine. Package on a $BUILD_ARCH machine." >&2
    exit 1
fi

pagemake=$(cd "$(dirname "$0")/../PageMake" && pwd)
system=$(uname -s)
case "$system" in
    Linux) static=--static-swift-stdlib bundle=PageMake_PageMake.resources ;;
    Darwin) static= bundle=PageMake_PageMake.bundle ;;
    *) echo "pgmk-publish.sh: packaging on $system isn't supported." >&2; exit 1 ;;
esac
# Kept apart from the development builds, which Nuvo also finds, and per system, since a checkout can be shared
# between a Mac and a Linux container.
scratch=${PGMK_SCRATCH_PATH:-$pagemake/.build/package-$system}

set -- --package-path "$pagemake" --scratch-path "$scratch" -c release --product pgmk $static
swift build "$@"
bin=$(swift build "$@" --show-bin-path)

cp "$bin/pgmk" "$BUILD_APP_BIN/pgmk"
rm -rf "${BUILD_APP_BIN:?}/$bundle"
cp -R "$bin/$bundle" "$BUILD_APP_BIN/$bundle"
echo "pgmk-publish.sh: pgmk is in $BUILD_APP_BIN."
