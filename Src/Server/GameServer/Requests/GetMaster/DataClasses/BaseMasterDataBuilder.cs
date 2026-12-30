using Newtonsoft.Json;
using Puniemu.Src.Utils.GeneralUtils;
using System;
using System.Collections.Generic;

namespace Puniemu.Src.Server.GameServer.Requests.GetMaster.DataClasses
{
    public static class BaseMasterDataBuilder
    {
        public static Dictionary<string, object?> Build()
        {
            // webServerIp/token must stay consistent with CommonResponse
            // (init etc.): an empty webServerIp here may overwrite the
            // private host the client learned from init, sending its next
            // request (login/getL5idStatus/...) to a baked-in official
            // host or nowhere. The real client stopped right after
            // getMaster (2026-12-28) with no further request reaching us.
            var result = new Dictionary<string, object?>
            {
                ["serverDt"] = DateTimeOffset.Now.ToUnixTimeMilliseconds(),
                ["resultType"] = 0,
                ["shopSaleList"] = GeneralUtils.DeserializeGameDataToTypeAndCheckValidity<List<int>>("shopSaleList"),
                ["dialogTitle"] = "",
                ["resultCode"] = 0,
                ["hitodamaShopSaleList"] = GeneralUtils.DeserializeGameDataToTypeAndCheckValidity<List<int>>("hitodamaShopSaleList"),
                ["ywpToken"] = "",
                ["token"] = null,
                ["storeUrl"] = "",
                ["webServerIp"] = "",
                ["mstVersionMaster"] = int.Parse(DataManager.Logic.DataManager.GameDataManager!.GamedataCache["mstVersionMaster"]),
                ["nextScreenType"] = 0,
                ["ymoneyShopSaleList"] = GeneralUtils.DeserializeGameDataToTypeAndCheckValidity<List<int>>("ymoneyShopSaleList"),
                ["dialogMsg"] = ""
            };

            return result;
        }
    }
}
