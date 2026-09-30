#!/bin/zsh
# A layout sketch for the logo: grey placeholder shapes and handwritten notes,
# no piece of the existing artwork, so it reads as direction, not a redraw.
set -e
cd "$(dirname "$0")"
BLOCK="/System/Library/Fonts/Supplemental/Arial Rounded Bold.ttf"
HAND="/System/Library/Fonts/Supplemental/Bradley Hand Bold.ttf"
PAPER='#F7F4EC'; GREY='#B9B4C4'; DARK='#55506A'; PEN='#D2462E'; BLUE='#2E6FD2'

placeholder() { # text size tilt out : flat grey word, dark outline, no style of its own
  magick -background none -font "$BLOCK" -pointsize $2 -fill $GREY -stroke $DARK -strokewidth 5 label:"$1" -background none -rotate $3 $4
}

placeholder "CRAZY" 110 -8 w_crazy.png
placeholder "PAN" 230 3 w_pan.png
placeholder "D" 230 -6 w_d.png
placeholder "G" 230 6 w_g.png

# pan as the O: an ellipse with a handle, drawn as plain shapes
magick -size 300x330 xc:none -fill $GREY -stroke $DARK -strokewidth 5 \
  -draw "roundrectangle 128,170 172,320 18,18" -draw "ellipse 150,120 135,95 0,360" -fill '#8C879B' -draw "ellipse 150,110 100,62 0,360" w_pan_o.png

# the dog as a simple capsule
magick -size 220x520 xc:none -fill $GREY -stroke $DARK -strokewidth 5 -draw "roundrectangle 60,20 160,500 50,50" \
  -fill white -draw "circle 110,110 110,135" -background none -rotate 32 w_dog.png

magick -size 1900x1150 xc:$PAPER \
  w_crazy.png -geometry +230+110 -composite \
  w_pan.png -geometry +200+270 -composite \
  w_d.png -geometry +190+600 -composite \
  w_pan_o.png -geometry +395+600 -composite \
  w_g.png -geometry +690+610 -composite \
  w_dog.png -geometry +780+220 -composite \
  -fill none -stroke $DARK -strokewidth 8 -draw "stroke-linecap round arc 700,460 1130,940 160,215" -draw "stroke-linecap round arc 790,190 1250,670 295,345" \
  -font "$HAND" -pointsize 34 -stroke none -fill $PEN \
  -annotate +700+150 "1  CRAZY klein + schräg drüber" \
  -annotate +1300+330 "2  Der Hund gehört ins Logo:" -annotate +1345+370 "springt aus der Pfanne raus" \
  -annotate +40+1020 "3  Pfanne = das O in DOG," -annotate +85+1060 "Stiel hängt nach unten" \
  -annotate +1300+690 "4  PAN + DOG groß," -annotate +1345+730 "Buchstaben leicht verdreht," -annotate +1345+770 "als würden sie hüpfen" \
  -fill $BLUE -annotate +1300+900 "5  dicke helle Kontur + harter" -annotate +1345+940 "Schatten um alles (Sticker)," -annotate +1345+980 "damit es auf hellem und" -annotate +1345+1020 "dunklem Grund steht" \
  -stroke $PEN -strokewidth 4 -draw "line 690,140 610,160" -draw "line 1290,330 1160,380" -draw "line 290,990 390,880" -draw "line 1290,690 885,755" \
  -font "$HAND" -pointsize 46 -stroke none -fill $DARK -annotate +40+70 "Logo – Richtungsskizze (nur Aufbau, der Stil bleibt Marlons)" \
  logo_richtung.png

# before/after in pure layout: three equal words vs. hierarchy
magick -size 700x520 xc:$PAPER -font "$BLOCK" -fill $GREY -stroke $DARK -strokewidth 4 -pointsize 110 \
  -annotate +150+170 "CRAZY" -annotate +200+310 "PAN" -annotate +200+450 "DOG" \
  -font "$HAND" -stroke none -fill $PEN -pointsize 34 -annotate +20+45 "jetzt: 3 Wörter gleich groß, gestapelt" jetzt.png
magick -size 700x520 xc:$PAPER \( w_crazy.png -resize 70% \) -geometry +120+80 -composite \( w_pan.png -resize 80% \) -geometry +110+170 -composite \
  \( w_d.png -resize 70% \) -geometry +120+340 -composite \( w_pan_o.png -resize 65% \) -geometry +250+345 -composite \( w_g.png -resize 70% \) -geometry +430+350 -composite \
  \( w_dog.png -resize 60% \) -geometry +480+90 -composite \
  -font "$HAND" -stroke none -fill $PEN -pointsize 34 -annotate +20+45 "Idee: eine Marke mit Hund + Pfanne drin" idee.png
magick jetzt.png idee.png +append -bordercolor '#DDD8CC' -border 3 vergleich.png
echo done
