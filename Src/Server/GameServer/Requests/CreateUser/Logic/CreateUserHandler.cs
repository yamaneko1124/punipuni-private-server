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

        // Master rows whose deck-screen rendering values are outside the
        // normal distribution: width/height 0 (おぼろ入道・暗闇の雲) and
        // big-size 999 collab forms. Granting them is a deck-crash suspect,
        // so all-unlock grants and login repair exclude them.
        public static bool IsDeckSafe(YwpMstYoukai m) =>
            m.Width > 0 && m.Height > 0 && m.YoukaiSize != 999;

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
            // Youkai with no dictionary entry / no skill master row are not
            // normally ownable (event boss forms etc.); granting them makes
            // the deck screen crash when it looks up skill/icon data.
            var skillIds = new HashSet<long>();
            try
            {
                var skillMst = new TableParser.Logic.TableParser(gm.GetTableStringFromJson("ywp_mst_youkai_skill"));
                foreach (var row in skillMst.Table)
                    if (row.Length > 0 && long.TryParse(row[0], out var sid)) skillIds.Add(sid);
            }
            catch { }
            var bonusIds = new HashSet<long>();
            try
            {
                var bonusMst = new TableParser.Logic.TableParser(gm.GetTableStringFromJson("ywp_mst_youkai_bonus_effect"));
                foreach (var row in bonusMst.Table)
                    if (row.Length > 0 && long.TryParse(row[0], out var bid)) bonusIds.Add(bid);
            }
            catch { }

            // Grant rows in exactly the normal-grant form
            // (YoukaiManager.AddYoukai): level 1, exp 0, base hp/atk,
            // ExpDenominator = level-1 MaxExp, numerator/percentage 0,
            // skill level 1 / points 0 / denominator 1000. Level-max /
            // skill-7 grant rows (percentage 100, numerator=denominator)
            // crashed the deck screen even at limit 10, while the
            // initial-5 normal-grant account does not. Raising level /
            // skill afterwards is done from the admin page.
            var youkai = new TableParser<YwpUserYoukai>("");
            var skill = new TableParser<YwpUserYoukaiSkill>("");
            var bonus = new TableParser<YwpUserYoukaiBonusEffect>("");
            var dictRows = new List<string>();
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var seenIds = new HashSet<long>();
            long grantIndex = 0;
            long skipped = 0;
            // The default deck references these 5; a capped/offset grant
            // that omits them leaves the deck pointing at unowned youkai.
            // Always grant them first, in the same order as the
            // initial-only account (in addition to the limit window).
            long[] initialIds = { 2157000, 2213000, 2231000, 2235000, 2281000 };
            var ordered = mst.Items.OrderBy(x => x.DictionaryId).ToList();
            var byId = new Dictionary<long, YwpMstYoukai>();
            foreach (var m0 in ordered) byId[m0.YoukaiId] = m0;
            var grantOrder = initialIds.Where(id => byId.ContainsKey(id)).Select(id => byId[id])
                .Concat(ordered.Where(x => !initialIds.Contains(x.YoukaiId)));
            foreach (var m in grantOrder)
            {
                if (!cfg.YoukaiTypes.Contains(m.YoukaiType)) continue;
                if ((int)m.YoukaiRarity < cfg.MinRarity) continue;
                if (m.MaxLevel <= 0) continue;
                if (m.DictionaryId <= 0) continue;
                if (skillIds.Count > 0 && !skillIds.Contains(m.YoukaiId)) continue;
                if (m.BaseHp <= 0 || m.BaseAtk <= 0) continue;
                if (!IsDeckSafe(m)) continue;
                bool isInitial = initialIds.Contains(m.YoukaiId);
                if (!isInitial && skipped < cfg.UnlockAllOffset) { skipped++; continue; }
                if (!isInitial && cfg.UnlockAllLimit > 0 && youkai.Items.Count - initialIds.Length >= cfg.UnlockAllLimit) break;
                if (!seenIds.Add(m.YoukaiId)) continue;
                int denom = levelByTypeLevel.TryGetValue((m.LevelType, 1), out var li1) ? (li1.MaxExp + 1) - li1.BaseExp : 1;
                youkai.Items.Add(new YwpUserYoukai
                {
                    YoukaiId = m.YoukaiId, Level = 1, Exp = 0, Hp = m.BaseHp, Atk = m.BaseAtk,
                    ExpDenominator = denom, ExpNumerator = 0, Percentage = 0,
                    IsLockedLevel = 0, BefriendDate = now - 100000 + grantIndex++, BreakLimitCount = 0
                });
                skill.Items.Add(new YwpUserYoukaiSkill
                {
                    YoukaiId = m.YoukaiId, Level = 1, Points = 0,
                    PercentageDenominator = 1000, PercentageNumerator = 0, Percentage = 0
                });
                if (bonusIds.Contains(m.YoukaiId))
                    bonus.Items.Add(new YwpUserYoukaiBonusEffect { YoukaiID = m.YoukaiId, BonusEffectLevel = 1, BonusEff2ActivatedFlg = 0, BonusEff3ActivatedFlg = 0 });
                dictRows.Add($"{m.YoukaiId}|1|0");
            }
            Console.WriteLine($"createUser: granted {youkai.Items.Count} youkai (unlockAll, normal-grant form level1/skill1)");
            return new Tuple<string, string, string, string>(
                youkai.ToString(), skill.ToString(), bonus.ToString(), string.Join("*", dictRows));
        }

        // Repair owned-youkai tables of existing accounts (all-unlock grants
        // included un-ownable youkai: dictionaryId 0 / no skill master row,
        // which crash the deck screen; also dedupe, clamp levels, fix
        // hp/atk 0, and make skill/bonus/dictionary rows correspond 1:1).
        // Returns (youkai, skill, bonus, dictionary, changed).
        public static Tuple<string, string, string, string, bool> RepairYoukaiTables(
            string? youkaiStr, string? skillStr, string? bonusStr, string? dictStr)
        {
            var gm = DataManager.Logic.DataManager.GameDataManager;
            var mst = new TableParser<YwpMstYoukai>(gm.GetTableStringFromJson("ywp_mst_youkai"));
            var byId = new Dictionary<long, YwpMstYoukai>();
            foreach (var m in mst.Items) byId[m.YoukaiId] = m;
            HashSet<long> MasterIds(string table)
            {
                var set = new HashSet<long>();
                try
                {
                    var t = new TableParser.Logic.TableParser(gm.GetTableStringFromJson(table));
                    foreach (var row in t.Table)
                        if (row.Length > 0 && long.TryParse(row[0], out var id)) set.Add(id);
                }
                catch { }
                return set;
            }
            var skillIds = MasterIds("ywp_mst_youkai_skill");
            var bonusIds = MasterIds("ywp_mst_youkai_bonus_effect");
            bool Ownable(long id) => byId.TryGetValue(id, out var m)
                && m.DictionaryId > 0 && m.MaxLevel > 0 && IsDeckSafe(m)
                && (skillIds.Count == 0 || skillIds.Contains(id));

            string[] Rows(string? str) => string.IsNullOrEmpty(str)
                ? Array.Empty<string>() : str.Split('*', StringSplitOptions.RemoveEmptyEntries);

            var levelByTypeLevel = new Dictionary<(int, int), YwpMstYoukaiLevel>();
            try
            {
                var levels = new TableParser<YwpMstYoukaiLevel>(gm.GetTableStringFromJson("ywp_mst_youkai_level"));
                foreach (var l in levels.Items) levelByTypeLevel[(l.LevelTtype, l.Level)] = l;
            }
            catch { }
            var owned = new List<string[]>();
            var ownedIds = new HashSet<long>();
            var seenDates = new HashSet<long>();
            long repairNow = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            foreach (var r in Rows(youkaiStr))
            {
                var f = r.Split('|');
                if (f.Length < 11 || !long.TryParse(f[0], out var id)) continue;
                if (!Ownable(id) || !ownedIds.Add(id)) continue;
                var m = byId[id];
                int level = int.TryParse(f[1], out var lv) ? Math.Clamp(lv, 1, m.MaxLevel) : 1;
                f[1] = level.ToString();
                int maxHp = m.MaxHp > 0 ? m.MaxHp : m.BaseHp;
                int maxAtk = m.MaxAtk > 0 ? m.MaxAtk : m.BaseAtk;
                int hp = level >= m.MaxLevel ? maxHp
                    : m.BaseHp + (int)((long)(maxHp - m.BaseHp) * (level - 1) / Math.Max(1, m.MaxLevel - 1));
                int atk = level >= m.MaxLevel ? maxAtk
                    : m.BaseAtk + (int)((long)(maxAtk - m.BaseAtk) * (level - 1) / Math.Max(1, m.MaxLevel - 1));
                if (!int.TryParse(f[3], out var curHp) || curHp <= 0 || curHp > Math.Max(1, maxHp)) f[3] = Math.Max(1, hp).ToString();
                if (!int.TryParse(f[4], out var curAtk) || curAtk <= 0 || curAtk > Math.Max(1, maxAtk)) f[4] = Math.Max(1, atk).ToString();
                // Exp bar must never have denominator 0 (deck screen divides
                // by it; all-unlock grants were level-max with 0/0/0).
                YwpMstYoukaiLevel? li = null;
                for (int lv2 = level; lv2 >= 1 && li == null; lv2--)
                    levelByTypeLevel.TryGetValue((m.LevelType, lv2), out li);
                if (li != null)
                {
                    int denom = Math.Max(1, (li.MaxExp + 1) - li.BaseExp);
                    if (level >= m.MaxLevel)
                    {
                        // Normal progression to max level leaves the exp
                        // bar at 0/0/0 (MoneyExpManager), not 100%.
                        f[2] = li.MaxExp.ToString();
                        f[5] = "0"; f[6] = "0"; f[7] = "0";
                    }
                    else
                    {
                        if (!long.TryParse(f[2], out var curExp) || curExp < li.BaseExp || curExp > li.MaxExp)
                            f[2] = li.BaseExp.ToString();
                        f[5] = denom.ToString();
                        long numer = Math.Clamp(long.Parse(f[2]) - li.BaseExp, 0, denom);
                        f[6] = numer.ToString();
                        f[7] = ((int)(numer * 100 / denom)).ToString();
                    }
                }
                if (f[8] != "0" && f[8] != "1") f[8] = "0";
                // Stagger duplicate befriend timestamps.
                if (!long.TryParse(f[9], out var bdate) || bdate <= 0) bdate = repairNow;
                while (!seenDates.Add(bdate)) bdate -= 1000;
                f[9] = bdate.ToString();
                if (!int.TryParse(f[10], out var blc) || blc < 0) f[10] = "0";
                owned.Add(f.Take(11).ToArray());
            }

            // Deck references the initial 5; capped grants used to omit
            // some of them. Add any missing ones in normal-grant form.
            foreach (var initId in new long[] { 2157000, 2213000, 2231000, 2235000, 2281000 })
            {
                if (ownedIds.Contains(initId) || !byId.TryGetValue(initId, out var im)) continue;
                ownedIds.Add(initId);
                YwpMstYoukaiLevel? ili = null;
                levelByTypeLevel.TryGetValue((im.LevelType, 1), out ili);
                int idenom = ili != null ? (ili.MaxExp + 1) - ili.BaseExp : 1;
                long idate = repairNow;
                while (!seenDates.Add(idate)) idate -= 1000;
                owned.Add(new[] { initId.ToString(), "1", "0", im.BaseHp.ToString(), im.BaseAtk.ToString(),
                    idenom.ToString(), "0", "0", "0", idate.ToString(), "0" });
            }

            var skillRows = new List<string[]>();
            var skillSeen = new HashSet<long>();
            foreach (var r in Rows(skillStr))
            {
                var f = r.Split('|');
                if (f.Length < 6 || !long.TryParse(f[0], out var id)) continue;
                if (!ownedIds.Contains(id) || !skillSeen.Add(id)) continue;
                int slv = int.TryParse(f[1], out var v) ? Math.Clamp(v, 1, 7) : 1;
                f[1] = slv.ToString();
                int[] soulCosts = { 0, 1000, 2000, 4000, 6000, 9000, 12000 };
                if (!int.TryParse(f[2], out var pts) || pts < 0) pts = 0;
                if (slv >= 7)
                {
                    // Normal progression to skill 7 leaves the bar at
                    // 0/0/0 (AddYoukaiSkill), not 12000/12000.
                    f[2] = "34000"; f[3] = "0"; f[4] = "0"; f[5] = "0";
                }
                else
                {
                    int denom = soulCosts[slv];
                    int cum = 0; for (int i = 1; i < slv; i++) cum += soulCosts[i];
                    int numer = Math.Clamp(pts - cum, 0, denom);
                    f[2] = pts.ToString(); f[3] = denom.ToString();
                    f[4] = numer.ToString(); f[5] = ((int)((long)numer * 100 / denom)).ToString();
                }
                skillRows.Add(f.Take(6).ToArray());
            }
            foreach (var id in ownedIds)
                if (skillSeen.Add(id))
                    skillRows.Add(new[] { id.ToString(), "1", "0", "1000", "0", "0" });

            var bonusRows = new List<string[]>();
            var bonusSeen = new HashSet<long>();
            foreach (var r in Rows(bonusStr))
            {
                var f = r.Split('|');
                if (f.Length < 4 || !long.TryParse(f[0], out var id)) continue;
                if (!ownedIds.Contains(id) || !bonusIds.Contains(id) || !bonusSeen.Add(id)) continue;
                if (!int.TryParse(f[1], out var blv) || blv < 1) f[1] = "1";
                if (f[2] != "0" && f[2] != "1") f[2] = "0";
                if (f[3] != "0" && f[3] != "1") f[3] = "0";
                bonusRows.Add(f.Take(4).ToArray());
            }

            foreach (var id in ownedIds)
                if (bonusIds.Contains(id) && bonusSeen.Add(id))
                    bonusRows.Add(new[] { id.ToString(), "1", "0", "0" });

            var dictRows = new List<string>();
            var dictSeen = new HashSet<long>();
            foreach (var r in Rows(dictStr))
            {
                var f = r.Split('|');
                if (f.Length < 3 || !long.TryParse(f[0], out var id)) continue;
                if (!Ownable(id) || !dictSeen.Add(id)) continue;
                dictRows.Add(ownedIds.Contains(id) ? $"{id}|1|0" : $"{id}|{f[1]}|{f[2]}");
            }
            foreach (var id in ownedIds)
                if (dictSeen.Add(id)) dictRows.Add($"{id}|1|0");

            string Join(List<string[]> rows) => string.Join("*", rows.Select(f => string.Join("|", f)));
            var result = new Tuple<string, string, string, string, bool>(
                Join(owned), Join(skillRows), Join(bonusRows), string.Join("*", dictRows), false);
            bool changed = result.Item1 != (youkaiStr ?? "") || result.Item2 != (skillStr ?? "")
                || result.Item3 != (bonusStr ?? "") || result.Item4 != (dictStr ?? "");
            return new Tuple<string, string, string, string, bool>(
                result.Item1, result.Item2, result.Item3, result.Item4, changed);
        }


        // G技 (strong skill) ownership: ywp_user_youkai_strong_skill was
        // always created empty and never populated, so sSkillLv was 0 in
        // gameStart and G技 could not be used (and G技 holders' 必殺 did
        // nothing). Row form mirrors the normal skill table:
        // youkaiId|level|points|denominator|numerator|percentage.
        public static HashSet<long> StrongSkillIds()
        {
            var set = new HashSet<long>();
            try
            {
                var t = new TableParser.Logic.TableParser(
                    DataManager.Logic.DataManager.GameDataManager.GetTableStringFromJson("ywp_mst_youkai_strong_skill"));
                foreach (var row in t.Table)
                    if (row.Length > 0 && long.TryParse(row[0], out var id)) set.Add(id);
            }
            catch { }
            return set;
        }

        public static string BuildStrongSkillTable(IEnumerable<long> ownedIds)
        {
            var strong = StrongSkillIds();
            return string.Join("*", ownedIds.Where(id => strong.Contains(id))
                .Select(id => $"{id}|1|0|1000|0|0"));
        }

        // Merge missing G技 rows for owned youkai, keeping existing levels.
        public static string RepairStrongSkillTable(string? ownedStr, string? existingStr)
        {
            var strong = StrongSkillIds();
            var rows = new Dictionary<long, string>();
            if (!string.IsNullOrEmpty(existingStr))
                foreach (var r in existingStr.Split('*', StringSplitOptions.RemoveEmptyEntries))
                {
                    var f = r.Split('|');
                    if (f.Length >= 2 && long.TryParse(f[0], out var id) && strong.Contains(id))
                        rows[id] = f.Length >= 6 ? r : $"{id}|{f[1]}|0|1000|0|0";
                }
            var ordered = new List<string>();
            if (!string.IsNullOrEmpty(ownedStr))
                foreach (var r in ownedStr.Split('*', StringSplitOptions.RemoveEmptyEntries))
                {
                    var f = r.Split('|');
                    if (f.Length == 0 || !long.TryParse(f[0], out var id) || !strong.Contains(id)) continue;
                    ordered.Add(rows.TryGetValue(id, out var row) ? row : $"{id}|1|0|1000|0|0");
                }
            return string.Join("*", ordered);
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
            tables.Add("ywp_user_youkai_strong_skill", RepairStrongSkillTable(youkai.Item1, ""));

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
        // Event conditions for every event in the master (was hard-coded
        // to event 1386, so newer events never appeared for the account).
        public static Newtonsoft.Json.Linq.JArray EventCondition()
        {
            var arr = new Newtonsoft.Json.Linq.JArray();
            try {
                var evs = Newtonsoft.Json.Linq.JArray.Parse(DataManager.Logic.DataManager.GameDataManager!.GamedataCache["ywp_mst_event"]);
                foreach (var e in evs)
                    arr.Add(new Newtonsoft.Json.Linq.JObject { ["eventId"] = e["eventId"], ["progress"] = "1|0|0*2|0|0*3|0|0*4|0|0*5|0|0*6|0|0", ["eventNo"] = 0 });
            } catch { }
            return arr;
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
                case "ywp_user_event_condition": return EventCondition();
                case "ywp_user_ads_play": return Newtonsoft.Json.Linq.JArray.Parse("[{\"playCnt\":2,\"adsType\":1,\"remainSec\":0},{\"playCnt\":2,\"adsType\":2,\"remainSec\":0}]");
                case "ywp_user_watch": return Newtonsoft.Json.Linq.JArray.Parse("[{\"watchStatus\":1,\"watchId\":10101,\"equipFlg\":1,\"readFlg\":1},{\"watchStatus\":10,\"watchId\":10201,\"equipFlg\":0,\"readFlg\":0}]");
                case "ywp_user_score_attack_point_trade": return Newtonsoft.Json.Linq.JObject.Parse("{\"point\":0,\"tradeList\":[]}");
                default: return "";
            }
        }
    }
}
