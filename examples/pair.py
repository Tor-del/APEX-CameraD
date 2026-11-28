"""Python 3.10+, standard library only. Start explicitly when the user chooses Connect."""
import json
import time
import urllib.request
import urllib.error

BASE = "http://127.0.0.1:17381"

def post(path, body):
    request = urllib.request.Request(BASE + path, data=json.dumps(body).encode(), headers={"Content-Type": "application/json"}, method="POST")
    try:
        with urllib.request.urlopen(request, timeout=10) as response:
            return response.status, json.load(response)
    except urllib.error.HTTPError as error:
        try:
            value = json.load(error)
        except (json.JSONDecodeError, ValueError):
            value = {}
        return error.code, value

def main():
    status, challenge = post("/api/v1/access/requests", {"appName": "APEX CameraD Python example", "scope": "read", "gestures": [{"key": "example.like", "name": "Like for my app", "module": "hands", "gesture": "thumbs_up", "side": "right"}]})
    if status != 202:
        raise RuntimeError(f"Access request failed: HTTP {status}")
    print(f"Compare code {challenge['userCode']} in APEX CameraD, then approve or decline.")
    expires = time.monotonic() + challenge["expiresIn"]
    interval = challenge["interval"]
    while time.monotonic() < expires:
        time.sleep(interval)
        status, result = post("/api/v1/access/token", {"requestId": challenge["requestId"], "requestSecret": challenge["requestSecret"]})
        if status == 202:
            continue
        if status == 429:
            interval += 1
            continue
        if status != 200:
            raise RuntimeError(f"Access not granted: {result.get('state', status)}")
        request = urllib.request.Request(BASE + "/api/v1/status", headers={"Authorization": "Bearer " + result["accessToken"]})
        with urllib.request.urlopen(request, timeout=10) as response:
            print("Connected. Individual token received (not printed).")
            print(json.load(response))
        return
    raise RuntimeError("Access request expired")

if __name__ == "__main__":
    main()
