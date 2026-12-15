#!/bin/sh
# Draws Nuvo's icon from nuvo.svg: an ICO for Windows and the window, an ICNS for macOS, and a PNG for Linux. Run
# it after changing the SVG and commit what it makes; building Nuvo doesn't need these tools. Needs rsvg-convert
# (librsvg), ImageMagick, and, for the ICNS, a Mac's iconutil.
set -eu
cd "$(dirname "$0")"
for tool in rsvg-convert magick iconutil; do
    command -v "$tool" >/dev/null 2>&1 || { echo "render.sh: $tool wasn't found." >&2; exit 1; }
done

draw() {
    rsvg-convert -w "$1" -h "$1" nuvo.svg -o "$2"
}

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
for size in 16 24 32 48 64 256; do
    draw "$size" "$work/$size.png"
done
magick "$work/16.png" "$work/24.png" "$work/32.png" "$work/48.png" "$work/64.png" "$work/256.png" nuvo.ico
cp "$work/256.png" nuvo.256x256.png

mkdir "$work/nuvo.iconset"
for size in 16 32 128 256 512; do
    draw "$size" "$work/nuvo.iconset/icon_${size}x${size}.png"
    draw "$((size * 2))" "$work/nuvo.iconset/icon_${size}x${size}@2x.png"
done
iconutil -c icns "$work/nuvo.iconset" -o nuvo.icns
