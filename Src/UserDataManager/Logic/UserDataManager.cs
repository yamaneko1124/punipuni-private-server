using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Puniemu.Src.Server.GameServer.DataClasses;
using Puniemu.Src.UserDataManager.DataClasses;
using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Puniemu.Src.UserDataManager.Logic
{
    // Personal-use file store replacing the upstream PostgreSQL/Supabase layer.
    // Same public API as upstream; data lives in data/puniemu_db.json
    // (override with env PUNIEMU_DB_PATH). Writes are atomic (tmp + move).
    public static class UserDataManager
    {
        public class TableNotFoundException : Exception { }
        public class ServerFullException : Exception { }

        private class Db
        {
            public Dictionary<string, Account> Accounts { get; set; } = new();
            public Dictionary<string, List<string>> Devices { get; set; } = new();
            public Dictionary<string, string?> Mails { get; set; } = new();
        }

        private static Db _db = new();
        private static string _dbPath = "";
        private static readonly object _dbLock = new();
        private static ConcurrentDictionary<string, Account> _accountCache = new();
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> _accountLocks = new();
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> _deviceLocks = new();
        private static PeriodicTimer? _flushTimer;
        private static Task? _flushTask;
        private static CancellationTokenSource _cts = new();

        private static SemaphoreSlim GetAccountLock(string gdkey) => _accountLocks.GetOrAdd(gdkey, _ => new SemaphoreSlim(1, 1));
        private static SemaphoreSlim GetDeviceLock(string udkey) => _deviceLocks.GetOrAdd(udkey, _ => new SemaphoreSlim(1, 1));

        public static void Initialize()
        {
            _dbPath = Environment.GetEnvironmentVariable("PUNIEMU_DB_PATH")
                ?? Path.Combine(Directory.GetCurrentDirectory(), "data", "puniemu_db.json");
            Directory.CreateDirectory(Path.GetDirectoryName(_dbPath)!);
            if (File.Exists(_dbPath))
            {
                try { _db = JsonConvert.DeserializeObject<Db>(File.ReadAllText(_dbPath)) ?? new Db(); }
                catch (Exception ex) { Console.WriteLine($"db load failed ({ex.Message}); starting empty"); _db = new Db(); }
            }
            foreach (var acc in _db.Accounts.Values)
                if (acc.Gdkey != null) _accountCache[acc.Gdkey] = acc;
            _flushTimer = new PeriodicTimer(TimeSpan.FromSeconds(60));
            _flushTask = FlushLoopAsync(_cts.Token);
            Console.WriteLine($"db service started (file store: {_dbPath}, accounts={_db.Accounts.Count})");
        }

        private static void SaveLocked()
        {
            // Caller must hold _dbLock. Cache objects are the same references as _db.Accounts.
            var tmp = _dbPath + ".tmp";
            File.WriteAllText(tmp, JsonConvert.SerializeObject(_db));
            File.Move(tmp, _dbPath, overwrite: true);
        }
        private static void Save() { lock (_dbLock) SaveLocked(); }

        private static async Task FlushLoopAsync(CancellationToken token)
        {
            try
            {
                while (await _flushTimer!.WaitForNextTickAsync(token))
                    await FlushAllDirtyAccountsAsync();
            }
            catch (OperationCanceledException) { Console.WriteLine("bg flush stopped gracefully"); }
            catch (Exception ex) { Console.WriteLine($"Error in background flush loop: {ex.Message}"); }
        }

        private static async Task FlushAllDirtyAccountsAsync()
        {
            bool anyDirty = _accountCache.Values.Any(a => a.IsDirty);
            if (anyDirty)
            {
                Save();
                foreach (var a in _accountCache.Values) a.IsDirty = false;
            }
            await Task.CompletedTask;
        }

        public static async Task ShutdownAsync()
        {
            _cts.Cancel();
            await FlushAllDirtyAccountsAsync();
            Save();
        }

        public static Task<Account> GetAccountFromGdkeyAsync(string gdkey)
        {
            if (_accountCache.TryGetValue(gdkey, out var acc)) return Task.FromResult(acc);
            ThrowIfCacheFull();
            lock (_dbLock)
            {
                if (_db.Accounts.TryGetValue(gdkey, out var found))
                {
                    _accountCache[gdkey] = found;
                    return Task.FromResult(found);
                }
            }
            return Task.FromResult<Account>(null!);
        }

        public static Task<string> NewDeviceAsync(string? udkey = null)
        {
            udkey ??= Guid.NewGuid().ToString();
            lock (_dbLock)
            {
                if (!_db.Devices.ContainsKey(udkey)) _db.Devices[udkey] = new List<string>();
                SaveLocked();
            }
            return Task.FromResult(udkey);
        }

        public static Task<bool> IsDeviceExists(string udkey)
        {
            lock (_dbLock) return Task.FromResult(_db.Devices.ContainsKey(udkey));
        }

        private static void ThrowIfCacheFull()
        {
            if (_accountCache.Count >= DataManager.Logic.DataManager.MaxCachedAccounts)
                throw new ServerFullException();
        }

        public static Task<string> NewAccountAsync()
        {
            ThrowIfCacheFull();
            var fc = GenerateFriendCode();
            var acc = new Account
            {
                Gdkey = Guid.NewGuid().ToString(),
                YwpUserTables = new(),
                LastLoginTime = "",
                CharacterId = fc,
                UserId = System.IO.Hashing.Crc32.HashToUInt32(System.Text.Encoding.UTF8.GetBytes(fc)).ToString()
            };
            lock (_dbLock)
            {
                _db.Accounts[acc.Gdkey!] = acc;
                SaveLocked();
            }
            _accountCache[acc.Gdkey!] = acc;
            return Task.FromResult(acc.Gdkey!);
        }

        private static string GenerateFriendCode()
        {
            char[] letters = "abcdefghijklmnopqrstuvwxyz0123456789".ToCharArray();
            var code = new char[8];
            byte[] buffer = new byte[8];
            RandomNumberGenerator.Fill(buffer);
            for (int i = 0; i < code.Length; i++) code[i] = letters[buffer[i] % letters.Length];
            return new string(code);
        }

        public static async Task SetYwpUserAsync(string gdkey, string tableId, object data)
        {
            var account = await GetAccountFromGdkeyAsync(gdkey);
            var l = GetAccountLock(gdkey); await l.WaitAsync();
            try { account.YwpUserTables![tableId] = data; account.IsDirty = true; }
            finally { l.Release(); }
        }

        public static async Task SetYwpUserDictAsync(string gdkey, Dictionary<string, object?> data)
        {
            var account = await GetAccountFromGdkeyAsync(gdkey);
            var l = GetAccountLock(gdkey); await l.WaitAsync();
            try { foreach (var kvp in data) account.YwpUserTables![kvp.Key] = kvp.Value!; account.IsDirty = true; }
            finally { l.Release(); }
        }

        public static async Task SetEntireUserData(string gdkey, Dictionary<string, object?> data)
        {
            var account = await GetAccountFromGdkeyAsync(gdkey);
            var l = GetAccountLock(gdkey); await l.WaitAsync();
            try { account.YwpUserTables = data; account.IsDirty = true; }
            finally { l.Release(); }
            Save();
        }

        public static async Task DeleteUser(string udkey, string gdkey)
        {
            await RemoveGdkeyFromUdkey(udkey, gdkey);
            var l = GetAccountLock(gdkey); await l.WaitAsync();
            try
            {
                lock (_dbLock) { _db.Accounts.Remove(gdkey); SaveLocked(); }
                _accountCache.TryRemove(gdkey, out _);
            }
            finally { l.Release(); }
        }

        private static Task RemoveGdkeyFromUdkey(string udkey, string gdkey)
        {
            lock (_dbLock)
            {
                if (_db.Devices.TryGetValue(udkey, out var list)) list.Remove(gdkey);
                SaveLocked();
            }
            return Task.CompletedTask;
        }

        public static async Task<T?> GetYwpUserAsync<T>(string gdkey, string tableId)
        {
            var account = await GetAccountFromGdkeyAsync(gdkey);
            if (account == null) return default;
            if (account.YwpUserTables == null || !account.YwpUserTables.TryGetValue(tableId, out var tbl) || tbl == null)
                return default;
            var obj = JToken.FromObject(tbl).ToObject<T>();
            if (obj is YwpUserData ywp) await ywp.HitodamaRecover(gdkey);
            return obj;
        }

        public static async Task DeleteYwpUserAsync(string gdkey, string tableId)
        {
            var account = await GetAccountFromGdkeyAsync(gdkey);
            var l = GetAccountLock(gdkey); await l.WaitAsync();
            try { account.YwpUserTables!.Remove(tableId); account.IsDirty = true; }
            finally { l.Release(); }
        }

        public static async Task<T?> GetYwpUserFromJson<T>(string tableId, Dictionary<string, object?> YwpUserTables, string? gdkey)
        {
            var tbl = YwpUserTables[tableId];
            if (tbl == null) return default;
            var obj = JToken.FromObject(tbl).ToObject<T>();
            if (gdkey != null && obj is YwpUserData ywp) await ywp.HitodamaRecover(gdkey);
            return obj;
        }

        public static async Task<Dictionary<string, object?>> GetEntireUserData(string gdkey)
        {
            var account = await GetAccountFromGdkeyAsync(gdkey);
            return account.YwpUserTables!;
        }

        public static Task<string> GetGdkeyFromCharacterId(string charId)
        {
            lock (_dbLock)
                return Task.FromResult(_db.Accounts.Values.FirstOrDefault(a => a.CharacterId == charId)?.Gdkey ?? string.Empty);
        }

        public static Task TransferGdkeys(string udkeyFrom, string udkeyTo)
        {
            lock (_dbLock)
            {
                if (!_db.Devices.TryGetValue(udkeyFrom, out var from)) throw new Exception($"Device {udkeyFrom} not found");
                if (!_db.Devices.ContainsKey(udkeyTo)) throw new Exception($"Device {udkeyTo} not found");
                _db.Devices[udkeyTo] = from.Distinct().ToList();
                _db.Devices[udkeyFrom] = new List<string>();
                SaveLocked();
            }
            return Task.CompletedTask;
        }

        public static Task<Mail> GetDataByMail(string email)
        {
            lock (_dbLock)
            {
                if (_db.Mails.TryGetValue(email, out var udkey))
                    return Task.FromResult(new Mail { MailAddress = email, CurrentUdkey = udkey });
            }
            return Task.FromResult<Mail>(null!);
        }

        public static Task AddOrEditEmail(string email, string udkey)
        {
            lock (_dbLock) { _db.Mails[email] = udkey; SaveLocked(); }
            return Task.CompletedTask;
        }

        public static Task<string> GetGdkeyFromUserId(string userId)
        {
            lock (_dbLock)
                return Task.FromResult(_db.Accounts.Values.FirstOrDefault(a => a.UserId == userId)?.Gdkey ?? string.Empty);
        }

        public static async Task<string> GetLastLoginTime(string gdkey)
        {
            var account = await GetAccountFromGdkeyAsync(gdkey);
            return account?.LastLoginTime!;
        }

        public static async Task<List<string>> GetGdkeysFromUdkeyAsync(string udkey)
        {
            List<string> gdkeys;
            lock (_dbLock)
                gdkeys = _db.Devices.TryGetValue(udkey, out var list) ? new List<string>(list) : new List<string>();
            foreach (var gdkey in gdkeys)
            {
                var account = await GetAccountFromGdkeyAsync(gdkey);
                if (account != null && string.IsNullOrEmpty(account.Udkey))
                {
                    account.Udkey = udkey;
                    account.IsDirty = true;
                }
            }
            return gdkeys;
        }

        public static Task AddAccountToDevice(string udkey, string gdkey)
        {
            lock (_dbLock)
            {
                if (!_db.Devices.TryGetValue(udkey, out var list))
                    _db.Devices[udkey] = list = new List<string>();
                if (!list.Contains(gdkey)) list.Add(gdkey);
                SaveLocked();
            }
            return Task.CompletedTask;
        }

        // Snapshot of all accounts (mod menu). References are live; mutate via SetYwpUserAsync.
        public static List<Account> ListAccounts()
        {
            lock (_dbLock) return _db.Accounts.Values.ToList();
        }

        // Write the whole DB to disk now (mod menu edits must survive a restart).
        public static void FlushNow()
        {
            Save();
            foreach (var a in _accountCache.Values) a.IsDirty = false;
        }

        public static async Task UpdateAccountAsync(Account account)
        {
            var l = GetAccountLock(account.Gdkey!); await l.WaitAsync();
            try
            {
                lock (_dbLock) { _db.Accounts[account.Gdkey!] = account; SaveLocked(); }
                account.IsDirty = false;
            }
            finally { l.Release(); }
        }
    }
}
