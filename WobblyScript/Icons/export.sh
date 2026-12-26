#!/bin/sh
# Makes the PNGs the mod embeds from the drawings next to them (needs Inkscape).
cd "$(dirname "$0")" || exit 1
for f in *.svg; do inkscape "$f" -w 128 -h 128 -o "${f%.svg}.png" </dev/null || exit 1; done
