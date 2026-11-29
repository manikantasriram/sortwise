using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace Sortwise.Core.Tools;

public sealed class ImageOptions
{
    /// <summary>"jpg", "png", "webp", "gif", "bmp", "tiff" or "same".</summary>
    public string Format { get; set; } = "jpg";
    /// <summary>Longest side in pixels; 0 keeps the original size.</summary>
    public int MaxSide { get; set; }
    /// <summary>JPG / WebP quality, 30–100.</summary>
    public int Quality { get; set; } = 85;
    /// <summary>Replace the originals (they go to the Recycle Bin) instead of saving copies in a "Converted" folder.</summary>
    public bool ReplaceOriginals { get; set; }
}

public sealed record ImageResult(int Ok, int Failed, long BytesBefore, long BytesAfter, string? OutputFolder, string? FirstError);

/// <summary>
/// Converts, resizes and compresses images. Reads JPG, PNG, BMP, GIF, TIFF, WebP (built in) and HEIC (with the
/// free Windows HEIF extension). Writes JPG, PNG, WebP, GIF, BMP or TIFF. Always strips GPS and camera data.
/// </summary>
public static class ImageProcessor
{
    public static readonly HashSet<string> Supported = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".jfif", ".png", ".bmp", ".gif", ".tif", ".tiff", ".heic", ".heif", ".webp", ".ico" };

    public static readonly string[] OutputFormats = { "jpg", "png", "webp", "gif", "bmp", "tiff" };

    public static Task<ImageResult> ProcessAsync(IReadOnlyList<string> files, ImageOptions o, IProgress<int> progress, CancellationToken ct) => Task.Run(() =>
    {
        int ok = 0, failed = 0, i = 0;
        long before = 0, after = 0;
        string? outFolder = null, firstError = null;
        var recycle = new List<string>();

        foreach (var src in files)
        {
            ct.ThrowIfCancellationRequested();
            progress.Report(i++);
            try
            {
                var srcExt = Path.GetExtension(src).ToLowerInvariant();
                var fmt = o.Format == "same" ? SameFormat(srcExt) : o.Format;
                var dir = o.ReplaceOriginals ? Path.GetDirectoryName(src)! : Path.Combine(Path.GetDirectoryName(src)!, "Converted");
                Directory.CreateDirectory(dir);
                outFolder ??= dir;

                var frame = Prepare(Decode(src), o.MaxSide, fmt);
                var name = Path.GetFileNameWithoutExtension(src) + "." + fmt;
                bool sameFile = o.ReplaceOriginals && string.Equals(Path.Combine(dir, name), src, StringComparison.OrdinalIgnoreCase);
                var target = sameFile ? Path.Combine(dir, Path.GetFileNameWithoutExtension(src) + ".sw-tmp." + fmt) : NativeFile.FreePath(dir, name);
                using (var outFs = File.Create(target)) Encode(frame, fmt, o.Quality, outFs);

                before += new FileInfo(src).Length;
                if (o.ReplaceOriginals)
                {
                    if (sameFile)
                    {
                        try { NativeFile.Recycle(src); }
                        catch { try { File.Delete(target); } catch { } throw; } // keep the original, drop the temp copy
                        File.Move(target, src);
                        target = src;
                    }
                    else recycle.Add(src);
                }
                after += new FileInfo(target).Length;
                ok++;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                failed++;
                firstError ??= Path.GetExtension(src).ToLowerInvariant() is ".heic" or ".heif"
                    ? $"{Path.GetFileName(src)}: Windows can't read HEIC yet. Install the free “HEIF Image Extensions” from the Microsoft Store."
                    : $"{Path.GetFileName(src)}: {ex.Message}";
            }
        }
        if (recycle.Count > 0) { try { NativeFile.RecycleMany(recycle); } catch { } }
        progress.Report(files.Count);
        return new ImageResult(ok, failed, before, after, o.ReplaceOriginals ? null : outFolder, firstError);
    }, ct);

    private static string SameFormat(string ext) => ext switch
    {
        ".png" => "png", ".gif" => "gif", ".bmp" => "bmp", ".tif" or ".tiff" => "tiff", ".webp" => "webp", _ => "jpg",
    };

    /// <summary>Decodes with Windows imaging (applying the camera rotation); falls back to Skia for WebP and friends.</summary>
    public static BitmapSource Decode(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            var decoded = BitmapFrame.Create(fs, BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            ushort orientation = 1;
            try { if (decoded.Metadata is BitmapMetadata md && md.GetQuery("System.Photo.Orientation") is ushort ori) orientation = ori; } catch { }
            BitmapSource frame = decoded;
            double angle = orientation switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 };
            if (angle != 0) frame = new TransformedBitmap(frame, new RotateTransform(angle)); // we drop metadata, so bake the rotation in
            frame.Freeze();
            return frame;
        }
        catch when (Path.GetExtension(path).ToLowerInvariant() is not (".heic" or ".heif"))
        {
            using var fs = File.OpenRead(path);
            using var bmp = SKBitmap.Decode(fs) ?? throw new InvalidDataException("Unsupported or damaged image.");
            using var bgra = bmp.Copy(SKColorType.Bgra8888) ?? throw new InvalidDataException("Couldn't read the image pixels.");
            var src = BitmapSource.Create(bgra.Width, bgra.Height, 96, 96, PixelFormats.Bgra32, null, bgra.Bytes, bgra.RowBytes);
            src.Freeze();
            return src;
        }
    }

    private static BitmapSource Prepare(BitmapSource frame, int maxSide, string fmt)
    {
        int longest = Math.Max(frame.PixelWidth, frame.PixelHeight);
        if (maxSide > 0 && longest > maxSide)
        {
            double s = (double)maxSide / longest;
            frame = new TransformedBitmap(frame, new ScaleTransform(s, s));
        }
        if (fmt is "jpg" or "bmp") frame = Flatten(frame); // no transparency in these formats: put it on white
        frame.Freeze();
        return frame;
    }

    /// <summary>Draws the image onto a white background (so transparent PNG areas don't turn black in JPG).</summary>
    public static BitmapSource Flatten(BitmapSource src)
    {
        if (!src.Format.ToString().Contains("A", StringComparison.Ordinal) && src.Format != PixelFormats.Pbgra32) return src;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, src.PixelWidth, src.PixelHeight));
            dc.DrawImage(src, new Rect(0, 0, src.PixelWidth, src.PixelHeight));
        }
        var rtb = new RenderTargetBitmap(src.PixelWidth, src.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var bgr = new FormatConvertedBitmap(rtb, PixelFormats.Bgr24, null, 0);
        bgr.Freeze();
        return bgr;
    }

    public static void Encode(BitmapSource frame, string fmt, int quality, Stream output)
    {
        if (fmt == "webp")
        {
            var bgra = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            int stride = bgra.PixelWidth * 4;
            var px = new byte[stride * bgra.PixelHeight];
            bgra.CopyPixels(px, stride, 0);
            var info = new SKImageInfo(bgra.PixelWidth, bgra.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Unpremul);
            using var img = SKImage.FromPixelCopy(info, px, stride);
            using var data = img.Encode(SKEncodedImageFormat.Webp, Math.Clamp(quality, 30, 100));
            data.SaveTo(output);
            return;
        }
        BitmapEncoder enc = fmt switch
        {
            "png" => new PngBitmapEncoder(),
            "gif" => new GifBitmapEncoder(),
            "bmp" => new BmpBitmapEncoder(),
            "tiff" => new TiffBitmapEncoder { Compression = TiffCompressOption.Lzw },
            _ => new JpegBitmapEncoder { QualityLevel = Math.Clamp(quality, 30, 100) },
        };
        enc.Frames.Add(BitmapFrame.Create(frame)); // new frame without metadata = no GPS / camera details
        enc.Save(output);
    }
}
