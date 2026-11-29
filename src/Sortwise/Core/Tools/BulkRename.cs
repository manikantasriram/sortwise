using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Sortwise.Core.Tools;

public enum NameCase { Keep, Lower, Upper, Title, Kebab }

public sealed class RenameOptions
{
    public string Pattern { get; set; } = "{name}";
    public string Find { get; set; } = "";
    public string Replace { get; set; } = "";
    public bool UseRegex { get; set; }
    public NameCase Case { get; set; } = NameCase.Keep;
    public int Start { get; set; } = 1;
}

public sealed record RenamePlan(string From, string To, string? Problem)
{
    public bool Changes => Problem == null && !string.Equals(From, To, StringComparison.Ordinal);
}

/// <summary>Renames many files at once with a pattern, numbering, find/replace and case rules — previewed first, undoable after.</summary>
public static class BulkRename
{
    private static readonly Regex Counter = new(@"\{n(?::(0+))?\}", RegexOptions.Compiled);

    public static List<RenamePlan> Plan(IReadOnlyList<string> files, RenameOptions o)
    {
        var plans = new List<RenamePlan>();
        var targets = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int n = o.Start;
        foreach (var path in files)
        {
            string? problem = null;
            string to = path;
            try
            {
                int num = n++;
                var ctx = new FileContext(path);
                var pattern = Counter.Replace(o.Pattern.Length == 0 ? "{name}" : o.Pattern,
                    m => num.ToString(m.Groups[1].Success ? m.Groups[1].Value : "0", CultureInfo.InvariantCulture));
                var stem = Templates.Expand(pattern, ctx, path);
                if (o.Find.Length > 0)
                    stem = o.UseRegex
                        ? Regex.Replace(stem, o.Find, o.Replace, RegexOptions.None, TimeSpan.FromMilliseconds(200))
                        : stem.Replace(o.Find, o.Replace, StringComparison.OrdinalIgnoreCase);
                stem = o.Case switch
                {
                    NameCase.Lower => stem.ToLowerInvariant(),
                    NameCase.Upper => stem.ToUpperInvariant(),
                    NameCase.Title => CultureInfo.CurrentCulture.TextInfo.ToTitleCase(stem.ToLowerInvariant()),
                    NameCase.Kebab => SmartNamer.Slug(stem) is { Length: > 0 } s ? s : stem,
                    _ => stem,
                };
                stem = Templates.CleanFileName(stem);
                to = Path.Combine(Path.GetDirectoryName(path)!, stem + Path.GetExtension(path));
            }
            catch (RegexParseException) { problem = "Find pattern is not a valid regular expression"; }
            catch (Exception ex) { problem = ex.Message; }
            plans.Add(new RenamePlan(path, to, problem));
            if (problem == null) targets[to] = targets.GetValueOrDefault(to) + 1;
        }

        // Clashes: two files getting the same name, or a name already used by a file outside this batch.
        var batch = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < plans.Count; i++)
        {
            var p = plans[i];
            if (p.Problem != null || string.Equals(p.From, p.To, StringComparison.OrdinalIgnoreCase)) continue;
            if (targets[p.To] > 1) plans[i] = p with { Problem = "Same name as another file in this batch — add {n}" };
            else if (File.Exists(p.To) && !batch.Contains(p.To)) plans[i] = p with { Problem = "A file with this name already exists" };
        }
        return plans;
    }

    /// <summary>Applies the plan in two steps (via temporary names) so swaps like a↔b work. Returns activity entries for undo.</summary>
    public static List<ActivityEntry> Apply(IReadOnlyList<RenamePlan> plans)
    {
        var todo = plans.Where(p => p.Changes).ToList();
        var temps = new List<(RenamePlan plan, string temp)>();
        foreach (var p in todo)
        {
            var temp = p.From + ".sw-" + Guid.NewGuid().ToString("N")[..8];
            try { File.Move(p.From, temp); temps.Add((p, temp)); } catch (Exception ex) { AppPaths.LogError($"rename {p.From}", ex); }
        }
        var done = new List<ActivityEntry>();
        foreach (var (p, temp) in temps)
        {
            try
            {
                File.Move(temp, p.To);
                done.Add(new ActivityEntry
                {
                    Folder = Path.GetDirectoryName(p.From)!, RuleName = "Bulk rename", OriginalPath = p.From, FinalPath = p.To,
                    Kind = FileKinds.Of(Path.GetExtension(p.From)), Size = new FileInfo(p.To).Length,
                    Ops = { new FileOp(OpKind.Move, p.From, p.To) },
                });
            }
            catch (Exception ex)
            {
                AppPaths.LogError($"rename {p.From}", ex);
                try { File.Move(temp, p.From); } catch { }
            }
        }
        return done;
    }
}
