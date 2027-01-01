using Newtonsoft.Json;
using Puniemu.Src.DataManager.Logic;
using Puniemu.Src.Server.GameServer.DataClasses;
using Puniemu.Src.UserDataManager.Logic;
using Puniemu.Src.Utils.GeneralUtils;

public class CommonLoginResponse : CommonResponse
{
    [JsonProperty("noticePageListFlg")]
    public int NoticePageListFlag { get; set; }

    [JsonProperty("monthlyPurchasableLeft")]
    public long MonthlyPurchasableLeft { get; set; }

    [JsonProperty("teamEventButtonHiddenFlg")]
    public int TeamEventButtonHiddenFlag { get; set; }

    [JsonProperty("ywp_user_shop_item_remain_cnt")]
    public string YwpUserShopItemRemainCnt { get; set;
   }
    [JsonProperty("noticePageList")]
    public List<object> NoticePageList { get; set; }

    [JsonProperty("mstMapMobPeriodNoList")]
    public List<object> MstMapMobPeriodNoList { get; set; }

    [JsonProperty("responseCodeTeamEvent")]
    public int ResponseCodeTeamEvent { get; set; }

    [JsonProperty("requireAgeConfirm")]
    public bool RequireAgeConfirm { get; set; } = true;

    [JsonProperty("referralCnt")]
    public int ReferralCnt { get; set; }
    [JsonProperty("referralIndex")]
    public int ReferralIndex { get; set; }
    [JsonProperty("newReferralIndex")]
    public int NewReferralIndex { get; set; }
    [JsonProperty("scoreAttackStatus")]
    public int ScoreAttackStatus { get; set; } = 1;
    [JsonProperty("scoreAttackRemainSec")]
    public long ScoreAttackRemainSec { get; set; } =
        Puniemu.Src.Server.GameServer.Logic.ScoreAttackSchedule.RemainSec();
    [JsonProperty("scoreAttackId")]
    public int ScoreAttackId { get; set; } = 1068;
    [JsonProperty("weekSeq")]
    public int WeekSeq { get; set; } =
        Puniemu.Src.Server.GameServer.Logic.ScoreAttackSchedule.WeekSeq();
    [JsonProperty("leagueId")]
    public int LeagueId { get; set; } = 5;
    [JsonProperty("openingTutorialFlg")]
    public int OpeningTutorialFlag { get; set; }

    public CommonLoginResponse()
    {
        ResultCode = 0;
        ResultType = 0;
        NextScreenType = 0;
    }

    public virtual async Task ConstructAsync(string gdkey)
    {
        var gm = DataManager.GameDataManager!;

        NoticePageListFlag =
            int.Parse(gm.GamedataCache["noticePageListFlg"]);

        TeamEventButtonHiddenFlag =
            int.Parse(gm.GamedataCache["teamEventButtonHiddenFlg"]);

        NoticePageList =
            GeneralUtils.DeserializeGameDataToTypeAndCheckValidity<List<object>>("noticePageList");

        MstMapMobPeriodNoList =
            GeneralUtils.DeserializeGameDataToTypeAndCheckValidity<List<object>>("mstMapMobPeriodNoList");

        ResponseCodeTeamEvent =
            int.Parse(gm.GamedataCache["responseCodeTeamEvent"]);

        MonthlyPurchasableLeft = 2147483647;

        OpeningTutorialFlag = 0;
        try
        {
            var stored = await UserDataManager.GetYwpUserAsync<object>(gdkey, "opening_tutorial_flg");
            if (stored != null && (stored.ToString() == "1" || stored.ToString() == "True"))
                OpeningTutorialFlag = 1;
        } catch { }
        if (OpeningTutorialFlag == 0)
        {
            // Accounts that finished the opening before the flag was set:
            // tutorial 1|1000 at completion status means done.
            try
            {
                var tut = await UserDataManager.GetYwpUserAsync<string>(gdkey, "ywp_user_tutorial_list") ?? "";
                foreach (var row in tut.Split('*'))
                {
                    var f = row.Split('|');
                    if (f.Length >= 3 && f[0] == "1" && f[1] == "1000"
                        && int.TryParse(f[2], out var st) && st >= 8)
                        OpeningTutorialFlag = 1;
                }
            } catch { }
        }
    }
}