import json, os, subprocess, sys, time
U = os.path.join(os.path.dirname(__file__), "umcp.py")
D = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Captures", "raw")
takes = [
  dict(name="ios_run", width=1320, height=2868, seconds=200, titleSeconds=4, tailSeconds=5, maxFlipsPerJump=30, seed=7),
  dict(name="play_run", width=1080, height=1920, seconds=200, titleSeconds=4, tailSeconds=5, maxFlipsPerJump=30, seed=1),
  dict(name="ios_png", width=1320, height=2868, seconds=200, preRollSeconds=5.5, tailSeconds=5, maxFlipsPerJump=30, seed=7, pngFrames=True, pngFps=3),
  dict(name="play_png", width=1080, height=1920, seconds=200, preRollSeconds=5.5, tailSeconds=5, maxFlipsPerJump=30, seed=1, pngFrames=True, pngFps=3),
  dict(name="fail_run", width=1080, height=1920, seconds=90, preRollSeconds=5.5, tailSeconds=5, maxFlipsPerJump=30, seed=3, crashAfterLandings=5),
]
only = sys.argv[1:]
for t in takes:
    if only and t["name"] not in only: continue
    done = os.path.join(D, t["name"] + ".done")
    if os.path.exists(done): os.remove(done)
    js = json.dumps(json.dumps(t))
    code = "StoreCapture.Take(" + js + "); return \"ok\";"
    for _ in range(30):
        out = subprocess.run(["python3", U, "execute_code", json.dumps({"action": "execute", "code": code})], capture_output=True, text=True).stdout
        if '"ok"' in out: break
        time.sleep(5)
    print(t["name"], "started", flush=True)
    t0 = time.time()
    while not os.path.exists(done) and time.time() - t0 < 1500: time.sleep(5)
    print(t["name"], open(done).read() if os.path.exists(done) else "TIMEOUT", flush=True)
    time.sleep(8)
