using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Sortwise.Core;

public sealed class ApplyResult
{
    public string FinalPath { get; set; } = "";
    public List<FileOp> Ops { get; } = new();
    public string Note { get; set; } = "";
    public bool Changed => Ops.Count > 0;
}

public static class RuleEngine
{
    public static bool IsNumeric(ConditionField f) => f is ConditionField.SizeMB or ConditionField.ModifiedDaysAgo or ConditionField.AddedDaysAgo;

    public static bool Matches(Rule rule, FileContext c)
    {
        if (rule.Conditions.Count == 0) return true;
        return rule.Match == MatchMode.All ? rule.Conditions.All(x => Eval(x, c)) : rule.Conditions.Any(x => Eval(x, c));
    }

    private static string[] Values(string v) =>
        v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(s => s.TrimStart('.')).ToArray();

    public static bool Eval(Condition cond, FileContext c)
    {
        if (IsNumeric(cond.Field))
        {
            double actual = cond.Field switch
            {
                ConditionField.SizeMB => c.Info.Length / 1048576.0,
                ConditionField.ModifiedDaysAgo => (DateTime.Now - c.Info.LastWriteTime).TotalDays,
                _ => (DateTime.Now - c.Info.CreationTime).TotalDays,
            };
            if (!double.TryParse(cond.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var want)) return false;
            return cond.Op switch
            {
                ConditionOp.GreaterThan => actual > want,
                ConditionOp.LessThan => actual < want,
                ConditionOp.Is => Math.Abs(actual - want) < 0.5,
                ConditionOp.IsNot => Math.Abs(actual - want) >= 0.5,
                _ => false,
            };
        }

        string text = cond.Field switch
        {
            ConditionField.Kind => c.Kind,
            ConditionField.Extension => c.Info.Extension.TrimStart('.'),
            ConditionField.Name => c.Info.Name,
            ConditionField.SourceSite => $"{c.Site} {HostOf(c.HostUrl)} {HostOf(c.ReferrerUrl)}",
            _ => "",
        };
        var vals = Values(cond.Value);
        if (vals.Length == 0) vals = new[] { "" };
        var ic = StringComparison.OrdinalIgnoreCase;
        return cond.Op switch
        {
            ConditionOp.Is => cond.Field == ConditionField.SourceSite
                ? vals.Any(v => text.Split(' ').Any(p => p.Equals(v, ic) || p.EndsWith("." + v, ic)))
                : vals.Any(v => text.Equals(v, ic)),
            ConditionOp.IsNot => !vals.Any(v => text.Equals(v, ic)),
            ConditionOp.Contains => vals.Any(v => text.Contains(v, ic)),
            ConditionOp.NotContains => !vals.Any(v => text.Contains(v, ic)),
            ConditionOp.StartsWith => vals.Any(v => text.StartsWith(v, ic)),
            ConditionOp.EndsWith => vals.Any(v => text.EndsWith(v, ic)),
            ConditionOp.Matches => SafeRegex(text, cond.Value),
            _ => false,
        };
    }

    private static string HostOf(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : "";

    private static bool SafeRegex(string text, string pattern)
    {
        try { return Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(200)); }
        catch { return false; }
    }

    /// <summary>Whether the folder's mode lets an action run. Only sort: no renames. Only rename: nothing but renames.</summary>
    public static bool Allowed(ActionType t, FolderMode mode) => mode switch
    {
        FolderMode.SortOnly => t is not (ActionType.SmartRename or ActionType.Rename),
        FolderMode.RenameOnly => t is ActionType.SmartRename or ActionType.Rename,
        _ => true,
    };

    public static string ModeLabel(FolderMode m) => m switch
    {
        FolderMode.SortOnly => "Only sort — keep names",
        FolderMode.RenameOnly => "Only rename — keep files in place",
        _ => "Sort and rename",
    };

    /// <summary>Runs (or, with dryRun, simulates) a rule's actions on one file, limited to what the folder's mode allows.</summary>
    public static ApplyResult Apply(Rule rule, FileContext c, string watchedRoot, bool dryRun, FolderMode mode = FolderMode.SortAndRename)
    {
        var res = new ApplyResult();
        var current = c.OriginalPath;

        foreach (var a in rule.Actions.Where(a => Allowed(a.Type, mode)))
        {
            switch (a.Type)
            {
                case ActionType.SmartRename:
                case ActionType.Rename:
                {
                    var stem = a.Type == ActionType.SmartRename ? c.SmartBase : Templates.Expand(a.Value.Length > 0 ? a.Value : "{smart}", c, current);
                    var currentStem = Path.GetFileNameWithoutExtension(current);
                    if (a.Type == ActionType.SmartRename && stem == currentStem) break; // good name already: leave it untouched
                    var newName = Templates.CleanFileName(stem) + c.Info.Extension.ToLowerInvariant();
                    if (string.Equals(newName, Path.GetFileName(current), StringComparison.Ordinal)) break;
                    var dir = Path.GetDirectoryName(current)!;
                    var target = string.Equals(newName, Path.GetFileName(current), StringComparison.OrdinalIgnoreCase)
                        ? Path.Combine(dir, newName) // only the letter case changes
                        : NativeFile.FreePath(dir, newName);
                    if (!dryRun) File.Move(current, target);
                    res.Ops.Add(new FileOp(OpKind.Move, current, target));
                    current = target;
                    break;
                }
                case ActionType.MoveTo:
                case ActionType.CopyTo:
                {
                    var dir = Templates.ResolveFolder(a.Value.Length > 0 ? a.Value : "{kind}", c, current, watchedRoot);
                    if (string.Equals(dir.TrimEnd('\\'), Path.GetDirectoryName(current)!.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) break;
                    var name = Path.GetFileName(current);
                    var existing = Path.Combine(dir, name);
                    if (a.SkipDuplicates && File.Exists(existing) && NativeFile.SameContent(current, existing))
                    {
                        if (a.Type == ActionType.MoveTo)
                        {
                            if (!dryRun) NativeFile.Recycle(current);
                            res.Ops.Add(new FileOp(OpKind.Recycle, current, ""));
                            res.Note = $"Duplicate of {Path.GetFileName(existing)} — sent to Recycle Bin";
                            res.FinalPath = existing;
                            return res;
                        }
                        break; // identical copy already there
                    }
                    var target = NativeFile.FreePath(dir, name);
                    if (!dryRun)
                    {
                        Directory.CreateDirectory(dir);
                        if (a.Type == ActionType.MoveTo) File.Move(current, target); else File.Copy(current, target);
                    }
                    res.Ops.Add(new FileOp(a.Type == ActionType.MoveTo ? OpKind.Move : OpKind.Copy, current, target));
                    if (a.Type == ActionType.MoveTo) current = target;
                    break;
                }
                case ActionType.Unzip:
                {
                    if (!current.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) break;
                    var dir = Path.GetDirectoryName(current)!;
                    var dest = NativeFile.FreePath(dir, Path.GetFileNameWithoutExtension(current));
                    if (!dryRun) ZipFile.ExtractToDirectory(current, dest); // .NET blocks "zip slip" paths
                    res.Ops.Add(new FileOp(OpKind.Extract, current, dest));
                    break;
                }
                case ActionType.Recycle:
                {
                    if (!dryRun) NativeFile.Recycle(current);
                    res.Ops.Add(new FileOp(OpKind.Recycle, current, ""));
                    res.FinalPath = "";
                    res.Note = "Sent to Recycle Bin";
                    return res;
                }
            }
        }
        res.FinalPath = current;
        return res;
    }

    /// <summary>Reverses what Apply did, newest step first.</summary>
    public static void Undo(ActivityEntry e)
    {
        foreach (var op in Enumerable.Reverse(e.Ops))
        {
            switch (op.Kind)
            {
                case OpKind.Move:
                    if (!File.Exists(op.To)) throw new FileNotFoundException($"{Path.GetFileName(op.To)} is no longer where Sortwise put it.");
                    var back = File.Exists(op.From) ? NativeFile.FreePath(Path.GetDirectoryName(op.From)!, Path.GetFileName(op.From)) : op.From;
                    Directory.CreateDirectory(Path.GetDirectoryName(back)!);
                    File.Move(op.To, back);
                    break;
                case OpKind.Copy:
                    if (File.Exists(op.To)) NativeFile.Recycle(op.To);
                    break;
                case OpKind.Extract:
                    if (Directory.Exists(op.To)) NativeFile.Recycle(op.To);
                    break;
                case OpKind.Recycle:
                    throw new InvalidOperationException("Restore this file from the Recycle Bin.");
            }
        }
    }

    // ---------- human-readable text for the UI ----------

    public static string FieldLabel(ConditionField f) => f switch
    {
        ConditionField.Kind => "File type", ConditionField.Extension => "Extension", ConditionField.Name => "Name",
        ConditionField.SizeMB => "Size (MB)", ConditionField.ModifiedDaysAgo => "Days since modified",
        ConditionField.AddedDaysAgo => "Days since added", ConditionField.SourceSite => "Downloaded from", _ => f.ToString(),
    };

    public static string OpLabel(ConditionOp o) => o switch
    {
        ConditionOp.Is => "is", ConditionOp.IsNot => "is not", ConditionOp.Contains => "contains",
        ConditionOp.NotContains => "does not contain", ConditionOp.StartsWith => "starts with", ConditionOp.EndsWith => "ends with",
        ConditionOp.Matches => "matches pattern", ConditionOp.GreaterThan => "is more than", ConditionOp.LessThan => "is less than", _ => o.ToString(),
    };

    public static string ActionLabel(ActionType t) => t switch
    {
        ActionType.SmartRename => "Smart rename", ActionType.Rename => "Rename to", ActionType.MoveTo => "Move to folder",
        ActionType.CopyTo => "Copy to folder", ActionType.Unzip => "Extract zip", ActionType.Recycle => "Send to Recycle Bin", _ => t.ToString(),
    };

    public static string Describe(Rule r)
    {
        var when = r.Conditions.Count == 0
            ? "Every file"
            : "If " + string.Join(r.Match == MatchMode.All ? " and " : " or ",
                r.Conditions.Select(c => $"{FieldLabel(c.Field).ToLowerInvariant()} {OpLabel(c.Op)} {c.Value}"));
        var then = r.Actions.Count == 0 ? "do nothing" : string.Join(", ", r.Actions.Select(a => a.Type switch
        {
            ActionType.SmartRename => "smart rename",
            ActionType.Rename => $"rename to {a.Value}",
            ActionType.MoveTo => $"move to {a.Value}",
            ActionType.CopyTo => $"copy to {a.Value}",
            ActionType.Unzip => "extract",
            ActionType.Recycle => "recycle",
            _ => "",
        }));
        return $"{when} → {then}";
    }
}
