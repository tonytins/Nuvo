#!/bin/sh
# Draws Nuvo's icon at the sizes packages and the window use, from nuvo.svg. Run it after changing the SVG and
# commit what it makes; building Nuvo doesn't need these tools. Needs rsvg-convert (librsvg) and ImageMagick.
set -eu
cd "$(dirname "$0")"
for tool in rsvg-convert magick; do
    command -v "$tool" >/dev/null 2>&1 || { echo "render.sh: $tool wasn't found." >&2; exit 1; }
done
for size in 16 24 32 48 64 128 256 512; do
    rsvg-convert -w "$size" -h "$size" nuvo.svg -o "nuvo.${size}x${size}.png"
done
magick nuvo.16x16.png nuvo.24x24.png nuvo.32x32.png nuvo.48x48.png nuvo.64x64.png nuvo.256x256.png nuvo.ico
