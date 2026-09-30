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
