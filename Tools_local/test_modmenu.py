# Admin API (/admin/api) smoke test: 401 without token, get/set/unlockAll/gacha,
# and login values changing after set. Restores defaults at the end.
# Token is read from ../modmenu_token.txt and never printed.
# Env: PUNIEMU_BASE (default http://127.0.0.1:8080), PUNIEMU_UA, PUNIEMU_BYPASS=1
import json, os, sys
sys.path.insert(0, os.path.expanduser("~/workspace/punipuni_private/upstream/Tools"))
from sharedLogic import NHN
import requests

BASE = os.environ.get("PUNIEMU_BASE", "http://127.0.0.1:8080")
TOKEN = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "modmenu_token.txt")).read().strip()
EXTRA = {}
if os.environ.get("PUNIEMU_UA"):
    EXTRA["User-Agent"] = os.environ["PUNIEMU_UA"]
if os.environ.get("PUNIEMU_BYPASS"):
    EXTRA["Bypass-Tunnel-Reminder"] = "true"
S = requests.Session()
S.headers.update(EXTRA)

def admin(body, token=TOKEN):
    h = dict(EXTRA)
    if token:
        h["X-Mod-Token"] = token
    r = requests.post(BASE + "/admin/api", json=body, headers=h, timeout=60)
    print("admin", body.get("action"), "http", r.status_code, r.text[:300])
    return r

def post(path, obj):
    r = S.post(BASE + path, headers={**NHN.headers, **EXTRA},
               data=NHN.encrypt_req(json.dumps(obj)), timeout=60)
    print(path, "http", r.status_code, "bytes", len(r.content))
    return json.loads(NHN.decrypt_res(r.text))

common = {"appVer": "4.180.0", "deviceID": "modmenu-test", "mstVersionVer": 16958,
          "osType": 2, "userID": "0", "ywpToken": "0"}

# 1. auth
assert admin({"action": "get"}, token=None).status_code == 401
assert admin({"action": "get"}, token="wrong-token").status_code == 401

# 2. create account + login baseline
r = S.get(BASE + "/api/v1/active?apkey=test", timeout=30)
print("active alias", r.status_code)
u = r.json().get("udkey"); udkey = u.get("value") if isinstance(u, dict) else u
r = S.get(BASE + "/api/v1/create_gdkey", params={"udkey": udkey}, timeout=30)
print("create_gdkey alias", r.status_code)
gd = r.json(); gdkey = gd["gdkey"].get("value") if isinstance(gd.get("gdkey"), dict) else gd.get("gdkey")
cu = post("/createUser.nhn", {**common, "deviceID": udkey, "iconID": 1, "level5UserID": gdkey,
                              "playerName": "もどめにゅ", "playerSexType": "\u0001"})
print("createUser resultCode", cu.get("resultCode"))

def login_values():
    login = post("/login.nhn", {**common, "deviceId": udkey, "gdkeyValue": gdkey})
    item = login.get("ywp_user_item") or ""
    ypoint = None
    for row in str(item).split("*"):
        c = row.split("|")
        if len(c) >= 2 and c[0] == "80101":
            ypoint = int(c[1])
    ud = login.get("ywp_user_data") or {}
    if isinstance(ud, str):
        ud = json.loads(ud)
    yk = login.get("ywp_user_youkai") or ""
    vals = {"ypoint": ypoint, "ymoney": ud.get("ymoney"),
            "hitodama": (ud.get("hitodama") or 0) + (ud.get("freeHitodama") or 0),
            "youkai": len([x for x in str(yk).split("*") if x])}
    print("login values", vals)
    return vals

before = login_values()
admin({"action": "get"})

# 3. set -> login must reflect
admin({"action": "set", "ypoint": 777001, "ymoney": 888002, "hitodama": 99})
after = login_values()
assert after["ypoint"] == 777001 and after["ymoney"] == 888002 and after["hitodama"] == 99, after

# 4. unlockAll
admin({"action": "unlockAll"})
vals = login_values()
assert vals["youkai"] >= 2700, vals

# 5. gacha showAll toggle
r = admin({"action": "gacha", "showAll": False}); assert r.json()["showAll"] is False
r = admin({"action": "get"}); assert r.json()["showAll"] is False
r = admin({"action": "gacha", "showAll": True}); assert r.json()["showAll"] is True

# 6. restore defaults for the real account/config
admin({"action": "set", "ypoint": 999999999, "ymoney": 999999999, "hitodama": 5})
final = login_values()
assert final["ypoint"] == 999999999 and final["ymoney"] == 999999999, final
print("MODMENU TEST OK before=", before, "after-set=", after, "final=", final)
