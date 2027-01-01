using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Newtonsoft.Json;
using Puniemu.Src.Server.GameServer.DataClasses;
using Puniemu.Src.Server.GameServer.Requests.FriendRequestAccept.DataClasses;
using Puniemu.Src.Server.GameServer.Requests.FriendRequestAccept.Logic;
using Puniemu.Src.Server.GameServer.Requests.GetRanking.DataClasses;
using Puniemu.Src.Utils.GeneralUtils;
using Puniemu.Src.Server.GameServer.Logic;
using Newtonsoft.Json.Linq;

namespace Puniemu.Src.Server.GameServer.Requests.GetRanking.Logic
{
    public static class GetRankingHandler
    {
        public static async Task HandleAsync(HttpContext ctx)
        {
            ctx.Request.EnableBuffering();
            var readResult = await ctx.Request.BodyReader.ReadAsync();
            var encRequest = System.Text.Encoding.UTF8.GetString(readResult.Buffer.ToArray());
            ctx.Request.BodyReader.AdvanceTo(readResult.Buffer.End);
            // Décryptage (même technique que tes autres handlers)
            var requestJsonString = NHNCrypt.Logic.NHNCrypt.DecryptRequest(encRequest);
            var req = JsonConvert.DeserializeObject<GetRankingRequest>(requestJsonString!);
            var res = new GetRankingResponse
            {
                RankType = req?.RankType ?? 0,
            };
            var resdict = JsonConvert.DeserializeObject<Dictionary<string, object>>(JsonConvert.SerializeObject(res))!;
            List<string> tables = new();
            tables.Add("ywp_user_data");
            tables.Add("ywp_user_icon_budge");
            tables.Add("ywp_user_score_attack_reward");
            tables.Add("ywp_user_self_rank");
            tables.Add("ywp_mst_score_attack_league");
            res.ResponseCode = 0;
            switch (req!.RankType)
            {
                case 3:
                    tables.Add("ywp_user_friend_star_rank");
                    break;
                case 4:
                    tables.Add("ywp_user_friend_star_rank");
                    tables.Add("ywp_user_friend_rank");
                    tables.Add("ywp_user_league_rank");
                    break;

                case 5:
                    tables.Add("ywp_user_friend_dictionary_rank");
                    break;

                case 8:
                    tables.Add("ywp_user_all_rank");
                    break;

                default:
                    tables.Add("ywp_user_all_rank");
                    tables.Add("ywp_user_friend_dictionary_rank");
                    tables.Add("ywp_user_friend_star_rank");
                    tables.Add("ywp_user_friend_rank");
                    tables.Add("ywp_user_league_rank");
                    break;
            }
            await GeneralUtils.AddTablesToResponse(tables, resdict!, false, req!.Level5UserId!);
            var scalars = new Dictionary<string, object?>();
            ScoreAttackSchedule.AddScalars(scalars, 5);
            foreach (var kv in scalars) resdict[kv.Key] = kv.Value!;
            resdict["serverDt"] = DateTimeOffset.Now.ToUnixTimeMilliseconds();
            if (resdict.TryGetValue("ywp_user_self_rank", out var srObj) && srObj is JObject sr)
            {
                sr["remainSec"] = ScoreAttackSchedule.RemainSec();
                if ((sr["leagueId"]?.Value<int>() ?? 0) == 0) sr["leagueId"] = 5;
            }
            var marshalledResponse = JsonConvert.SerializeObject(resdict);
            var encryptedResponse = NHNCrypt.Logic.NHNCrypt.EncryptResponse(marshalledResponse);
            await ctx.Response.WriteAsync(encryptedResponse);
        }
    }
}
