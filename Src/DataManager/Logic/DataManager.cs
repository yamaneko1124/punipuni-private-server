using System.Data.Common;

namespace Puniemu.Src.DataManager.Logic
{
    public static class DataManager
    {
        public static GameDataManager GameDataManager = new GameDataManager();

        public static string? SupabaseKey { get; private set; }

        public static string? SupabaseURL { get; private set; }

        public static string? PostgresConnectionString { get; private set; }

        // Kestrel cap on simultaneous open connections
        public static int MaxConnections { get; private set; }

        // Account cache ceiling. New players are refused while the cache is at capacity.
        public static int MaxCachedAccounts { get; private set; }

        // If false, the data download will be downloaded from a different server rather than the Supabase storage. Supabase storage method isnt implemented yet
        public static bool IsDataDownloadFromSupabase { get; private set; }

        //0 if the data is retrieved from Supabase
        public static string? DataDownloadURL { get; private set; }

        public static string? GameVersion { get; private set; }

        // Public base URL handed to the client as gameServerUrl / webServerIp.
        // appsettings "GameServerURL"; defaults to the localtunnel fixed subdomain
        // baked into the patched APK.
        public static string GameServerURL { get; private set; } = "https://punipuni-private.loca.lt";

        // Upstream official CDN that /eal/* resource requests are proxied to
        // (with on-disk cache), so clients on overseas/datacenter IPs (UGPhone
        // etc.) never talk to resource.yw-p.com directly. The client is told
        // imgServer = GameServerURL + "/eal" instead.
        public static string ResourceUpstreamURL { get; private set; } = "https://resource.yw-p.com/eal";

        public static string EmailForAuthMessages { get; private set; }

        public static string AppPasswordForAuthMessages { get; private set; }
        //Can be displayed in text boxes
        public static string? ServerName { get; private set; }

        //Specifies if the current run is meant for WibWob or Puni
        public static bool IsWibWob { get; set; }

        //is the data download built in?
        public static void StaticInit(IConfiguration config)
        {
            SupabaseKey = config["SupabaseKey"];
            SupabaseURL = config["SupabaseURL"];
            PostgresConnectionString = config["PostgresConnectionString"];
            MaxConnections = int.TryParse(config["MaxConnections"], out var maxConnections) ? maxConnections : 1500;
            MaxCachedAccounts = int.TryParse(config["MaxCachedAccounts"], out var maxCachedAccounts) ? maxCachedAccounts : 2000;
            GameVersion = config["GameVersion"] ?? "4.180.0";
            GameServerURL = (config["GameServerURL"] ?? "https://punipuni-private.loca.lt").TrimEnd('/');
            ServerName = config["ServerName"] ?? "Puniemu Local";
            EmailForAuthMessages = config["EmailForAuthMessages"];
            AppPasswordForAuthMessages = config["AppPasswordForAuthMessages"];
            if (bool.TryParse(config["IsWibWob"], out bool isWib))
            {
                IsWibWob = isWib;
            }
            else IsWibWob = false;
            //now check if the data download link is 0. if it is, it means we will draw the data download files from supabase storage
            if (int.TryParse(config["DataDownloadURL"], out int result) && result == 0)
            {
                IsDataDownloadFromSupabase = true;
            }
            else DataDownloadURL = (config["DataDownloadURL"] ?? (GameServerURL + "/eal")).TrimEnd('/');
            ResourceUpstreamURL = (config["ResourceUpstreamURL"] ?? "https://resource.yw-p.com/eal").TrimEnd('/');
        }
    }
}
