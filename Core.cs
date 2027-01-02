global using System;
global using System.IO;
global using System.Linq;
global using System.Diagnostics;
global using System.Collections.Generic;
global using System.Threading.Tasks;
global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Media;
global using System.Windows.Interop;
global using System.Windows.Threading;
global using System.Text.Json;
global using System.Text.RegularExpressions;
global using static UI;
global using static Store;
using Microsoft.Data.Sqlite;
using System.Net.Http;
using System.Runtime.InteropServices;

static class Store
{
    public static string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ConBlox");
    static SqliteConnection db = null!;
    public static void Init()
    {
        Directory.CreateDirectory(Home);
        SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());
        db = new(new SqliteConnectionStringBuilder { DataSource = Path.Combine(Home, "local.db") }.ToString());
        db.Open();
        Run("create table if not exists prefs(k text primary key,v text);create table if not exists samples(id integer,t integer,n integer,primary key(id,t))");
    }
    static SqliteTransaction? batch;
    public static void WriteBatch(Action write)
    {
        using var tx = db.BeginTransaction();
        batch = tx;
        try { write(); tx.Commit(); }
        finally { batch = null; }
    }
    static SqliteCommand Cmd(string sql, params object[] args)
    {
        var c = db.CreateCommand(); c.Transaction = batch; c.CommandText = sql;
        for (int i = 0; i < args.Length; i++) c.Parameters.AddWithValue("@p" + i, args[i]); return c;
    }
    static void Run(string sql, params object[] args) { using var c = Cmd(sql, args); c.ExecuteNonQuery(); }
    public static string Get(string k, string fallback = "") { using var c = Cmd("select v from prefs where k=@p0", k); return c.ExecuteScalar() as string ?? fallback; }
    public static void Put(string k, string v) => Run("insert or replace into prefs values(@p0,@p1)", k, v);
    public static void Forget(string k) => Run("delete from prefs where k=@p0", k);
    public static T Read<T>(string k, T fallback) { try { return JsonSerializer.Deserialize<T>(Get(k)) ?? fallback; } catch { return fallback; } }
    public static void Save<T>(string k, T v) => Put(k, JsonSerializer.Serialize(v));
    public static long Minute => DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60;
    public static void Sample(long id, long n)
    {
        Run("insert or replace into samples values(@p0,@p1,@p2)", id, Minute, n);
        Run("delete from samples where t<@p0", Minute - 10080);
    }
    public static List<(long t, long n)> History(long id, int minutes)
    {
        using var c = Cmd("select t,n from samples where id=@p0 and t>=@p1 order by t", id, Minute - minutes);
        using var r = c.ExecuteReader(); var list = new List<(long, long)>(); while (r.Read()) list.Add((r.GetInt64(0), r.GetInt64(1))); return list;
    }
}
static class Api
{
    public static string Key(string path, object? post = null) => "public:" + path + (post == null ? "" : ":" + JsonSerializer.Serialize(post));
    public static Task<JsonElement> Fetch(string path, object? post = null)
        => ApiData.Get(Key(path, post), ApiData.Lifetime(path), () => ApiTransport.Send("https://" + path, post));
    public static IDisposable Subscribe(string path, Action<ApiData.Change> changed) => ApiData.Subscribe(Key(path), changed);
    public static string S(this JsonElement j, string key) => j.ValueKind == JsonValueKind.Object && j.TryGetProperty(key, out var v) ? v.ToString() : "";
    public static long N(this JsonElement j, string key) => long.TryParse(j.S(key), out var n) ? n : 0;
    public static async Task<long> Universe(long place) => (await Fetch($"apis.roblox.com/universes/v1/places/{place}/universe")).N("universeId");
    public static async Task<JsonElement> Game(long id) => (await Fetch($"games.roblox.com/v1/games?universeIds={id}")).GetProperty("data").EnumerateArray().FirstOrDefault();
}
static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int X, Y, R, B; }
    [DllImport("user32")] public static extern bool GetClientRect(nint h, out Rect r);
    [DllImport("user32")] public static extern bool ClientToScreen(nint h, ref Rect r);
    [DllImport("user32")] public static extern nint GetForegroundWindow();
    [DllImport("user32")] public static extern bool SetForegroundWindow(nint h);
    [DllImport("user32")] public static extern bool IsIconic(nint h);
    [DllImport("user32")] public static extern bool IsWindow(nint h);
    [DllImport("user32")] public static extern int GetWindowLongW(nint h, int i);
    [DllImport("user32")] public static extern int SetWindowLongW(nint h, int i, int value);
    [DllImport("user32")] public static extern bool SetWindowPos(nint h, nint order, int x, int y, int w, int height, uint flags);
    [DllImport("user32")] public static extern bool RegisterHotKey(nint h, int id, uint mod, uint key);
    [DllImport("user32")] public static extern bool UnregisterHotKey(nint h, int id);
    public static nint Handle(Window w) => new WindowInteropHelper(w).Handle;
}
class PlayerLog
{
    string? path; long offset; string tail = "";
    public static (long place, long universe, double load)? Parse(string line)
    {
        if (line.Contains("[DFLog::NetworkClient] Client:Disconnect")) return (0, 0, 0);
        var m = Regex.Match(line, @"\[FLog::GameJoinLoadTime\] Report game_join_loadtime: placeid:(\d+), join_time:([\d.]+), universeid:(\d+)");
        if (m.Success && long.TryParse(m.Groups[1].Value, out long p) && long.TryParse(m.Groups[3].Value, out long u))
            return (p, u, double.TryParse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture, out double t) ? t : 0);
        m = Regex.Match(line, @"\[FLog::Output\] ! Joining game '[\w-]+' place (\d+) at ");
        return m.Success && long.TryParse(m.Groups[1].Value, out p) ? (p, 0, 0) : null;
    }
    public (long place, long universe, double load)? Poll(DateTime start)
    {
        var dir = new DirectoryInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "logs"));
        if (!dir.Exists) return null;
        var f = dir.GetFiles("*Player*.log").Where(x => x.CreationTime >= start.AddSeconds(-10)).OrderByDescending(x => x.LastWriteTimeUtc).FirstOrDefault();
        if (f == null) return null;
        using var s = f.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (f.FullName != path || s.Length < offset) { path = f.FullName; offset = 0; tail = ""; }
        if (s.Length == offset) return null;
        s.Position = Math.Max(offset, s.Length - 512 * 1024);
        using var reader = new StreamReader(s); var lines = (tail + reader.ReadToEnd()).Split('\n'); offset = s.Position;
        tail = lines[^1].Length < 8192 ? lines[^1] : "";
        for (int i = lines.Length - 2; i >= 0; i--) if (Parse(lines[i]) is { } hit) return hit;
        return null;
    }
}
