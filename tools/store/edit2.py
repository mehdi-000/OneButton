#!/usr/bin/env python3
"""edit2.py cut.json — story cut for shorts: per-segment effects, popping captions, music bed, SFX.

Segment keys: src, ss, dur (output seconds), speed, reverse, freeze (hold the frame at ss),
fade (seconds of dissolve from the previous segment; shortens the timeline by that much),
desat (0..1), zoom [z0, z1] (punch-in over the segment), shake [t, dur, px], mute.
Caption keys: text ("|" = new line, *word* = yellow), t0, t1, y (centre, fraction of height), ps.
Music: {"file", "gain_db", "sections": [[t0, t1, offset_in_file], ...]}.
SFX: [{"file", "at", "gain_db"}]. Paths are relative to the repo root.
"""
import json, os, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))


def atempo_chain(speed):
    parts, s = [], speed
    while s > 2.0:
        parts.append("atempo=2.0"); s /= 2.0
    while s < 0.5:
        parts.append("atempo=0.5"); s /= 0.5
    parts.append(f"atempo={s:.4f}")
    return ",".join(parts)


def stack_segment(seg, si, n, args, fc, W, H, FPS):
    """Two takes one above the other; a half can freeze (and grey out) at freeze_at."""
    d, hh = seg["dur"], H // 2
    vs, aus = [], []
    for k, half in enumerate(seg["stack"]):
        fa = half.get("freeze_at")
        args += ["-ss", str(half["ss"]), "-t", f"{d:.3f}", "-i", half["src"]]
        v = f"[{n}:v]setpts=PTS-STARTPTS,scale={W}:{hh}:force_original_aspect_ratio=increase:flags=lanczos,crop={W}:{hh},fps={FPS},setsar=1"
        a = f"[{n}:a]asetpts=PTS-STARTPTS,aresample=48000"
        if fa is not None:
            v += f",trim=end={fa},tpad=stop_mode=clone:stop_duration={d - fa:.3f},hue=s=0.25:enable='gte(t,{fa})'"
            a += f",atrim=end={fa + 0.4},afade=t=out:st={fa + 0.2}:d=0.2"
        fc.append(v + f",trim=duration={d},setpts=PTS-STARTPTS[s{si}_{k}]")
        fc.append(a + f",apad,atrim=duration={d:.3f}[sa{si}_{k}]")
        vs.append(f"[s{si}_{k}]"); aus.append(f"[sa{si}_{k}]")
        n += 1
    fc.append("".join(vs) + f"vstack=inputs=2,drawbox=x=0:y={hh - 5}:w={W}:h=10:color=0x140a1e:t=fill,setsar=1,format=yuv420p,settb=1/{FPS}[v{si}]")
    fc.append("".join(aus) + f"amix=inputs=2:normalize=0,afade=t=in:d=0.03,afade=t=out:st={max(0, d - 0.04):.3f}:d=0.04[a{si}]")
    return n


def main():
    cfg = json.load(open(sys.argv[1]))
    os.chdir(ROOT)
    W, H, FPS = cfg["W"], cfg["H"], cfg.get("fps", 30)
    work = os.path.join(ROOT, "Captures", "work", cfg["name"])
    os.makedirs(work, exist_ok=True)
    args, fc, cat = ["ffmpeg", "-v", "error", "-y"], [], []
    n, total = 0, 0.0

    for si, seg in enumerate(cfg["segments"]):
        d = seg["dur"]
        if "stack" in seg:
            n = stack_segment(seg, si, n, args, fc, W, H, FPS)
            cat.append(f"[v{si}][a{si}]")
            total += d
            continue
        speed = seg.get("speed", 1.0)
        raw = 0.2 if seg.get("freeze") else d * speed
        args += ["-ss", str(seg["ss"]), "-t", f"{raw:.3f}", "-i", seg["src"]]
        v = [f"[{n}:v]setpts=PTS-STARTPTS"]
        if seg.get("freeze"):
            v.append(f"select='eq(n,0)',tpad=stop_mode=clone:stop_duration={d},trim=duration={d},setpts=N/{FPS}/TB")
        else:
            if seg.get("reverse"):
                v.append("reverse")
            v.append(f"setpts=(PTS-STARTPTS)/{speed}")
        v.append(f"scale={W}:{H}:force_original_aspect_ratio=increase:flags=lanczos,crop={W}:{H},fps={FPS},setsar=1")
        if "zoom" in seg:
            z0, z1 = seg["zoom"]
            frames = max(1, int(round(d * FPS)))
            v.append(f"zoompan=z='{z0}+({z1}-{z0})*on/{frames}':d=1:x='iw/2-iw/zoom/2':y='ih/2-ih/zoom/2':s={W}x{H}:fps={FPS}")
        if "shake" in seg:
            t, sd, px = seg["shake"]
            m = 2 * px
            win = f"between(t,{t},{t + sd})"
            v.append(f"crop={W - m}:{H - m}:x='{px}+{px}*sin(t*71)*{win}':y='{px}+{px}*cos(t*89)*{win}',scale={W}:{H}")
        if seg.get("desat"):
            v.append(f"hue=s={1 - seg['desat']:.2f}")
        v.append(f"setsar=1,format=yuv420p,trim=duration={d},setpts=PTS-STARTPTS,settb=1/{FPS}[v{si}]")
        fc.append(",".join(v))

        if seg.get("freeze") or seg.get("mute"):
            args += ["-f", "lavfi", "-t", f"{d:.3f}", "-i", "anullsrc=r=48000:cl=stereo"]
            fc.append(f"[{n + 1}:a]anull[a{si}]")
            n += 2
        else:
            a = [f"[{n}:a]asetpts=PTS-STARTPTS"]
            if seg.get("reverse"):
                a.append("areverse")
            if speed != 1.0:
                a.append(atempo_chain(speed))
            a.append(f"aresample=48000,apad,atrim=duration={d:.3f},afade=t=in:d=0.03,afade=t=out:st={max(0, d - 0.04):.3f}:d=0.04[a{si}]")
            fc.append(",".join(a))
            n += 1
        cat.append(f"[v{si}][a{si}]")
        total += d

    # Join pairwise: a hard cut by default, a dissolve where a segment asks for "fade" seconds.
    segs = cfg["segments"]
    cur_v, cur_a, cum = "v0", "a0", segs[0]["dur"]
    for si in range(1, len(segs)):
        td = segs[si].get("fade", 0)
        out_v, out_a = f"jv{si}", f"ja{si}"
        if td > 0:
            fc.append(f"[{cur_v}][v{si}]xfade=transition=fade:duration={td}:offset={cum - td:.3f},settb=1/{FPS}[{out_v}]")
            fc.append(f"[{cur_a}][a{si}]acrossfade=d={td}[{out_a}]")
            cum += segs[si]["dur"] - td
        else:
            fc.append(f"[{cur_v}][{cur_a}][v{si}][a{si}]concat=n=2:v=1:a=1[{out_v}c][{out_a}];[{out_v}c]settb=1/{FPS}[{out_v}]")
            cum += segs[si]["dur"]
        cur_v, cur_a = out_v, out_a
    total = cum
    fc.append(f"[{cur_v}]null[vc];[{cur_a}]anull[ac]")

    last = "vc"
    for ci, c in enumerate(cfg.get("captions", [])):
        card = os.path.join(work, f"cap{ci}.png")
        ps = int(c.get("ps", 118) * W / 1080)
        subprocess.run(["python3", os.path.join(HERE, "caption2.py"), card, str(ps), c["text"]], check=True)
        args += ["-loop", "1", "-framerate", str(FPS), "-t", f"{total:.3f}", "-i", card]
        t0, t1 = c["t0"], c["t1"]
        r = f"(t-{t0})"
        pop = f"if(lt({r},0.07),0.55+0.6*{r}/0.07,if(lt({r},0.15),1.15-0.15*({r}-0.07)/0.08,1))"
        y = c.get("y", 0.22) * H
        fc.append(f"[{n}:v]format=rgba,scale=w='trunc(iw*{pop}/2)*2':h='trunc(ih*{pop}/2)*2':eval=frame[c{ci}]")
        fc.append(f"[{last}][c{ci}]overlay=x='(W-w)/2':y='{y:.0f}-h/2':eval=frame:enable='between(t,{t0},{t1})'[o{ci}]")
        last = f"o{ci}"
        n += 1

    mix = [f"[ac]volume={cfg.get('game_gain_db', 0)}dB[g]"]
    mix_in = ["[g]"]
    music = cfg.get("music")
    if music:
        for mi, (t0, t1, off) in enumerate(music["sections"]):
            args += ["-ss", str(off), "-t", f"{t1 - t0:.3f}", "-i", music["file"]]
            dl = int(t0 * 1000)
            fc.append(f"[{n}:a]aresample=48000,afade=t=in:d=0.05,afade=t=out:st={max(0, t1 - t0 - 0.12):.3f}:d=0.12,"
                      f"volume={music.get('gain_db', -8)}dB,adelay={dl}|{dl}[m{mi}]")
            mix_in.append(f"[m{mi}]")
            n += 1
    for xi, x in enumerate(cfg.get("sfx", [])):
        args += ["-i", x["file"]]
        dl = int(x["at"] * 1000)
        fc.append(f"[{n}:a]aresample=48000,volume={x.get('gain_db', 0)}dB,adelay={dl}|{dl}[x{xi}]")
        mix_in.append(f"[x{xi}]")
        n += 1
    fc += mix
    fc.append("".join(mix_in) + f"amix=inputs={len(mix_in)}:normalize=0:duration=first,"
              f"atrim=duration={total:.3f},loudnorm=I=-14:TP=-1.5:LRA=11,aresample=48000[aout]")

    out = cfg["out"]
    os.makedirs(os.path.dirname(out), exist_ok=True)
    args += ["-filter_complex", ";".join(fc), "-map", f"[{last}]", "-map", "[aout]",
             "-c:v", "libx264", "-profile:v", "high", "-pix_fmt", "yuv420p", "-r", str(FPS),
             "-b:v", cfg.get("bitrate", "12M"), "-maxrate", cfg.get("bitrate", "12M"), "-bufsize", "24M",
             "-c:a", "aac", "-b:a", "256k", "-ac", "2", "-ar", "48000", "-movflags", "+faststart",
             "-t", f"{total:.3f}", out]
    subprocess.run(args, check=True)
    print(out, f"{total:.2f}s")


if __name__ == "__main__":
    main()
