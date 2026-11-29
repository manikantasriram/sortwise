using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sortwise.Core;

public static class AppPaths
{
    /// <summary>Developer/testing override: run an isolated copy with its own settings, e.g. SORTWISE_HOME=C:\temp\sw.
    /// Declared first because static fields initialize top to bottom.</summary>
    public static string? HomeOverride { get; } = Environment.GetEnvironmentVariable("SORTWISE_HOME") is { Length: > 0 } h ? h : null;

    public static string Roaming { get; } = Dir(Environment.SpecialFolder.ApplicationData);
    public static string Local { get; } = HomeOverride != null ? Dir(Environment.SpecialFolder.LocalApplicationData, "Data") : InstalledLocal();

    /// <summary>Machine-local data (licence, activity history, logs) for the installed app. It must live OUTSIDE
    /// %LOCALAPPDATA%\Sortwise: running the installer over an existing install wipes that whole folder.</summary>
    public static string InstalledDataRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SortwiseData");

    private static string InstalledLocal()
    {
        var d = InstalledDataRoot;
        Directory.CreateDirectory(d);
        // Carry over data from the old location inside the install folder (1.2.2 and earlier), never overwriting.
        var old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sortwise", "Data");
        try
        {
            if (Directory.Exists(old))
                foreach (var f in Directory.GetFiles(old))
                    if (!File.Exists(Path.Combine(d, Path.GetFileName(f)))) File.Move(f, Path.Combine(d, Path.GetFileName(f)));
        }
        catch { /* best effort */ }
        return d;
    }
    public static string Settings => Path.Combine(Roaming, "settings.json");
    public static string Activity => Path.Combine(Local, "activity.jsonl");
    public static string ErrorLog => Path.Combine(Local, "errors.log");
    public static string License => Path.Combine(Local, "license.json");

    // Settings live in %APPDATA% (Roaming), which the installer never touches; under SORTWISE_HOME everything is isolated.
    private static string Dir(Environment.SpecialFolder root, string sub = "")
    {
        var d = HomeOverride != null
            ? Path.Combine(HomeOverride, root == Environment.SpecialFolder.ApplicationData ? "roaming" : "local", sub)
            : Path.Combine(Environment.GetFolderPath(root), "Sortwise", sub);
        Directory.CreateDirectory(d);
        return d;
    }

    public static void LogError(string what, Exception ex)
    {
        try
        {
            var fi = new FileInfo(ErrorLog);
            if (fi.Exists && fi.Length > 1_000_000) fi.Delete();
            File.AppendAllText(ErrorLog, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {what}: {ex.Message}{Environment.NewLine}");
        }
        catch { }
    }
}

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static readonly JsonSerializerOptions Compact = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Write to a temp file then swap, so a crash never leaves a half-written file.</summary>
    public static void WriteAtomic(string path, string content)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, content);
        File.Move(tmp, path, overwrite: true);
    }
}

public sealed class SettingsStore
{
    private readonly object _lock = new();
    public AppSettings Current { get; private set; } = new();
    public event Action? Saved;

    public void Load()
    {
        try
        {
            if (File.Exists(AppPaths.Settings))
                Current = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.Settings), Json.Options) ?? new();
        }
        catch (Exception ex)
        {
            AppPaths.LogError("settings unreadable, starting fresh", ex);
            try { File.Copy(AppPaths.Settings, AppPaths.Settings + ".broken", true); } catch { }
            Current = new();
        }
    }

    public void Save()
    {
        lock (_lock)
        {
            Current.LastSeenUtc = DateTime.UtcNow > Current.LastSeenUtc ? DateTime.UtcNow : Current.LastSeenUtc;
            Json.WriteAtomic(AppPaths.Settings, JsonSerializer.Serialize(Current, Json.Options));
        }
        Saved?.Invoke();
    }

    public string ExportRules() => JsonSerializer.Serialize(Current.Folders, Json.Options);

    public void ImportRules(string json)
    {
        var folders = JsonSerializer.Deserialize<List<WatchedFolder>>(json, Json.Options) ?? throw new InvalidDataException("No folders found in that file.");
        foreach (var f in folders.Where(f => Safety.WhyNotWatchable(f.Path) == null))
        {
            var existing = Current.Folders.FirstOrDefault(x => string.Equals(x.Path, f.Path, StringComparison.OrdinalIgnoreCase));
            if (existing != null) existing.Rules = f.Rules;
            else { f.Id = Guid.NewGuid(); f.AddedUtc = DateTime.UtcNow; Current.Folders.Add(f); }
        }
        Save();
    }
}

public sealed class ActivityLog
{
    private const int MaxEntries = 5000;
    private readonly object _lock = new();
    private readonly List<ActivityEntry> _items = new(); // newest first
    public event Action? Changed;

    public void Load()
    {
        lock (_lock)
        {
            _items.Clear();
            if (!File.Exists(AppPaths.Activity)) return;
            foreach (var line in File.ReadLines(AppPaths.Activity))
            {
                try { if (JsonSerializer.Deserialize<ActivityEntry>(line, Json.Compact) is { } e) _items.Add(e); }
                catch { /* skip damaged line */ }
            }
            _items.Reverse();
            if (_items.Count > MaxEntries) { _items.RemoveRange(MaxEntries, _items.Count - MaxEntries); Rewrite(); }
        }
    }

    public IReadOnlyList<ActivityEntry> Snapshot() { lock (_lock) return _items.ToList(); }

    public void Add(ActivityEntry e)
    {
        lock (_lock)
        {
            _items.Insert(0, e);
            File.AppendAllText(AppPaths.Activity, JsonSerializer.Serialize(e, Json.Compact) + Environment.NewLine);
            if (_items.Count > MaxEntries + 500) { _items.RemoveRange(MaxEntries, _items.Count - MaxEntries); Rewrite(); }
        }
        Changed?.Invoke();
    }

    /// <summary>Adds many entries with one disk write and one change notification (bulk tools).</summary>
    public void AddRange(IReadOnlyCollection<ActivityEntry> entries)
    {
        if (entries.Count == 0) return;
        lock (_lock)
        {
            foreach (var e in entries) _items.Insert(0, e);
            File.AppendAllLines(AppPaths.Activity, entries.Select(e => JsonSerializer.Serialize(e, Json.Compact)));
            if (_items.Count > MaxEntries + 500) { _items.RemoveRange(MaxEntries, _items.Count - MaxEntries); Rewrite(); }
        }
        Changed?.Invoke();
    }

    public void Update() { lock (_lock) Rewrite(); Changed?.Invoke(); }

    public void Clear() { lock (_lock) { _items.Clear(); Rewrite(); } Changed?.Invoke(); }

    private void Rewrite()
    {
        var lines = Enumerable.Reverse(_items).Select(e => JsonSerializer.Serialize(e, Json.Compact));
        Json.WriteAtomic(AppPaths.Activity, string.Join(Environment.NewLine, lines) + Environment.NewLine);
    }

    public sealed record Stats(int Total, int ThisWeek, int Today, long BytesReclaimed, Dictionary<string, int> ByKind);

    public Stats GetStats()
    {
        lock (_lock)
        {
            var live = _items.Where(e => !e.Undone).ToList();
            var weekAgo = DateTime.Now.AddDays(-7);
            return new Stats(
                live.Count,
                live.Count(e => e.Time >= weekAgo),
                live.Count(e => e.Time.Date == DateTime.Today),
                live.Where(e => e.Recycled).Sum(e => e.Size),
                live.GroupBy(e => e.Kind).ToDictionary(g => g.Key, g => g.Count()));
        }
    }
}
