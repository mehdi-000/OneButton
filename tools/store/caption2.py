#!/usr/bin/env python3
"""caption2.py out.png POINTSIZE "Er hatte|*EINEN* Job." [stroke]

Trimmed transparent caption card: white words, *starred* words yellow, thick black
outline and a soft shadow. Lines split on "|". The card is placed and animated by edit2.py.
"""
import os, subprocess, sys, tempfile

FONT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Fonts", "LilitaOne-Regular.ttf")
WHITE, YELLOW, INK = "rgb(255,255,255)", "rgb(255,214,0)", "rgb(20,10,30)"


def word_png(path, word, ps, fill, sw):
    # Outline and face are drawn on the same canvas so they line up exactly.
    w = int(ps * (0.62 * len(word) + 1.2)) + 4 * sw
    h = int(ps * 1.6) + 4 * sw
    subprocess.run(["magick", "-size", f"{w}x{h}", "xc:none", "-font", FONT, "-pointsize", str(ps),
                    "-gravity", "center",
                    "-fill", INK, "-stroke", INK, "-strokewidth", str(sw * 2), "-annotate", "+0+0", word,
                    "-fill", fill, "-stroke", "none", "-annotate", "+0+0", word,
                    "-define", "trim:edges=east,west", "-trim", "+repage", "-bordercolor", "none", "-border", f"{sw}x0", path], check=True)


def main():
    out, ps, text = sys.argv[1], int(sys.argv[2]), sys.argv[3]
    sw = int(sys.argv[4]) if len(sys.argv) > 4 else max(6, ps // 7)
    tmp = tempfile.mkdtemp(prefix="cap2_", dir=os.path.dirname(os.path.abspath(out)))
    lines = []
    for li, line in enumerate(text.split("|")):
        words = []
        for wi, w in enumerate(line.split()):
            yellow = w.startswith("*") and w.endswith("*") and len(w) > 2
            w = w.strip("*") if yellow else w
            p = os.path.join(tmp, f"w{li}_{wi}.png")
            word_png(p, w, int(ps * (1.12 if yellow else 1.0)), YELLOW if yellow else WHITE, sw)
            words.append(p)
        lp = os.path.join(tmp, f"l{li}.png")
        gap = max(4, ps // 5 - 2 * sw)
        subprocess.run(["magick", "-background", "none", "-gravity", "south", *words,
                        "+smush", str(gap), lp], check=True)
        lines.append(lp)
    body = os.path.join(tmp, "body.png")
    subprocess.run(["magick", "-background", "none", "-gravity", "center", *lines,
                    "-smush", str(-int(ps * 0.14)), body], check=True)
    subprocess.run(["magick", body, "(", "+clone", "-background", "rgba(0,0,0,0.45)",
                    "-shadow", f"100x{max(2, ps // 18)}+0+{max(3, ps // 14)}", ")",
                    "+swap", "-background", "none", "-layers", "merge", "+repage", out], check=True)


if __name__ == "__main__":
    main()
