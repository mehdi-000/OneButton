#!/bin/zsh
# Icon 12 with the dog leaning the other way: butt left, head right, gentler tilt.
set -e
cd "$(dirname "$0")"
source lib.sh >/dev/null 2>&1
zmodload zsh/mathfunc
source <(sed -n '/^pop()/,/^}/p' round3.sh)
CREAM='#FFF3DC'; EDGE='#2B1242'
istars() { magick -size 1024x1024 xc:none -fill $GOLD -draw "$(star 830 200 55)" -fill $CREAM -draw "$(star 175 290 38)" \
    -fill $CREAM -draw "$(star 880 520 26)" -fill $GOLD -draw "$(star 150 560 22)" $1; }
istars ist.png
magick bgA2.png panA2.png -geometry +62+585 -composite ib.png
for t in 10 15 20; do
  magick dog.png -resize x600 \( +clone -alpha extract -morphology Dilate Disk:10 -background $CREAM -alpha shape \) +swap -background none -layers merge +repage -background none -rotate $t dS.png
  magick dS.png \( +clone -background black -shadow 60x10+0+22 \) +swap -background none -layers merge +repage dI.png
  pop 1024 1024 512 392 300 380 0 330 12 14 $CREAM ip.png
  magick ib.png ip.png -composite dI.png -gravity center -geometry +0-120 -composite ist.png -gravity northwest -geometry +0+0 -composite I12_t$t.png
done
