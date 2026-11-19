#!/bin/bash
# Logo end cards for previews and shorts -> Captures/work/endcards
set -e
cd "$(dirname "$0")/../.."
O=Captures/work/endcards; mkdir -p "$O"
L=docs/logo/title_logo_v2.png
card(){ W=$1; H=$2; out=$3; tag="$4"
  magick -size ${W}x${H} radial-gradient:"rgb(255,250,230)-rgb(140,215,185)" \
    \( "$L" -resize $((W*86/100))x \) -gravity center -geometry +0-$((H/14)) -composite "$O/tmp.png"
  python3 tools/store/caption.py "$O/tag.png" $W $H 0.70 $((W*11/100)) "$tag"
  magick "$O/tmp.png" "$O/tag.png" -composite "$O/$out"; }
card 1320 2868 end_ios.png "HOW HIGH|CAN YOU GO?"
card 1320 2868 end_ios_de.png "WIE HOCH|KOMMST DU?"
card 1080 1920 end_916.png "HOW HIGH|CAN YOU GO?"
card 1080 1920 end_916_free.png "FREE ON|iOS & ANDROID"
