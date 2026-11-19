#!/bin/bash
# Store screenshots from the PNG takes -> Captures/store/screenshots_{ios,play}/{en,de}
# Frame numbers are picked by eye from a contact sheet of each take; re-pick after a re-take.
set -e
cd "$(dirname "$0")/../.."
shots(){ take=$1 W=$2 H=$3 dir=$4; shift 4
  mkdir -p "$dir/en" "$dir/de"
  while [ $# -gt 0 ]; do f=$1 name=$2 en=$3 de=$4; shift 4
    python3 tools/store/shot.py "Captures/raw/$take/${take}_$f.png" "$dir/en/$name.png" $W $H "$en" &
    python3 tools/store/shot.py "Captures/raw/$take/${take}_$f.png" "$dir/de/$name.png" $W $H "$de" &
  done; wait; }
shots ios_png 1320 2868 Captures/store/screenshots_ios \
  0045 1_spin "HOLD TO|SPIN!" "HALTEN ZUM|DREHEN!" \
  0051 2_land "LAND ON|YOUR BUTT!" "LANDE AUF|DEM PO!" \
  0186 3_crowd "THE CROWD|GOES WILD!" "DIE MENGE|RASTET AUS!" \
  0203 4_dogs "MORE|DOGS!" "MEHR|HUNDE!" \
  0339 5_space "REACH|SPACE!" "AB INS|ALL!"
shots play_png 1080 1920 Captures/store/screenshots_play \
  0044 1_spin "HOLD TO|SPIN!" "HALTEN ZUM|DREHEN!" \
  0051 2_land "LAND ON|YOUR BUTT!" "LANDE AUF|DEM PO!" \
  0186 3_crowd "THE CROWD|GOES WILD!" "DIE MENGE|RASTET AUS!" \
  0203 4_dogs "MORE|DOGS!" "MEHR|HUNDE!" \
  0436 5_space "REACH|SPACE!" "AB INS|ALL!"
