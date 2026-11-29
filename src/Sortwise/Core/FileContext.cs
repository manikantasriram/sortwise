using System.IO;

namespace Sortwise.Core;

/// <summary>Everything Sortwise knows about one file while rules run on it. Expensive facts are read lazily.</summary>
public sealed class FileContext
{
    public FileContext(string path)
    {
        OriginalPath = path;
        Info = new FileInfo(path);
        Kind = FileKinds.Of(Info.Extension);
        CloudOnly = Safety.IsCloudOnly(path);
        (HostUrl, ReferrerUrl) = ReadZone(path);
        Site = SmartNamer.SiteName(HostUrl, ReferrerUrl);
    }

    public string OriginalPath { get; }
    /// <summary>OneDrive file that only exists in the cloud: never read its content (that would download it).</summary>
    public bool CloudOnly { get; }
    public FileInfo Info { get; }
    public string Kind { get; }
    public string HostUrl { get; }
    public string ReferrerUrl { get; }
    /// <summary>Short website name the file was downloaded from ("linkedin"), or "".</summary>
    public string Site { get; }

    private string? _smart;
    /// <summary>Smart file name without extension.</summary>
    public string SmartBase => _smart ??= SmartNamer.Suggest(this);

    private DateTime? _taken;
    private bool _takenRead;
    /// <summary>Photo "date taken" from EXIF, if any.</summary>
    public DateTime? DateTaken
    {
        get
        {
            if (!_takenRead) { _takenRead = true; _taken = CloudOnly ? null : SmartNamer.ReadDateTaken(Info.FullName, Info.Extension); }
            return _taken;
        }
    }

    private (string artist, string album)? _tags;
    /// <summary>Music artist and album from the file's tags ("Unknown artist" / "Unknown album" if missing).</summary>
    public (string Artist, string Album) MusicTags => _tags ??= ReadTags();

    private (string, string) ReadTags()
    {
        string artist = "", album = "";
        if (Kind == "Audio" && !CloudOnly)
        {
            try
            {
                using var tf = TagLib.File.Create(Info.FullName);
                artist = tf.Tag.FirstAlbumArtist ?? tf.Tag.FirstPerformer ?? "";
                album = tf.Tag.Album ?? "";
            }
            catch { }
        }
        return (artist.Trim().Length > 0 ? artist.Trim() : "Unknown artist", album.Trim().Length > 0 ? album.Trim() : "Unknown album");
    }

    /// <summary>Reads the "Mark of the Web" that browsers attach to downloads (where the file came from).</summary>
    private static (string host, string referrer) ReadZone(string path)
    {
        try
        {
            string host = "", referrer = "";
            foreach (var line in File.ReadLines(path + ":Zone.Identifier"))
            {
                if (line.StartsWith("HostUrl=", StringComparison.OrdinalIgnoreCase)) host = line[8..];
                else if (line.StartsWith("ReferrerUrl=", StringComparison.OrdinalIgnoreCase)) referrer = line[12..];
            }
            return (host, referrer);
        }
        catch { return ("", ""); }
    }
}
