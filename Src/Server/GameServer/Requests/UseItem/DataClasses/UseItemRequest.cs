using Newtonsoft.Json;
using Puniemu.Src.Server.GameServer.DataClasses;

namespace Puniemu.Src.Server.GameServer.Requests.UseItem.DataClasses
{
    public class UseItemRequest : CommonRequest
    {
        // Item to use
        [JsonProperty("itemId")]
        public int ItemID;

        // Target youkai master id; 0 for items with no target
        // (timed items, passes, watch books).
        [JsonProperty("youkaiId")]
        public long YoukaiID;

        // Optional bulk-use count; absent/0 means 1.
        [JsonProperty("cnt")]
        public int Cnt;

        [JsonProperty("useCnt")]
        public int UseCnt;

        [JsonIgnore]
        public int EffectiveCnt => Math.Max(1, Math.Max(Cnt, UseCnt));
    }
}
