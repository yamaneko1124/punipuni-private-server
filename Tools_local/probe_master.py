import json, os, sys, time
sys.path.insert(0, os.path.expanduser("~/workspace/punipuni_private/upstream/Tools"))
from sharedLogic import NHN
import requests
BASE=os.environ.get("PUNIEMU_BASE","http://127.0.0.1:8080")
EXTRA={}
if os.environ.get("PUNIEMU_UA"): EXTRA["User-Agent"]=os.environ["PUNIEMU_UA"]
if os.environ.get("PUNIEMU_BYPASS"): EXTRA["Bypass-Tunnel-Reminder"]="true"
S=requests.Session(); S.headers.update(EXTRA)
def post(path,obj):
    t0=time.time(); r=S.post(BASE+path,headers={**NHN.headers,**EXTRA},data=NHN.encrypt_req(json.dumps(obj)),timeout=180)
    print(path,"http",r.status_code,"bytes",len(r.content),"%.2fs"%(time.time()-t0))
    try: return json.loads(NHN.decrypt_res(r.text))
    except Exception as e: print(" decrypt fail",e,r.text[:200]); return {}
common={"appVer":"4.180.0","deviceID":"test-device","mstVersionVer":16958,"osType":2,"userID":"0","ywpToken":"0"}
init=post("/init.nhn",{**common,"level5UserID":"0"})
vm=init.get("ywp_mst_version_master") or ""
print("init resultCode",init.get("resultCode"),"mstVersionMaster",init.get("mstVersionMaster"),
      "ywp_mst_version_master type",type(vm).__name__,"len",len(vm),"rows",len([x for x in vm.split('*') if x]) if isinstance(vm,str) else None,
      "head",vm[:60] if isinstance(vm,str) else vm)
r=S.get(BASE+"/l5id/api/v1/active/",timeout=30); u=r.json().get("udkey"); udkey=u.get("value") if isinstance(u,dict) else u
r=S.get(BASE+"/l5id/api/v1/create_gdkey/",params={"udkey":udkey},timeout=30); gd=r.json()
gdkey=gd["gdkey"].get("value") if isinstance(gd.get("gdkey"),dict) else gd.get("gdkey")
cu=post("/createUser.nhn",{**common,"deviceID":udkey,"iconID":1,"level5UserID":gdkey,"playerName":"てすと","playerSexType":""})
print("createUser",cu.get("resultCode"))
login=post("/login.nhn",{**common,"deviceId":udkey,"gdkeyValue":gdkey})
yk=login.get("ywp_user_youkai") or ""
print("login youkai",len([x for x in yk.split('*') if x]),"item",login.get("ywp_user_item"),
      "ymoney",(login.get("ywp_user_data") or {}).get("ymoney"))
for k in ["ywp_mst_map","ywp_mst_event","ywp_mst_version_master","ywp_mst_event_condition"]:
    v=login.get(k); print(" login",k,type(v).__name__,len(v) if hasattr(v,'__len__') else v)
gm=post("/getMaster.nhn",{**common,"level5UserID":gdkey,"tableNames":"all"})
tables={k:v for k,v in gm.items() if k.startswith("ywp_mst_")}
def nonempty(v):
    if isinstance(v,dict):
        if "tableData" in v: return bool(v["tableData"])
        if "data" in v: return bool(v["data"])
        return bool(v)
    return bool(v)
empty=[k for k,v in tables.items() if not nonempty(v)]
print("getMaster all: tables",len(tables),"nonempty",len(tables)-len(empty),"empty",empty)
for k in ["ywp_mst_map","ywp_mst_shop_item_list","ywp_mst_shop_hitodama_list","ywp_mst_tutorial","ywp_mst_event_block"]:
    v=tables.get(k); print(" ",k, type(v).__name__, list(v.keys()) if isinstance(v,dict) else None,
          len(v.get("data",[])) if isinstance(v,dict) else None)
mp=post("/map.nhn",{**common,"level5UserID":gdkey})
print("map resultCode",mp.get("resultCode"),"mst_map rows",len(mp.get("ywp_mst_map") or []),
      "mst_event rows",len(mp.get("ywp_mst_event") or []),"user_map len",len(str(mp.get("ywp_user_map"))))
ms=post("/getMission.nhn",{**common,"level5UserID":gdkey})
print("getMission resultCode",ms.get("resultCode"),"keys",sorted(ms.keys()))
for k,v in ms.items():
    if isinstance(v,str): print(" ",k,"str len",len(v),"rows",len([x for x in v.split('*') if x]))
gs=post("/gameStart.nhn",{**common,"deviceId":udkey,"level5UserId":gdkey,"stageId":1001001,"battleType":0})
print("gameStart stage1001001 resultCode",gs.get("resultCode"),"dialogTitle",gs.get("dialogTitle"),
      "dialogMsg",repr(gs.get("dialogMsg"))[:200],"keys",sorted(gs.keys())[:20])
ig=post("/initGacha.nhn",{**common,"deviceId":udkey,"level5UserId":gdkey})
rows=[r.split('|') for r in (ig.get("ywp_mst_gacha") or "").split('*') if r]
print("initGacha rows",len(rows))
g=post("/executeGacha.nhn",{**common,"deviceID":udkey,"level5UserId":gdkey,"gachaId":102334,"gachaCnt":1,"requestYoukaiId":0})
print("ypoint gacha 102334 resultCode",g.get("resultCode"),"prizes",json.dumps(g.get("gachaPrizeList"),ensure_ascii=False)[:200])
login2=post("/login.nhn",{**common,"deviceId":udkey,"gdkeyValue":gdkey})
print("item after ypoint gacha",login2.get("ywp_user_item"))
