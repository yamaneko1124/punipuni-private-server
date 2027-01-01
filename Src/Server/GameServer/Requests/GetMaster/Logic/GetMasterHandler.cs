using Newtonsoft.Json;
using System.Text;
using Puniemu.Src.Utils.GeneralUtils;
using Puniemu.Src.Server.GameServer.DataClasses;
using Puniemu.Src.Server.GameServer.Logic;
using Puniemu.Src.Server.GameServer.Requests.GetMaster.DataClasses;
using System.Buffers;
using System.Collections.Concurrent;
namespace Puniemu.Src.Server.GameServer.Requests.GetMaster.Logic
{
    public class GetMasterHandler
    {
        // To not unmarshal every time and improve performance, we store the unmarshalled versions of previously unmarshalled jsons
        private static ConcurrentDictionary<string, object> UnmarshalCache = new();
        //Tables sometimes requested by the server that are never delivered, even on the official servers.
        private static object UnmarshalOrGetFromCache(string jsonName, string jsonStr)
        {
            if (!UnmarshalCache.ContainsKey(jsonName))
            {
                object? unmarshalledJson = null!;
                try
                {
                    unmarshalledJson = JsonConvert.DeserializeObject<object>(jsonStr);
                }
                //if can't deserialize it means we need to serve a table so it's a string
                catch
                {
                    unmarshalledJson = jsonStr;
                }

                UnmarshalCache[jsonName] = unmarshalledJson!;
            }
            return UnmarshalCache[jsonName];
        }

        static int MasterVersion(string tbl)
        {
            try
            {
                var vm = DataManager.Logic.DataManager.GameDataManager!.GamedataCache["ywp_mst_version_master"];
                var td = Newtonsoft.Json.Linq.JObject.Parse(vm)["tableData"]!.ToString();
                foreach (var row in td.Split('*'))
                {
                    var f = row.Split('|');
                    if (f.Length >= 2 && f[0] == tbl) return int.Parse(f[1]);
                }
            } catch { }
            return 1;
        }
        public static async Task HandleAsync(HttpContext ctx)
        {
            ctx.Response.ContentType = "application/json";
            ctx.Request.EnableBuffering();
            var buffer = new MemoryStream();
            await ctx.Request.Body.CopyToAsync(buffer);
            buffer.Seek(0, SeekOrigin.Begin);
            string? requestJsonString;
            using (var reader = new StreamReader(buffer, Encoding.UTF8))
            {
                var readResult = await reader.ReadToEndAsync();
                requestJsonString = NHNCrypt.Logic.NHNCrypt.DecryptRequest(readResult);
            }
            Dictionary<string, object> requestJson = JsonConvert.DeserializeObject<Dictionary<string, object>>(requestJsonString!)!;
            // Load base MasterData JSON. the base MasterData JSON contains data other than the requested tables that is shipped with the requested tables.
            var MasterDataJson = BaseMasterDataBuilder.Build();
            //Tables contains all the requested tables
            string[] tables;
            if (!requestJson.ContainsKey("tableNames"))
            {
                await GeneralUtils.SendBadRequest(ctx);
                return;
            }
            else
            {
                var tblNames = (string)requestJson["tableNames"];
                if (tblNames != "all")
                {
                    tables = tblNames.Split('|');
                }
                else
                {
                    tables = Consts.ALL_TABLE.Split('|');
                }
            }
            //Put all the requested tables into the base json
            foreach (var tblName in tables)
            {
                //Not sending the stuff you don't have seemingly works? I may be shooting myself in the foot with this rn
                //god knows, check back in like a month
                if (DataManager.Logic.DataManager.GameDataManager!.GamedataCache.ContainsKey(tblName))
                {
                    var selectedJsonUnmarshalled = UnmarshalOrGetFromCache(tblName, DataManager.Logic.DataManager.GameDataManager.GamedataCache[tblName]);
                    // Official returns null for known-but-empty tables and
                    // always includes version from version_master.
                    if (selectedJsonUnmarshalled is Newtonsoft.Json.Linq.JObject jo)
                    {
                        // Empty stub tables (never fetched, no version) are
                        // returned as null like official; versioned empty
                        // tables are real official empties and stay as-is.
                        bool emptyStub = jo["version"] == null &&
                            (jo["tableData"]?.ToString() == "" ||
                             (jo["data"] is Newtonsoft.Json.Linq.JArray ja && ja.Count == 0));
                        if (emptyStub)
                        {
                            MasterDataJson[tblName] = null;
                            continue;
                        }
                        if (jo["version"] == null)
                        {
                            var clone = (Newtonsoft.Json.Linq.JObject)jo.DeepClone();
                            clone["version"] = MasterVersion(tblName);
                            MasterDataJson[tblName] = clone;
                            continue;
                        }
                    }
                    // Score-attack period/week must be current, or the
                    // client shows 集計中 (tallying) and blocks play.
                    if ((tblName == "ywp_mst_score_attack" || tblName == "ywp_mst_score_attack_league_weekly")
                        && selectedJsonUnmarshalled is Newtonsoft.Json.Linq.JObject saJo
                        && saJo["data"] is Newtonsoft.Json.Linq.JArray saData)
                    {
                        var clone = (Newtonsoft.Json.Linq.JObject)saJo.DeepClone();
                        foreach (var row in ((Newtonsoft.Json.Linq.JArray)clone["data"]!).OfType<Newtonsoft.Json.Linq.JObject>())
                        {
                            if (tblName == "ywp_mst_score_attack")
                            {
                                row["startDt"] = ScoreAttackSchedule.StartJst().ToString("yyyy-MM-dd HH:mm:ss");
                                row["endDt"] = ScoreAttackSchedule.EndJst().ToString("yyyy-MM-dd HH:mm:ss");
                                row["startSec"] = ScoreAttackSchedule.StartSecUtc();
                                row["endSec"] = ScoreAttackSchedule.EndSecUtc();
                            }
                            else row["weekSeq"] = ScoreAttackSchedule.WeekSeq();
                        }
                        MasterDataJson[tblName] = clone;
                        continue;
                    }
                    MasterDataJson[tblName] = selectedJsonUnmarshalled;
                }
                else
                {
                    // Official returns null for these, omits the rest.
                    if (tblName is "ywp_mst_daily_card" or "ywp_mst_gacha_box_cnt" or "ywp_mst_gacha_box_promotion" or "ywp_mst_key_value" or "ywp_mst_stage_training_clear_condition")
                        MasterDataJson[tblName] = null;
                    else
                        Console.WriteLine("warn not foudn: " + tblName);
                }
            }
            var outResponse = NHNCrypt.Logic.NHNCrypt.EncryptResponse(JsonConvert.SerializeObject(MasterDataJson));
            await ctx.Response.WriteAsync(outResponse);

        }
    }
}
