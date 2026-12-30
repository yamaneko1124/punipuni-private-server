using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Puniemu.Src.DataManager.Logic;
using Puniemu.Src.Server.GameServer.DataClasses;
using Puniemu.Src.Server.GameServer.Requests.CreateUser.Logic;
using Puniemu.Src.Server.GameServer.Requests.ExecuteGacha.Logic;
using Puniemu.Src.UserDataManager.DataClasses;
using UDM = Puniemu.Src.UserDataManager.Logic.UserDataManager;
using DM = Puniemu.Src.DataManager.Logic.DataManager;
using System.Security.Cryptography;
using System.Text;

namespace Puniemu.Src.Server.ModMenu
{
    // Personal-use "mod menu": a web page (/modmenu, modmenu.html next to the
    // server) plus a token-authenticated JSON API to change Y-point / Y-money
    // / hitodama, re-grant all youkai, and adjust gacha settings on the spot.
    // The token lives in modmenu_token.txt (chmod 600) next to the server;
    // it is generated on first use if missing. Never log the token value.
    // Changes apply to all existing accounts (or one userId) AND to
    // puni_config.json initial values for new accounts, and are flushed to
    // the JSON DB immediately. In-game reflection: re-login (or a screen
    // transition that re-fetches user data); gacha list changes need the
    // client to re-fetch master (app restart / master re-acquisition).
    public static class ModMenuHandler
    {
        private const long YPointItemId = 80101;

        private static string TokenPath()
        {
            foreach (var dir in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                var p = Path.Combine(dir, "modmenu_token.txt");
                if (File.Exists(p)) return p;
            }
            return Path.Combine(Directory.GetCurrentDirectory(), "modmenu_token.txt");
        }

        private static string LoadOrCreateToken()
        {
            var path = TokenPath();
            if (File.Exists(path))
            {
                var t = File.ReadAllText(path).Trim();
                if (t.Length >= 16) return t;
            }
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            File.WriteAllText(path, token + "\n");
            try { File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite); }
            catch { /* non-unix or restricted fs; file still written */ }
            Console.WriteLine($"modmenu: token file created at {path} (value not logged)");
            return token;
        }

        private static bool Authorized(HttpContext ctx)
        {
            var provided = ctx.Request.Headers["X-Mod-Token"].ToString();
            if (string.IsNullOrEmpty(provided))
                provided = ctx.Request.Headers["X-ModMenu-Token"].ToString();
            if (string.IsNullOrEmpty(provided))
            {
                var auth = ctx.Request.Headers.Authorization.ToString();
                if (auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                    provided = auth.Substring(7).Trim();
            }
            if (string.IsNullOrEmpty(provided)) return false;
            var expected = LoadOrCreateToken();
            return CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(provided), Encoding.UTF8.GetBytes(expected));
        }

        private static async Task WriteJson(HttpContext ctx, int status, object body)
        {
            ctx.Response.StatusCode = status;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            ctx.Response.Headers.CacheControl = "no-store";
            await ctx.Response.WriteAsync(JsonConvert.SerializeObject(body));
        }

        public static async Task HandlePageAsync(HttpContext ctx)
        {
            foreach (var dir in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                var p = Path.Combine(dir, "modmenu.html");
                if (File.Exists(p))
                {
                    ctx.Response.ContentType = "text/html; charset=utf-8";
                    ctx.Response.Headers.CacheControl = "no-store";
                    await ctx.Response.WriteAsync(await File.ReadAllTextAsync(p));
                    return;
                }
            }
            ctx.Response.StatusCode = 500;
            await ctx.Response.WriteAsync("modmenu.html not found next to the server");
        }

        private static long ParseItemCount(string? table, long itemId)
        {
            if (string.IsNullOrEmpty(table)) return 0;
            foreach (var row in table.Split('*'))
            {
                var cols = row.Split('|');
                if (cols.Length >= 2 && long.TryParse(cols[0], out var id) && id == itemId
                    && long.TryParse(cols[1], out var count))
                    return count;
            }
            return 0;
        }

        private static string SetItemCount(string? table, long itemId, long count)
        {
            var rows = new List<string>();
            bool found = false;
            if (!string.IsNullOrEmpty(table))
            {
                foreach (var row in table.Split('*'))
                {
                    if (string.IsNullOrEmpty(row)) continue;
                    var cols = row.Split('|');
                    if (cols.Length >= 2 && long.TryParse(cols[0], out var id) && id == itemId)
                    {
                        cols[1] = count.ToString();
                        rows.Add(string.Join("|", cols));
                        found = true;
                    }
                    else rows.Add(row);
                }
            }
            if (!found) rows.Add($"{itemId}|{count}");
            return string.Join("*", rows);
        }

        private static async Task<List<Account>> TargetAccounts(string? userId)
        {
            var result = new List<Account>();
            foreach (var acc in UDM.ListAccounts())
            {
                if (acc.Gdkey == null) continue;
                if (!string.IsNullOrEmpty(userId) && acc.UserId != userId) continue;
                var data = await UDM.GetYwpUserAsync<YwpUserData>(acc.Gdkey, "ywp_user_data");
                if (data == null) continue; // gdkey issued but character not created yet
                result.Add(acc);
            }
            return result;
        }

        private static async Task<object> BuildStateAsync()
        {
            var cfg = PuniConfig.Instance;
            var accounts = new List<object>();
            foreach (var acc in await TargetAccounts(null))
            {
                var data = await UDM.GetYwpUserAsync<YwpUserData>(acc.Gdkey!, "ywp_user_data");
                var items = await UDM.GetYwpUserAsync<string>(acc.Gdkey!, "ywp_user_item");
                var youkai = await UDM.GetYwpUserAsync<string>(acc.Gdkey!, "ywp_user_youkai");
                accounts.Add(new
                {
                    userId = acc.UserId,
                    characterId = acc.CharacterId,
                    playerName = data?.PlayerName,
                    ypoint = ParseItemCount(items, YPointItemId),
                    ymoney = data?.YMoney ?? 0,
                    hitodama = (data?.Hitodama ?? 0) + (data?.FreeHitodama ?? 0),
                    youkaiCount = string.IsNullOrEmpty(youkai) ? 0 : youkai.Split('*').Count(r => r.Length > 0),
                });
            }
            // Gacha rows currently served (after showAll rewrite, if on).
            int gachaCount = 0, gachaInPeriod = 0;
            try
            {
                var td = DM.GameDataManager.GetTableStringFromJson("ywp_mst_gacha");
                var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                foreach (var row in td.Split('*'))
                {
                    if (string.IsNullOrEmpty(row)) continue;
                    var cols = row.Split('|');
                    if (cols.Length < 3) continue;
                    gachaCount++;
                    if (string.CompareOrdinal(cols[1], now) <= 0 && string.CompareOrdinal(now, cols[2]) <= 0)
                        gachaInPeriod++;
                }
            }
            catch { }
            return new
            {
                config = new
                {
                    initialYPoint = cfg.InitialYPoint,
                    initialYMoney = cfg.InitialYMoney,
                    initialHitodama = cfg.InitialHitodama,
                    unlockAllYoukai = cfg.UnlockAllYoukai,
                    gacha = new
                    {
                        showAll = cfg.Gacha.ShowAll,
                        poolMode = cfg.Gacha.PoolMode,
                        maxedMode = cfg.Gacha.MaxedMode,
                        priceOverride = cfg.Gacha.PriceOverride == null ? null
                            : new { type = cfg.Gacha.PriceOverride.Type, amount = cfg.Gacha.PriceOverride.Amount },
                        rarityWeights = cfg.Gacha.RarityWeights,
                    },
                },
                gachaCount,
                gachaInPeriod,
                accounts,
            };
        }

        public static async Task HandleStateAsync(HttpContext ctx)
        {
            if (!Authorized(ctx)) { await WriteJson(ctx, 401, new { error = "unauthorized" }); return; }
            await WriteJson(ctx, 200, await BuildStateAsync());
        }

        private static bool TryGetInt(JObject body, string key, out int value)
        {
            value = 0;
            var t = body[key];
            if (t == null || t.Type == JTokenType.Null) return false;
            if (!long.TryParse(t.ToString(), out var v)) return false;
            value = (int)Math.Clamp(v, 0, 999999999);
            return true;
        }

        // Core apply logic shared by /admin/api and the web page.
        // Returns (applied descriptions, number of accounts touched).
        private static async Task<(List<string> Applied, int Accounts)> ApplyCoreAsync(JObject body)
        {
            var cfg = PuniConfig.Instance;
            var userId = body["userId"]?.ToString();
            if (string.IsNullOrWhiteSpace(userId) || userId == "all") userId = null;
            var targets = await TargetAccounts(userId);
            var applied = new List<string>();

            bool hasYPoint = TryGetInt(body, "ypoint", out var ypoint);
            bool hasYMoney = TryGetInt(body, "ymoney", out var ymoney);
            bool hasHitodama = TryGetInt(body, "hitodama", out var hitodama);
            bool unlockAll = body["unlockAll"]?.Value<bool?>() ?? false;

            foreach (var acc in targets)
            {
                var gdkey = acc.Gdkey!;
                if (hasYPoint)
                {
                    var items = await UDM.GetYwpUserAsync<string>(gdkey, "ywp_user_item");
                    await UDM.SetYwpUserAsync(gdkey, "ywp_user_item",
                        SetItemCount(items, YPointItemId, ypoint));
                }
                if (hasYMoney || hasHitodama)
                {
                    var data = await UDM.GetYwpUserAsync<YwpUserData>(gdkey, "ywp_user_data");
                    if (data != null)
                    {
                        if (hasYMoney) data.YMoney = ymoney;
                        if (hasHitodama)
                        {
                            data.FreeHitodama = Math.Min(5, hitodama);
                            data.Hitodama = hitodama - data.FreeHitodama;
                            data.HitodamaRecoverSec = 0;
                        }
                        await UDM.SetYwpUserAsync(gdkey, "ywp_user_data", data);
                    }
                }
                if (unlockAll)
                {
                    var save = CreateUserHandler.BuildAllYoukaiSave(cfg);
                    await UDM.SetYwpUserAsync(gdkey, "ywp_user_youkai", save.Item1);
                    await UDM.SetYwpUserAsync(gdkey, "ywp_user_youkai_skill", save.Item2);
                    await UDM.SetYwpUserAsync(gdkey, "ywp_user_youkai_bonus_effect", save.Item3);
                    await UDM.SetYwpUserAsync(gdkey, "ywp_user_dictionary", save.Item4);
                }
            }
            if (hasYPoint) { cfg.InitialYPoint = ypoint; applied.Add($"ypoint={ypoint}"); }
            if (hasYMoney) { cfg.InitialYMoney = ymoney; applied.Add($"ymoney={ymoney}"); }
            if (hasHitodama) { cfg.InitialHitodama = hitodama; applied.Add($"hitodama={hitodama}"); }
            if (unlockAll) applied.Add("unlockAll");

            // Gacha settings (server-wide; not per account).
            bool poolDirty = false;
            if (body["gachaShowAll"] is JToken showAllTok && showAllTok.Type == JTokenType.Boolean)
            {
                cfg.Gacha.ShowAll = showAllTok.Value<bool>();
                DM.GameDataManager.ApplyGachaShowAll(cfg.Gacha.ShowAll);
                applied.Add($"gachaShowAll={cfg.Gacha.ShowAll}");
            }
            var poolMode = body["gachaPoolMode"]?.ToString();
            if (!string.IsNullOrEmpty(poolMode) && new[] { "choiceOrAll", "all", "choice" }.Contains(poolMode))
            {
                cfg.Gacha.PoolMode = poolMode; poolDirty = true; applied.Add($"poolMode={poolMode}");
            }
            var maxedMode = body["gachaMaxedMode"]?.ToString();
            if (!string.IsNullOrEmpty(maxedMode) && new[] { "convert", "reroll" }.Contains(maxedMode))
            {
                cfg.Gacha.MaxedMode = maxedMode; applied.Add($"maxedMode={maxedMode}");
            }
            if (body["priceOverrideSet"]?.Value<bool?>() ?? false)
            {
                var po = body["priceOverride"] as JObject;
                var type = po?["type"]?.ToString();
                if (po == null || string.IsNullOrEmpty(type) || type == "none")
                {
                    cfg.Gacha.PriceOverride = null; applied.Add("priceOverride=none");
                }
                else if (new[] { "free", "ymoney", "ypoint" }.Contains(type))
                {
                    cfg.Gacha.PriceOverride = new PuniConfig.PriceOverride
                    {
                        Type = type,
                        Amount = Math.Clamp(po["amount"]?.Value<int?>() ?? 0, 0, 999999999),
                    };
                    applied.Add($"priceOverride={type}:{cfg.Gacha.PriceOverride.Amount}");
                }
            }
            if (body["rarityWeights"] is JObject weights)
            {
                foreach (var prop in weights.Properties())
                {
                    if (int.TryParse(prop.Name, out var r) && r >= 1 && r <= 14
                        && double.TryParse(prop.Value.ToString(), out var w) && w >= 0)
                        cfg.Gacha.RarityWeights[prop.Name] = w;
                }
                poolDirty = true; applied.Add("rarityWeights");
            }
            if (poolDirty) GachaPoolManager.Reload();

            cfg.Save();
            UDM.FlushNow();
            Console.WriteLine($"modmenu apply: accounts={targets.Count} [{string.Join(", ", applied)}]");
            return (applied, targets.Count);
        }

        private static async Task<JObject?> ReadJsonBodyAsync(HttpContext ctx)
        {
            string text;
            using (var reader = new StreamReader(ctx.Request.Body, Encoding.UTF8))
                text = await reader.ReadToEndAsync();
            try { return JObject.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text); }
            catch { return null; }
        }

        // Web page API (richer state/apply). Same token auth.
        public static async Task HandleApplyAsync(HttpContext ctx)
        {
            if (!Authorized(ctx)) { await WriteJson(ctx, 401, new { ok = false, error = "unauthorized" }); return; }
            var body = await ReadJsonBodyAsync(ctx);
            if (body == null) { await WriteJson(ctx, 400, new { ok = false, error = "bad json" }); return; }
            var (applied, accounts) = await ApplyCoreAsync(body);
            await WriteJson(ctx, 200, new
            {
                ok = true,
                accountsApplied = accounts,
                applied,
                state = await BuildStateAsync(),
            });
        }

        // Canonical admin API shared with the APK overlay mod menu:
        //   POST /admin/api   header: X-Mod-Token: <token>
        //   {"action":"get"}                 -> {ok, ypoint, ymoney, hitodama, showAll}
        //   {"action":"set","ypoint":N,...}  -> set values (any subset; all
        //                                       accounts + new-account defaults)
        //   {"action":"unlockAll"}           -> re-grant all youkai
        //   {"action":"gacha","showAll":B}   -> toggle all-gacha display
        //   {"action":"state"|"apply",...}   -> web page extensions
        // Always JSON {ok:bool,...}; auth failure is 401 {ok:false}.
        public static async Task HandleAdminApiAsync(HttpContext ctx)
        {
            if (!Authorized(ctx)) { await WriteJson(ctx, 401, new { ok = false }); return; }
            var body = await ReadJsonBodyAsync(ctx);
            if (body == null) { await WriteJson(ctx, 400, new { ok = false, error = "bad json" }); return; }
            var action = body["action"]?.ToString() ?? "";
            switch (action)
            {
                case "get":
                    await WriteJson(ctx, 200, await BuildGetAsync());
                    return;
                case "set":
                {
                    var apply = new JObject();
                    foreach (var key in new[] { "ypoint", "ymoney", "hitodama", "userId" })
                        if (body[key] != null) apply[key] = body[key]!.DeepClone();
                    var (applied, accounts) = await ApplyCoreAsync(apply);
                    var get = await BuildGetAsync();
                    get["applied"] = JArray.FromObject(applied);
                    get["accountsApplied"] = accounts;
                    await WriteJson(ctx, 200, get);
                    return;
                }
                case "unlockAll":
                {
                    var (applied, accounts) = await ApplyCoreAsync(
                        new JObject { ["unlockAll"] = true, ["userId"] = body["userId"]?.DeepClone() });
                    await WriteJson(ctx, 200, new { ok = true, accountsApplied = accounts, applied });
                    return;
                }
                case "gacha":
                {
                    var apply = new JObject();
                    if (body["showAll"] != null) apply["gachaShowAll"] = body["showAll"]!.DeepClone();
                    var (applied, accounts) = await ApplyCoreAsync(apply);
                    await WriteJson(ctx, 200, new
                    {
                        ok = true,
                        showAll = PuniConfig.Instance.Gacha.ShowAll,
                        accountsApplied = accounts,
                        applied,
                    });
                    return;
                }
                case "state":
                    await WriteJson(ctx, 200, new { ok = true, state = await BuildStateAsync() });
                    return;
                case "apply":
                {
                    var (applied, accounts) = await ApplyCoreAsync(body);
                    await WriteJson(ctx, 200, new
                    {
                        ok = true,
                        accountsApplied = accounts,
                        applied,
                        state = await BuildStateAsync(),
                    });
                    return;
                }
                default:
                    await WriteJson(ctx, 400, new { ok = false, error = "unknown action" });
                    return;
            }
        }

        // Current values for the overlay: first existing account, else the
        // new-account defaults from puni_config.
        private static async Task<JObject> BuildGetAsync()
        {
            var cfg = PuniConfig.Instance;
            long ypoint = cfg.InitialYPoint;
            long ymoney = cfg.InitialYMoney;
            long hitodama = cfg.InitialHitodama;
            var targets = await TargetAccounts(null);
            if (targets.Count > 0)
            {
                var acc = targets[0];
                var data = await UDM.GetYwpUserAsync<YwpUserData>(acc.Gdkey!, "ywp_user_data");
                var items = await UDM.GetYwpUserAsync<string>(acc.Gdkey!, "ywp_user_item");
                ypoint = ParseItemCount(items, YPointItemId);
                if (data != null)
                {
                    ymoney = data.YMoney;
                    hitodama = data.Hitodama + data.FreeHitodama;
                }
            }
            return new JObject
            {
                ["ok"] = true,
                ["ypoint"] = ypoint,
                ["ymoney"] = ymoney,
                ["hitodama"] = hitodama,
                ["showAll"] = cfg.Gacha.ShowAll,
                ["accounts"] = targets.Count,
            };
        }
    }
}
