using System.Buffers;
using Newtonsoft.Json;
using Puniemu.Src.Server.GameServer.DataClasses;
using Puniemu.Src.Server.GameServer.Logic;
using Puniemu.Src.Server.GameServer.Requests.InitScoreAttack.DataClasses;
using Puniemu.Src.Utils.GeneralUtils;

namespace Puniemu.Src.Server.GameServer.Requests.InitScoreAttack.Logic
{
    // resultScoreAttack.nhn was unimplemented (generic success shape with
    // no score-attack state), which reads as tallying on the client.
    public static class ResultScoreAttackHandler
    {
        public static async Task HandleAsync(HttpContext ctx)
        {
            ctx.Request.EnableBuffering();
            var readResult = await ctx.Request.BodyReader.ReadAsync();
            var encRequest = System.Text.Encoding.UTF8.GetString(readResult.Buffer.ToArray());
            ctx.Request.BodyReader.AdvanceTo(readResult.Buffer.End);
            var requestJsonString = NHNCrypt.Logic.NHNCrypt.DecryptRequest(encRequest);
            var req = JsonConvert.DeserializeObject<InitScoreAttackRequest>(requestJsonString!);

            var res = new InitScoreAttackResponse { ResponseCode = 0 };
            var resdict = JsonConvert.DeserializeObject<Dictionary<string, object>>(
                JsonConvert.SerializeObject(res))!;
            var tables = new List<string>
            {
                "ywp_user_score_attack_reward",
                "ywp_mst_score_attack_reward",
                "ywp_user_hist_total",
                "ywp_user_score_attack_point_trade",
                "ywp_mst_score_attack_league",
                "ywp_mst_score_attack",
            };
            await GeneralUtils.AddTablesToResponse(tables, resdict!, false, req!.Level5UserId!);
            if (resdict.TryGetValue("ywp_mst_score_attack", out var saObj)
                && saObj is Newtonsoft.Json.Linq.JArray saArr)
                ScoreAttackSchedule.ApplyPeriod(saArr);
            var scalars = new Dictionary<string, object?>();
            ScoreAttackSchedule.AddScalars(scalars, 5);
            foreach (var kv in scalars) resdict[kv.Key] = kv.Value!;
            resdict["serverDt"] = DateTimeOffset.Now.ToUnixTimeMilliseconds();

            var encrypted = NHNCrypt.Logic.NHNCrypt.EncryptResponse(
                JsonConvert.SerializeObject(resdict));
            await ctx.Response.WriteAsync(encrypted);
        }
    }
}
