using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace Sortwise.Core;

/// <summary>
/// Turns meaningless names (IMG_4821.jpg, download (3).pdf, 8f3a9c1e.png) into readable ones.
/// Best clue first: app name + version, music tags, a meaningful original name, the name in the
/// download URL, the title stored inside the document, the photo's date taken, and finally
/// type + source website + date. Names are lowercase-kebab-case and keep non-Latin letters.
/// It never tries to identify people from what is in a picture.
/// </summary>
public static class SmartNamer
{
    private static readonly TimeSpan RxTimeout = TimeSpan.FromMilliseconds(250);

    private static readonly Regex GenericWord = new(
        @"^(img|image|images|pic|picture|photo|photos|dsc|dscn|dcim|pxl|mvimg|vid|video|movie|clip|file|files|download|downloads|untitled|document|doc|scan|new|copy|temp|tmp|output|export|final|unnamed|default|blob|media|attachment|data|test|wa|whatsapp|track|song|audio|recording|voice|setup|installer|install)$",
        RegexOptions.Compiled, RxTimeout);

    private static readonly Regex ExtWord = new(@"^(jpg|jpeg|png|pdf|mp4|exe|webp|gif|zip)$", RegexOptions.Compiled, RxTimeout);

    private static readonly Regex Watermark = new(
        @"\b(pngtree|freepik|shutterstock|istock|gettyimages|dreamstime|123rf|depositphotos|vecteezy|pexels|unsplash|pixabay|wallpaperflare|wallpapercave)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase, RxTimeout);

    private static readonly Regex StubProduct = new(
        @"^(microsoft-)?(store-installer|setup|installer|install|web-installer|bootstrapper|launcher|update|updater)$",
        RegexOptions.Compiled, RxTimeout);

    public static string Slug(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var t = text.Replace('+', ' ');
        try { t = Uri.UnescapeDataString(t); } catch { /* keep as is */ }
        t = Regex.Replace(t, @"^microsoft (word|powerpoint|excel) - ", "", RegexOptions.IgnoreCase, RxTimeout);
        t = Regex.Replace(t, @"\bcopy of\b|\(\d+\)|\[\d+\]", " ", RegexOptions.IgnoreCase, RxTimeout);
        t = Watermark.Replace(t, " ");
        t = Regex.Replace(t, @"(\p{Ll})(\p{Lu})", "$1 $2", RegexOptions.None, RxTimeout); // camelCase -> words
        t = t.ToLowerInvariant();
        t = Regex.Replace(t, @"[^\p{L}\p{M}\p{Nd}]+", "-", RegexOptions.None, RxTimeout); // \p{M}: vowel signs in Telugu, Hindi…
        var parts = t.Trim('-').Split('-', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => !Regex.IsMatch(p, "^[0-9a-f]{8,}$", RegexOptions.None, RxTimeout) && !Regex.IsMatch(p, @"^\d{5,}$", RegexOptions.None, RxTimeout));
        var slug = string.Join('-', parts);
        if (slug.Length > 70) slug = slug[..70].TrimEnd('-');
        return slug;
    }

    public static bool Meaningful(string slug) =>
        !string.IsNullOrEmpty(slug) &&
        slug.Split('-').Select(w => Regex.Replace(w, @"\d+", "", RegexOptions.None, RxTimeout)) // "track01", "dsc01234" → "track", "dsc"
            .Any(w => Regex.IsMatch(w, @"\p{L}[\p{L}\p{M}]{2,}", RegexOptions.None, RxTimeout) && !GenericWord.IsMatch(w) && !ExtWord.IsMatch(w));

    /// <summary>Smart base name (no extension) for a file.</summary>
    public static string Suggest(FileContext c)
    {
        var f = c.Info;
        var ext = f.Extension.ToLowerInvariant();
        var orig = Slug(Path.GetFileNameWithoutExtension(f.Name));

        // Already a good name? Keep it exactly as the person wrote it — Sortwise only moves the file.
        if (Meaningful(orig)) return Path.GetFileNameWithoutExtension(f.Name);

        if (c.Kind == "Installers" && ext == ".exe" && !c.CloudOnly)
        {
            try
            {
                var vi = FileVersionInfo.GetVersionInfo(f.FullName);
                var prod = Slug(Regex.Replace(vi.ProductName ?? "", @"[^\x20-\x7E]", "", RegexOptions.None, RxTimeout));
                if (Meaningful(prod) && !StubProduct.IsMatch(prod))
                {
                    var m = Regex.Match(vi.ProductVersion ?? "", @"^\s*(\d+(\.\d+){0,3})", RegexOptions.None, RxTimeout);
                    return m.Success ? $"{prod}_{m.Groups[1].Value}" : prod;
                }
            }
            catch { /* unreadable */ }
        }

        if (c.Kind == "Audio" && !c.CloudOnly)
        {
            try
            {
                using var tf = TagLib.File.Create(f.FullName);
                var title = Slug(tf.Tag.Title);
                var artist = Slug(tf.Tag.FirstPerformer);
                if (Meaningful(title)) return artist.Length > 0 ? $"{artist}_{title}" : title;
            }
            catch { /* no tags */ }
        }

        var fromUrl = Slug(UrlName(c.HostUrl));
        if (Meaningful(fromUrl)) return fromUrl;

        var inner = c.CloudOnly ? "" : Slug(ext switch
        {
            ".pdf" => PdfTitle(f.FullName),
            ".docx" or ".xlsx" or ".pptx" => OfficeTitle(f.FullName),
            _ => "",
        });
        if (Meaningful(inner)) return inner;

        var parts = new List<string> { FileKinds.WordFor(c.Kind) };
        if (c.Site.Length > 0) parts.Add(c.Site);
        var when = (c.Kind == "Photos" ? c.DateTaken : null) ?? f.LastWriteTime;
        parts.Add(when.ToString("dd-MM-yyyy_HHmmss", CultureInfo.InvariantCulture)); // DD-MM-YYYY (Windows forbids '/' in names)
        return string.Join('_', parts);
    }

    /// <summary>File name hidden inside a download URL (…/report.pdf, ?filename=…, ?n=…).</summary>
    public static string UrlName(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https")) return "";
        string q;
        try { q = Uri.UnescapeDataString(u.Query); } catch { q = u.Query; }
        foreach (var pat in new[] { @"filename\*?=(?:UTF-8'')?""?([^"";&]+)", @"[?&]n=([^&]+)", @"[?&](?:name|title|file)=([^&]+)" })
        {
            var m = Regex.Match(q, pat, RegexOptions.IgnoreCase, RxTimeout);
            if (m.Success) return Path.GetFileNameWithoutExtension(m.Groups[1].Value);
        }
        var seg = u.Segments.Length > 0 ? u.Segments[^1].Trim('/') : "";
        try { seg = Uri.UnescapeDataString(seg); } catch { }
        return Path.GetFileNameWithoutExtension(seg);
    }

    private static readonly HashSet<string> SkipLabels = new() { "www", "m", "mail", "cdn", "media", "static", "img", "images", "files", "download", "dl" };
    private static readonly HashSet<string> BadSites = new() { "co", "com", "amazonaws", "cloudfront", "akamaihd", "akamaized", "windows", "blob" };

    public static string SiteName(string host, string referrer)
    {
        foreach (var url in new[] { referrer, host })
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https")) continue;
            var labels = u.Host.ToLowerInvariant().Split('.').Where(l => !SkipLabels.Contains(l)).ToArray();
            if (labels.Length == 0) continue;
            var site = labels.Length >= 2 ? labels[^2] : labels[^1];
            if (labels.Length >= 3 && labels[^2] is "co" or "com" or "org" or "net" or "gov" or "ac") site = labels[^3]; // bbc.co.uk
            site = site switch
            {
                "googleusercontent" or "gstatic" or "googleapis" => "google",
                "licdn" => "linkedin", "fbcdn" => "facebook", "cdninstagram" => "instagram", "twimg" => "x",
                "githubusercontent" => "github", "whatsapp" => "whatsapp",
                _ => site,
            };
            if (site.Length > 0 && !BadSites.Contains(site)) return Slug(site);
        }
        return "";
    }

    public static string PdfTitle(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            var head = ReadChunk(fs, 0, 262144);
            var tail = ReadChunk(fs, Math.Max(0, fs.Length - 65536), 65536);
            var text = Encoding.Latin1.GetString(head) + Encoding.Latin1.GetString(tail);
            var m = Regex.Match(text, @"/Title\s*\(([^)]{3,200})\)", RegexOptions.None, RxTimeout);
            if (m.Success) return m.Groups[1].Value;
            m = Regex.Match(text, @"/Title\s*<FEFF([0-9A-Fa-f]{6,400})>", RegexOptions.None, RxTimeout);
            if (m.Success)
            {
                var hex = m.Groups[1].Value;
                var sb = new StringBuilder();
                for (int i = 0; i + 3 < hex.Length; i += 4) sb.Append((char)Convert.ToInt32(hex.Substring(i, 4), 16));
                return sb.ToString();
            }
        }
        catch { }
        return "";
    }

    private static byte[] ReadChunk(FileStream fs, long offset, int max)
    {
        fs.Seek(offset, SeekOrigin.Begin);
        var buf = new byte[(int)Math.Min(max, fs.Length - offset)];
        int read = 0;
        while (read < buf.Length) { int n = fs.Read(buf, read, buf.Length - read); if (n <= 0) break; read += n; }
        return buf;
    }

    public static string OfficeTitle(string path)
    {
        try
        {
            using var zip = ZipFile.OpenRead(path);
            var entry = zip.GetEntry("docProps/core.xml");
            if (entry == null || entry.Length > 1_000_000) return "";
            using var s = entry.Open();
            var doc = XDocument.Load(s);
            return doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "title")?.Value ?? "";
        }
        catch { return ""; }
    }

    public static DateTime? ReadDateTaken(string path, string ext)
    {
        if (ext.ToLowerInvariant() is not (".jpg" or ".jpeg" or ".jfif" or ".tif" or ".tiff" or ".png" or ".heic")) return null;
        try
        {
            using var fs = File.OpenRead(path);
            var frame = BitmapFrame.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            if (frame.Metadata is BitmapMetadata md && DateTime.TryParse(md.DateTaken, CultureInfo.CurrentCulture, DateTimeStyles.None, out var d))
                return d;
        }
        catch { }
        return null;
    }
}
