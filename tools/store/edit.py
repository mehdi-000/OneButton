#!/usr/bin/env python3
"""edit.py cut.json — concat segments, overlay captions, append end card, encode for stores."""
import json, os, subprocess, sys
HERE = os.path.dirname(os.path.abspath(__file__))
cfg = json.load(open(sys.argv[1]))
W, H, FPS = cfg["W"], cfg["H"], cfg.get("fps", 30)
work = os.path.join(HERE, "..", "..", "Captures", "work", cfg["name"]); os.makedirs(work, exist_ok=True)
args, fc, cat = ["ffmpeg", "-v", "error", "-y"], [], []
n = 0
total = 0.0
for seg in cfg["segments"]:
    d = seg["dur"]
    if "image" in seg:
        args += ["-loop", "1", "-framerate", str(FPS), "-t", str(d), "-i", seg["image"]]
        args += ["-f", "lavfi", "-t", str(d), "-i", "anullsrc=r=48000:cl=stereo"]
        fc.append(f"[{n}:v]scale={W}:{H},fps={FPS},setsar=1,format=yuv420p,fade=t=in:st=0:d=0.25[v{n}]")
        fc.append(f"[{n+1}:a]anull[a{n}]")
        cat.append(f"[v{n}][a{n}]"); n += 2
    else:
        speed = seg.get("speed", 1.0)
        args += ["-ss", str(seg["ss"]), "-t", str(d * speed), "-i", seg["src"]]
        fc.append(f"[{n}:v]setpts=(PTS-STARTPTS)/{speed},scale={W}:{H}:force_original_aspect_ratio=increase:flags=lanczos,crop={W}:{H},fps={FPS},setsar=1,format=yuv420p[v{n}]")
        atempo = f",atempo={speed}" if speed != 1.0 else ""
        fc.append(f"[{n}:a]asetpts=PTS-STARTPTS{atempo},aresample=48000,afade=t=in:d=0.05,afade=t=out:st={d-0.06:.3f}:d=0.06[a{n}]")
        cat.append(f"[v{n}][a{n}]"); n += 1
    total += d
fc.append("".join(cat) + f"concat=n={len(cat)}:v=1:a=1[vc][ac]")
last = "vc"
for i, c in enumerate(cfg.get("captions", [])):
    png = os.path.join(work, f"cap{i}.png")
    subprocess.run(["python3", os.path.join(HERE, "caption.py"), png, str(W), str(H), str(c.get("y", 0.13)),
                    str(int(c.get("ps", 0.135) * W)), c["text"]] + ([c["fill"]] if "fill" in c else []), check=True)
    args += ["-loop", "1", "-framerate", str(FPS), "-t", f"{total:.3f}", "-i", png]
    t0, t1 = c["t0"], c["t1"]
    fc.append(f"[{n}:v]format=rgba,fade=t=in:st={t0}:d=0.12:alpha=1,fade=t=out:st={t1-0.15}:d=0.15:alpha=1[c{i}]")
    fc.append(f"[{last}][c{i}]overlay=0:0:enable='between(t,{t0},{t1})'[o{i}]")
    last = f"o{i}"; n += 1
fc.append(f"[ac]loudnorm=I=-16:TP=-1.5:LRA=11,aresample=48000[aout]")
out = cfg["out"]
args += ["-filter_complex", ";".join(fc), "-map", f"[{last}]", "-map", "[aout]",
         "-c:v", "libx264", "-profile:v", "high", "-pix_fmt", "yuv420p", "-r", str(FPS), "-b:v", cfg.get("bitrate", "11M"),
         "-maxrate", cfg.get("bitrate", "11M"), "-bufsize", "22M",
         "-c:a", "aac", "-b:a", "256k", "-ac", "2", "-ar", "48000", "-movflags", "+faststart", "-t", f"{total:.3f}", out]
subprocess.run(args, check=True)
print(out, f"{total:.1f}s")
