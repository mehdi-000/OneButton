#!/bin/zsh
# Title logo, second pass: the sticker version, made to look hand-made —
# wobbly contour instead of a perfect offset, a pan "O" outlined like the
# letters, tapered hand-drawn swoosh lines, one consistent shadow.
set -e
cd "$(dirname "$0")"
CREAM='#FFF3DC'; EDGE='#2B1242'; LINE='#FFC83C'

W=1300; H=1150

# wobble map: low-frequency noise, so contours bend like a marker line
magick -size ${W}x${H} xc:gray50 -seed 7 +noise Random -blur 0x9 -auto-level wob.png

wobble() { # in amount out
  magick $1 wob.png -compose displace -set option:compose:args $2x$2 -composite $3
}

# the pan as the O: the game's pan, with a purple marker edge like the letters
magick pan.png -resize 330x -background none -rotate -10 \
  \( +clone -alpha extract -morphology Dilate Disk:5 -background '#5B2A86' -alpha shape \) +swap -background none -layers merge +repage pan_o2.png

# the dog, slightly bigger and turned into the jump
magick dog.png -resize x500 -background none -rotate 36 dog_l2.png

# tapered swoosh: thick middle, thin ends, built from stacked arcs
swoosh() { # x0 y0 x1 y1 a0 a1 out
  local mid=$(( ($5 + $6) / 2 )) q=$(( ($6 - $5) / 4 ))
  magick -size ${W}x${H} xc:none -fill none -stroke $LINE \
    -strokewidth 8  -draw "stroke-linecap round arc $1,$2 $3,$4 $5,$6" \
    -strokewidth 14 -draw "stroke-linecap round arc $1,$2 $3,$4 $(( $5 + q / 2 )),$(( $6 - q / 2 ))" \
    -strokewidth 20 -draw "stroke-linecap round arc $1,$2 $3,$4 $(( mid - q )),$(( mid + q ))" $7
}
swoosh 690 420 1120 900 158 218 sw1.png
swoosh 780 150 1240 640 293 349 sw2.png
magick sw1.png sw2.png -compose over -composite sw.png

magick -size ${W}x${H} xc:none \
  \( crazy.png -resize 78% -background none -rotate -8 \) -geometry +120+20 -composite \
  \( pan_w.png -resize 155% -background none -rotate 4 \) -geometry +150+250 -composite \
  \( L_D_b.png -resize 115% -background none -rotate -7 \) -geometry +120+650 -composite \
  pan_o2.png -geometry +350+695 -composite \
  \( L_G_b.png -resize 115% -background none -rotate 7 \) -geometry +660+660 -composite \
  sw.png -composite \
  dog_l2.png -geometry +780+235 -composite wm2.png

# sticker contour (cream) and a thin dark edge outside it, both wobbled
magick wm2.png -alpha extract -morphology Dilate Disk:17 cream_mask0.png
wobble cream_mask0.png 7 cream_mask.png
magick cream_mask.png -morphology Dilate Disk:5 edge_mask0.png
wobble edge_mask0.png 3 edge_mask.png
magick -size ${W}x${H} xc:$EDGE edge_mask.png -alpha off -compose copy_opacity -composite edge.png
magick -size ${W}x${H} xc:$CREAM cream_mask.png -alpha off -compose copy_opacity -composite cream.png

# a little paper grain on the cream, so it is not a flat vector fill
magick -size ${W}x${H} xc:gray50 -seed 3 +noise Gaussian -colorspace gray -blur 0x0.6 grain.png
magick cream.png \( grain.png -alpha set -channel A -evaluate set 7% +channel \) -compose soft_light -composite cream.png -compose copy_opacity -composite cream_g.png 2>/dev/null || cp cream.png cream_g.png

magick edge.png cream_g.png -compose over -composite wm2.png -compose over -composite stack.png
magick stack.png \( +clone -background $EDGE -shadow 100x0+14+16 -channel A -evaluate multiply 0.45 +channel \) +swap -background none -layers merge +repage -trim +repage logo_v2.png
magick identify -format "logo_v2 %wx%h\n" logo_v2.png
