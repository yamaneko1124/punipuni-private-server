# Import a master_latest.zip into server/Resources/.
# .txt tables are raw tableData and get wrapped as {"tableData": ...};
# .json tables already carry their official shape ({"data":[...],"version":N},
# {"tableData":...}, or a bare list for ywp_mst_event) and are stored as-is
# under a .txt name because the server loader only scans Resources/*.txt.
# Usage: python import_master.py [path-to-master_latest.zip]
import json, os, sys, zipfile, collections
ZIP = sys.argv[1] if len(sys.argv) > 1 else os.path.expanduser(
    "~/workspace/user/files/57229592-D12E-4233-AE13-FE42379259E5-master_latest.zip")
BASE = os.path.expanduser("~/workspace/punipuni_private/server")
RES = os.path.join(BASE, "Resources"); os.makedirs(RES, exist_ok=True)
counts = collections.Counter()
with zipfile.ZipFile(ZIP) as z:
    for info in z.infolist():
        name = info.filename
        assert not name.startswith("/") and ".." not in name.split("/"), name
        base = os.path.basename(name)
        if not base or base == "current_event_stage_ids.txt":
            continue
        if base == "manifest.json":
            open(os.path.join(BASE, "master_manifest.json"), "wb").write(z.read(info))
            counts["manifest"] += 1
            continue
        table, ext = os.path.splitext(base)
        raw = z.read(info).decode("utf-8", errors="replace")
        if ext == ".txt":
            content = json.dumps({"tableData": raw}, ensure_ascii=False)
        elif ext == ".json":
            json.loads(raw)  # validate before storing
            content = raw
        else:
            raise AssertionError(base)
        with open(os.path.join(RES, table + ".txt"), "w", encoding="utf-8") as f:
            f.write(content)
        counts[ext] += 1
print("imported", dict(counts), "resources total", len(os.listdir(RES)))
def rows(t):
    d = json.load(open(os.path.join(RES, t + ".txt")))["tableData"]
    return [r.split("|") for r in d.split("*") if r]
yk = rows("ywp_mst_youkai")
print("youkai rows", len(yk), "type dist", collections.Counter(r[2] for r in yk))
print("gacha rows", len(rows("ywp_mst_gacha")), "stage rows", len(rows("ywp_mst_stage")),
      "mission rows", len(rows("ywp_mst_mission")),
      "version_master rows", len(rows("ywp_mst_version_master")))
for t in ["ywp_mst_map", "ywp_mst_shop_item_list", "ywp_mst_shop_hitodama_list", "ywp_mst_tutorial"]:
    print(t, "data rows", len(json.load(open(os.path.join(RES, t + ".txt")))["data"]))
print("ywp_mst_event list rows", len(json.load(open(os.path.join(RES, "ywp_mst_event.txt")))))
