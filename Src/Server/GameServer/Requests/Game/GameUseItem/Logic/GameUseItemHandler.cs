using Newtonsoft.Json;
using Puniemu.Src.Server.GameServer.Requests.GameUseItem.DataClasses;
using Puniemu.Src.Server.GameServer.DataClasses;
using System.Text;
using System.Buffers;
using Puniemu.Src.Server.GameServer.Logic;
using Puniemu.Src.TableParser.DataClasses;

namespace Puniemu.Src.Server.GameServer.Requests.GameUseItem.Logic
{
    public class GameUseItemHandler
    {
        // Battle item use: food (type 2, with enemyId) and ofuda (type 8).
        // The client applies the effect locally; the server only spends the
        // item and returns ywp_user_data + ywp_user_item + itemId.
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
                var req = JsonConvert.DeserializeObject<GameUseItemRequest>(requestJsonString!);
                if (string.IsNullOrEmpty(req.Level5UserID))
                {
                    await MsgBox(ctx, "Invalid request");
                    return;
                }
                Console.WriteLine($"gameUseItem: itemId={req.ItemId} enemyId={req.EnemyId}");

                
                var userData = await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<YwpUserData>(req.Level5UserID, "ywp_user_data");
                var playerItem = await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<string>(req.Level5UserID, "ywp_user_item") ?? "";
                var playerItemTable = new TableParser.Logic.TableParser<YwpUserItem>(playerItem);
                var item = playerItemTable.Items.FirstOrDefault(x => x.ItemId == req.ItemId && x.Count > 0);
                if (item == null)
                {
                    await MsgBox(ctx, "You don't have the item");
                    return;
                }

                item.Count--;
                var itemStr = playerItemTable.ToString();
                await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(req.Level5UserID, "ywp_user_item", itemStr);
                try
                {
                    await MissionManager.UpdateProgress(req.Level5UserID,
                        GameServer.DataClasses.Mission.MissionType.UseSpecificItemInBattle, req.ItemId);
                    await MissionManager.UpdateProgress(req.Level5UserID,
                        GameServer.DataClasses.Mission.MissionType.UseTotalItems, 1);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"gameUseItem: mission update skipped: {ex.Message}");
                }
                var response = new GameUseItemResponse(userData!, itemStr, req.ItemId);
                await ctx.Response.WriteAsync(
                    NHNCrypt.Logic.NHNCrypt.EncryptResponse(JsonConvert.SerializeObject(response)));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"gameUseItem: error {ex.GetType().Name}: {ex.Message}");
                try { await MsgBox(ctx, "An error has occured."); } catch { }
            }
        }

        private static async Task MsgBox(HttpContext ctx, string msg)
        {
            await ctx.Response.WriteAsync(NHNCrypt.Logic.NHNCrypt.EncryptResponse(
                JsonConvert.SerializeObject(new MsgBoxResponse(msg, "Err"))));
        }
    }
}
