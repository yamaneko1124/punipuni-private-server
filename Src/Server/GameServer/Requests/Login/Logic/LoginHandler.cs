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
            // Merge event conditions for events added to the master after
            // the account was created (existing progress is kept).
            try {
                var ecCur = await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<object>(deserialized.Gdkey, "ywp_user_event_condition");
                var ecArr = ecCur is Newtonsoft.Json.Linq.JArray ja ? ja : Newtonsoft.Json.Linq.JArray.Parse(ecCur?.ToString() ?? "[]");
                var have = new System.Collections.Generic.HashSet<int>(ecArr.Select(x => (int?)x["eventId"] ?? 0));
                bool ecChanged = false;
                foreach (var e in Puniemu.Src.Server.GameServer.Requests.CreateUser.Logic.CreateUserHandler.EventCondition())
                    if (!have.Contains((int)e["eventId"]!)) { ecArr.Add(e); ecChanged = true; }
                if (ecChanged) await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_event_condition", ecArr);
            } catch { }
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
            if (!string.IsNullOrEmpty(tutStr) && tutStr.Split('*').Any(r => r.Split('|').Length >= 4))
            {
                // Rows were saved 4-wide (firstClear leaked in as a column).
                // Trim to official 3 fields, preserving status: forcing
                // 1|1000 back to 1 here undid opening progress every login.
                var fixedTut = string.Join("*", tutStr.Split('*').Select(r => { var f=r.Split('|'); return f.Length>=3 ? $"{f[0]}|{f[1]}|{f[2]}" : r; }));
                await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_tutorial_list", fixedTut);
                tutStr = fixedTut;
                Console.WriteLine("login: tutorial_list 4 fields -> 3 fields");
            }
            // Rescue: recompute menu/tutorial unlocks from cleared stages.
            // Menus open on the befriend gameEnd of 1-4/1-6/1-8/1-12; accounts
            // that cleared those while unlock data was missing stay locked
            // forever otherwise. Only ever raise flags.
            {
                var stageStr = await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(deserialized.Gdkey, "ywp_user_stage") ?? "";
                var cleared = new HashSet<string>(stageStr.Split('*')
                    .Select(r => r.Split('|'))
                    .Where(f => f.Length >= 2 && f[1] == "1")
                    .Select(f => f[0]));
                var menuStages = new[] { (1, "1001004"), (2, "1001006"), (4, "1001008"), (3, "1001012") };
                var mfNow = await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(deserialized.Gdkey, "ywp_user_menufunc") ?? "";
                var mfRows = mfNow.Split('*').Select(r => r.Split('|')).Where(f => f.Length >= 2).ToList();
                bool mfChanged = false;
                foreach (var (menuId, stageId) in menuStages)
                {
                    if (!cleared.Contains(stageId)) continue;
                    var row = mfRows.FirstOrDefault(f => f[0] == menuId.ToString());
                    if (row == null) { mfRows.Add(new[] { menuId.ToString(), "1" }); mfChanged = true; }
                    else if (row[1] != "1") { row[1] = "1"; mfChanged = true; }
                }
                if (mfChanged)
                {
                    await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_menufunc",
                        string.Join("*", mfRows.Select(f => string.Join("|", f))));
                    Console.WriteLine("login: rescued menufunc unlocks from cleared stages");
                }
                if (!string.IsNullOrEmpty(tutStr))
                {
                    var tutRows = tutStr.Split('*').Select(r => r.Split('|')).Where(f => f.Length >= 3).ToList();
                    bool tutChanged = false;
                    void RaiseTut(string type, string id, int status)
                    {
                        var row = tutRows.FirstOrDefault(f => f[0] == type && f[1] == id);
                        if (row == null) { tutRows.Add(new[] { type, id, status.ToString() }); tutChanged = true; }
                        else if (int.TryParse(row[2], out var cur) && cur < status) { row[2] = status.ToString(); tutChanged = true; }
                    }
                    // Repair type-2 rows saved as 2 (completion is 1;
                    // 2 made deck/gacha explanations repeat every time).
                    foreach (var row in tutRows)
                        if (row[0] == "2" && int.TryParse(row[2], out var tv) && tv > 1) { row[2] = "1"; tutChanged = true; }
                    foreach (var (menuId, stageId) in menuStages)
                        if (cleared.Contains(stageId)) RaiseTut("2", menuId.ToString(), 1);
                    // Opening 1|1000: 1-1..1-4 -> 3..6, 1-5 -> 8 (deckEdit 6->7
                    // happens in its handler; 1000 completion is client-sent).
                    var opening = new[] { ("1001001", 3), ("1001002", 4), ("1001003", 5), ("1001004", 6), ("1001005", 8) };
                    foreach (var (stageId, status) in opening)
                        if (cleared.Contains(stageId)) RaiseTut("1", "1000", status);
                    if (tutChanged)
                    {
                        await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_tutorial_list",
                            string.Join("*", tutRows.Select(f => string.Join("|", f))));
                        Console.WriteLine("login: rescued tutorial flags from cleared stages");
                    }
                    // Opening done once 1-5 is cleared (status 8) or any
                    // later stage is cleared: persist openingTutorialFlg so
                    // the client stops replaying the opening tutorial.
                    var openingRow = tutRows.FirstOrDefault(f => f[0] == "1" && f[1] == "1000");
                    int openingStatus = openingRow != null && int.TryParse(openingRow[2], out var os) ? os : 0;
                    bool progressed = cleared.Any(s => long.TryParse(s, out var sid) && sid >= 1001005 && sid < 1002000);
                    if (openingStatus >= 8 || progressed)
                    {
                        await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "opening_tutorial_flg", 1);
                        // Opening done: deck/gacha explanations are done too.
                        RaiseTut("2", "1", 1);
                        RaiseTut("2", "2", 1);
                        if (tutChanged)
                            await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_tutorial_list",
                                string.Join("*", tutRows.Select(f => string.Join("|", f))));
                    }
                }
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
            // Repair owned-youkai tables (all-unlock grants included
            // un-ownable youkai that crash the deck screen).
            try
            {
                var rep = Puniemu.Src.Server.GameServer.Requests.CreateUser.Logic.CreateUserHandler.RepairYoukaiTables(
                    await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(deserialized.Gdkey, "ywp_user_youkai"),
                    await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(deserialized.Gdkey, "ywp_user_youkai_skill"),
                    await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(deserialized.Gdkey, "ywp_user_youkai_bonus_effect"),
                    await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(deserialized.Gdkey, "ywp_user_dictionary"));
                if (rep.Item5)
                {
                    await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_youkai", rep.Item1);
                    await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_youkai_skill", rep.Item2);
                    await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_youkai_bonus_effect", rep.Item3);
                    await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_dictionary", rep.Item4);
                    Console.WriteLine("login: repaired youkai tables (removed un-ownable / fixed rows)");
                }
            }
            catch (Exception ex) { Console.WriteLine($"login: youkai repair skipped: {ex.Message}"); }
            // G技 ownership rows were never populated; backfill on login.
            try
            {
                var ownedNow = await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(deserialized.Gdkey, "ywp_user_youkai");
                var strongNow = await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(deserialized.Gdkey, "ywp_user_youkai_strong_skill");
                var strongFixed = Puniemu.Src.Server.GameServer.Requests.CreateUser.Logic.CreateUserHandler.RepairStrongSkillTable(ownedNow, strongNow);
                if (strongFixed != (strongNow ?? ""))
                {
                    await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(deserialized.Gdkey, "ywp_user_youkai_strong_skill", strongFixed);
                    Console.WriteLine("login: backfilled G技 (strong skill) rows");
                }
            }
            catch (Exception ex) { Console.WriteLine($"login: strong skill repair skipped: {ex.Message}"); }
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
