"""Run a Python file inside the live Blender session via the BlenderMCP addon socket.

usage: python blender_exec.py <path-to-python-file>
"""
import json
import socket
import sys

path = sys.argv[1]
code = open(path, encoding="utf-8").read()

sock = socket.create_connection(("127.0.0.1", 9876), timeout=900)
sock.sendall(json.dumps({"type": "execute_code",
                         "params": {"code": code}}).encode("utf-8"))

buf = b""
while True:
    chunk = sock.recv(65536)
    if not chunk:
        break
    buf += chunk
    try:
        data = json.loads(buf.decode("utf-8"))
        break
    except Exception:
        continue

sock.close()
print(json.dumps(data, indent=2)[:6000])
