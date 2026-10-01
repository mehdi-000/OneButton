#!/bin/zsh
# Logo variants for the review page. Pieces come from logo2.sh (run it first).
set -e
cd "$(dirname "$0")"
source lib.sh >/dev/null 2>&1 || true
CREAM='#FFF3DC'; EDGE='#2B1242'
W=1500; H=1150

magick -size ${W}x${H} xc:gray50 -seed 7 +noise Random -blur 0x9 -auto-level wobL.png
wob() { magick $1 wobL.png -compose displace -set option:compose:args $2x$2 -composite $3; }

finish() { # in out [cream|none]
  if [ "$3" = "none" ]; then
    magick $1 -alpha extract -morphology Dilate Disk:9 em0.png; wob em0.png 4 em.png
    magick -size ${W}x${H} xc:$EDGE em.png -alpha off -compose copy_opacity -composite e.png
    magick e.png $1 -compose over -composite st.png
  else
    magick $1 -alpha extract -morphology Dilate Disk:17 cm0.png; wob cm0.png 7 cm.png
    magick cm.png -morphology Dilate Disk:5 em0.png; wob em0.png 3 em.png
    magick -size ${W}x${H} xc:$EDGE em.png -alpha off -compose copy_opacity -composite e.png
    magick -size ${W}x${H} xc:$CREAM cm.png -alpha off -compose copy_opacity -composite c.png
    magick e.png c.png -compose over -composite $1 -compose over -composite st.png
  fi
  magick st.png \( +clone -background $EDGE -shadow 100x0+14+16 -channel A -evaluate multiply 0.45 +channel \) +swap -background none -layers merge +repage -trim +repage $2
}

crazy="( crazy.png -resize 78% -background none -rotate -8 )"
P() { echo "( pan_w.png -resize ${1}% -background none -rotate $2 )"; }

# L1 — the current one (logo_v2.png), copied for the page
cp logo_v2.png L1.png

# L2 — tighter: no swooshes, the dog lies on top of PAN as if it just landed there
magick dog.png -resize x470 -background none -rotate 82 dog_lay.png
magick -size ${W}x${H} xc:none \
  \( crazy.png -resize 70% -background none -rotate -8 \) -geometry +150+0 -composite \
  \( pan_w.png -resize 155% -background none -rotate 3 \) -geometry +150+330 -composite \
  dog_lay.png -geometry +260+195 -composite \
  \( L_D_b.png -resize 115% -background none -rotate -6 \) -geometry +120+700 -composite \
  pan_o2.png -geometry +350+745 -composite \
  \( L_G_b.png -resize 115% -background none -rotate 6 \) -geometry +660+710 -composite l2.png
finish l2.png L2.png

# L3 — wide: CRAZY over one line PAN DOG, for store banners and the itch header
magick -size ${W}x${H} xc:none \
  \( crazy.png -resize 70% -background none -rotate -6 \) -geometry +330+40 -composite \
  \( pan_w.png -resize 130% -background none -rotate -4 \) -geometry +60+330 -composite \
  \( L_D_b.png -resize 100% -background none -rotate -6 \) -geometry +660+330 -composite \
  \( pan_o2.png -resize 88% \) -geometry +855+370 -composite \
  \( L_G_b.png -resize 100% -background none -rotate 7 \) -geometry +1120+340 -composite \
  \( dog.png -resize x330 -background none -rotate 30 \) -geometry +1220+20 -composite l3.png
finish l3.png L3.png

# L4 — punchier colours: DOG in gold, CRAZY in orange
magick L_D_b.png -modulate 115,120,112 Dgold.png
magick L_G_b.png -modulate 115,120,112 Ggold.png
magick crazy.png -modulate 125,115,160 crazy_or.png
magick -size ${W}x${H} xc:none \
  \( crazy_or.png -resize 78% -background none -rotate -8 \) -geometry +120+20 -composite \
  \( pan_w.png -resize 155% -background none -rotate 4 \) -geometry +150+250 -composite \
  \( Dgold.png -resize 115% -background none -rotate -7 \) -geometry +120+650 -composite \
  pan_o2.png -geometry +350+695 -composite \
  \( Ggold.png -resize 115% -background none -rotate 7 \) -geometry +660+660 -composite \
  sw.png -composite dog_l2.png -geometry +780+235 -composite l4.png
finish l4.png L4.png

# L5 — without the cream sticker edge: just a dark marker outline, plus spin stars
stars_layer stL.png 1100 120 60 $GOLD 1180 520 40 $CREAM 80 560 34 $LILAC 1000 880 46 $ORANGE 2>/dev/null || true
magick -size ${W}x${H} xc:none \
  \( crazy.png -resize 78% -background none -rotate -8 \) -geometry +120+20 -composite \
  \( pan_w.png -resize 155% -background none -rotate 4 \) -geometry +150+250 -composite \
  \( L_D_b.png -resize 115% -background none -rotate -7 \) -geometry +120+650 -composite \
  pan_o2.png -geometry +350+695 -composite \
  \( L_G_b.png -resize 115% -background none -rotate 7 \) -geometry +660+660 -composite \
  sw.png -composite dog_l2.png -geometry +780+235 -composite l5a.png
finish l5a.png l5b.png none
magick -size ${W}x${H} xc:none \( l5b.png \) -geometry +0+0 -composite \
  \( -size 1024x1024 xc:none -fill $GOLD -stroke $EDGE -strokewidth 6 -draw "$(star 950 120 58)" -fill $CREAM -draw "$(star 990 520 40)" -fill $LILAC -draw "$(star 60 520 34)" -fill $ORANGE -draw "$(star 900 860 44)" \) -geometry +120+0 -composite -trim +repage L5.png

# L6 — badge: the mark on a round purple sticker with stars, for social and merch
magick -size 1300x1300 xc:none -fill '#3A1A5C' -stroke $CREAM -strokewidth 26 -draw "circle 650,650 650,40" \
  \( -size 1300x1300 radial-gradient:'#8E5FC4'-'#2B1242' -alpha set -channel A -evaluate set 100% +channel \) \
  \( -size 1300x1300 xc:black -fill white -draw "circle 650,650 650,56" \) -alpha off -compose copy_opacity -composite badge_bg_in.png 2>/dev/null || true
magick -size 1300x1300 radial-gradient:'#8E5FC4'-'#2B1242' \( -size 1300x1300 xc:black -fill white -draw "circle 650,650 650,40" \) -alpha off -compose copy_opacity -composite badge_fill.png
magick badge_fill.png -fill none -stroke $CREAM -strokewidth 26 -draw "circle 650,650 650,53" \
  \( L1.png -resize 860x \) -gravity center -geometry +0+10 -composite \
  -gravity northwest -fill $GOLD -stroke $EDGE -strokewidth 6 -draw "$(star 215 300 52)" -fill $CREAM -draw "$(star 1100 400 40)" -fill $LILAC -draw "$(star 1060 1010 34)" -fill $ORANGE -draw "$(star 260 1000 30)" \
  \( +clone -background $EDGE -shadow 100x0+14+16 -channel A -evaluate multiply 0.45 +channel \) +swap -background none -layers merge +repage L6.png

for f in L1 L2 L3 L4 L5 L6; do magick identify -format "$f %wx%h\n" $f.png; done
