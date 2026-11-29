namespace Sortwise.Core;

/// <summary>Maps file extensions to a kind. The kind name doubles as the default sub-folder name.</summary>
public static class FileKinds
{
    public static readonly string[] All =
    {
        "Photos", "Videos", "Audio", "PDFs", "Documents", "Spreadsheets", "Presentations",
        "Archives", "Installers", "Code", "Design", "Fonts", "Other",
    };

    private static readonly Dictionary<string, string> Map = Build(new()
    {
        ["Photos"] = "jpg jpeg png gif webp heic heif bmp tif tiff avif svg ico raw cr2 nef arw dng jfif",
        ["Videos"] = "mp4 mov mkv avi webm wmv flv m4v 3gp mts",
        ["Audio"] = "mp3 wav m4a aac flac ogg opus wma aiff",
        ["PDFs"] = "pdf",
        ["Documents"] = "doc docx odt rtf txt md tex pages epub",
        ["Spreadsheets"] = "xls xlsx xlsm ods csv tsv numbers",
        ["Presentations"] = "ppt pptx odp key",
        ["Archives"] = "zip rar 7z tar gz tgz bz2 xz iso",
        ["Installers"] = "exe msi msix msixbundle appx appxbundle dmg apk",
        ["Code"] = "js jsx ts tsx py ipynb java c cpp cs go rs rb php html css scss json yaml yml xml sql sh ps1 bat toml ini",
        ["Design"] = "psd ai fig sketch xd eps indd prproj aep afdesign afphoto blend obj fbx stl",
        ["Fonts"] = "ttf otf woff woff2",
    });

    private static readonly Dictionary<string, string> Word = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Photos"] = "photo", ["Videos"] = "video", ["Audio"] = "audio", ["PDFs"] = "pdf", ["Documents"] = "document",
        ["Spreadsheets"] = "sheet", ["Presentations"] = "slides", ["Archives"] = "archive", ["Installers"] = "app",
        ["Code"] = "code", ["Design"] = "design", ["Fonts"] = "font", ["Other"] = "file",
    };

    /// <summary>Extensions of files that are still downloading or are temporary; never touched.</summary>
    public static readonly HashSet<string> Temporary = new(StringComparer.OrdinalIgnoreCase)
    {
        ".crdownload", ".part", ".partial", ".download", ".opdownload", ".tmp", ".!ut", ".aria2", ".!qb", ".filepart",
    };

    private static Dictionary<string, string> Build(Dictionary<string, string> src)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (kind, exts) in src)
            foreach (var e in exts.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                d["." + e] = kind;
        return d;
    }

    public static string Of(string extension) => Map.TryGetValue(extension, out var k) ? k : "Other";

    public static string WordFor(string kind) => Word.TryGetValue(kind, out var w) ? w : "file";

    /// <summary>Fluent icon name used in the UI for a kind.</summary>
    public static string IconFor(string kind) => kind switch
    {
        "Photos" => "Image24", "Videos" => "Video24", "Audio" => "MusicNote224", "PDFs" => "DocumentPdf24",
        "Documents" => "Document24", "Spreadsheets" => "Table24", "Presentations" => "SlideText24",
        "Archives" => "FolderZip24", "Installers" => "AppsAddIn24", "Code" => "Code24", "Design" => "Color24",
        "Fonts" => "TextFont24", _ => "DocumentQuestionMark24",
    };
}
