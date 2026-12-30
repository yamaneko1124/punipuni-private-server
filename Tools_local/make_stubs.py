# Create stub Resources for tables not present in master_latest.zip, so the
# server can start. Real master files dropped into Resources/ (same name)
# override these at runtime (disk load wins over embedded). Shapes follow
# how the code parses each key. See PUNI_LOCAL_README.md for the missing list.
import json, os, re, glob
BASE=os.path.expanduser("~/workspace/punipuni_private/server")
RES=os.path.join(BASE,"Resources")
def put(name, content, force=False):
    p=os.path.join(RES,name+".txt")
    if os.path.exists(p) and not force:
        print("keep ",name); return
    open(p,"w",encoding="utf-8").write(content); print("stub ",name)
def table(name): put(name, json.dumps({"tableData":""}))
# scalar / json custom resources
put("mstVersionMaster","16958")
put("noticePageListFlg","0"); put("teamEventButtonHiddenFlg","1"); put("responseCodeTeamEvent","0")
for n in ["noticePageList","shopSaleList","hitodamaShopSaleList","ymoneyShopSaleList",
          "mstMapMobPeriodNoList","maps_to_add_login","unavailable_maps","mission_cfg",
          "rare_enemy","gachaStampList"]:
    put(n,"[]")
put("map_add_tutorial","{}")
put("stage_data","{}")
# leaderYoukaiBGM: reuse bgm_leader master tableData if available
try:
    d=json.load(open(os.path.join(RES,"ywp_mst_bgm_leader.txt")))["tableData"]
    put("leaderYoukaiBGM",d)
except Exception:
    put("leaderYoukaiBGM","")
# shop lists are {"data":[...]} shaped in code
put("ywp_mst_shop_item_list", json.dumps({"data":[]}))
put("ywp_mst_shop_hitodama_list", json.dumps({"data":[]}))
# version master: raw string field in init response; exact official format unknown
put("ywp_mst_version_master","16958")
# every other referenced / ALL_TABLE table that is missing -> empty table
src=""
for f in glob.glob(os.path.join(BASE,"Src/**/*.cs"),recursive=True):
    src+=open(f,encoding="utf-8",errors="ignore").read()
keys=set(re.findall(r'GamedataCache\["([^"]+)"\]',src))|set(re.findall(r'GetTableStringFromJson\("([^"]+)"\)',src))
consts=open(os.path.join(BASE,"Src/Server/GameServer/DataClasses/Consts.cs")).read()
keys|=set(re.search(r'ALL_TABLE = "([^"]+)"',consts).group(1).split("|"))
login=re.findall(r'"([^"]+)"',re.search(r'LOGIN_TABLES_PUNI.*?\{([^}]+)\}',consts,re.S).group(1))
keys|={t for t in login if not t.startswith("ywp_user")}
keys|={"ywp_mst_event_condition","ywp_mst_gacha_convert_item","ywp_mst_youkai_pos_effect_exclude","ywp_mst_game_const"}
for k in sorted(keys):
    if k.endswith("_def"): continue
    if not os.path.exists(os.path.join(RES,k+".txt")):
        table(k)
print("total resources",len(os.listdir(RES)))
