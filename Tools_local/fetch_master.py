# Minimal official getMaster fetch (no account creation / no gameplay).
# Saves each returned table to Resources/<name>.txt ; prints only names/sizes.
import json, os, sys
sys.path.insert(0, os.path.expanduser("~/workspace/punipuni_private/upstream/Tools"))
from sharedLogic import NHN
import requests

OUT = os.path.expanduser("~/workspace/punipuni_private/server/Resources")
EXTRA = ["ywp_mst_version_master","ywp_mst_event_tutorial","ywp_mst_event_tutorial_message",
 "ywp_mst_event_condition","ywp_mst_gacha_convert_item","ywp_mst_youkai_pos_effect_exclude",
 "ywp_mst_game_const","ywp_mst_version_resource"]

def fetch(table_names):
    payload = json.dumps({"appVer":"4.180.0","deviceId":"d-822a61c56b60d03dd373aab9826210e1",
        "level5UserId":"0","osType":2,"tableNames":table_names,"userId":"0","ywpToken":"0"})
    r = requests.post(NHN.GAMESERVER+"getMaster.nhn", headers=getattr(NHN,"headers",{}),
                      data=NHN.encrypt_req(payload), timeout=60)
    print("http", r.status_code, "resp bytes", len(r.content))
    try:
        return json.loads(NHN.decrypt_res(r.text))
    except Exception as e:
        print("decrypt fail", type(e).__name__, "body[:200]:", r.text[:200]); raise

os.makedirs(OUT, exist_ok=True)
meta = {}
ALL=open("Src/Server/GameServer/DataClasses/Consts.cs").read()
import re as _re
alltbl=_re.search(r'ALL_TABLE = "([^"]+)"',ALL).group(1)
for names in [alltbl, "|".join(EXTRA)]:
    data = fetch(names)
    print("keys:", len(data))
    for k, v in data.items():
        if k.startswith("ywp_mst_"):
            path = os.path.join(OUT, k + ".txt")
            text = v if isinstance(v, str) else json.dumps(v, ensure_ascii=False)
            with open(path, "w", encoding="utf-8") as f: f.write(text)
            print("saved", k, len(text))
        else:
            meta[k] = v
    print("meta keys:", {k: (len(v) if isinstance(v,(list,str)) else type(v).__name__) for k,v in meta.items()})
with open(os.path.join(OUT, "_getmaster_meta.json"), "w") as f:
    json.dump({k:v for k,v in meta.items() if k not in ("ywpToken","token")}, f, ensure_ascii=False)
print("mstVersionMaster:", meta.get("mstVersionMaster"))
