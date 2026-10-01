#!/bin/zsh
# Round 3: logo with L5's stars + sticker contour and better motion marks;
# icon 1's layout and stars with HIGHER!-style pop instead of the arcs.
set -e
cd "$(dirname "$0")"
source lib.sh >/dev/null 2>&1
zmodload zsh/mathfunc
CREAM='#FFF3DC'; EDGE='#2B1242'

# ── shared motion marks ──────────────────────────────────────────────
pop() { # w h cx cy r0 r1 a0 a1 n width colour out : radiating lines over an angle range (the HIGHER! burst)
  local cmd=() i a x0 y0 x1 y1 len
  for i in $(seq 0 $(( $9 - 1 ))); do
    a=$(( $7 + ($8 - $7) * i / ($9 - 1.0) ))
    len=$(( i % 2 == 0 ? $6 : $5 + ($6 - $5) * 0.6 ))
    x0=$(printf "%.0f" $(( $3 + $5 * cos(a * 3.14159 / 180) ))); y0=$(printf "%.0f" $(( $4 + $5 * sin(a * 3.14159 / 180) )))
    x1=$(printf "%.0f" $(( $3 + len * cos(a * 3.14159 / 180) ))); y1=$(printf "%.0f" $(( $4 + len * sin(a * 3.14159 / 180) )))
    cmd+=(-draw "stroke-linecap round line $x0,$y0 $x1,$y1")
  done
  if [ "${11}" = "$GOLD" ]; then
    magick -size ${1}x${2} xc:none -stroke $EDGE -strokewidth $(( ${10} + 9 )) "${cmd[@]}" -stroke ${11} -strokewidth ${10} "${cmd[@]}" ${12}
  else
    magick -size ${1}x${2} xc:none -stroke ${11} -strokewidth ${10} "${cmd[@]}" ${12}
  fi
}

trail() { # w h x0 y0 cx cy x1 y1 n out : dotted flight path (quadratic curve), dots grow toward the dog
  local cmd=() i t x y r
  for i in $(seq 0 $(( $9 - 1 ))); do
    t=$(( i / ($9 - 1.0) ))
    x=$(printf "%.0f" $(( (1-t)*(1-t)*$3 + 2*(1-t)*t*$5 + t*t*$7 )))
    y=$(printf "%.0f" $(( (1-t)*(1-t)*$4 + 2*(1-t)*t*$6 + t*t*$8 )))
    r=$(printf "%.0f" $(( 9 + 14 * t )))
    cmd+=(-draw "circle $x,$y $((x+r)),$y")
  done
  magick -size ${1}x${2} xc:none -fill $GOLD -stroke $EDGE -strokewidth 4 "${cmd[@]}" ${10}
}

speed() { # w h out : three parallel speed streaks behind a dog moving up-right
  local L=(-draw "stroke-linecap round line 700,700 860,540" -draw "stroke-linecap round line 640,650 770,520" -draw "stroke-linecap round line 790,760 900,650")
  magick -size ${1}x${2} xc:none -fill none -stroke $EDGE -strokewidth 27 "${L[@]}" -stroke $GOLD -strokewidth 18 "${L[@]}" $3
}

# ── LOGO ────────────────────────────────────────────────────────────
W=1500; H=1150
magick -size ${W}x${H} xc:gray50 -seed 7 +noise Random -blur 0x9 -auto-level wobL.png
wob() { magick $1 wobL.png -compose displace -set option:compose:args $2x$2 -composite $3; }

base() { # out : letters, pan O and dog in L1's placement
  magick -size ${W}x${H} xc:none \
    \( crazy.png -resize 78% -background none -rotate -8 \) -geometry +120+20 -composite \
    \( pan_w.png -resize 155% -background none -rotate 4 \) -geometry +150+250 -composite \
    \( L_D_b.png -resize 115% -background none -rotate -7 \) -geometry +120+650 -composite \
    pan_o2.png -geometry +350+695 -composite \
    \( L_G_b.png -resize 115% -background none -rotate 7 \) -geometry +660+660 -composite $1
}
dogon() { magick $1 dog_l2.png -geometry +780+235 -composite $2; }

sticker() { # in out : wobbly cream contour + dark edge, no trim
  magick $1 -alpha extract -morphology Dilate Disk:17 cm0.png; wob cm0.png 7 cm.png
  magick cm.png -morphology Dilate Disk:5 em0.png; wob em0.png 3 em.png
  magick -size ${W}x${H} xc:$EDGE em.png -alpha off -compose copy_opacity -composite e.png
  magick -size ${W}x${H} xc:$CREAM cm.png -alpha off -compose copy_opacity -composite c.png
  magick e.png c.png -compose over -composite $1 -compose over -composite $2
}

l5stars() { # out : the star placement Mehdi liked (from L5), in canvas coordinates
  magick -size ${W}x${H} xc:none -stroke $EDGE -strokewidth 6 \
    -fill $GOLD -draw "$(star 1070 120 58)" -fill $CREAM -draw "$(star 1110 520 40)" \
    -fill $LILAC -draw "$(star 180 520 34)" -fill $ORANGE -draw "$(star 1020 860 44)" $1
}

shadowtrim() { magick $1 \( +clone -background $EDGE -shadow 100x0+14+16 -channel A -evaluate multiply 0.45 +channel \) +swap -background none -layers merge +repage -trim +repage $2; }

base b.png
l5stars stars.png

# L7 — pop: HIGHER!-style burst lines around the dog's head
dogon b.png bd.png
sticker bd.png sbd.png
pop $W $H 985 479 310 400 -118 14 7 16 $GOLD popl.png
magick sbd.png popl.png -compose over -composite stars.png -compose over -composite s7.png; shadowtrim s7.png L7.png

# L8 — flight path: a dotted arc from the pan up to the dog, plus a smaller pop
trail $W $H 600 700 760 330 880 640 8 tr.png
pop $W $H 985 479 300 370 -130 -10 5 14 $GOLD popm.png
magick sbd.png tr.png -compose over -composite popm.png -compose over -composite stars.png -compose over -composite s8.png; shadowtrim s8.png L8.png

# L9 — speed streaks behind the dog and a short pop in front
speed $W $H sp.png
pop $W $H 985 479 300 380 -110 -30 4 14 $GOLD popf.png
magick sbd.png sp.png -compose over -composite popf.png -compose over -composite stars.png -compose over -composite s9.png; shadowtrim s9.png L9.png

# L10 — the badge again, now around L7
magick -size 1300x1300 radial-gradient:'#8E5FC4'-'#2B1242' \( -size 1300x1300 xc:black -fill white -draw "circle 650,650 650,40" \) -alpha off -compose copy_opacity -composite badge_fill.png
magick badge_fill.png -fill none -stroke $CREAM -strokewidth 26 -draw "circle 650,650 650,53" \
  \( L7.png -resize 900x \) -gravity center -geometry +0+10 -composite \
  \( +clone -background $EDGE -shadow 100x0+14+16 -channel A -evaluate multiply 0.45 +channel \) +swap -background none -layers merge +repage L10.png

# ── ICON: icon 1's layout and stars, the arcs swapped for pop ─────────
iconbase() { # out
  magick dog.png -resize x600 \( +clone -alpha extract -morphology Dilate Disk:10 -background $CREAM -alpha shape \) +swap -background none -layers merge +repage -background none -rotate -30 dS.png
  magick dS.png \( +clone -background black -shadow 60x10+0+22 \) +swap -background none -layers merge +repage dI.png
  magick bgA2.png panA2.png -geometry +62+585 -composite $1
}
istars() { # out : icon 1's star placement
  magick -size 1024x1024 xc:none -fill $GOLD -draw "$(star 830 200 55)" -fill $CREAM -draw "$(star 175 290 38)" \
    -fill $CREAM -draw "$(star 880 520 26)" -fill $GOLD -draw "$(star 150 560 22)" $1
}
iconbase ib.png; istars ist.png

# I12 — pop all around the dog
pop 1024 1024 512 392 300 380 0 330 12 14 $CREAM ip12.png
magick ib.png ip12.png -composite dI.png -gravity center -geometry +0-120 -composite ist.png -gravity northwest -geometry +0+0 -composite I12.png

# I13 — launch: pop on the pan where it bounced + ember trail up to the dog
pop 1024 1024 512 700 140 240 190 350 7 14 $CREAM ip13.png
embers 440 560 600 720 26 ie13.png
magick ib.png ip13.png -composite ie13.png -composite dI.png -gravity center -geometry +0-150 -composite ist.png -gravity northwest -geometry +0+0 -composite I13.png

# I14 — HIGHER! word with the pop, icon 1 stars
pop 1024 1024 512 392 300 380 190 350 7 14 $CREAM ip14.png
word "HIGHER!" 130 -6 w14.png
magick ib.png ip14.png -composite dI.png -gravity center -geometry +0-80 -composite w14.png -gravity south -geometry +0+190 -composite ist.png -gravity northwest -geometry +0+0 -composite I14.png

for f in L7 L8 L9 L10 I12 I13 I14; do magick identify -format "$f %wx%h\n" $f.png; done
