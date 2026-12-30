using Newtonsoft.Json;
using System.Collections.Concurrent;
using System.Reflection;
using System.Text;

namespace Puniemu.Src.DataManager.Logic;

public class GameDataManager
{
    public ConcurrentDictionary<string, string> GamedataCache = new();
    private string? _originalGachaTable;
    public GameDataManager()
    {
        CacheGamedataFromResources();
        CacheGamedataFromDisk();
        if (GamedataCache.TryGetValue("ywp_mst_gacha", out var gacha))
            _originalGachaTable = gacha;
        ApplyGachaShowAll(PuniConfig.Instance.Gacha.ShowAll);
    }

    // gacha.showAll: rewrite every ywp_mst_gacha row to always-in-period
    // (start 2015-01-01, end / display-end 9999-01-01) so the client lists
    // collab and limited gachas too. All other columns (banner resource,
    // name, price, pull count) keep their master values. Applied to the
    // cache, so getMaster / initGacha / login all serve the same table.
    // Toggling from the mod menu swaps between original and rewritten.
    public void ApplyGachaShowAll(bool showAll)
    {
        if (_originalGachaTable == null) return;
        if (!showAll)
        {
            GamedataCache["ywp_mst_gacha"] = _originalGachaTable;
            Console.WriteLine("gacha showAll=off (master dates as-is)");
            return;
        }
        try
        {
            var tableData = GetTableStringFromJsonRaw(_originalGachaTable);
            var rows = tableData.Split('*');
            int rewritten = 0;
            for (int i = 0; i < rows.Length; i++)
            {
                if (string.IsNullOrEmpty(rows[i])) continue;
                var cols = rows[i].Split('|');
                if (cols.Length < 20) continue;
                cols[1] = "2015-01-01 00:00:00";   // start date
                cols[2] = "9999-01-01 00:00:00";   // end date
                cols[19] = "9999-01-01 00:00:00";  // display end date
                rows[i] = string.Join("|", cols);
                rewritten++;
            }
            GamedataCache["ywp_mst_gacha"] = JsonConvert.SerializeObject(
                new Dictionary<string, string> { ["tableData"] = string.Join("*", rows) });
            Console.WriteLine($"gacha showAll=on ({rewritten} gachas always in-period)");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"gacha showAll rewrite failed ({ex.Message}); serving master as-is");
            GamedataCache["ywp_mst_gacha"] = _originalGachaTable;
        }
    }

    private static string GetTableStringFromJsonRaw(string raw)
    {
        try
        {
            var json = JsonConvert.DeserializeObject<Dictionary<string, object>>(raw);
            if (json != null && json.TryGetValue("tableData", out var td) && td is string s)
                return s;
        }
        catch { }
        return raw;
    }
    // Files in ./Resources/*.txt (working dir or exe dir) override embedded
    // resources, so master data can be added/replaced without rebuilding.
    // A file may contain either {"tableData":"..."} JSON or raw tableData text;
    // raw text for ywp_mst_* tables is wrapped automatically.
    private void CacheGamedataFromDisk()
    {
        foreach (var dir in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var resDir = Path.Combine(dir, "Resources");
            if (!Directory.Exists(resDir)) continue;
            foreach (var file in Directory.GetFiles(resDir, "*.txt"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                var content = File.ReadAllText(file, Encoding.UTF8);
                // Bare JSON lists (ywp_mst_event) are already in official shape; only
                // raw tableData text needs wrapping.
                if (name.StartsWith("ywp_mst_") && !content.TrimStart().StartsWith("{")
                    && !content.TrimStart().StartsWith("["))
                    content = JsonConvert.SerializeObject(new Dictionary<string, string> { ["tableData"] = content });
                GamedataCache[name] = content;
            }
            Console.WriteLine($"gamedata: {GamedataCache.Count} tables loaded (disk override from {resDir})");
            return;
        }
    }
    public string GetTableStringFromJson(string tableId)
    {
        var raw = GamedataCache[tableId];
        try
        {
            var json = JsonConvert.DeserializeObject<Dictionary<string, object>>(raw);
            if (json != null && json.TryGetValue("tableData", out var td) && td is string s)
                return s;
        }
        catch { }
        // Raw tableData text (not wrapped) is also accepted.
        return raw;
    }
    private void CacheGamedataFromResources()
    {
        var assembly = Assembly.GetExecutingAssembly();
        string rootNamespace = assembly.GetName().Name!;
        string[] resourceNames = assembly.GetManifestResourceNames();

        foreach (var resourceName in resourceNames)
        {
            using (Stream stream = assembly.GetManifestResourceStream(resourceName)!)
            {
                if (stream != null)
                {
                    using (StreamReader reader = new StreamReader(stream, encoding: Encoding.UTF8))
                    {
                        string content = reader.ReadToEnd();
                        var filteredName = resourceName
                            .Replace($"{rootNamespace}.Resources.", "")
                            .Replace(".txt", "");
                        GamedataCache[filteredName] = content;
                    }
                }
            }
        }
    }
}
