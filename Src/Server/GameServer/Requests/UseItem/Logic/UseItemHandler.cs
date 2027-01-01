using Newtonsoft.Json;
using Puniemu.Src.Server.GameServer.DataClasses;
using Puniemu.Src.Server.GameServer.Logic;
using Puniemu.Src.Server.GameServer.Requests.UseItem.DataClasses;
using Puniemu.Src.TableParser.DataClasses;
using Puniemu.Src.TableParser.Logic;
using Puniemu.Src.UserDataManager.Logic;
using System.Buffers;
using System.Text;

namespace Puniemu.Src.Server.GameServer.Requests.UseItem.Logic
{
    public class UseItemHandler
    {
        private static async Task MsgBox(HttpContext ctx, string msg, string title = "Error")
        {
            var err = new MsgBoxResponse(msg, title);
            await ctx.Response.WriteAsync(
                NHNCrypt.Logic.NHNCrypt.EncryptResponse(JsonConvert.SerializeObject(err)));
        }

        public static async Task HandleAsync(HttpContext ctx)
        {
            ctx.Response.ContentType = "application/json";
            try
            {
                ctx.Request.EnableBuffering();
                var readResult = await ctx.Request.BodyReader.ReadAsync();
                var encRequest = Encoding.UTF8.GetString(readResult.Buffer.ToArray());
                ctx.Request.BodyReader.AdvanceTo(readResult.Buffer.End);
                var requestJsonString = NHNCrypt.Logic.NHNCrypt.DecryptRequest(encRequest);
                var req = JsonConvert.DeserializeObject<UseItemRequest>(requestJsonString!);
                if (string.IsNullOrEmpty(req.Level5UserID))
                {
                    await MsgBox(ctx, "Invalid request.");
                    return;
                }
                var gdkey = req.Level5UserID;

                var mstItem = new TableParser<YwpMstItem>(
                    DataManager.Logic.DataManager.GameDataManager.GetTableStringFromJson("ywp_mst_item"));
                var itemInfo = mstItem.Items.FirstOrDefault(x => x.ItemID == req.ItemID);
                if (itemInfo == null)
                {
                    Console.WriteLine($"useItem: unknown itemId={req.ItemID}");
                    await MsgBox(ctx, "Error while fetching data for item.");
                    return;
                }
                Console.WriteLine($"useItem: itemId={req.ItemID} type={(int)itemInfo.ItemType} youkaiId={req.YoukaiID} cnt={req.EffectiveCnt}");

                async Task<string> Table(string name) =>
                    await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(gdkey, name) ?? "";

                var response = new UseItemResponse { ItemType = itemInfo.ItemType };
                // Official form: these tables are strings, never null.
                response.YwpUserIconBudge = await Table("ywp_user_icon_budge");
                response.YwpUserDictionary = await Table("ywp_user_dictionary");
                var userBonus = new TableParser<YwpUserYoukaiBonusEffect>(await Table("ywp_user_youkai_bonus_effect"));
                var userYoukaiSkill = new TableParser<YwpUserYoukaiSkill>(await Table("ywp_user_youkai_skill"));
                var userYoukai = new TableParser<YwpUserYoukai>(await Table("ywp_user_youkai"));
                var userItem = new TableParser<YwpUserItem>(await Table("ywp_user_item"));
                var strongStr = await Table("ywp_user_youkai_strong_skill");

                var svc = new UseItemService(req.ItemID, req.YoukaiID, req.EffectiveCnt,
                    userItem, userYoukai, userYoukaiSkill, itemInfo, userBonus);

                // youkaiExp is set only for exp items (1, 28), youkaiSkillExp
                // only for soult items (3); both stay null otherwise, which
                // matches the captured official-shaped response.
                switch (itemInfo.ItemType)
                {
                    case ItemType.Exporb:
                        response.YoukaiExp = await svc.UseExporb(gdkey);
                        break;
                    case ItemType.SodateTicket:
                        response.YoukaiExp = svc.UseSodateTicket();
                        break;
                    case ItemType.SoultBooster:
                        response.YoukaiSkillExp = svc.UseSoultBooster();
                        break;
                    case ItemType.BonusEffectBooster:
                        svc.UseBonusEffectBooster();
                        break;
                    case ItemType.StrongSkillBooster:
                        strongStr = svc.UseStrongSkill(strongStr, teach: false);
                        break;
                    case ItemType.StrongSkillBook:
                        strongStr = svc.UseStrongSkill(strongStr, teach: true);
                        break;
                    case ItemType.Skill2Book:
                    case ItemType.Skill2RerollBook:
                        svc.UseSkill2Book();
                        break;
                    case ItemType.MapWarpItem:
                    case ItemType.WatchBook:
                        svc.SpendOnly();
                        await UnlockMap(gdkey, itemInfo.ItemParam);
                        break;
                    default:
                        // Timed items (14/18/19), rank-up (29) and every
                        // non-menu type if it ever arrives here: spend and
                        // return the updated tables. The client applies
                        // timed effects from itemType + master params.
                        svc.SpendOnly();
                        break;
                }

                response.YwpUserYoukai = userYoukai.ToString();
                response.YwpUserYoukaiSkill = userYoukaiSkill.ToString();
                response.YwpUserItem = userItem.ToString();
                response.YwpUserBonusEff = userBonus.ToString();
                response.YwpUserYoukaiStrongSkill = strongStr;

                
                await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(gdkey, "ywp_user_item", response.YwpUserItem);
                await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(gdkey, "ywp_user_youkai", response.YwpUserYoukai);
                await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(gdkey, "ywp_user_youkai_skill", response.YwpUserYoukaiSkill);
                await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(gdkey, "ywp_user_youkai_bonus_effect", response.YwpUserBonusEff);
                await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(gdkey, "ywp_user_youkai_strong_skill", response.YwpUserYoukaiStrongSkill);

                try
                {
                    await MissionManager.UpdateProgress(gdkey,
                        GameServer.DataClasses.Mission.MissionType.UseTotalItems, req.EffectiveCnt);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"useItem: mission update skipped: {ex.Message}");
                }
                Console.WriteLine($"useItem: ok itemId={req.ItemID}");
                await ctx.Response.WriteAsync(
                    NHNCrypt.Logic.NHNCrypt.EncryptResponse(JsonConvert.SerializeObject(response)));
            }
            catch (KeyNotFoundException)
            {
                await MsgBox(ctx, "You don't have the item.");
            }
            catch (ItemUseException ex)
            {
                await MsgBox(ctx, ex.Message);
            }
            catch (Exception ex)
            {
                // Never leak a bare 500: the client shows a connection error
                // and the item state becomes ambiguous.
                Console.WriteLine($"useItem: error {ex.GetType().Name}: {ex.Message}");
                try { await MsgBox(ctx, "An error has occured."); } catch { }
            }
        }

        // Passes (9) and watch books (22) open param's map. The useItem
        // response carries no map table, but unlocking server-side lets the
        // following mapWarp / next login see it.
        private static async Task UnlockMap(string gdkey, int mapId)
        {
            if (mapId <= 0) return;
            try
            {
                
                var userMap = new TableParser<YwpUserMap>(
                    await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(gdkey, "ywp_user_map") ?? "");
                var row = userMap.Items.FirstOrDefault(x => x.MapId == mapId);
                if (row == null)
                    userMap.AddItem(new YwpUserMap { MapId = mapId, IsUnlocked = 1, FriendCount = 0 });
                else
                    row.IsUnlocked = 1;
                await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(gdkey, "ywp_user_map", userMap.ToString());

                var userStage = new TableParser<YwpUserStage>(
                    await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(gdkey, "ywp_user_stage") ?? "");
                long stageId = (long)mapId * 1000 + 1;
                if (userStage.Items.All(x => x.StageId != stageId))
                {
                    userStage.AddItem(new YwpUserStage { StageId = stageId });
                    await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(gdkey, "ywp_user_stage", userStage.ToString());
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"useItem: map unlock skipped: {ex.Message}");
            }
        }
    }
}
