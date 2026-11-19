#!/usr/bin/env python3
"""Call a Unity MCP tool over the editor's HTTP server: umcp.py <tool> '<json args>' (or @file.json)."""
import json, sys, urllib.request, os
URL = "http://127.0.0.1:8080/mcp"
SID = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Captures", "work", ".umcp_session")
os.makedirs(os.path.dirname(SID), exist_ok=True)
H = {"Content-Type": "application/json", "Accept": "application/json, text/event-stream"}

def post(body, sid=None, timeout=600):
    h = dict(H)
    if sid: h["mcp-session-id"] = sid
    req = urllib.request.Request(URL, json.dumps(body).encode(), h)
    with urllib.request.urlopen(req, timeout=timeout) as r:
        sid2 = r.headers.get("mcp-session-id")
        raw = r.read().decode()
    msgs = []
    for line in raw.splitlines():
        if line.startswith("data:"):
            msgs.append(json.loads(line[5:]))
    if not msgs and raw.strip():
        msgs.append(json.loads(raw))
    return sid2, msgs

def session():
    if os.path.exists(SID):
        return open(SID).read().strip()
    sid, _ = post({"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {"protocolVersion": "2025-03-26", "capabilities": {}, "clientInfo": {"name": "cli", "version": "1"}}})
    post({"jsonrpc": "2.0", "method": "notifications/initialized"}, sid)
    open(SID, "w").write(sid)
    return sid

tool = sys.argv[1]
arg = sys.argv[2] if len(sys.argv) > 2 else "{}"
args = json.load(open(arg[1:])) if arg.startswith("@") else json.loads(arg)
for attempt in range(2):
    try:
        _, msgs = post({"jsonrpc": "2.0", "id": 2, "method": "tools/call", "params": {"name": tool, "arguments": args}}, session())
        break
    except urllib.error.HTTPError as e:
        if attempt == 0 and e.code in (400, 404):
            os.path.exists(SID) and os.remove(SID); continue
        raise
for m in msgs:
    res = m.get("result", m)
    for c in res.get("content", []) if isinstance(res, dict) else []:
        print(c.get("text", c))
    if "error" in m: print(json.dumps(m["error"]))
