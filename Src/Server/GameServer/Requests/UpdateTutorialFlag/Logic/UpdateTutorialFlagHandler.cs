using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Puniemu.Src.Server.GameServer.DataClasses;
using Puniemu.Src.Server.GameServer.Requests.UpdateTutorialFlag.DataClasses;
using System.Buffers;
using System.Text;

namespace Puniemu.Src.Server.GameServer.Requests.UpdateTutorialFlag.Logic
{
    public class UpdateTutorialFlagHandler
    {
        public static async Task HandleAsync(HttpContext ctx)
        {
            ctx.Request.EnableBuffering();
            var readResult = await ctx.Request.BodyReader.ReadAsync();
            var encRequest = Encoding.UTF8.GetString(readResult.Buffer.ToArray());
            ctx.Request.BodyReader.AdvanceTo(readResult.Buffer.End);
            var requestJsonString = NHNCrypt.Logic.NHNCrypt.DecryptRequest(encRequest);
            // Accept every plausible shape: flat fields, nested object,
            // array of entries, alternate key spellings, string numbers.
            var root = JToken.Parse(requestJsonString!);
            string? gdkey = null;
            var entries = new List<(int type, long id, int status)>();
            void Scan(JToken t)
            {
                if (t is JObject o)
                {
                    foreach (var prop in o.Properties())
                    {
                        var k = prop.Name.ToLowerInvariant();
                        if ((k == "level5userid" || k == "gdkey" || k == "gdkeyvalue" || k == "userid") && gdkey == null)
                            gdkey = prop.Value?.ToString();
                    }
                    int? type = GetInt(o, "tutorialType", "type");
                    long? id = GetLong(o, "tutorialId", "id");
                    int? status = GetInt(o, "tutorialStatus", "status", "value");
                    if (type != null && id != null && status != null)
                        entries.Add((type.Value, id.Value, status.Value));
                    foreach (var prop in o.Properties()) Scan(prop.Value);
                }
                else if (t is JArray a)
                {
                    foreach (var item in a) Scan(item);
                }
            }
            static int? GetInt(JObject o, params string[] keys)
            {
                foreach (var k in keys)
                    foreach (var prop in o.Properties())
                        if (string.Equals(prop.Name, k, StringComparison.OrdinalIgnoreCase)
                            && int.TryParse(prop.Value?.ToString(), out var v)) return v;
                return null;
            }
            static long? GetLong(JObject o, params string[] keys)
            {
                foreach (var k in keys)
                    foreach (var prop in o.Properties())
                        if (string.Equals(prop.Name, k, StringComparison.OrdinalIgnoreCase)
                            && long.TryParse(prop.Value?.ToString(), out var v)) return v;
                return null;
            }
            Scan(root);
            Console.WriteLine($"updateTutorialFlg: entries={entries.Count} " +
                string.Join(",", entries.Select(e => $"{e.type}|{e.id}|{e.status}")));
            var tutorialList = await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<TutorialList>(gdkey!, "ywp_user_tutorial_list") ?? new TutorialList();
            foreach (var (type, id, status) in entries)
            {
                tutorialList.EditTutorialFlg(type, id, status);
                if (type == 1 && id == 1000 && status >= 8)
                    await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(gdkey!, "opening_tutorial_flg", 1);
            }
            await UserDataManager.Logic.UserDataManager.SetYwpUserAsync(gdkey!, "ywp_user_tutorial_list", tutorialList);
            var userdata = await UserDataManager.Logic.UserDataManager.GetYwpUserAsync<YwpUserData>(gdkey!, "ywp_user_data");
            var res = new UpdateTutorialFlagResponse(tutorialList, userdata!);
            await ctx.Response.WriteAsync(NHNCrypt.Logic.NHNCrypt.EncryptResponse(JsonConvert.SerializeObject(res)));
        }
    }
}
