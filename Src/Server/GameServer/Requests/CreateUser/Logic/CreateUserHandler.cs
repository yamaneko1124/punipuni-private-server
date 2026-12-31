using Newtonsoft.Json;
using Puniemu.Src.DataManager.Logic;
using Puniemu.Src.Server.GameServer.DataClasses;
using Puniemu.Src.Server.GameServer.Requests.CreateUser.DataClasses;
using Puniemu.Src.TableParser.DataClasses;
using Puniemu.Src.UserDataManager.DataClasses;
using Puniemu.Src.UserDataManager.Logic;
using Puniemu.Src.TableParser.Logic;
using System.Buffers;
using System.Text;
using Puniemu.Src.Server.GameServer.Logic;
using Puniemu.Src.Server.GameServer.Requests.Init.InitGacha.DataClasses.WibWob;

namespace Puniemu.Src.Server.GameServer.Requests.CreateUser.Logic
{
    public class CreateUserHandler
    {

        // Returns (ywp_user_youkai, ywp_user_youkai_skill, ywp_user_youkai_bonus_effect, ywp_user_dictionary)
        public static async Task<Tuple<string, string, string, string>> CreateUserYoukaiSave(string gdkey)
        {
            var cfg = Puniemu.Src.DataManager.Logic.PuniConfig.Instance;
            if (!cfg.UnlockAllYoukai)
            {
                TableParser<YwpUserYoukai> value = new("");
                TableParser<YwpUserYoukaiSkill> value2 = new("");
                TableParser<YwpUserYoukaiBonusEffect> userBonus = new("");
                long[] initial = { 2157000, 2213000, 2231000, 2235000, 2281000 };
                foreach (var id in initial)
                    await YoukaiManager.AddYoukai(value, id, value2, userBonus, gdkey);
                var dict0 = string.Join("*", initial.Select(id => $"{id}|1|0"));
                return new Tuple<string, string, string, string>(value.ToString(), value2.ToString(), userBonus.ToString(), dict0);
            }
            return BuildAllYoukaiSave(cfg);
        }

        // Bulk-grant every playable youkai from ywp_mst_youkai without the
        // per-youkai mission updates in YoukaiManager.AddYoukai (too slow for
        // ~2700 youkai and missions are not initialized yet at createUser).
        public static Tuple<string, string, string, string> BuildAllYoukaiSave(Puniemu.Src.DataManager.Logic.PuniConfig cfg)
        {
            var gm = DataManager.Logic.DataManager.GameDataManager;
            var mst = new TableParser<YwpMstYoukai>(gm.GetTableStringFromJson("ywp_mst_youkai"));
            var levels = new TableParser<YwpMstYoukaiLevel>(gm.GetTableStringFromJson("ywp_mst_youkai_level"));
            var levelByTypeLevel = new Dictionary<(int, int), YwpMstYoukaiLevel>();
            foreach (var l in levels.Items) levelByTypeLevel[(l.LevelTtype, l.Level)] = l;
            var bonusIds = new HashSet<long>();
            try
            {
                var bonusMst = new TableParser.Logic.TableParser(gm.GetTableStringFromJson("ywp_mst_youkai_bonus_effect"));
                foreach (var row in bonusMst.Table)
                    if (row.Length > 0 && long.TryParse(row[0], out var bid)) bonusIds.Add(bid);
            }
            catch { }

            int skillLevel = Math.Clamp(cfg.YoukaiSkillLevel, 1, 7);
            int[] soulCosts = { 0, 1000, 2000, 4000, 6000, 9000, 12000 };
            int skillPoints = 0;
            for (int i = 1; i < skillLevel; i++) skillPoints += soulCosts[i];
            if (skillLevel >= 7) skillPoints = 34000;
            int skillDenom = skillLevel >= 7 ? 0 : soulCosts[skillLevel];

            var youkai = new TableParser<YwpUserYoukai>("");
            var skill = new TableParser<YwpUserYoukaiSkill>("");
            var bonus = new TableParser<YwpUserYoukaiBonusEffect>("");
            var dictRows = new List<string>();
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            bool levelIsMax = string.Equals(cfg.YoukaiLevel, "max", StringComparison.OrdinalIgnoreCase);
            int fixedLevel = 1;
            if (!levelIsMax) int.TryParse(cfg.YoukaiLevel, out fixedLevel);

            foreach (var m in mst.Items)
            {
                if (!cfg.YoukaiTypes.Contains(m.YoukaiType)) continue;
                if ((int)m.YoukaiRarity < cfg.MinRarity) continue;
                if (m.MaxLevel <= 0) continue;
                int level = levelIsMax ? m.MaxLevel : Math.Clamp(fixedLevel, 1, m.MaxLevel);
                long exp = 0; int denom = 0;
                // ywp_mst_youkai_level rows stop one level below MaxLevel,
                // so fall back to the highest available row for the type.
                YwpMstYoukaiLevel? li = null;
                for (int lv = level; lv >= 1 && li == null; lv--)
                    levelByTypeLevel.TryGetValue((m.LevelType, lv), out li);
                if (li != null)
                {
                    exp = level >= m.MaxLevel ? li.MaxExp : li.BaseExp;
                    denom = level >= m.MaxLevel ? 0 : (li.MaxExp + 1) - li.BaseExp;
                }
                int hp = m.MaxHp > 0 && level >= m.MaxLevel ? m.MaxHp : m.BaseHp;
                int atk = m.MaxAtk > 0 && level >= m.MaxLevel ? m.MaxAtk : m.BaseAtk;
                if (level > 1 && level < m.MaxLevel && m.MaxLevel > 1)
                {
                    hp = m.BaseHp + (int)((long)(m.MaxHp - m.BaseHp) * (level - 1) / (m.MaxLevel - 1));
                    atk = m.BaseAtk + (int)((long)(m.MaxAtk - m.BaseAtk) * (level - 1) / (m.MaxLevel - 1));
                }
                youkai.Items.Add(new YwpUserYoukai
                {
                    YoukaiId = m.YoukaiId, Level = level, Exp = exp, Hp = hp, Atk = atk,
                    ExpDenominator = denom, ExpNumerator = 0, Percentage = 0,
                    IsLockedLevel = 0, BefriendDate = now, BreakLimitCount = 0
                });
                skill.Items.Add(new YwpUserYoukaiSkill
                {
                    YoukaiId = m.YoukaiId, Level = skillLevel, Points = skillPoints,
                    PercentageDenominator = skillDenom, PercentageNumerator = 0, Percentage = 0
                });
                if (bonusIds.Contains(m.YoukaiId))
                    bonus.Items.Add(new YwpUserYoukaiBonusEffect { YoukaiID = m.YoukaiId, BonusEffectLevel = 1, BonusEff2ActivatedFlg = 0, BonusEff3ActivatedFlg = 0 });
                dictRows.Add($"{m.YoukaiId}|1|1");
            }
            Console.WriteLine($"createUser: granted {youkai.Items.Count} youkai (unlockAll, level={cfg.YoukaiLevel}, skill={skillLevel})");
            return new Tuple<string, string, string, string>(
                youkai.ToString(), skill.ToString(), bonus.ToString(), string.Join("*", dictRows));
        }
        public static async Task CreateSave(Dictionary<string, object?> tables, YwpUserData generatedUserData, string gdkey)
        {
            tables.Add("ywp_user_data", generatedUserData);



            // empty tables

            tables.Add("ywp_user_youkai_collect", new List<object> {});
            tables.Add("ywp_user_youkai_intro", new List<object> {});
            tables.Add("ywp_user_goku_youkai_intro_release", new List<object> {});
            tables.Add("ywp_user_goku_story", new List<object> {});
            tables.Add("ywp_user_friend_request_recv", new List<object> {});
            tables.Add("ywp_user_friend", new List<object> {});
            tables.Add("ywp_user_present_box_list", new List<object> {});
            tables.Add("ywp_user_crystal_menu", new List<object> {});
            tables.Add("ywp_user_drive_progress", new List<object> {});
            tables.Add("ywp_user_event_point", new List<object> {});
            tables.Add("ywp_user_event_point_trade", new List<object> {});
            tables.Add("ywp_user_event_ranking_reward", new List<object> {});
            tables.Add("ywp_user_event_tutorial", new List<object> {});
            tables.Add("ywp_user_friend_stage", new List<object> {});
            if (DataManager.Logic.DataManager.IsWibWob) tables.Add("ywp_user_gacha", new List<WibWobUserGachaEntry> { new WibWobUserGachaEntry { GachaType = 3, FeverPctg = 0 } });
            else tables.Add("ywp_user_gacha", new List<object> {});
            tables.Add("ywp_user_medal_point_trade", new List<object> {});
            tables.Add("ywp_user_mini_game_map", new List<object> {});
            tables.Add("ywp_user_mini_game_map_friend", new List<object> {});
            tables.Add("ywp_user_raid_boss", new List<object> {});
            tables.Add("ywp_user_score_attack_reward", new List<object> {});
            tables.Add("ywp_user_stage_rank", new List<object> {});
            tables.Add("ywp_user_stage_relation_progress", new List<object> {});
            tables.Add("ywp_user_steal_progress", new List<object> {});
            tables.Add("ywp_user_league_rank", "");

            // string
            tables.Add("ywp_user_gacha_stamp", "");
            tables.Add("ywp_user_youkai_strong_skill", "");
            tables.Add("ywp_user_youkai_legend_release_history", "");
            tables.Add("ywp_user_treasure_series", "");
            tables.Add("ywp_user_treasure", "");
            tables.Add("ywp_user_shop_item_unlock", "");
            tables.Add("ywp_user_item", $"80101|{Puniemu.Src.DataManager.Logic.PuniConfig.Instance.InitialYPoint}");
            tables.Add("ywp_user_event_progress", "");
            tables.Add("ywp_user_conflate", "");


            // tables

            var selfRank = new FriendRankEntry
            {
                IconId = generatedUserData.IconID,
                PlayerName = generatedUserData.PlayerName,
                TitleId = generatedUserData.CharacterTitleID,
                GetStar = 0,
                UserId = generatedUserData.UserID,
                DicCnt = 0,
                Score = 0,
                YoukaiId = generatedUserData.YoukaiId,
                GetStarModiDt = null,
                HitodamaSendFlg = 1,
                OnedariSendFlg = 1,
                Rank = 1,
                Self = 1,
            };
            tables.Add("ywp_user_friend_star_rank", new List<FriendRankEntry> {selfRank});
            tables.Add("ywp_user_friend_rank", new List<FriendRankEntry> {selfRank});
            tables.Add("ywp_user_friend_dictionary_rank", new List<FriendRankEntry> {selfRank});
            tables.Add("ywp_user_self_rank", new SelfRank(generatedUserData));
            tables.Add("login_stamp", "0|0|0");
            tables.Add("ywp_user_youkai_medal_cnt", "0");
            tables.Add("ywp_user_player_plate", "1");
            tables.Add("ywp_user_player_effect", "1");
            tables.Add("ywp_user_player_codename", "1");

            var youkai = await CreateUserYoukaiSave(gdkey);
            tables.Add("ywp_user_youkai", youkai.Item1);
            tables.Add("ywp_user_youkai_skill", youkai.Item2);
            tables.Add("ywp_user_youkai_bonus_effect", youkai.Item3);
            tables.Add("ywp_user_dictionary", youkai.Item4);

        }
        public static async Task HandleAsync(HttpContext ctx)
        {
            ctx.Request.EnableBuffering();
            var readResult = await ctx.Request.BodyReader.ReadAsync();
            var encRequest = Encoding.UTF8.GetString(readResult.Buffer.ToArray());
            ctx.Request.BodyReader.AdvanceTo(readResult.Buffer.End);
            var requestJsonString = NHNCrypt.Logic.NHNCrypt.DecryptRequest(encRequest);
            var deserialized = JsonConvert.DeserializeObject<CreateUserRequest>(requestJsonString!);
            var acc = await UserDataManager.Logic.UserDataManager.GetAccountFromGdkeyAsync(deserialized.Level5UserID);
            ctx.Response.ContentType = "application/json";
            // in wibwob the title is not gender specific in puni yes
            var title = PlayerTitle.Kun_Little;
            if (!DataManager.Logic.DataManager.IsWibWob) title = (PlayerTitle)deserialized.IconID;
            var generatedUserData = new YwpUserData((PlayerIcon)deserialized.IconID, title, deserialized.PlayerName);
            acc.StartDate = DateTimeOffset.Now.ToUnixTimeMilliseconds();
            generatedUserData.CharacterID = acc.CharacterId;
            generatedUserData.UserID = acc.UserId;
            acc.UserId = generatedUserData.UserID;
            acc.IsDirty = true;
            await UserDataManager.Logic.UserDataManager.UpdateAccountAsync(acc);
            try
            {
                await RegisterDefaultTables(deserialized, generatedUserData, acc.Gdkey);
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
                ctx.Response.StatusCode = 500;
                await ctx.Response.WriteAsync("Internal server error");
                return;
            }
            var createUserResponse = new CreateUserResponse(DataManager.Logic.DataManager.GameDataManager.GamedataCache.TryGetValue("ywp_user_tutorial_list_def", out var tutDef) ? tutDef : "", generatedUserData);
            var marshalledResponse = JsonConvert.SerializeObject(createUserResponse);
            var encryptedResponse = NHNCrypt.Logic.NHNCrypt.EncryptResponse(marshalledResponse);
            await ctx.Response.WriteAsync(encryptedResponse);            
            
        }

        private static async Task RegisterDefaultTables(CreateUserRequest deserialized,YwpUserData generatedUserData, string gdkey)
        {
            Dictionary<string,object?> tables = new Dictionary<string,object?>();
            await CreateSave(tables, generatedUserData, gdkey);

            tables["opening_tutorial_flg"] = false;
            foreach (var userTable in Consts.LOGIN_TABLES_PUNI.Where(x => x.Contains("ywp_user") && x != "ywp_user_data"))
            {
                //initialize with default if exists, else 
                if (tables.ContainsKey(userTable) == true)
                {
                    continue;
                }
                if (DataManager.Logic.DataManager.GameDataManager!.GamedataCache.TryGetValue(userTable+"_def", out var data))
                {
                    object? deserializedDefaultUserTable = null!;
                    try
                    {
                        deserializedDefaultUserTable = JsonConvert.DeserializeObject<object>(data);
                    }
                    catch
                    {
                        deserializedDefaultUserTable = data;
                    }

                    tables.Add(userTable, deserializedDefaultUserTable!);
                }
                else
                {
                    // No *_def resource shipped: use a synthesized default
                    // (see DefaultUserTable). Real defs dropped into
                    // Resources/ take precedence via the branch above.
                    tables.Add(userTable, DefaultUserTable(userTable));
                }
            }
            await UserDataManager.Logic.UserDataManager.SetEntireUserData(deserialized.Level5UserID, tables!);
        }
    

        public static int[] InitialMapIds()
        {
            var ids = new List<int> { 1001, 1901 };
            for (int i = 5001; i <= 5054; i++) ids.Add(i);
            for (int i = 5101; i <= 5128; i++) ids.Add(i);
            ids.Add(30301); ids.Add(80021);
            return ids.ToArray();
        }
        public static string InitialMapTable() => string.Join("*", InitialMapIds().Select(id => $"{id}|1|0"));
        public static string InitialStageTable() => string.Join("*", InitialMapIds().Select(id => $"{(long)id * 1000 + 1}|0|0|0|0|0|0|0"));
        // Synthesized initial values for user tables whose *_def resource is
        // not available. Table-string tables default to empty unless a
        // sensible seed is known; JSON-list tables default to [].
        static string HistDaily(int cols) => string.Join("*", Enumerable.Range(0,7).Select(d => DateTime.Now.Date.AddDays(d-6).ToString("yyyy-MM-dd 00:00:00") + string.Concat(Enumerable.Repeat("|0", cols))));
        static string HistTotal() => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + string.Concat(Enumerable.Repeat("|0|2000-01-01 00:00:00", 5)) + "|0|0|2000-01-01 00:00:00|0|0";
        static string UserEvent()
        {
            var rows = new System.Collections.Generic.List<string> { @"52\|0\|1\|0\|0\|0\|0\|2037-01-01 00:00:00\|\|401|80101|0|0" };
            for (int i = 402; i <= 460; i++) rows.Add($"{i}|80101|0|0");
            return string.Join("*", rows);
        }
        public static object? DefaultUserTable(string table)
        {
            switch (table)
            {
                case "ywp_user_tutorial_list":
                    try {
                        var tut = Newtonsoft.Json.Linq.JObject.Parse(DataManager.Logic.DataManager.GameDataManager!.GamedataCache["ywp_mst_tutorial"]);
                        var rows = tut["data"]!.Select(t => $"{t["tutorialType"]}|{t["tutorialId"]}|{((int)t["tutorialType"]==1 && (int)t["tutorialId"]==1000 ? 1 : 0)}");
                        return string.Join("*", rows);
                    } catch { return ""; }
                case "ywp_user_dictionary": return "";
                case "ywp_user_map": return InitialMapTable();
                case "ywp_user_youkai_deck": return "1|2235000|2231000|2157000|2213000|2281000|1|10101";
                case "ywp_user_player_icon": return "1*2";
                case "ywp_user_player_title": return "1*2";
                case "ywp_user_icon_budge": return "9000|10*5|1*2000|0*10|1*9004|12*9011|0*9012|0*9013|0*9014|0*9015|0*9026|1*9027|1";
                case "ywp_user_menufunc": return "1|0*15|0*2|0*3|0*4|0*2012|0*5|0*6|0*7|0*10|0*2014|0*2000|1*2010|0*2009|0*2008|0*2007|0*2002|1*2003|1*2001|1*8|0*2005|1*2004|1*9|0*11|0*12|0*14|0*16|0*17|0*18|0*2006|0";
                case "ywp_user_mission": return "";
                case "ywp_user_stage": return InitialStageTable();
                case "ywp_user_shop_item_remain_cnt": return "20501|0*20502|0*20503|0*20506|0*10304|0*10104|0*10105|0";
                case "ywp_user_hist_total": return HistTotal();
                case "ywp_user_hist_youkai_daily": return HistDaily(12);
                case "ywp_user_hist_youkai_total": return string.Join("*", Enumerable.Range(1,8).Select(i => $"{i}|0|2000-01-01 00:00:00|0|0"));
                case "ywp_user_hist_puzzle_daily": return HistDaily(13);
                case "ywp_user_hist_puzzle_weekly": return "0|0*0|0*0|0*0|0";
                case "ywp_user_event": return UserEvent();
                case "ywp_user_event_condition": return Newtonsoft.Json.Linq.JArray.Parse("[{\"eventId\":1386,\"progress\":\"1|0|0*2|0|0*3|0|0*4|0|0*5|0|0*6|0|0\",\"eventNo\":0}]");
                case "ywp_user_ads_play": return Newtonsoft.Json.Linq.JArray.Parse("[{\"playCnt\":2,\"adsType\":1,\"remainSec\":0},{\"playCnt\":2,\"adsType\":2,\"remainSec\":0}]");
                case "ywp_user_watch": return Newtonsoft.Json.Linq.JArray.Parse("[{\"watchStatus\":1,\"watchId\":10101,\"equipFlg\":1,\"readFlg\":1},{\"watchStatus\":10,\"watchId\":10201,\"equipFlg\":0,\"readFlg\":0}]");
                case "ywp_user_score_attack_point_trade": return Newtonsoft.Json.Linq.JObject.Parse("{\"point\":0,\"tradeList\":[]}");
                default: return "";
            }
        }
    }
}
