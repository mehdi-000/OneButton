#!/bin/zsh
# Icon variants in the style of the title tutorial (TitleButtShow):
# spin stars, BUTT! pop, HIGHER! with burst lines, ember trail, landing flash.
set -e
zmodload zsh/mathfunc
cd "$(dirname "$0")"
FONT="/System/Library/Fonts/Supplemental/Arial Rounded Bold.ttf"
CREAM='#FFF7E6'; INK='#664D9E'; INKDARK='#2B1242'
VIOLET='#8C66CC'; ORANGE='#FFB347'; LILAC='#D9C7F2'; GOLD='#FFC83C'

star() { # cx cy r -> 4-point star polygon (the tutorial's spin star)
  local x=$1 y=$2 r=$3 i=$(( $3 * 28 / 100 ))
  echo "polygon $x,$((y-r)) $((x+i)),$((y-i)) $((x+r)),$y $((x+i)),$((y+i)) $x,$((y+r)) $((x-i)),$((y+i)) $((x-r)),$y $((x-i)),$((y-i))"
}

word() { # text size tilt out  -> cream word, purple outline, hard shadow
  magick -background none -font "$FONT" -pointsize $2 -fill $CREAM -stroke $INK -strokewidth $(( $2 / 9 )) label:"$1" \
    -font "$FONT" -pointsize $2 -fill $CREAM -stroke none label:"$1" -gravity center -compose over -composite \
    \( +clone -background $INKDARK -shadow 100x0+6+9 -channel A -evaluate multiply 0.6 +channel \) +swap -background none -layers merge +repage \
    -background none -rotate $3 $4
}

sticker_dog() { # height tilt out
  magick dog.png -resize x$1 \( +clone -alpha extract -morphology Dilate Disk:9 -background $CREAM -alpha shape \) +swap -background none -layers merge +repage \
    -background none -rotate $2 \( +clone -background black -shadow 55x10+0+20 \) +swap -background none -layers merge +repage $3
}

bg() { magick -size 1024x1024 radial-gradient:"$1"-"$2" $3; }

glow() { # cx cy r color out
  magick -size 1024x1024 xc:none -fill "$4" -draw "circle $1,$2 $(($1+$3)),$2" -blur 0x$(( $3 / 2 )) $5
}

embers() { # x0 y0 x1 y1 count out : falling squares like the game's spark trail
  local cmd=() i x y s c
  for i in $(seq 1 $5); do
    x=$(( $1 + RANDOM % ($3 - $1 + 1) )); y=$(( $2 + RANDOM % ($4 - $2 + 1) )); s=$(( 8 + RANDOM % 14 ))
    case $(( RANDOM % 3 )) in 0) c=$ORANGE;; 1) c=$GOLD;; 2) c=$CREAM;; esac
    cmd+=(-fill $c -draw "rectangle $x,$y $((x+s)),$((y+s))")
  done
  magick -size 1024x1024 xc:none "${cmd[@]}" $6
}

burst() { # cx cy r0 r1 n out : radiating lines (HIGHER! burst)
  local cmd=() i a x0 y0 x1 y1
  for i in $(seq 0 $(( $5 - 1 ))); do
    a=$(( i * 360 / $5 + 8 ))
    x0=$(printf "%.0f" $(( $1 + $3 * cos(a * 3.14159 / 180) ))); y0=$(printf "%.0f" $(( $2 + $3 * sin(a * 3.14159 / 180) )))
    x1=$(printf "%.0f" $(( $1 + $4 * cos(a * 3.14159 / 180) ))); y1=$(printf "%.0f" $(( $2 + $4 * sin(a * 3.14159 / 180) )))
    cmd+=(-draw "stroke-linecap round line $x0,$y0 $x1,$y1")
  done
  magick -size 1024x1024 xc:none -stroke $CREAM -strokewidth 14 "${cmd[@]}" $6
}

stars_layer() { # out, then triples cx cy r color
  local out=$1; shift
  local cmd=()
  while [ $# -ge 4 ]; do cmd+=(-fill $4 -stroke $INKDARK -strokewidth 5 -draw "$(star $1 $2 $3)"); shift 4; done
  magick -size 1024x1024 xc:none "${cmd[@]}" $out
}

mask() { magick $1 \( -size 1024x1024 xc:black -fill white -draw "roundrectangle 0,0 1023,1023 225,225" \) -alpha off -compose copy_opacity -composite $2; }

magick pan.png -resize 900x panT.png

# ── T1 BUTT! : landing butt-first, flash on the pan, the word pops ──
bg '#C79BF0' '#3A1A5C' b1.png
sticker_dog 560 -8 d1.png
glow 400 740 150 'rgba(255,224,166,0.9)' g1.png
magick -size 1024x1024 xc:none -fill none -stroke $CREAM -strokewidth 12 -draw "ellipse 400,780 190,48 0,360" -blur 0x1 ring1.png
word "BUTT!" 150 -8 w1.png
stars_layer s1.png 170 230 50 $ORANGE 820 170 44 $CREAM 150 520 26 $LILAC 700 300 30 $VIOLET
magick b1.png panT.png -geometry +62+585 -composite g1.png -composite ring1.png -composite d1.png -gravity center -geometry -120+10 -composite \
  w1.png -gravity northeast -geometry +45+400 -composite s1.png -gravity northwest -geometry +0+0 -composite T1.png

# ── T2 SPIN : stars orbit the flipping dog, counter ticks x3 ──
bg '#B98AE8' '#2E1349' b2.png
sticker_dog 560 -32 d2.png
glow 512 420 230 'rgba(255,224,166,0.55)' g2.png
magick -size 1024x1024 xc:none -fill none -stroke 'rgba(255,247,230,0.35)' -strokewidth 6 -draw "ellipse 512,430 330,150 0,360" orbit2.png
stars_layer s2.png 190 430 58 $CREAM 820 360 52 $ORANGE 560 590 44 $LILAC 300 250 34 $VIOLET 760 530 30 $CREAM
word "x3" 170 8 w2.png
magick b2.png panT.png -geometry +62+640 -composite g2.png -composite orbit2.png -composite d2.png -gravity center -geometry +0-90 -composite \
  s2.png -gravity northwest -geometry +0+0 -composite w2.png -gravity northeast -geometry +50+40 -composite T2.png

# ── T3 HIGHER! : shooting up with the ember trail and burst lines ──
bg '#C79BF0' '#3A1A5C' b3.png
sticker_dog 500 12 d3.png
embers 440 560 600 900 38 e3.png
burst 520 330 250 330 12 l3.png
word "HIGHER!" 150 -6 w3.png
magick b3.png panT.png -geometry +62+700 -composite e3.png -composite l3.png -composite d3.png -gravity center -geometry +10-150 -composite \
  w3.png -gravity south -geometry +0+170 -composite T3.png

# ── T4 no text : glow halo, orbit stars, embers — the tutorial's mood only ──
bg '#4B2475' '#12081F' b4.png
glow 512 470 260 'rgba(255,224,166,0.75)' g4.png
sticker_dog 600 -24 d4.png
embers 430 690 610 1000 34 e4.png
stars_layer s4.png 200 380 62 $CREAM 830 300 54 $ORANGE 800 650 40 $LILAC 230 680 34 $VIOLET 520 150 28 $GOLD
magick b4.png g4.png -composite e4.png -composite d4.png -gravity center -geometry +0-40 -composite s4.png -gravity northwest -geometry +0+0 -composite T4.png

for f in T1 T2 T3 T4; do mask $f.png p$f.png; done
magick pT1.png pT2.png pT3.png pT4.png -background '#222' -resize 400x400 -gravity center -extent 430x430 +append big.png
magick pT1.png pT2.png pT3.png pT4.png -background '#222' -resize 120x120 -gravity center -extent 430x150 +append small_row.png
magick big.png small_row.png -append tut_sheet.png
echo done
