"""Python 3.10+, pip install websockets. APEX_CAMERA_TOKEN: read token from the app."""
import asyncio
import json
import os
import urllib.request
import urllib.parse
import websockets

BASE = "http://127.0.0.1:17381"
TOKEN = os.environ["APEX_CAMERA_TOKEN"]

async def main():
    request = urllib.request.Request(BASE + "/api/v1/status", headers={"Authorization": "Bearer " + TOKEN})
    with urllib.request.urlopen(request) as response:
        print(json.load(response))
    uri = BASE.replace("http:", "ws:") + "/api/v1/events?" + urllib.parse.urlencode({"token": TOKEN, "types": "tracking,presence,recognition,status", "hz": 10})
    async for socket in websockets.connect(uri, max_size=1024 * 1024):
        try:
            async for message in socket:
                print(json.loads(message))
        except websockets.ConnectionClosed:
            continue

asyncio.run(main())
