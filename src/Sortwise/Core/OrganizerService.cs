using System.Collections.Concurrent;
using System.IO;

namespace Sortwise.Core;

public sealed record PreviewItem(string FileName, string RuleName, string Result, string Kind);

/// <summary>
/// Watches folders and applies their rules. Work runs on a background thread, one file at a time,
/// so the UI never stutters and nothing races.
/// </summary>
public sealed class OrganizerService : IDisposable
{
    private readonly SettingsStore _settings;
    private readonly ActivityLog _log;
    private readonly Func<bool> _canOrganize;
    private readonly List<FileSystemWatcher> _watchers = new();
    private readonly ConcurrentDictionary<string, DateTime> _arrived = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTime> _produced = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Timer _debounce;
    private readonly Timer _periodic;
    private bool _disposed;

    public event Action<ActivityEntry>? Processed;
    public event Action? StateChanged;

    public OrganizerService(SettingsStore settings, ActivityLog log, Func<bool> canOrganize)
    {
        _settings = settings;
        _log = log;
        _canOrganize = canOrganize;
        _debounce = new Timer(_ => _ = ScanAllAsync(), null, Timeout.Infinite, Timeout.Infinite);
        _periodic = new Timer(_ => _ = ScanAllAsync(), null, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(60));
    }

    private AppSettings S => _settings.Current;

    public bool IsActive => !S.Paused && _canOrganize() && WatchedCount > 0;
    public int WatchedCount => S.Folders.Count(f => f.Enabled && Directory.Exists(f.Path));

    /// <summary>Re-creates folder watchers after settings change.</summary>
    public void Reload()
    {
        lock (_watchers)
        {
            foreach (var w in _watchers) w.Dispose();
            _watchers.Clear();
            foreach (var f in S.Folders.Where(f => f.Enabled && Directory.Exists(f.Path)))
            {
                try
                {
                    var w = new FileSystemWatcher(f.Path)
                    {
                        IncludeSubdirectories = false,
                        NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                        InternalBufferSize = 64 * 1024,
                    };
                    w.Created += (_, e) => OnEvent(e.FullPath);
                    w.Renamed += (_, e) => OnEvent(e.FullPath);
                    w.Changed += (_, e) => OnEvent(e.FullPath);
                    w.Error += (_, _) => Schedule(2000); // buffer overflow: fall back to a full scan
                    w.EnableRaisingEvents = true;
                    _watchers.Add(w);
                }
                catch (Exception ex) { AppPaths.LogError($"watch {f.Path}", ex); }
            }
        }
        StateChanged?.Invoke();
        Schedule(1000);
    }

    private void OnEvent(string path)
    {
        if (_produced.ContainsKey(path)) return;
        _arrived[path] = DateTime.UtcNow;
        Schedule(1500);
    }

    private void Schedule(int ms)
    {
        if (!_disposed) _debounce.Change(ms, Timeout.Infinite);
    }

    /// <summary>Automatic pass: only files that arrived after the folder was added.</summary>
    public async Task ScanAllAsync()
    {
        if (_disposed || S.Paused || !_canOrganize()) return;
        if (!await _gate.WaitAsync(0)) { Schedule(2000); return; }
        try
        {
            Prune();
            bool waiting = false;
            foreach (var folder in S.Folders.Where(f => f.Enabled && Directory.Exists(f.Path)).ToList())
                waiting |= ProcessFolder(folder, everything: false, results: null);
            if (waiting) Schedule(Math.Max(2, S.SettleSeconds) * 1000);
        }
        catch (Exception ex) { AppPaths.LogError("scan", ex); }
        finally { _gate.Release(); }
    }

    /// <summary>"Organize now": every file currently in the folder.</summary>
    public async Task<List<ActivityEntry>> RunNowAsync(WatchedFolder folder)
    {
        var results = new List<ActivityEntry>();
        await _gate.WaitAsync();
        try { await Task.Run(() => ProcessFolder(folder, everything: true, results)); }
        finally { _gate.Release(); }
        return results;
    }

    public Task<List<PreviewItem>> PreviewAsync(WatchedFolder folder) => Task.Run(() =>
    {
        var list = new List<PreviewItem>();
        foreach (var path in Candidates(folder.Path))
        {
            try
            {
                var ctx = new FileContext(path);
                foreach (var rule in folder.Rules.Where(r => r.Enabled))
                {
                    if (!RuleEngine.Matches(rule, ctx)) continue;
                    var r = RuleEngine.Apply(rule, ctx, folder.Path, dryRun: true, folder.Mode);
                    if (!r.Changed) break;
                    var result = r.FinalPath.Length == 0 ? r.Note : Relative(folder.Path, r.FinalPath) + (r.Note.Length > 0 ? $"  ({r.Note})" : "");
                    list.Add(new PreviewItem(Path.GetFileName(path), rule.Name, result, ctx.Kind));
                    break;
                }
            }
            catch (Exception ex) { list.Add(new PreviewItem(Path.GetFileName(path), "—", "Skipped: " + ex.Message, "Other")); }
        }
        return list;
    });

    public static string Relative(string root, string path)
    {
        var rel = Path.GetRelativePath(root, path);
        return rel.StartsWith("..") ? path : rel;
    }

    private static IEnumerable<string> Candidates(string dir)
    {
        IEnumerable<string> files;
        try { files = Directory.EnumerateFiles(dir).ToList(); } catch { yield break; }
        foreach (var p in files)
        {
            var name = Path.GetFileName(p);
            if (name.StartsWith('.') || name.StartsWith("~$") || name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)
                || name.Equals("thumbs.db", StringComparison.OrdinalIgnoreCase) || name.Contains("recovery-codes", StringComparison.OrdinalIgnoreCase)) continue;
            if (FileKinds.Temporary.Contains(Path.GetExtension(p))) continue;
            FileAttributes attr;
            try { attr = File.GetAttributes(p); } catch { continue; }
            if ((attr & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
            yield return p;
        }
    }

    /// <summary>Returns true if some file is still downloading and needs another look soon.</summary>
    private bool ProcessFolder(WatchedFolder folder, bool everything, List<ActivityEntry>? results)
    {
        bool waiting = false;
        foreach (var path in Candidates(folder.Path))
        {
            if (_produced.ContainsKey(path)) continue;
            var fi = new FileInfo(path);
            if (!everything)
            {
                bool isNew = fi.CreationTimeUtc >= folder.AddedUtc || fi.LastWriteTimeUtc >= folder.AddedUtc || _arrived.ContainsKey(path);
                if (!isNew) continue;
            }
            if (!NativeFile.IsReady(fi, S.SettleSeconds)) { waiting = true; continue; }

            try
            {
                var ctx = new FileContext(path);
                foreach (var rule in folder.Rules.Where(r => r.Enabled))
                {
                    if (!RuleEngine.Matches(rule, ctx)) continue;
                    var size = fi.Length;
                    var r = RuleEngine.Apply(rule, ctx, folder.Path, dryRun: false, folder.Mode);
                    _arrived.TryRemove(path, out _);
                    if (!r.Changed) break;
                    foreach (var op in r.Ops) if (op.To.Length > 0) _produced[op.To] = DateTime.UtcNow;
                    var entry = new ActivityEntry
                    {
                        Folder = folder.Path, RuleName = rule.Name, OriginalPath = path, FinalPath = r.FinalPath,
                        Kind = ctx.Kind, Size = size, Note = r.Note, Ops = r.Ops.ToList(),
                    };
                    _log.Add(entry);
                    results?.Add(entry);
                    Processed?.Invoke(entry);
                    break;
                }
            }
            catch (Exception ex)
            {
                AppPaths.LogError($"process {path}", ex);
                _produced[path] = DateTime.UtcNow; // don't retry a failing file every few seconds
            }
        }
        return waiting;
    }

    private void Prune()
    {
        var cutoff = DateTime.UtcNow.AddMinutes(-10);
        foreach (var (k, v) in _produced) if (v < cutoff) _produced.TryRemove(k, out _);
        foreach (var (k, v) in _arrived) if (v < cutoff.AddHours(-1)) _arrived.TryRemove(k, out _);
    }

    public void Undo(ActivityEntry e)
    {
        foreach (var op in e.Ops) if (op.From.Length > 0) _produced[op.From] = DateTime.UtcNow; // don't re-sort what was just undone
        RuleEngine.Undo(e);
        e.Undone = true;
        _log.Update();
    }

    public void Dispose()
    {
        _disposed = true;
        _debounce.Dispose();
        _periodic.Dispose();
        lock (_watchers) { foreach (var w in _watchers) w.Dispose(); _watchers.Clear(); }
    }
}
