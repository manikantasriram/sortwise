using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Sortwise.Core;

/// <summary>Expands {tokens} in folder and name templates.</summary>
public static class Templates
{
    public const string Help =
        "{smart} smart name · {name} current name · {kind} file type · {site} source website · " +
        "{date} 29-11-2026 (DD-MM-YYYY) · {year} {month} {day} · {taken} photo date · {artist} {album} music tags · {ext} extension · " +
        "custom formats like {date:yyyy-MM} or {taken:yyyy} · %USERPROFILE% and other variables";

    private static readonly Regex Token = new(@"\{(\w+)(?::([^}]+))?\}", RegexOptions.Compiled, TimeSpan.FromMilliseconds(250));
    private static readonly char[] BadNameChars = Path.GetInvalidFileNameChars();

    public static string Expand(string template, FileContext c, string currentPath)
    {
        var modified = c.Info.LastWriteTime;
        var expanded = Token.Replace(template, m =>
        {
            var fmt = m.Groups[2].Success ? m.Groups[2].Value : null;
            string D(DateTime d, string def) => d.ToString(fmt ?? def, CultureInfo.InvariantCulture);
            return m.Groups[1].Value.ToLowerInvariant() switch
            {
                "smart" => c.SmartBase,
                "name" => Path.GetFileNameWithoutExtension(currentPath),
                "ext" => c.Info.Extension.TrimStart('.').ToLowerInvariant(),
                "kind" => c.Kind.ToLowerInvariant(),
                "site" => c.Site.Length > 0 ? c.Site : "web",
                "date" => D(modified, "dd-MM-yyyy"),
                "year" => D(modified, "yyyy"),
                "month" => D(modified, "MM"),
                "monthname" => D(modified, "MMMM"),
                "day" => D(modified, "dd"),
                "added" => D(c.Info.CreationTime, "dd-MM-yyyy"),
                "taken" => D(c.DateTaken ?? modified, "dd-MM-yyyy"),
                "artist" => c.MusicTags.Artist,
                "album" => c.MusicTags.Album,
                _ => m.Value,
            };
        });
        return Environment.ExpandEnvironmentVariables(expanded);
    }

    /// <summary>Removes characters Windows does not allow in a file name.</summary>
    public static string CleanFileName(string name)
    {
        var cleaned = new string(name.Where(ch => !BadNameChars.Contains(ch)).ToArray()).Trim().TrimEnd('.');
        return cleaned.Length == 0 ? "file" : cleaned;
    }

    /// <summary>Resolves a folder template: absolute paths stay, relative ones live inside the watched folder.</summary>
    public static string ResolveFolder(string template, FileContext c, string currentPath, string watchedRoot)
    {
        var raw = Expand(template, c, currentPath).Replace('/', '\\').Trim();
        var segments = raw.Split('\\').Select((s, i) => i == 0 && s.EndsWith(':') ? s : CleanFileName(s)).Where(s => s.Length > 0);
        var joined = string.Join('\\', segments);
        if (raw.StartsWith(@"\\")) joined = @"\\" + joined; // network share
        return Path.IsPathRooted(joined) ? Path.GetFullPath(joined) : Path.GetFullPath(Path.Combine(watchedRoot, joined));
    }
}
