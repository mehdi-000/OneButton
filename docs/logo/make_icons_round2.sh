#!/bin/zsh
# Second round: BUTT! colour/zoom variants plus new concepts.
source "$(dirname "$0")/lib.sh"

sticker_img() { # in height tilt out  (same sticker treatment for any sprite)
  magick $1 -resize x$2 \( +clone -alpha extract -morphology Dilate Disk:9 -background $CREAM -alpha shape \) +swap -background none -layers merge +repage \
    -background none -rotate $3 \( +clone -background black -shadow 55x10+0+20 \) +swap -background none -layers merge +repage $4
}

butt_scene() { # bgInner bgOuter wordColourOutline out  -> BUTT! scene on any background
  bg "$1" "$2" bb.png
  sticker_dog 560 -8 bd.png
  glow 400 740 150 'rgba(255,224,166,0.9)' bgl.png
  magick -size 1024x1024 xc:none -fill none -stroke $CREAM -strokewidth 12 -draw "ellipse 400,780 190,48 0,360" br.png
  INK=$3 word "BUTT!" 150 -8 bw.png
  stars_layer bs.png 170 230 50 $ORANGE 820 170 44 $CREAM 150 520 26 $LILAC 700 300 30 $VIOLET
  magick bb.png panT.png -geometry +62+585 -composite bgl.png -composite br.png -composite bd.png -gravity center -geometry -120+10 -composite \
    bw.png -gravity northeast -geometry +45+400 -composite bs.png -gravity northwest -geometry +0+0 -composite $4
}

# U1–U3: BUTT! on other backgrounds
butt_scene '#FFD978' '#F0782E' '#8A3B12' U1.png          # warm: kitchen fire
butt_scene '#9EF0D2' '#1D6B67' '#1D4F4C' U2.png          # mint: the kitchen tiles
butt_scene '#8FD3FF' '#274C9E' '#1F2F6B' U3.png          # sky: the climb

# U4 OUCH: the other way to land — head first, the fail flash
bg '#FF9C8A' '#7A1E3A' b.png
sticker_dog 560 172 d.png
glow 470 700 170 'rgba(255,245,220,0.9)' g.png
magick -size 1024x1024 xc:none -stroke $CREAM -strokewidth 12 -draw "stroke-linecap round line 300,640 230,590" -draw "stroke-linecap round line 640,640 720,590" o.png
INK='#7A1E3A' word "OUCH!" 150 7 w.png
stars_layer s.png 160 220 46 $CREAM 860 200 40 $ORANGE 140 520 26 $LILAC
magick b.png panT.png -geometry +62+585 -composite g.png -composite d.png -gravity center -geometry -40+10 -composite o.png -gravity northwest -geometry +0+0 -composite \
  w.png -gravity north -geometry +0+80 -composite s.png -gravity northwest -geometry +0+0 -composite U4.png

# U5 juggle: three dogs at three heights, the escalation of a run
bg '#C79BF0' '#3A1A5C' b.png
sticker_dog 480 -35 j1.png; sticker_dog 400 28 j2.png; sticker_dog 340 150 j3.png
stars_layer s.png 110 120 40 $CREAM 930 470 34 $ORANGE 470 70 28 $LILAC 110 640 30 $GOLD
word "x3" 150 8 w.png
magick b.png panT.png -geometry +62+720 -composite j1.png -gravity northwest -geometry +330+250 -composite \
  j2.png -geometry +620+60 -composite j3.png -geometry +70+180 -composite s.png -geometry +0+0 -composite w.png -gravity northeast -geometry +40+620 -composite U5.png

# U6 space + tutorial: beam lifts the dog out of the pan, stars and embers
bg '#4B2475' '#12081F' b.png
magick ufo.png -resize 560x u.png
magick -size 1024x1024 xc:none -fill 'rgba(170,255,200,0.32)' -draw "polygon 440,300 584,300 790,1024 234,1024" -blur 0x14 beam.png
sticker_dog 470 16 d.png
embers 450 760 580 980 26 e.png
stars_layer s.png 140 520 44 $CREAM 880 560 40 $ORANGE 150 170 30 $LILAC 880 140 34 $GOLD
magick b.png panT.png -geometry +62+760 -composite beam.png -composite e.png -composite u.png -gravity north -geometry +0+70 -composite \
  d.png -gravity center -geometry +10+120 -composite s.png -gravity northwest -geometry +0+0 -composite U6.png

for f in U1 U2 U3 U4 U5 U6; do mask $f.png p$f.png; done
magick pU1.png pU2.png pU3.png pU4.png pU5.png pU6.png -background '#222' -resize 300x300 -gravity center -extent 320x320 +append big2.png
magick pU1.png pU2.png pU3.png pU4.png pU5.png pU6.png -background '#222' -resize 110x110 -gravity center -extent 320x140 +append small2.png
magick big2.png small2.png -append sheet2.png
echo done
