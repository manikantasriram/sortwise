using System.IO;
using System.Windows.Media.Imaging;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Sortwise.Core.Tools;

public enum PdfPageSize { FitImage, A4, Letter }

public sealed record PdfResult(string OutputPath, int Pages, int Skipped, string? FirstError);

/// <summary>
/// Combines PDFs and images, in the order given, into one PDF. Images become pages (scans, receipts, photos);
/// PDF pages are copied as they are.
/// </summary>
public static class PdfTools
{
    public static bool IsPdf(string path) => Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase);
    public static bool CanUse(string path) => IsPdf(path) || ImageProcessor.Supported.Contains(Path.GetExtension(path));

    public static Task<PdfResult> CombineAsync(IReadOnlyList<string> inputs, string outputPath, PdfPageSize size, IProgress<int>? progress = null) => Task.Run(() =>
    {
        int skipped = 0, i = 0;
        string? firstError = null;
        using var output = new PdfDocument();
        output.Info.Title = Path.GetFileNameWithoutExtension(outputPath);
        output.Info.Creator = "Sortwise";

        foreach (var path in inputs)
        {
            progress?.Report(i++);
            try
            {
                if (IsPdf(path))
                {
                    using var input = PdfReader.Open(path, PdfDocumentOpenMode.Import);
                    foreach (var page in input.Pages) output.AddPage(page);
                }
                else AddImagePage(output, path, size);
            }
            catch (Exception ex)
            {
                skipped++;
                firstError ??= $"{Path.GetFileName(path)}: {(ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase) ? "this PDF is password-protected" : ex.Message)}";
            }
        }
        int pages = output.PageCount; // read before Save(): a saved document can't be touched any more
        if (pages == 0) throw new InvalidOperationException(firstError ?? "Nothing could be added to the PDF.");
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        output.Save(outputPath);
        progress?.Report(inputs.Count);
        return new PdfResult(outputPath, pages, skipped, firstError);
    });

    private static void AddImagePage(PdfDocument doc, string path, PdfPageSize size)
    {
        // Decode with the same reader as Image Tools (rotation, WebP), then embed as a high-quality JPEG.
        var frame = ImageProcessor.Flatten(ImageProcessor.Decode(path));
        var ms = new MemoryStream();
        var enc = new JpegBitmapEncoder { QualityLevel = 92 };
        enc.Frames.Add(BitmapFrame.Create(frame));
        enc.Save(ms);
        ms.Position = 0;

        using var img = XImage.FromStream(ms);
        var page = doc.AddPage();
        double iw = img.PixelWidth * 72.0 / 96.0, ih = img.PixelHeight * 72.0 / 96.0; // points at 96 dpi
        if (size == PdfPageSize.FitImage)
        {
            page.Width = XUnit.FromPoint(iw);
            page.Height = XUnit.FromPoint(ih);
            using var g = XGraphics.FromPdfPage(page);
            g.DrawImage(img, 0, 0, iw, ih);
            return;
        }
        // Paper: A4 595x842 pt, Letter 612x792 pt; landscape images get a landscape page. 24 pt margin.
        double pw = size == PdfPageSize.A4 ? 595 : 612, ph = size == PdfPageSize.A4 ? 842 : 792;
        if (iw > ih) (pw, ph) = (ph, pw);
        page.Width = XUnit.FromPoint(pw);
        page.Height = XUnit.FromPoint(ph);
        double margin = 24, scale = Math.Min((pw - 2 * margin) / iw, (ph - 2 * margin) / ih);
        double w = iw * scale, h = ih * scale;
        using var gfx = XGraphics.FromPdfPage(page);
        gfx.DrawImage(img, (pw - w) / 2, (ph - h) / 2, w, h);
    }

    public static int CountPages(string pdf)
    {
        using var d = PdfReader.Open(pdf, PdfDocumentOpenMode.Import);
        return d.PageCount;
    }
}
