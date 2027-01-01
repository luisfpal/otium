#!/usr/bin/env python3
"""Write the signed list that tells every installed app about a new version.

Usage: scripts/sign-update.py KEY VERSION NEWS OUT mac=FILE windows=FILE linux=FILE android=FILE
The apps hold the public half of KEY in shared/updates.json and refuse everything else.
"""
import base64, hashlib, json, pathlib, subprocess, sys

key, version, news, out, *files = sys.argv[1:]
listed = {}
for one in files:
    kind, name = one.split("=", 1)
    data = pathlib.Path(name).read_bytes()
    listed[kind] = {"name": pathlib.Path(name).name, "sha256": hashlib.sha256(data).hexdigest(), "size": len(data)}
text = json.dumps({"version": version, "news": news, "files": listed}).encode()
signature = subprocess.run(["openssl", "dgst", "-sha256", "-sign", key], input=text, capture_output=True, check=True).stdout
pathlib.Path(out).write_text(json.dumps({"list": base64.b64encode(text).decode(), "signature": base64.b64encode(signature).decode()}) + "\n")
print(f"sign-update: {out} for {version}")
