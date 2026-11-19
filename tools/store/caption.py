#!/usr/bin/env python3
"""caption.py out.png W H Y_FRAC POINTSIZE "LINE1|LINE2" [fill]  -> transparent PNG with a game-style caption."""
import subprocess, sys
import os
FONT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Fonts", "LilitaOne-Regular.ttf")
out, W, H, yf, ps, text = sys.argv[1], int(sys.argv[2]), int(sys.argv[3]), float(sys.argv[4]), int(sys.argv[5]), sys.argv[6]
fill = sys.argv[7] if len(sys.argv) > 7 else "rgb(255,200,60)"
text = text.replace("|", "\n")
y = int(H * yf)
sw = max(6, ps // 6)
common = ["-font", FONT, "-pointsize", str(ps), "-gravity", "north", "-interline-spacing", str(-ps // 8)]
cmd = ["magick", "-size", f"{W}x{H}", "xc:none",
       # soft drop shadow
       "(", "-size", f"{W}x{H}", "xc:none", *common, "-fill", "rgba(20,0,45,0.55)", "-stroke", "rgba(20,0,45,0.55)",
       "-strokewidth", str(sw * 2), "-annotate", f"+0+{y + ps // 9}", text, "-blur", f"0x{ps // 14}", ")", "-composite",
       # outline
       *common, "-fill", "rgb(40,0,90)", "-stroke", "rgb(40,0,90)", "-strokewidth", str(sw * 2), "-annotate", f"+0+{y}", text,
       # face
       "-stroke", "none", "-fill", fill, "-annotate", f"+0+{y}", text,
       out]
subprocess.run(cmd, check=True)
