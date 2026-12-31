using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Puniemu.Src.DataManager.Logic
{
    // Local, personal-use customization. Loaded from puni_config.json
    // (working directory first, then the executable directory).
    // See PUNI_LOCAL_README.md for the meaning of each key.
    public class PuniConfig
    {
        public int InitialYPoint { get; set; } = 999999999;
        public int InitialYMoney { get; set; } = 999999999;
        // Total hitodama for new accounts (free portion is capped at 5, rest is paid).
        public int InitialHitodama { get; set; } = 5;
        public bool UnlockAllYoukai { get; set; } = true;
        // Cap for all-unlock grants (dictionary order). 0 = grant all.
        public int UnlockAllLimit { get; set; } = 0;
        // Skip this many youkai (dictionary order) before granting; for
        // bisecting deck-crash suspects. Initial deck 5 are always granted.
        public int UnlockAllOffset { get; set; } = 0;
        // "max" or a number (clamped to each youkai's max level)
        public string YoukaiLevel { get; set; } = "max";
        public int YoukaiSkillLevel { get; set; } = 7;
        // ywp_mst_youkai column 2 (type). 1 = normal playable youkai.
        public List<int> YoukaiTypes { get; set; } = new() { 1 };
        public int MinRarity { get; set; } = 1;
        public GachaConfig Gacha { get; set; } = new();

        public class GachaConfig
        {
            // choiceOrAll: use ywp_mst_gacha_youkai_choice pool when present, else all playable
            // all: always all playable youkai / choice: only choice pools (others get all-playable fallback)
            public string PoolMode { get; set; } = "choiceOrAll";
            // rarity (1=E .. 14=UZ+) -> relative weight
            public Dictionary<string, double> RarityWeights { get; set; } = new()
            {
                ["1"] = 1, ["2"] = 1, ["3"] = 1, ["4"] = 1, ["5"] = 1,
                ["6"] = 2, ["7"] = 3, ["8"] = 5, ["9"] = 8, ["10"] = 12,
                ["11"] = 15, ["12"] = 20, ["13"] = 15, ["14"] = 10
            };
            // null = use master price. Or {"type":"free"} / {"type":"ymoney","amount":3000}
            // / {"type":"ypoint","amount":1}
            public PriceOverride? PriceOverride { get; set; } = null;
            // convert = maxed youkai becomes convert item / reroll = reroll until not maxed
            public string MaxedMode { get; set; } = "convert";
            // If non-empty, every gacha pool is exactly these youkai IDs.
            public List<long> CustomYoukaiIds { get; set; } = new();
            // true (default): every gacha in the master (collab/limited included)
            // is always in-period, so the client lists all of them, and coin
            // gachas can be executed even without owning the coin.
            // false: master dates/prices are used as-is.
            public bool ShowAll { get; set; } = true;
        }

        public class PriceOverride
        {
            public string Type { get; set; } = "free";
            public int Amount { get; set; } = 0;
        }

        private static PuniConfig? _instance;
        public static PuniConfig Instance => _instance ??= Load();
        private static string? _path;

        // Persist current values back to puni_config.json (mod menu edits),
        // preserving any keys this class does not know about.
        public void Save()
        {
            var path = _path ?? Path.Combine(Directory.GetCurrentDirectory(), "puni_config.json");
            JObject root;
            try { root = File.Exists(path) ? JObject.Parse(File.ReadAllText(path)) : new JObject(); }
            catch { root = new JObject(); }
            root["initialYPoint"] = InitialYPoint;
            root["initialYMoney"] = InitialYMoney;
            root["initialHitodama"] = InitialHitodama;
            root["unlockAllYoukai"] = UnlockAllYoukai;
            root["unlockAllLimit"] = UnlockAllLimit;
            root["unlockAllOffset"] = UnlockAllOffset;
            root["youkaiLevel"] = YoukaiLevel;
            root["youkaiSkillLevel"] = YoukaiSkillLevel;
            root["youkaiTypes"] = JArray.FromObject(YoukaiTypes);
            root["minRarity"] = MinRarity;
            var g = root["gacha"] as JObject ?? new JObject();
            g["poolMode"] = Gacha.PoolMode;
            g["rarityWeights"] = JObject.FromObject(Gacha.RarityWeights);
            g["priceOverride"] = Gacha.PriceOverride == null ? null
                : new JObject { ["type"] = Gacha.PriceOverride.Type, ["amount"] = Gacha.PriceOverride.Amount };
            g["maxedMode"] = Gacha.MaxedMode;
            g["customYoukaiIds"] = JArray.FromObject(Gacha.CustomYoukaiIds);
            g["showAll"] = Gacha.ShowAll;
            root["gacha"] = g;
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, root.ToString(Formatting.Indented));
            File.Move(tmp, path, overwrite: true);
            _path = path;
            Console.WriteLine($"puni_config saved: {path}");
        }

        private static PuniConfig Load()
        {
            foreach (var dir in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                var path = Path.Combine(dir, "puni_config.json");
                if (File.Exists(path))
                {
                    try
                    {
                        var cfg = JsonConvert.DeserializeObject<PuniConfig>(File.ReadAllText(path));
                        if (cfg != null)
                        {
                            _path = path;
                            Console.WriteLine($"puni_config loaded: {path}");
                            return cfg;
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"puni_config parse error ({path}): {ex.Message} -- using defaults");
                    }
                }
            }
            Console.WriteLine("puni_config.json not found -- using defaults");
            return new PuniConfig();
        }
    }
}
