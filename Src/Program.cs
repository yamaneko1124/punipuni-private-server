using Microsoft.AspNetCore.Rewrite;
using Puniemu.Src.Server.GameServer.Requests.DefaultHandler.Logic;
using Puniemu.Src.Server.GameServer.Requests.GetL5IDStatus.Logic;
using Puniemu.Src.Server.GameServer.Requests.CreateUser.Logic;
using Puniemu.Src.Server.GameServer.Requests.Init.Logic;
using Puniemu.Src.Server.GameServer.Requests.GetMaster.Logic;
using Puniemu.Src.Server.L5ID.Requests.CreateGDKey.Logic;
using Puniemu.Src.Server.GameServer.Requests.GetGdkeyAccounts.Logic;
using Puniemu.Src.Server.GameServer.Requests.UpdateProfile.Logic;
using Puniemu.Src.Server.GameServer.Requests.DeleteUser.Logic;
using Puniemu.Src.Server.GameServer.Requests.UserInfoRefresh.Logic;
using Puniemu.Src.Server.GameServer.Requests.UserStageRanking.Logic;
using Puniemu.Src.Server.GameServer.Requests.Login.Logic;
using Puniemu.Src.Server.GameServer.Requests.BuyHitodama.Logic;
using Puniemu.Src.Server.GameServer.Requests.InitBilling.Logic;
using Puniemu.Src.Server.GameServer.Requests.DeckEdit.Logic;
using Puniemu.Src.Server.GameServer.Requests.GameEnd.Logic;
using Puniemu.Src.Server.GameServer.Requests.GameEnd;
using Puniemu.Src.Server.GameServer.Requests.Rename.Logic;
using Puniemu.Src.Server.GameServer.Requests.GameUseItem.Logic;
using Puniemu.Src.Server.GameServer.Requests.GameContinue.Logic;
using Puniemu.Src.Server.GameServer.Requests.LoginStamp.Logic;
using Puniemu.Src.Server.GameServer.Requests.ExecuteGacha.Logic;
using Puniemu.Src.Server.GameServer.Requests.InitCollectMenu.Logic;
using Puniemu.Src.Server.GameServer.Requests.Friend.Logic;
using Puniemu.Src.Server.GameServer.Requests.FriendRequest.Logic;
using Puniemu.Src.Server.GameServer.Requests.FriendSearch.Logic;
using Puniemu.Src.Server.GameServer.Requests.FriendRequestDelete.Logic;
using Puniemu.Src.Server.GameServer.Requests.InitGoku.Logic;
using Puniemu.Src.Server.GameServer.Requests.UpdateGokuStory.Logic;
using Puniemu.Src.Server.GameServer.Requests.UpdateGokuMenu.Logic;
using Puniemu.Src.Server.GameServer.Requests.InitCrystal.Logic;
using Puniemu.Src.Server.GameServer.Requests.UpdateCrystalMenu.Logic;
using Puniemu.Src.Server.GameServer.Requests.FriendDelete.Logic;
using Puniemu.Src.Server.GameServer.Requests.GetPresentBox.Logic;
using Puniemu.Src.Server.GameServer.Requests.GameEndScoreAttack.Logic;
using Puniemu.Src.Server.GameServer.Requests.InitScoreAttack.Logic;
using Puniemu.Src.Server.GameServer.Requests.StartScoreAttack.Logic;
using Puniemu.Src.Server.GameServer.Requests.MapWarp.Logic;
using Puniemu.Src.Server.GameServer.Requests.MapUnLock.Logic;


using Puniemu.Src.Utils.GeneralUtils;
using Puniemu.Src.Server.GameServer.Requests.FriendRequestAccept.Logic;
using Puniemu.Src.Server.GameServer.Requests.GetRanking.Logic;
using Puniemu.Src.Server.L5ID.Requests;
using Puniemu.Src.DataManager.Logic;
using Puniemu.Src.Server.GameServer.Requests.UpdateTutorialFlag.Logic;
using Puniemu.Src.Server.GameServer.Requests.Game.GameStart.Logic;
using Newtonsoft.Json;
using Puniemu.Src.Server.GameServer.Requests.Init.InitGacha.Logic.Puni;
using Puniemu.Src.Server.GameServer.Requests.Init.InitGacha.Logic.WibWob;
using Puniemu.Src.Server.GameServer.Requests.BuyItem.Logic;
using Puniemu.Src.Server.GameServer.Requests.Map.Map.Logic;
using Puniemu.Src.Server.GameServer.Requests.LevelLockOff.Logic;
using Puniemu.Src.Server.GameServer.Requests.GetMission.Logic;
using Puniemu.Src.Server.GameServer.Requests.UseItem.Logic;
using Puniemu.Src.Server.GameServer.Requests.Watch.InitWatch.Logic;
using Puniemu.Src.Server.GameServer.Requests.Watch.UpdateWatchReadFlg.Logic;
using Puniemu.Src.Server.GameServer.Requests.Conflate.Logic;
using Puniemu.Src.Server.GameServer.Requests.UseAddition.Logic;
using Puniemu.Src.Server.GameServer.Requests.MissionReward.Logic;
using Puniemu.Src.Server.CustomAuth.Requests.Link.Logic;
using Puniemu.Src.Server.GameServer.Requests.SerialConfirm.Logic;
using Puniemu.Src.Server.GameServer.Requests.ReleaseYoukai.Logic;
using Puniemu.Src.Server.GameServer.Requests.EvolveYoukai.Logic;
namespace Puniemu.Src;
class Program
{
    static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        //Add the config to DataManager so it can be used globally
        DataManager.Logic.DataManager.StaticInit(builder.Configuration);

        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Limits.MaxConcurrentConnections = DataManager.Logic.DataManager.MaxConnections;
        });

        var app = builder.Build();
        //Rewrite to redirect mainly all .NHN requests to .NHN/, as ASP.NET Core thinks it's static serving otherwise or something 
        //second rewrite is in case it's for example /////////////////////init.nhn it makes it /init.nhn
        var rewriteOptions = new RewriteOptions()
           .AddRewrite(@"^/+(.+)$", "/$1", skipRemainingRules: false)
           .AddRewrite(@"^(.+\.nhn)$", "$1/", skipRemainingRules: false);


        app.UseRewriter(rewriteOptions);
        // REQLOG: timestamped, path-only request log (no query string, so
        // no udkey/apkey values) to pinpoint where the real client stops.
        // Also kept in a ring buffer served at /diag (Japanese summary).
        var reqLog = new System.Collections.Concurrent.ConcurrentQueue<string>();
        app.Use(async (ctx, next) =>
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { await next(); }
            finally
            {
                var line = $"REQLOG {DateTimeOffset.UtcNow:yyyy-MM-ddTHH:mm:ssZ} {ctx.Request.Method} {ctx.Request.Path.Value} -> {ctx.Response.StatusCode} {sw.ElapsedMilliseconds}ms len={ctx.Request.ContentLength}";
                Console.WriteLine(line);
                reqLog.Enqueue(line);
                while (reqLog.Count > 500) reqLog.TryDequeue(out _);
            }
        });
        app.MapGet("/diag", async ctx =>
        {
            ctx.Response.ContentType = "text/plain; charset=utf-8";
            var lines = reqLog.ToArray();
            int Count(string p) => lines.Count(l => l.Contains(" " + p));
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("ぷにぷに診断ログ（Puniemu C#版）");
            sb.AppendLine($"届いた通信: init={Count("/init.nhn")} active={Count("active")} getMaster={Count("/getMaster.nhn")} create_gdkey={Count("create_gdkey")} createUser={Count("/createUser.nhn")} login={Count("/login.nhn")} getGdkeyAccounts={Count("/getGdkeyAccounts.nhn")} リソース/eal={Count("/eal/")}");
            sb.AppendLine("--- 直近の通信（パスと応答コードのみ）---");
            foreach (var l in lines) sb.AppendLine(l);
            await ctx.Response.WriteAsync(sb.ToString());
        });

        //Refuse new players while the account cache is at capacity
        app.Use(async (ctx, next) =>
        {
            try
            {
                await next();
            }
            catch (UserDataManager.Logic.UserDataManager.ServerFullException)
            {
                if (!ctx.Response.HasStarted)
                {
                    ctx.Response.StatusCode = 503;
                    var serverFullMsg = new Src.Server.GameServer.DataClasses.MsgBoxResponse("The server is full.\nPlease try again later.", "Busy");
                    await ctx.Response.WriteAsync(NHNCrypt.Logic.NHNCrypt.EncryptResponse(JsonConvert.SerializeObject(serverFullMsg)));
                }
            }
        });

        //Init database connection
        UserDataManager.Logic.UserDataManager.Initialize();

        //Add shutdown async from userdatadb
        app.Lifetime.ApplicationStopping.Register(() =>
        {
            Console.WriteLine("server stopping: flushing accounts");

            try
            {
                Task.Run(async () =>
                {
                    await UserDataManager.Logic.UserDataManager.ShutdownAsync();
                }).GetAwaiter().GetResult();

                Console.WriteLine("flush complete");
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }
        });

        if (bool.TryParse(builder.Configuration["UseHttpsRedirect"], out var httpsRedirect) && httpsRedirect) app.UseHttpsRedirection();
        app.Use(async (ctx, next) =>
        {
            var path = ctx.Request.Path.Value;

            if (path != null && path.StartsWith("/eal/") && path.EndsWith("/"))
            {
                ctx.Request.Path = path.TrimEnd('/');
            }
            // Client concatenates imgServer (= <base>/eal) with
            // "<version>/<date>/<file>" and no slash: /eal1.0.3/...,
            // /eal1.2.0/..., /eal1.3.0/... all mean /eal/<date>/<file>.
            else if (path != null)
            {
                var m = System.Text.RegularExpressions.Regex.Match(
                    path, @"^/eal[0-9]+(?:\.[0-9]+)*(/.*)$");
                if (m.Success)
                {
                    ctx.Request.Path = "/eal" + m.Groups[1].Value.TrimEnd('/');
                }
            }

            await next();
        });
        //Assign handlers
        AssignResourceProxyHandlers(app);
        AssignModMenuHandlers(app);
        AssignCustomAuthHandlers(app);
        AssignL5IDHandlers(app);
        AssignGameServerHandlers(app);
        AssignDefault(app);
        app.Run();
    }

    static void AssignL5IDHandlers(WebApplication app)
    {
        const string L5ID_BASE = "/api/v1/";
        // for Puni 
        app.MapGet("/l5id" + L5ID_BASE +"active/", async ctx =>
        {
            await Puniemu.Src.Server.L5ID.Requests.Active.Logic.Puni.ActiveHandler.HandleAsync(ctx);
        });
        app.MapGet("/l5id" + L5ID_BASE + "create_gdkey/", async ctx =>
        {
            await CreateGDKeyHandler.HandleAsync(ctx);
        });
        //For WibWob
        app.MapGet(L5ID_BASE + "active.nhn/", async ctx =>
        {
            await Puniemu.Src.Server.L5ID.Requests.Active.Logic.WibWob.ActiveHandler.HandleAsync(ctx);
        });
        app.MapGet(L5ID_BASE + "create_gdkey.nhn/", async ctx =>
        {
            await CreateGDKeyHandler.HandleAsync(ctx);
        });
        // Uniplay-style initial URLs: the patched APK only swaps the host of
        // https://pf-api-dev.uniplay.jp/api/v1/active?apkey=... , so the same
        // paths must work here too. One pattern each: ASP.NET routing treats a
        // trailing slash as equivalent, and registering both forms is an
        // AmbiguousMatchException (verified). GET or POST both accepted.
        app.MapMethods(L5ID_BASE + "active", new[] { "GET", "POST" }, async ctx =>
        {
            await Puniemu.Src.Server.L5ID.Requests.Active.Logic.Puni.ActiveHandler.HandleAsync(ctx);
        });
        app.MapMethods(L5ID_BASE + "create_gdkey", new[] { "GET", "POST" }, async ctx =>
        {
            await CreateGDKeyHandler.HandleAsync(ctx);
        });
    }

    // Resource download proxy: GET/HEAD /eal/{*filePath}
    // The client is told imgServer = <private base>/eal (init response), and
    // the patched APK also rewrites resource.yw-p.com URLs to the private
    // host, so overseas/datacenter-IP clients (UGPhone etc.) never need to
    // reach the official CDN (which may geo-block them) or use a VPN.
    // Files are fetched once from the official CDN and cached on disk under
    // data/resource_cache/, then served from cache.
    static readonly HttpClient ResourceHttp = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SemaphoreSlim> ResourceLocks = new();

    // Basename -> full path index over data/resource_cache/. The cache is
    // laid out by category (sound/, image/, skill/, ...) while the client
    // requests eal1.0.3/<date>/<file>, so misses fall back to a basename
    // lookup. Rebuilt on a miss when the last build is over 30s old, so
    // extracting punidata into data/resource_cache/ while the server is
    // already running takes effect without a restart (an index built
    // before the extraction would otherwise stay empty forever).
    static Dictionary<string, string> _resourceBasenameIndex = new(StringComparer.OrdinalIgnoreCase);
    static DateTime _resourceIndexBuiltAt = DateTime.MinValue;
    static readonly object _resourceIndexLock = new();

    static bool _resourceIndexRebuilding;

    static bool TryFindResourceByBasename(string basename, out string? path)
    {
        lock (_resourceIndexLock)
        {
            if (_resourceBasenameIndex.TryGetValue(basename, out var hit) && File.Exists(hit))
            {
                path = hit;
                return true;
            }
            if ((DateTime.UtcNow - _resourceIndexBuiltAt).TotalSeconds < 30
                && _resourceIndexBuiltAt != DateTime.MinValue)
            {
                path = null;
                return false;
            }
            if (_resourceBasenameIndex.Count > 0)
            {
                // A full scan of ~57k files takes seconds on a phone and
                // holding the lock stalls every other resource request,
                // which the client reports as a communication error
                // mid-download. Rebuild in the background instead and
                // answer this miss immediately.
                if (!_resourceIndexRebuilding)
                {
                    _resourceIndexRebuilding = true;
                    _resourceIndexBuiltAt = DateTime.UtcNow;
                    _ = Task.Run(() =>
                    {
                        try { RebuildResourceIndex(); }
                        finally { lock (_resourceIndexLock) { _resourceIndexRebuilding = false; } }
                    });
                }
                path = null;
                return false;
            }
            RebuildResourceIndexLocked();
            if (_resourceBasenameIndex.TryGetValue(basename, out var rebuilt))
            {
                path = rebuilt;
                return true;
            }
            path = null;
            return false;
        }
    }

    static void RebuildResourceIndex()
    {
        var index = BuildResourceIndex();
        lock (_resourceIndexLock)
        {
            _resourceBasenameIndex = index;
            _resourceIndexBuiltAt = DateTime.UtcNow;
        }
        Console.WriteLine($"resource basename index: {index.Count} files");
    }

    static void RebuildResourceIndexLocked()
    {
        _resourceBasenameIndex = BuildResourceIndex();
        _resourceIndexBuiltAt = DateTime.UtcNow;
        Console.WriteLine($"resource basename index: {_resourceBasenameIndex.Count} files");
    }

    static Dictionary<string, string> BuildResourceIndex()
    {
            var index = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var candidates = new[]
            {
                Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "data", "resource_cache")),
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "data", "resource_cache")),
            };
            foreach (var candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(candidate)) continue;
                foreach (var file in Directory.EnumerateFiles(candidate, "*", SearchOption.AllDirectories))
                {
                    var name = Path.GetFileName(file);
                    if (!index.ContainsKey(name)) index[name] = file;
                }
                if (index.Count > 0) break;
            }
            return index;
    }

    static void AssignResourceProxyHandlers(WebApplication app)
    {
        // The client concatenates imgServer (= <base>/eal) with
        // "1.0.3/<date>/<file>" and no slash, producing /eal1.0.3/... .
        foreach (var pattern in new[] { "/eal/{*filePath}", @"/eal{version:regex(^\d+(\.\d+)*$)}/{*filePath}" })
        app.MapMethods(pattern, new[] { "GET", "HEAD" }, async (HttpContext ctx, string filePath) =>
        {
            // Path safety: plain relative path segments only.
            if (string.IsNullOrWhiteSpace(filePath)
                || filePath.Split('/').Any(seg => seg.Length == 0 || seg == "." || seg == ".."
                    || seg.Any(c => !(char.IsLetterOrDigit(c) || c == '.' || c == '_' || c == '-' || c == '+'))))
            {
                ctx.Response.StatusCode = 400;
                return;
            }

            var cacheRoot = Path.Combine(app.Environment.ContentRootPath, "data", "resource_cache");
            var cachePath = Path.GetFullPath(Path.Combine(cacheRoot, filePath.Replace('/', Path.DirectorySeparatorChar)));
            if (!cachePath.StartsWith(Path.GetFullPath(cacheRoot), StringComparison.Ordinal))
            {
                ctx.Response.StatusCode = 400;
                return;
            }

            var isHead = ctx.Request.Method == "HEAD";
            if (!File.Exists(cachePath)
                && TryFindResourceByBasename(Path.GetFileName(filePath), out var indexedPath)
                && indexedPath != null)
            {
                cachePath = indexedPath;
            }
            if (!File.Exists(cachePath))
            {
                var gate = ResourceLocks.GetOrAdd(filePath, _ => new SemaphoreSlim(1, 1));
                await gate.WaitAsync();
                try
                {
                    if (!File.Exists(cachePath))
                    {
                        // ResourceUpstreamURL="off" (or empty) disables the
                        // upstream fetch entirely: cache-only, no external
                        // communication. See README_termux.md.
                        var upstreamBase = DataManager.Logic.DataManager.ResourceUpstreamURL;
                        if (string.IsNullOrWhiteSpace(upstreamBase)
                            || upstreamBase.Equals("off", StringComparison.OrdinalIgnoreCase))
                        {
                            ctx.Response.StatusCode = 404;
                            return;
                        }
                        var upstream = upstreamBase + "/" + filePath;
                        using var req = new HttpRequestMessage(isHead ? HttpMethod.Head : HttpMethod.Get, upstream);
                        req.Headers.UserAgent.ParseAdd("Puniemu/4.180.0");
                        HttpResponseMessage resp;
                        try
                        {
                            resp = await ResourceHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"resource proxy upstream error {filePath}: {ex.Message}");
                            ctx.Response.StatusCode = 502;
                            return;
                        }
                        using (resp)
                        {
                            if (!resp.IsSuccessStatusCode)
                            {
                                ctx.Response.StatusCode = (int)resp.StatusCode;
                                return;
                            }
                            if (isHead)
                            {
                                ctx.Response.ContentType = resp.Content.Headers.ContentType?.ToString() ?? "application/octet-stream";
                                if (resp.Content.Headers.ContentLength.HasValue)
                                    ctx.Response.ContentLength = resp.Content.Headers.ContentLength.Value;
                                return;
                            }
                            Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
                            var tmpPath = cachePath + ".tmp-" + Guid.NewGuid().ToString("N");
                            await using (var fs = File.Create(tmpPath))
                            {
                                await resp.Content.CopyToAsync(fs);
                            }
                            File.Move(tmpPath, cachePath, overwrite: true);
                            Console.WriteLine($"resource proxy cached {filePath} ({new FileInfo(cachePath).Length} bytes)");
                        }
                    }
                }
                finally
                {
                    gate.Release();
                }
            }

            var provider = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
            if (!provider.TryGetContentType(cachePath, out var contentType))
                contentType = "application/octet-stream";
            ctx.Response.ContentType = contentType;
            ctx.Response.ContentLength = new FileInfo(cachePath).Length;
            ctx.Response.Headers.CacheControl = "public, max-age=86400";
            if (!isHead)
                await ctx.Response.SendFileAsync(cachePath);
        });
    }

    static void AssignModMenuHandlers(WebApplication app)
    {
        // Personal-use mod menu page + token-authenticated admin API.
        // Canonical admin API (APK overlay mod menu contract).
        app.MapPost("/admin/api", async ctx =>
        {
            await Puniemu.Src.Server.ModMenu.ModMenuHandler.HandleAdminApiAsync(ctx);
        });
        app.MapGet("/modmenu", async ctx =>
        {
            await Puniemu.Src.Server.ModMenu.ModMenuHandler.HandlePageAsync(ctx);
        });
        app.MapGet("/modmenu/api/state", async ctx =>
        {
            await Puniemu.Src.Server.ModMenu.ModMenuHandler.HandleStateAsync(ctx);
        });
        app.MapPost("/modmenu/api/apply", async ctx =>
        {
            await Puniemu.Src.Server.ModMenu.ModMenuHandler.HandleApplyAsync(ctx);
        });
    }

    static void AssignCustomAuthHandlers(WebApplication app)
    {
        app.MapPost("/auth/link", async ctx =>
        {
            await InitAccountActionHandler.HandleAsync(ctx, true);
        });
        app.MapPost("/auth/restore", async ctx =>
        {
            await InitAccountActionHandler.HandleAsync(ctx, false);
        });
    }


    static void AssignGameServerHandlers(WebApplication app)
    {
        //Used as a bootstrap for custom auth
        app.MapGet("/help/inquiry/top.nhn", async ctx =>
        {
            var helpPath = Path.Combine(app.Environment.ContentRootPath, "dataDownload/help.html");
            if (!File.Exists(helpPath))
            {
                // No help page bundled: serve the mod menu instead, so it can
                // be opened from the in-game WebView (token still required).
                await Puniemu.Src.Server.ModMenu.ModMenuHandler.HandlePageAsync(ctx);
                return;
            }
            var html = await File.ReadAllTextAsync(helpPath);

            var userId = ctx.Request.Query["userId"].ToString();
            var appVer = ctx.Request.Query["appVer"].ToString();
            var sdkVer = ctx.Request.Query["sdkVer"].ToString();

            var inject = $$"""
        <script>
        window.__PARAMS__ = {
            userId: {{System.Text.Json.JsonSerializer.Serialize(userId)}},
            appVer: {{System.Text.Json.JsonSerializer.Serialize(appVer)}},
            sdkVer: {{System.Text.Json.JsonSerializer.Serialize(sdkVer)}}
        };
        </script>
        """;

            html = inject + html;

            ctx.Response.ContentType = "text/html; charset=utf-8";
            await ctx.Response.WriteAsync(html);
        });

        app.MapPost("/init.nhn", async ctx =>
        {
            await InitHandler.HandleAsync(ctx);
        });
        app.MapPost("/evolveYoukai.nhn", async ctx =>
        {
            await EvolveYoukaiHandler.HandleAsync(ctx);
        });
        app.MapPost("/releaseYoukai.nhn", async ctx =>
        {
            await ReleaseYoukaiHandler.HandleAsync(ctx);
        });
        app.MapPost("/initWatch.nhn", async ctx =>
        {
            await InitWatchHandler.HandleAsync(ctx);
        });
        app.MapPost("/updateWatchReadFlg.nhn", async ctx =>
        {
            await UpdateWatchReadFlgHandler.HandleAsync(ctx);
        });
        app.MapPost("/serialConfirm.nhn", async ctx =>
        {
            await SerialConfirmHandler.HandleAsync(ctx);
        });
        app.MapPost("/getMaster.nhn", async ctx =>
        {
            await GetMasterHandler.HandleAsync(ctx);
        });
        app.MapPost("/ageConfirm.nhn", async ctx =>
        {
            await ctx.Response.WriteAsync(NHNCrypt.Logic.NHNCrypt.EncryptResponse(JsonConvert.SerializeObject(new Src.Server.GameServer.DataClasses.MsgBoxResponse("Puniemu does not support\npaid content.", "Support NHN"))));
        });
        app.MapPost("/createUser.nhn", async ctx =>
        {
            await CreateUserHandler.HandleAsync(ctx);
        });
        app.MapPost("/conflate.nhn", async ctx =>
        {
            await ConflateHandler.HandleAsync(ctx);
        });
        app.MapPost("/getGdkeyAccounts.nhn", async ctx =>
        {
            await GetGdkeyAccountsHandler.HandleAsync(ctx);
        });
        app.MapPost("/updateTutorialFlg.nhn", async ctx =>
        {
            await UpdateTutorialFlagHandler.HandleAsync(ctx);
        });
        app.MapPost("/getL5idStatus.nhn", async ctx =>
        {
            await GetL5IDStatusHandler.HandleAsync(ctx);
        });
        app.MapPost("/updateProfile.nhn", async ctx =>
        {
            await UpdateProfileHandler.HandleAsync(ctx);
        });
        app.MapPost("/missionReward.nhn", async ctx =>
        {
            await MissionRewardHandler.HandleAsync(ctx);
        });
        app.MapPost("/deleteUser.nhn", async ctx =>
        {
            await DeleteUserHandler.HandleAsync(ctx);
        });
        app.MapPost("/userInfoRefresh.nhn", async ctx =>
        {
            await UserInfoRefreshHandler.HandleAsync(ctx);
        });
        app.MapPost("/userStageRanking.nhn", async ctx =>
        {
            await UserStageRankingHandler.HandleAsync(ctx);
        });
        app.MapPost("/login.nhn", async ctx =>
        {
            await LoginHandler.HandleAsync(ctx);
        });
        app.MapPost("/levelLockOff.nhn", async ctx =>
        {
            await LevelLockOffHandler.HandleAsync(ctx);
        });
        app.MapPost("/buyHitodama.nhn", async ctx =>
        {
            await BuyHitodamaHandler.HandleAsync(ctx);
        });
        app.MapPost("/map.nhn", async ctx =>
        {
            await MapHandler.HandleAsync(ctx);
        });
        app.MapPost("/getMission.nhn", async ctx =>
        {
            await GetMissionHandler.HandleAsync(ctx, 0);
        });
        app.MapPost("/buyItem.nhn", async ctx =>
        {
            await BuyItemHandler.HandleAsync(ctx);
        });
        app.MapPost("/useItem.nhn", async ctx =>
        {
            await UseItemHandler.HandleAsync(ctx);
        });
        app.MapPost("/getLimitHitodama.nhn", async ctx =>
        {
            //an empty response works. seems to be unused, also a wibwob exclusive request.
            await ctx.Response.WriteAsync(NHNCrypt.Logic.NHNCrypt.EncryptResponse("{}"));
        });
        app.MapPost("/initBilling.nhn", async ctx =>
        {
            await InitBillingHandler.HandleAsync(ctx);
        });
        app.MapPost("/gameStart.nhn", async ctx =>
        {
            await GameStartHandler.HandleAsync(ctx);
        });
        app.MapPost("/deckEdit.nhn", async ctx =>
        {
            await DeckEditHandler.HandleAsync(ctx);
        });
        app.MapPost("/gameEnd.nhn", async ctx =>
        {
            await GameEndHandler.HandleAsync(ctx, GameEndType.GameEnd);
        });
        app.MapPost("/rename.nhn", async ctx =>
        {
            await RenameHandler.HandleAsync(ctx);
        });
        app.MapPost("/gameUseItem.nhn", async ctx =>
        {
            await GameUseItemHandler.HandleAsync(ctx);
        });
        app.MapPost("/gameRetire.nhn", async ctx =>
        {
            await GameEndHandler.HandleAsync(ctx, GameEndType.GameRetire);
        });
        app.MapPost("/gameContinue.nhn", async ctx =>
        {
            await GameContinueHandler.HandleAsync(ctx);
        });
        app.MapPost("/loginStamp.nhn", async ctx =>
        {
            await LoginStampHandler.HandleAsync(ctx);
        });
        app.MapPost("/initGacha.nhn", async ctx =>
        {
            if(DataManager.Logic.DataManager.IsWibWob) await Src.Server.GameServer.Requests.Init.InitGacha.Logic.WibWob.InitGachaHandler.HandleAsync(ctx);
            else await Src.Server.GameServer.Requests.Init.InitGacha.Logic.Puni.InitGachaHandler.HandleAsync(ctx);
        });
        app.MapPost("/executeGacha.nhn", async ctx =>
        {
            await ExecuteGachaHandler.HandleAsync(ctx);
        });
        app.MapPost("/gacha.nhn", async ctx =>
        {
            await ExecuteGachaHandler.HandleAsync(ctx);
        });
        app.MapPost("/friend.nhn", async ctx =>
        {
            await FriendsHandler.HandleAsync(ctx);
        });
        app.MapPost("/initCollectMenu.nhn", async ctx =>
        {
            await InitCollectMenuHandler.HandleAsync(ctx);
        });
        app.MapPost("/useAddition.nhn", async ctx =>
        {
            await UseAdditionHandler.HandleAsync(ctx);
        });
        app.MapPost("/initGoku.nhn", async ctx =>
        {
            await InitGokuHandler.HandleAsync(ctx);
        });
        app.MapPost("/updateGokuStory.nhn", async ctx =>
        {
            await UpdateGokuStoryHandler.HandleAsync(ctx);
        });
        app.MapPost("/friendSearch.nhn", async ctx =>
        {
            await FriendSearchHandler.HandleAsync(ctx);
        });
        app.MapPost("/friendRequest.nhn", async ctx =>
        {
            await FriendRequestHandler.HandleAsync(ctx);
        });
        app.MapPost("/friendRequestDelete.nhn", async ctx =>
        {
            await FriendRequestDeleteHandler.HandleAsync(ctx);
        });
        app.MapPost("/friendRequestAccept.nhn", async ctx =>
        {
            await FriendRequestAcceptHandler.HandleAsync(ctx);
        });
        app.MapPost("/initCrystal.nhn", async ctx =>
        {
            await InitCrystalHandler.HandleAsync(ctx);
        });
        app.MapPost("/updateGokuMenu.nhn", async ctx =>
        {
            await UpdateGokuMenuHandler.HandleAsync(ctx);
        });
        app.MapPost("/updateCrystalMenu.nhn", async ctx =>
        {
            await UpdateCrystalMenuHandler.HandleAsync(ctx);
        });
        app.MapPost("/friendDelete.nhn", async ctx =>
        {
            await FriendDeleteHandler.HandleAsync(ctx);
        });
        app.MapPost("/getPresentBox.nhn", async ctx =>
        {
            await GetPresentBoxHandler.HandleAsync(ctx);
        });
        app.MapPost("/getRanking.nhn", async ctx =>
        {
            await GetRankingHandler.HandleAsync(ctx);
        });
        app.MapPost("/mapWarp.nhn", async ctx =>
        {
            await MapWarpHandler.HandleAsync(ctx);
        });
        app.MapPost("/gameStartScoreAttack.nhn", async ctx =>
        {
            await StartScoreAttackHandler.HandleAsync(ctx);
        });
        app.MapPost("/gameEndScoreAttack.nhn", async ctx =>
        {
            await GameEndScoreAttackHandler.HandleAsync(ctx);
        });
        app.MapPost("/initScoreAttack.nhn", async ctx =>
        {
            await InitScoreAttackHandler.HandleAsync(ctx);
        });
        app.MapPost("/mapUnLock.nhn", async ctx =>
        {
            await MapUnLockHandler.HandleAsync(ctx);
        });
    }

    //Assigns all other, unknown request paths
    static void AssignDefault(WebApplication app)
    {
        app.MapFallback(async context =>
        {
            await DefaultHandler.HandleAsync(context);
        });
    }

}
