#!/usr/bin/env python3
"""shot.py frame.png out.png W H "CAPTION|LINE2" — store screenshot: caption band on top, framed gameplay below."""
import os, subprocess, sys
HERE = os.path.dirname(os.path.abspath(__file__))
src, out, W, H, text = sys.argv[1], sys.argv[2], int(sys.argv[3]), int(sys.argv[4]), sys.argv[5]
band = int(H * 0.175)
margin = int(W * 0.045)
gh = H - band - margin
gw = int(round(gh * W / H))
r = int(W * 0.05)
b = max(6, W // 110)
tmp = os.path.join(HERE, "..", "..", "Captures", "work", "shot_" + os.path.basename(os.path.dirname(out)) + "_" + os.path.basename(out))
os.makedirs(tmp, exist_ok=True)
cap = os.path.join(tmp, "cap.png")
subprocess.run(["python3", os.path.join(HERE, "caption.py"), cap, str(W), str(band + margin), "0.12", str(int(W * 0.118)), text], check=True)
game = os.path.join(tmp, "game.png")
subprocess.run(["magick", src, "-resize", f"{gw}x{gh}!",
    "(", "+clone", "-alpha", "extract", "-fill", "black", "-colorize", "100", "-fill", "white",
    "-draw", f"roundrectangle 0,0,{gw-1},{gh-1},{r},{r}", ")", "-alpha", "off", "-compose", "CopyOpacity", "-composite",
    "-bordercolor", "none", "-compose", "over",
    "(", "+clone", "-alpha", "extract", "-morphology", "Dilate", f"Disk:{b}", "-background", "rgb(40,0,90)", "-alpha", "shape", ")",
    "+swap", "-gravity", "center", "-composite", game], check=True)
subprocess.run(["magick", "-size", f"{W}x{H}", "gradient:rgb(255,236,170)-rgb(255,170,90)",
    "(", game, "-background", "rgba(40,0,90,0.35)", "-shadow", f"60x{W//60}+0+{W//80}", ")", "-gravity", "south", "-geometry", f"+0+{margin - W//80}", "-composite",
    game, "-gravity", "south", "-geometry", f"+0+{margin}", "-composite",
    cap, "-gravity", "north", "-geometry", "+0+0", "-composite",
    "-alpha", "off", "-depth", "8", out], check=True)
