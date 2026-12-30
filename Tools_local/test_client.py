# Smoke test: init -> active/create_gdkey -> createUser -> login -> getMaster -> executeGacha
# Default talks to the local server; set PUNIEMU_BASE=https://punipuni-private.loca.lt
# for the external tunnel path. Prints summaries, never keys/tokens.
# NHN.headers uses a Dalvik UA, which localtunnel blocks with a 511 warning page.
# For tunnel runs set PUNIEMU_UA=Puniemu/4.180.0 and PUNIEMU_BYPASS=1
# (same form the patched APK will use: simple UA + Bypass-Tunnel-Reminder).
import json, os, sys, time
sys.path.insert(0, os.path.expanduser("~/workspace/punipuni_private/upstream/Tools"))
from sharedLogic import NHN
import requests
BASE = os.environ.get("PUNIEMU_BASE", "http://127.0.0.1:8080")
EXTRA_HEADERS = {}
if os.environ.get("PUNIEMU_UA"):
    EXTRA_HEADERS["User-Agent"] = os.environ["PUNIEMU_UA"]
if os.environ.get("PUNIEMU_BYPASS"):
    EXTRA_HEADERS["Bypass-Tunnel-Reminder"] = "true"
S = requests.Session()
S.headers.update(EXTRA_HEADERS)
def post(path, obj):
    t0 = time.time()
    r = S.post(BASE+path, headers={**NHN.headers, **EXTRA_HEADERS},
               data=NHN.encrypt_req(json.dumps(obj)), timeout=120)
    print(path, "http", r.status_code, "bytes", len(r.content), "%.2fs" % (time.time()-t0))
    return json.loads(NHN.decrypt_res(r.text))
common = {"appVer":"4.181.0","deviceID":"test-device","mstVersionVer":16958,"osType":2,"userID":"0","ywpToken":"0"}
init = post("/init.nhn", {**common, "level5UserID":"0"})
print("init resultCode", init.get("resultCode"), "mstVersionMaster", init.get("mstVersionMaster"), "imgServer", init.get("imgServer"))
print("init gameServerUrl", init.get("gameServerUrl"), "webServerIp", init.get("webServerIp"), "l5idUrl", init.get("l5idUrl"))
r = S.get(BASE+"/l5id/api/v1/active/", timeout=30); print("active", r.status_code)
u=r.json().get("udkey"); udkey = u.get("value") if isinstance(u,dict) else u
print("udkey obtained:", bool(udkey))
r = S.get(BASE+"/l5id/api/v1/create_gdkey/", params={"udkey": udkey}, timeout=30)
print("create_gdkey", r.status_code)
gd = r.json(); gdkey = gd["gdkey"].get("value") if isinstance(gd.get("gdkey"), dict) else gd.get("gdkey")
print("gdkey obtained:", bool(gdkey))
cu = post("/createUser.nhn", {**common, "deviceID": udkey, "iconID":1, "level5UserID":gdkey,
                              "playerName":"てすと", "playerSexType":"\u0001"})
print("createUser resultCode", cu.get("resultCode"), "ymoney", (cu.get("ywp_user_data") or {}).get("ymoney"))
login = post("/login.nhn", {**common, "deviceId": udkey, "gdkeyValue":gdkey})
# login request field names vary; report keys if failed
print("login keys sample", sorted(login.keys())[:20])
yk = login.get("ywp_user_youkai") or ""
print("login youkai count", len([x for x in yk.split("*") if x]) if isinstance(yk,str) else type(yk))
print("login item", login.get("ywp_user_item"))
print("login ymoney", (login.get("ywp_user_data") or {}).get("ymoney") if isinstance(login.get("ywp_user_data"),dict) else login.get("ywp_user_data"))
gm = post("/getMaster.nhn", {**common, "level5UserID":gdkey, "tableNames":"ywp_mst_youkai|ywp_mst_gacha|ywp_mst_map"})
print("getMaster keys", sorted(gm.keys()))
for k in ["ywp_mst_youkai","ywp_mst_gacha","ywp_mst_map"]:
    v = gm.get(k); print(" ", k, type(v).__name__, len(str(v)))
gacha = post("/executeGacha.nhn", {**common, "deviceID":udkey, "level5UserId":gdkey,
             "gachaId":1055, "gachaCnt":1, "requestYoukaiId":0})
print("gacha resultCode", gacha.get("resultCode"), "prizes", json.dumps(gacha.get("gachaPrizeList"), ensure_ascii=False)[:400])
print("gacha ymoney after", (gacha.get("ywp_user_data") or {}).get("ymoney") if isinstance(gacha.get("ywp_user_data"),dict) else None)

ig = post("/initGacha.nhn", {**common, "deviceId":udkey, "level5UserId":gdkey})
print("initGacha keys", sorted(ig.keys())[:15], "resultCode", ig.get("resultCode"))
import datetime
_grows = [r.split("|") for r in (ig.get("ywp_mst_gacha") or "").split("*") if r]
_now = datetime.datetime.now().strftime("%Y-%m-%d %H:%M:%S")
print("initGacha gacha rows", len(_grows),
      "in-period", sum(1 for r in _grows if len(r) >= 3 and r[1] <= _now <= r[2]))
for _gid in (200013, 200015):  # collab gachas (200015 is a coin gacha)
    _g = post("/executeGacha.nhn", {**common, "deviceId":udkey, "level5UserId":gdkey,
              "gachaId":_gid, "gachaCnt":1, "requestYoukaiId":0})
    print("collab gacha", _gid, "resultCode", _g.get("resultCode"),
          "prizes", json.dumps(_g.get("gachaPrizeList"), ensure_ascii=False)[:200])
g2 = post("/executeGacha.nhn", {**common, "deviceId":udkey, "level5UserId":gdkey,
             "gachaId":102334, "gachaCnt":1, "requestYoukaiId":0})
print("ypoint gacha resultCode", g2.get("resultCode"), "prizes", json.dumps(g2.get("gachaPrizeList"), ensure_ascii=False)[:300])
login2 = post("/login.nhn", {**common, "deviceId": udkey, "gdkeyValue":gdkey})
print("item after ypoint gacha", login2.get("ywp_user_item"))
