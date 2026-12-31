using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Puniemu.Src.DataManager.Logic;
using Puniemu.Src.Server.GameServer.DataClasses;
using Puniemu.Src.Server.GameServer.Logic;
using Puniemu.Src.Server.GameServer.Requests.Login.DataClasses;
using Puniemu.Src.Server.GameServer.Requests.UseAddition.Logic;
using Puniemu.Src.TableParser.DataClasses;
using Puniemu.Src.TableParser.Logic;
using Puniemu.Src.UserDataManager.DataClasses;
using Puniemu.Src.UserDataManager.Logic;
using Puniemu.Src.Utils.GeneralUtils;
using System.Buffers;
using System.Text;

namespace Puniemu.Src.Server.GameServer.Requests.Login.Logic
{
    public static class LoginHandler
    {

        public static async Task HandleAsync(HttpContext ctx)
        {
            ctx.Request.EnableBuffering();
            var readResult = await ctx.Request.BodyReader.ReadAsync();
            var encRequest = Encoding.UTF8.GetString(readResult.Buffer.ToArray());
            ctx.Request.BodyReader.AdvanceTo(readResult.Buffer.End);
            var requestJsonString = NHNCrypt.Logic.NHNCrypt.DecryptRequest(encRequest);
            var deserialized = JsonConvert.DeserializeObject<LoginRequest>(requestJsonString!)!;
            var acc = await UserDataManager.Logic.UserDataManager.GetAccountFromGdkeyAsync(deserialized.Gdkey!);

            var additionService = new UseAdditionService(deserialized.Gdkey);
            if(await additionService.CanDoShrineToday())
            {
                await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_addition", false);
            }
            await ShopLimitManager.CheckShopLimitReset(deserialized.Gdkey);
            var mapsToAdd = JsonConvert.DeserializeObject<List<int>>(DataManager.Logic.DataManager.GameDataManager.GamedataCache["maps_to_add_login"]);
            var userMap = new TableParser<YwpUserMap>(await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(deserialized.Gdkey, "ywp_user_map"));
            foreach(var map in mapsToAdd)
            {
                var mapItem = userMap.Items.FirstOrDefault(x => x.MapId == map);
                if(mapItem == null)
                {
                    userMap.Items.Add(new()
                    {
                        MapId = map,
                        IsUnlocked = 1,
                        FriendCount = 0
                    });
                }
            }
            // Repair accounts: ensure the first map exists (1001, not 1).
            // Other maps unlock through normal progression.
            if (userMap.Items.All(x => x.MapId != 1001))
                userMap.Items.Add(new() { MapId = 1001, IsUnlocked = 1, FriendCount = 0 });
            await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_map", userMap.ToString());
            // Repair accounts created with codenameId 0 (master ids start at 1).
            var loginUserData = await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<YwpUserData>(deserialized.Gdkey, "ywp_user_data");
            if (loginUserData != null && loginUserData.CodeNameID == 0)
            {
                loginUserData.CodeNameID = 1;
                await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_data", loginUserData);
                Console.WriteLine("login: repaired codenameId 0 -> 1");
            }

            // Repair initial tables to official shape (watch/menufunc/etc.
            // were empty; tutorial rows had 4 fields instead of 3).
            foreach (var t in new[]{"ywp_user_watch","ywp_user_menufunc","ywp_user_ads_play","ywp_user_shop_item_remain_cnt","ywp_user_hist_puzzle_weekly","ywp_user_event_condition","ywp_user_score_attack_point_trade","ywp_user_event_addition","ywp_user_event","ywp_user_hist_total","ywp_user_hist_youkai_daily","ywp_user_hist_youkai_total","ywp_user_hist_puzzle_daily"})
            {
                object? cur = null;
                try { cur = await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<object>(deserialized.Gdkey, t); } catch { }
                var curStr = cur?.ToString() ?? "";
                if (string.IsNullOrEmpty(curStr) || curStr == "[]" || curStr.Contains("System.Collections"))
                    await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, t,
                        Puniemu.Src.Server.GameServer.Requests.CreateUser.Logic.CreateUserHandler.DefaultUserTable(t));
            }
            // Undo interim all-unlock: if every tutorial/menufunc flag is 1,
            // restore official initial state so progression unlocks normally.
            var mfCur = await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(deserialized.Gdkey, "ywp_user_menufunc");
            var tutCur = await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(deserialized.Gdkey, "ywp_user_tutorial_list");
            bool mfAll = !string.IsNullOrEmpty(mfCur) && mfCur.Split('*').All(r => r.EndsWith("|1"));
            bool tutAll = !string.IsNullOrEmpty(tutCur) && tutCur.Split('*').All(r => r.EndsWith("|1"));
            if (mfAll && tutAll)
            {
                await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_menufunc",
                    Puniemu.Src.Server.GameServer.Requests.CreateUser.Logic.CreateUserHandler.DefaultUserTable("ywp_user_menufunc"));
                await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_tutorial_list",
                    Puniemu.Src.Server.GameServer.Requests.CreateUser.Logic.CreateUserHandler.DefaultUserTable("ywp_user_tutorial_list"));
                Console.WriteLine("login: reset interim all-unlock tutorial/menufunc");
            }
            var tutStr = await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(deserialized.Gdkey, "ywp_user_tutorial_list");
            if (!string.IsNullOrEmpty(tutStr) && tutStr.Split('*')[0].Split('|').Length == 4)
            {
                var fixedTut = string.Join("*", tutStr.Split('*').Select(r => { var f=r.Split('|'); return f.Length>=3 ? $"{f[0]}|{f[1]}|{(f[0]=="1"&&f[1]=="1000"?"1":f[2])}" : r; }));
                await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_tutorial_list", fixedTut);
                Console.WriteLine("login: tutorial_list 4 fields -> 3 fields");
            }
            // Merge official initial maps/stages (event maps etc.)
            foreach (var mid in Puniemu.Src.Server.GameServer.Requests.CreateUser.Logic.CreateUserHandler.InitialMapIds())
                if (userMap.Items.All(x => x.MapId != mid))
                    userMap.Items.Add(new() { MapId = mid, IsUnlocked = 1, FriendCount = 0 });
            await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_map", userMap.ToString());
            //Construct response
            CommonLoginResponse res = new CommonLoginResponse();
            if (DataManager.Logic.DataManager.IsWibWob)
            {
                res = new DataClasses.WibWob.LoginResponse();
            }
            else res = new DataClasses.Puni.LoginResponse();

            //var userYokai = new TableParser<YwpUserYoukai>(await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(deserialized.Gdkey, "ywp_user_youkai"));
            //var userSkill = new TableParser<YwpUserYoukaiSkill>(await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(deserialized.Gdkey, "ywp_user_youkai_skill"));
            //var userBonus = new TableParser<YwpUserYoukaiBonusEffect>(await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(deserialized.Gdkey, "ywp_user_youkai_bonus_effect"));
            //var userDict = new TableParser<YwpUserDictionary>(await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(deserialized.Gdkey, "ywp_user_dictionary"));
            //await YoukaiManager.AddYoukai(userYokai, 2281000, userSkill, userBonus, deserialized.Gdkey);
            //DictionaryManager.EditDictionary(ref userDict, 2281000, true, true);
            //userYokai.Items.FirstOrDefault(x => x.YoukaiId == 2281000).Level = 32;


            //await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_youkai", userYokai.ToString());
            //await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_youkai_skill", userSkill.ToString());
            //await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_youkai_bonus_effect", userBonus.ToString());
            //await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_dictionary", userDict.ToString());
            await res.ConstructAsync(deserialized!.Gdkey!);
            //Get the user tables
            var resdict = (await res.ToDictionary())!;            
            //for now for testing just add puni login tables, similar anyway
            await GeneralUtils.AddTablesToResponse(Consts.LOGIN_TABLES_PUNI,resdict!,true,deserialized!.Gdkey!);
            resdict["ywp_user_map"] = userMap.ToString();
            // Repair accounts created before stage seeding existed:
            // empty ywp_user_stage crashes the client on map load.
            var userStage = await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(deserialized!.Gdkey!, "ywp_user_stage");
            if (string.IsNullOrEmpty(userStage) || !userStage.Contains("5001001"))
            {
                var seeded = Puniemu.Src.Server.GameServer.Requests.CreateUser.Logic.CreateUserHandler.InitialStageTable();
                if (!string.IsNullOrEmpty(userStage))
                {
                    var have = new HashSet<string>(userStage.Split('*').Select(r => r.Split('|')[0]));
                    var rows = userStage.Split('*').ToList();
                    rows.AddRange(seeded.Split('*').Where(r => !have.Contains(r.Split('|')[0])));
                    seeded = string.Join("*", rows);
                }
                await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized!.Gdkey!, "ywp_user_stage", seeded);
                resdict["ywp_user_stage"] = seeded;
                Console.WriteLine("login: seeded first stage");
            }
            //Set last login time to now
            acc.LastLoginTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            foreach (var kv in resdict)
            {
                var v = kv.Value?.ToString() ?? "null";
                Console.WriteLine($"login表 {kv.Key} 長さ={v.Length} 先頭={v.Substring(0, Math.Min(60, v.Length))}");
            }
            var encryptedRes = NHNCrypt.Logic.NHNCrypt.EncryptResponse(JsonConvert.SerializeObject(resdict));
            ctx.Response.Headers.ContentType = "application/json";
            await ctx.Response.WriteAsync(encryptedRes);

        }
    }
}
