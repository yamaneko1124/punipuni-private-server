using Newtonsoft.Json;
using Puniemu.Src.Utils.GeneralUtils;
using System.Reflection;

namespace Puniemu.Src.Server.GameServer.DataClasses
{
    public class CommonResponse
    {
        // The unix time when the response was sent.
        [JsonProperty("serverDt")]
        public long ServerDate = DateTimeOffset.Now.ToUnixTimeMilliseconds();

        [JsonProperty("resultCode")]
        public int ResultCode { get; set; }

        [JsonProperty("nextScreenType")]
        public int NextScreenType { get; set; }

        [JsonProperty("resultType")]
        public int ResultType { get; set; }

        //Version of assets on the server.
        [JsonProperty("mstVersionMaster")]
        public int MstVersionMaster = int.Parse(DataManager.Logic.DataManager.GameDataManager!.GamedataCache["mstVersionMaster"]);
       
        // Constant.
        [JsonProperty("shopSaleList")]
        public List<int> ShopSaleList { get; set; } = new();

        // Constant.
        [JsonProperty("ymoneyShopSaleList")]
        public List<int> YMoneyShopSaleList = GeneralUtils.DeserializeGameDataToTypeAndCheckValidity<List<int>>("ymoneyShopSaleList");

        // Constant.
        [JsonProperty("hitodamaShopSaleList")]
        public List<int> HitodamaShopSaleList { get; set; } = new();

        // Always empty.
        [JsonProperty("ywpToken")]
        public string YwpToken = "";

        [JsonProperty("token")]
        public string Token = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");

        [JsonProperty("dialogMsg")]
        public string DialogMsg = "";

        [JsonProperty("webServerIp")]
        public string WebServerIp = "";

        [JsonProperty("dialogTitle")]
        public string DialogTitle = "";

        [JsonProperty("storeUrl")]
        public string StoreUrl = "";

        [JsonProperty("mstVersionVer")]
        public int MstVersionVer { get; set; } // Version of assets on the server

        public async Task<Dictionary<string, object>> ToDictionary()
        {
            var dict = new Dictionary<string, object>();

            var type = GetType();

            var fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public);

            foreach (var field in fields)
            {
                var jsonProp = field.GetCustomAttribute<JsonPropertyAttribute>();
                if (jsonProp == null || string.IsNullOrWhiteSpace(jsonProp.PropertyName))
                    continue;
                dict[jsonProp.PropertyName] = field.GetValue(this)!;
            }
            // Properties too: resultCode/nextScreenType/resultType/mstVersionVer
            // were missing from dict responses, which the client treats as an
            // inconsistent response (rc error).
            foreach (var prop in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
            {
                var jsonProp = prop.GetCustomAttribute<JsonPropertyAttribute>();
                if (jsonProp == null || string.IsNullOrWhiteSpace(jsonProp.PropertyName))
                    continue;
                dict[jsonProp.PropertyName] = prop.GetValue(this)!;
            }
            if (dict.TryGetValue("mstVersionVer", out var mv) && (mv == null || (int)mv == 0))
                dict["mstVersionVer"] = MstVersionMaster;
            return dict;
        }

    }

    public class CommonRequest
    {
        // Client version
        [JsonProperty("appVer")]
        public string? AppVer { get; set; }

        // Equivalent to UDKey
        [JsonProperty("deviceID")]
        public string? DeviceID { get; set; }

        // Interchangeable with gdkey
        [JsonProperty("level5UserID")]
        public string? Level5UserID { get; set; }

        // Version of server data
        [JsonProperty("mstVersionVer")]
        public int MstVersionVer { get; set; }

        // OS type. 2 is Android.
        [JsonProperty("osType")]
        public int OsType { get; set; }

        // Always 0 here
        [JsonProperty("userID")]
        public string? UserID { get; set; }

        // Always 0
        [JsonProperty("ywpToken")]
        public string? YwpToken { get; set; }
    }
}
