// Sortwise full engine test suite. Everything happens inside a fresh temp sandbox; nothing outside it is modified.
// Licence tests need the local licence server:  node license-server/src/dev-server.mjs
//   dotnet run --project tests/Sortwise.Tests
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfSharp.Pdf;
using SkiaSharp;
using Sortwise.Core;
using Sortwise.Core.Tools;
using Sortwise.Licensing;

int pass = 0, fail = 0;
string section = "";
void Section(string s) { section = s; Console.WriteLine($"\n== {s} =="); }
void Check(bool ok, string what) { if (ok) pass++; else fail++; Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); }
void Throws(Action a, string what) { try { a(); Check(false, what + " (no exception)"); } catch { Check(true, what); } }

var repo = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
// Sandbox inside the repo (not %TEMP%, which lives in AppData — a folder Sortwise deliberately refuses to touch).
var root = Path.Combine(repo, "tests", "_sandbox-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(root);
Environment.SetEnvironmentVariable("SORTWISE_HOME", Path.Combine(root, "_home")); // settings/logs/licence go here, never the real app data

string Dir(string name) { var d = Path.Combine(root, name); Directory.CreateDirectory(d); return d; }
string Touch(string dir, string name, string content = "x") { var p = Path.Combine(dir, name); File.WriteAllText(p, content); return p; }
void Age(string path, int days) { var t = DateTime.Now.AddDays(-days); File.SetLastWriteTime(path, t); File.SetCreationTime(path, t); }

static void MakeImage(string path, int w, int h, Color a, Color b, string fmt = "jpg")
{
    var dv = new DrawingVisual();
    using (var dc = dv.RenderOpen())
    {
        dc.DrawRectangle(new LinearGradientBrush(a, b, 0), null, new System.Windows.Rect(0, 0, w, h));
        dc.DrawEllipse(Brushes.White, null, new System.Windows.Point(w * 0.3, h * 0.4), w * 0.15, h * 0.2);
        var rnd = new Random(a.GetHashCode());
        for (int i = 0; i < 3000; i++)
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(90, (byte)rnd.Next(256), (byte)rnd.Next(256), (byte)rnd.Next(256))), null,
                new System.Windows.Rect(rnd.NextDouble() * w, rnd.NextDouble() * h, w * 0.004, h * 0.004));
    }
    var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
    bmp.Render(dv);
    using var fs = File.Create(path);
    if (fmt == "webp")
    {
        var src = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
        var px = new byte[w * h * 4]; src.CopyPixels(px, w * 4, 0);
        using var img = SKImage.FromPixelCopy(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Unpremul), px, w * 4);
        img.Encode(SKEncodedImageFormat.Webp, 85).SaveTo(fs);
        return;
    }
    BitmapEncoder enc = fmt == "png" ? new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = 92 };
    enc.Frames.Add(BitmapFrame.Create(bmp));
    enc.Save(fs);
}

static string MakePdf(string path, int pages)
{
    using var d = new PdfDocument();
    for (int i = 0; i < pages; i++) d.AddPage();
    d.Save(path);
    return path;
}

static byte[] SilentWav()
{
    using var ms = new MemoryStream(); using var w = new BinaryWriter(ms);
    int samples = 8000; w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + samples * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
    w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(8000); w.Write(16000); w.Write((short)2); w.Write((short)16);
    w.Write(Encoding.ASCII.GetBytes("data")); w.Write(samples * 2); w.Write(new byte[samples * 2]);
    return ms.ToArray();
}

string Mint(string tier, int max = 2)
{
    var psi = new ProcessStartInfo("node", $"scripts/mint.mjs tests@example.com {max} {tier}") { WorkingDirectory = Path.Combine(repo, "license-server"), RedirectStandardOutput = true };
    using var p = Process.Start(psi)!; var key = p.StandardOutput.ReadToEnd().Trim(); p.WaitForExit(); return key;
}

var thread = new Thread(() =>
{
    try
    {
        // ========================================================================
        Section("Smart naming");
        Check(SmartNamer.Slug("Copy of Quarterly Report (3)") == "quarterly-report", "slug removes 'copy of' and (3)");
        Check(SmartNamer.Slug("myHolidayPhotos") == "my-holiday-photos", "slug splits camelCase");
        Check(SmartNamer.Slug("pngtree-sunset-8f3a9c1e44") == "sunset", "slug strips stock watermark and hex id");
        Check(SmartNamer.Slug("తెలుగు పత్రం") == "తెలుగు-పత్రం", "slug keeps non-Latin letters");
        Check(!SmartNamer.Meaningful("img-4821") && !SmartNamer.Meaningful("download") && SmartNamer.Meaningful("tax-return"), "meaningful vs generic names");
        Check(!SmartNamer.Meaningful("dsc01234") && !SmartNamer.Meaningful("track01") && !SmartNamer.Meaningful("img1234") && SmartNamer.Meaningful("invoice2026"),
              "generic words with numbers stuck on (dsc01234, track01) are still generic");
        Check(SmartNamer.SiteName("https://news.bbc.co.uk/x.jpg", "") == "bbc", "site from co.uk host");
        Check(SmartNamer.SiteName("https://media.licdn.com/a.png", "") == "linkedin", "licdn → linkedin");
        Check(SmartNamer.UrlName("https://x.com/dl?filename=Annual%20Report.pdf") == "Annual Report", "file name from ?filename=");
        var nd = Dir("naming");
        var img = Path.Combine(nd, "IMG_4821.jpg"); MakeImage(img, 400, 300, Colors.Red, Colors.Blue);
        Check(new FileContext(img).SmartBase.StartsWith("photo_"), "meaningless photo name → photo_<date>");
        var zoned = Touch(nd, "download (3).png", "x");
        File.WriteAllText(zoned + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\nHostUrl=https://cdn.example.com/files/team-photo.png\r\n");
        Check(new FileContext(zoned).SmartBase == "team-photo", "name taken from download link (Mark of the Web)");
        var pdf = Touch(nd, "8f3a9c1e44.pdf", "%PDF-1.4\n1 0 obj << /Title (Quarterly Report Q3 2026) >> endobj\n%%EOF");
        Check(new FileContext(pdf).SmartBase == "quarterly-report-q3-2026", "title read from inside PDF");
        var docx = Path.Combine(nd, "document.docx");
        using (var z = ZipFile.Open(docx, ZipArchiveMode.Create))
        using (var s = new StreamWriter(z.CreateEntry("docProps/core.xml").Open()))
            s.Write("<cp:coreProperties xmlns:cp=\"x\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:title>Project Proposal</dc:title></cp:coreProperties>");
        Check(new FileContext(docx).SmartBase == "project-proposal", "title read from inside Word file");
        var wav = Path.Combine(nd, "track01.wav"); File.WriteAllBytes(wav, SilentWav());
        using (var tf = TagLib.File.Create(wav)) { tf.Tag.Title = "Kesariya"; tf.Tag.Performers = new[] { "Arijit Singh" }; tf.Save(); }
        Check(new FileContext(wav).SmartBase == "arijit-singh_kesariya", "artist_title from music tags");
        var exe = Path.Combine(nd, "setup.exe"); File.Copy(Path.Combine(Environment.SystemDirectory, "notepad.exe"), exe);
        Check(new FileContext(exe).SmartBase.Contains("_10.0."), "installer → product name + version");
        var meaningful = Touch(nd, "Monthly Budget.xlsx");
        Check(new FileContext(meaningful).SmartBase == "Monthly Budget", "good name kept exactly as written (spaces, capitals)");

        var goodName = Touch(nd, "Quarterly Plan.XLSX");
        var keepGood = RuleEngine.Apply(new Rule { Actions = { new() { Type = ActionType.SmartRename } } }, new FileContext(goodName), nd, false);
        Check(!keepGood.Changed && File.Exists(goodName), "smart rename leaves an already-good name (and its extension case) untouched");
        Check(System.Text.RegularExpressions.Regex.IsMatch(new FileContext(img).SmartBase, @"^photo_\d{2}-\d{2}-\d{4}_\d{6}$"), "generated names use DD-MM-YYYY dates");
        Check(new FileContext(Touch(nd, "Screenshot 2026-11-29 101010.png")).SmartBase == "Screenshot 2026-11-29 101010", "screenshot names kept as they are");
        // ========================================================================
        Section("Templates");
        var tctx = new FileContext(meaningful);
        var mod = File.GetLastWriteTime(meaningful);
        Check(Templates.Expand("{kind}/{year}-{month}", tctx, meaningful) == $"spreadsheets/{mod:yyyy}-{mod:MM}", "kind/year/month tokens");
        Check(Templates.Expand("{date:yyyy_MM}", tctx, meaningful) == mod.ToString("yyyy_MM"), "custom date format");
        Check(Templates.Expand("%USERPROFILE%", tctx, meaningful) == Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "environment variables");
        Check(Templates.Expand("{site}", tctx, meaningful) == "web", "{site} falls back to 'web'");
        Check(Templates.CleanFileName("a<b>c:d?.") == "abcd", "invalid name characters removed");
        Check(Templates.ResolveFolder("{kind}", tctx, meaningful, nd) == Path.Combine(nd, "spreadsheets"), "relative folder lives inside watched folder");
        Check(Templates.ResolveFolder(@"D:\Archive\{year}", tctx, meaningful, nd) == $@"D:\Archive\{mod:yyyy}", "absolute folder kept");

        // ========================================================================
        Section("Rule conditions");
        var cd = Dir("conditions");
        var big = Path.Combine(cd, "Big Movie.mp4"); using (var f = File.Create(big)) f.SetLength(3 * 1048576);
        Age(big, 40);
        var bc = new FileContext(big);
        bool E(ConditionField fld, ConditionOp op, string v) => RuleEngine.Eval(new Condition { Field = fld, Op = op, Value = v }, bc);
        Check(E(ConditionField.Kind, ConditionOp.Is, "Videos") && !E(ConditionField.Kind, ConditionOp.Is, "Photos") && E(ConditionField.Kind, ConditionOp.IsNot, "Photos"), "file type is / is not");
        Check(E(ConditionField.Extension, ConditionOp.Is, "avi, mp4") && !E(ConditionField.Extension, ConditionOp.IsNot, "mp4"), "extension list (comma = any of)");
        Check(E(ConditionField.Name, ConditionOp.Contains, "movie") && E(ConditionField.Name, ConditionOp.StartsWith, "big") && E(ConditionField.Name, ConditionOp.EndsWith, ".mp4"), "name contains / starts / ends (any case)");
        Check(E(ConditionField.Name, ConditionOp.NotContains, "invoice"), "name does not contain");
        Check(E(ConditionField.Name, ConditionOp.Matches, @"^big\s+\w+\.mp4$") && !E(ConditionField.Name, ConditionOp.Matches, "(("), "regex match; invalid regex is just 'no match'");
        Check(E(ConditionField.SizeMB, ConditionOp.GreaterThan, "2") && E(ConditionField.SizeMB, ConditionOp.LessThan, "4") && !E(ConditionField.SizeMB, ConditionOp.GreaterThan, "abc"), "size more/less than; bad number = no match");
        Check(E(ConditionField.ModifiedDaysAgo, ConditionOp.GreaterThan, "30") && E(ConditionField.AddedDaysAgo, ConditionOp.GreaterThan, "30"), "days since modified / added");
        File.WriteAllText(big + ":Zone.Identifier", "[ZoneTransfer]\r\nReferrerUrl=https://www.youtube.com/watch\r\n");
        bc = new FileContext(big);
        Check(E(ConditionField.SourceSite, ConditionOp.Is, "youtube") && E(ConditionField.SourceSite, ConditionOp.Contains, "youtube.com"), "downloaded-from site");
        var rAll = new Rule { Match = MatchMode.All, Conditions = { new() { Field = ConditionField.Kind, Op = ConditionOp.Is, Value = "Videos" }, new() { Field = ConditionField.SizeMB, Op = ConditionOp.GreaterThan, Value = "100" } } };
        var rAny = new Rule { Match = MatchMode.Any, Conditions = rAll.Conditions };
        Check(!RuleEngine.Matches(rAll, bc) && RuleEngine.Matches(rAny, bc) && RuleEngine.Matches(new Rule(), bc), "match all / any / no conditions = every file");

        // ========================================================================
        Section("Rule actions + undo");
        var ad = Dir("actions");
        string W(string n) => Touch(ad, n, n);
        var a1 = W("IMG_0001.jpg");
        var res = RuleEngine.Apply(new Rule { Actions = { new() { Type = ActionType.SmartRename }, new() { Type = ActionType.MoveTo, Value = "{kind}" } } }, new FileContext(a1), ad, dryRun: true);
        Check(res.Changed && File.Exists(a1) && res.FinalPath.Contains(@"\photos\"), "dry run plans moves without touching disk");
        res = RuleEngine.Apply(new Rule { Actions = { new() { Type = ActionType.SmartRename }, new() { Type = ActionType.MoveTo, Value = "{kind}" } } }, new FileContext(a1), ad, dryRun: false);
        Check(!File.Exists(a1) && File.Exists(res.FinalPath) && res.Ops.Count == 2, "smart rename + move to {kind}");
        var entry = new ActivityEntry { OriginalPath = a1, FinalPath = res.FinalPath, Ops = res.Ops.ToList() };
        RuleEngine.Undo(entry);
        Check(File.Exists(a1) && !File.Exists(res.FinalPath), "undo puts the file back exactly");
        var a2 = W("report.txt");
        res = RuleEngine.Apply(new Rule { Actions = { new() { Type = ActionType.Rename, Value = "{date}_{name}" } } }, new FileContext(a2), ad, false);
        Check(Path.GetFileName(res.FinalPath) == $"{File.GetLastWriteTime(res.FinalPath):dd-MM-yyyy}_report.txt", "rename with template, dates as DD-MM-YYYY");
        var a3 = W("SHOUT.TXT");
        res = RuleEngine.Apply(new Rule { Actions = { new() { Type = ActionType.Rename, Value = "shout" } } }, new FileContext(a3), ad, false);
        Check(Path.GetFileName(Directory.GetFiles(ad, "shout.*")[0]) == "shout.txt", "letter-case-only rename works");
        var a4 = W("copyme.txt");
        res = RuleEngine.Apply(new Rule { Actions = { new() { Type = ActionType.CopyTo, Value = "backup" } } }, new FileContext(a4), ad, false);
        var copied = Path.Combine(ad, "backup", "copyme.txt");
        Check(File.Exists(a4) && File.Exists(copied), "copy to folder keeps the original");
        RuleEngine.Undo(new ActivityEntry { Ops = res.Ops.ToList() });
        Check(!File.Exists(copied) && File.Exists(a4), "undo copy removes the copy (to Recycle Bin)");
        var dupSrc = W("dup.txt"); Directory.CreateDirectory(Path.Combine(ad, "docs")); File.Copy(dupSrc, Path.Combine(ad, "docs", "dup.txt"));
        res = RuleEngine.Apply(new Rule { Actions = { new() { Type = ActionType.MoveTo, Value = "docs" } } }, new FileContext(dupSrc), ad, false);
        Check(!File.Exists(dupSrc) && res.Note.StartsWith("Duplicate of dup.txt"), "identical file at destination → incoming copy recycled");
        var notDup = W("clash.txt"); File.WriteAllText(Path.Combine(ad, "docs", "clash.txt"), "different");
        res = RuleEngine.Apply(new Rule { Actions = { new() { Type = ActionType.MoveTo, Value = "docs" } } }, new FileContext(notDup), ad, false);
        Check(Path.GetFileName(res.FinalPath) == "clash-2.txt", "different file with same name → never overwritten (-2)");
        var zip = Path.Combine(ad, "bundle.zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create)) using (var s = new StreamWriter(z.CreateEntry("inner/readme.txt").Open())) s.Write("hi");
        res = RuleEngine.Apply(new Rule { Actions = { new() { Type = ActionType.Unzip } } }, new FileContext(zip), ad, false);
        Check(File.Exists(Path.Combine(ad, "bundle", "inner", "readme.txt")), "extract zip next to itself");
        RuleEngine.Undo(new ActivityEntry { Ops = res.Ops.ToList() });
        Check(!Directory.Exists(Path.Combine(ad, "bundle")), "undo extract removes the folder");
        var junk = W("junk.tmp.txt");
        res = RuleEngine.Apply(new Rule { Actions = { new() { Type = ActionType.Recycle } } }, new FileContext(junk), ad, false);
        Check(!File.Exists(junk) && res.FinalPath == "", "send to Recycle Bin");
        Throws(() => RuleEngine.Undo(new ActivityEntry { Ops = res.Ops.ToList() }), "undo of a recycled file explains it's in the Recycle Bin");
        Check(RuleEngine.Describe(new Rule { Conditions = { new() { Field = ConditionField.Kind, Op = ConditionOp.Is, Value = "PDFs" } }, Actions = { new() { Type = ActionType.MoveTo, Value = "pdfs" } } })
              == "If file type is PDFs → move to pdfs", "human-readable rule summary");

        // ========================================================================
        Section("Sort only / rename only / both");
        var md = Dir("modes");
        var both = new Rule { Actions = { new() { Type = ActionType.SmartRename }, new() { Type = ActionType.MoveTo, Value = "{kind}" } } };
        string Fresh(string n) => Touch(md, n, n);
        var m1 = Fresh("IMG_7001.txt");
        var r1 = RuleEngine.Apply(both, new FileContext(m1), md, false, FolderMode.SortOnly);
        Check(Path.GetFileName(r1.FinalPath) == "IMG_7001.txt" && r1.FinalPath.Contains(@"\documents\"), "only sort: moved, name untouched");
        var m2 = Fresh("IMG_7002.txt");
        var r2 = RuleEngine.Apply(both, new FileContext(m2), md, false, FolderMode.RenameOnly);
        Check(Path.GetDirectoryName(r2.FinalPath) == md && Path.GetFileName(r2.FinalPath).StartsWith("document_"), "only rename: renamed, stays in place");
        var m3 = Fresh("IMG_7003.txt");
        var r3 = RuleEngine.Apply(both, new FileContext(m3), md, false, FolderMode.SortAndRename);
        Check(r3.FinalPath.Contains(@"\documents\document_"), "sort and rename: both");
        var m4 = Fresh("old.txt");
        var r4 = RuleEngine.Apply(new Rule { Actions = { new() { Type = ActionType.Recycle } } }, new FileContext(m4), md, false, FolderMode.RenameOnly);
        Check(!r4.Changed && File.Exists(m4), "only rename: never deletes, moves, copies or unzips");
        var r5 = RuleEngine.Apply(new Rule { Actions = { new() { Type = ActionType.Rename, Value = "x" } } }, new FileContext(m4), md, true, FolderMode.SortOnly);
        Check(!r5.Changed, "only sort: rename actions are skipped (preview too)");
        Check(RuleEngine.Allowed(ActionType.Unzip, FolderMode.SortOnly) && !RuleEngine.Allowed(ActionType.Unzip, FolderMode.RenameOnly), "mode table: unzip counts as sorting");
        var ms = new AppSettings { DefaultMode = FolderMode.SortOnly };
        SystemFolders.Apply(ms, SystemFolders.All().Take(1));
        Check(ms.Folders[0].Mode == FolderMode.SortOnly, "whole-PC setup uses the default mode");
        // ========================================================================
        Section("Folder watcher (OrganizerService)");
        var settings = new SettingsStore();
        var log = new ActivityLog();
        var watched = Dir("watched");
        var oldFile = Touch(watched, "old-notes.txt"); Age(oldFile, 3);
        var wf = new WatchedFolder { Path = watched, AddedUtc = DateTime.UtcNow, Rules = { Presets.SmartSort() } };
        settings.Current.Folders.Add(wf);
        settings.Current.SettleSeconds = 1;
        bool licensed = true;
        using (var org = new OrganizerService(settings, log, () => licensed))
        {
            org.Reload();
            Thread.Sleep(300);
            var fresh = Touch(watched, "Holiday Plan.pdf", "%PDF");
            Touch(watched, "partial.pdf.crdownload");
            bool moved = SpinWait.SpinUntil(() => File.Exists(Path.Combine(watched, "pdfs", "Holiday Plan.pdf")), 15000);
            Check(moved, "new file is sorted automatically (good name kept)");
            Check(File.Exists(oldFile), "files that were there before are left alone");
            Check(File.Exists(Path.Combine(watched, "partial.pdf.crdownload")), "unfinished downloads are never touched");
            // The file moves first; its activity entry is written a moment later — wait for it rather than racing it.
            bool logged = SpinWait.SpinUntil(() => log.Snapshot().Count >= 1, 5000);
            Check(logged && log.Snapshot().Count == 1 && log.Snapshot()[0].RuleName == wf.Rules[0].Name, "activity log records the move with its rule");
            if (!logged) throw new InvalidOperationException("no activity entry was written");
            org.Undo(log.Snapshot()[0]);
            Thread.Sleep(2500);
            Check(File.Exists(fresh) && log.Snapshot()[0].Undone, "undo restores it and Sortwise doesn't re-sort it immediately");
            settings.Current.Paused = true; org.Reload();
            var whilePaused = Touch(watched, "Paused Doc.txt");
            Thread.Sleep(4000);
            Check(File.Exists(whilePaused), "paused: nothing is moved");
            settings.Current.Paused = false;
            licensed = false; org.Reload();
            Thread.Sleep(3000);
            Check(File.Exists(whilePaused), "trial ended: nothing is moved");
            licensed = true;
            var preview = org.PreviewAsync(wf).Result;
            Check(preview.Count >= 2 && File.Exists(oldFile), "preview lists existing files without touching them");
            var done = org.RunNowAsync(wf).Result;
            Check(done.Count >= 2 && !File.Exists(oldFile), "'Organize now' tidies existing files");
        }

        // ========================================================================
        Section("Settings, activity log, presets, system folders");
        settings.Save();
        var reloaded = new SettingsStore(); reloaded.Load();
        Check(reloaded.Current.Folders.Count == 1 && reloaded.Current.Folders[0].Rules[0].Actions.Count == 2, "settings save and load round-trip");
        var exported = settings.ExportRules();
        var importer = new SettingsStore();
        importer.ImportRules(exported.Replace(watched.Replace(@"\", @"\\"), @"C:\\Windows\\Temp"));
        Check(importer.Current.Folders.Count == 0, "import refuses Windows folders");
        importer.ImportRules(exported);
        Check(importer.Current.Folders.Count == 1, "export → import round-trip");
        var log2 = new ActivityLog(); log2.Load();
        Check(log2.Snapshot().Count == log.Snapshot().Count && log2.Snapshot().Count > 0, "activity log survives restart");
        log2.AddRange(Enumerable.Range(0, 300).Select(i => new ActivityEntry { Kind = "PDFs", Size = 10, Ops = { new FileOp(OpKind.Recycle, $"x{i}", "") } }).ToList());
        var st = log2.GetStats();
        Check(st.BytesReclaimed >= 3000 && st.ByKind["PDFs"] >= 300, "bulk add + stats (space reclaimed, by type)");
        log2.Clear(); var log3 = new ActivityLog(); log3.Load();
        Check(log3.Snapshot().Count == 0, "clear history persists");
        Check(Presets.All.Length == 8 && Presets.All.All(p => p.Create().Actions.Count > 0 && RuleEngine.Describe(p.Create()).Length > 0), "all 8 recipes build valid rules");
        var sys = SystemFolders.All();
        Check(sys.Count >= 4 && sys.All(e => Directory.Exists(e.Path)), $"system folders found ({string.Join(", ", sys.Select(e => e.Name))})");
        var fresh2 = new AppSettings();
        Check(SystemFolders.Apply(fresh2, sys) == sys.Count && SystemFolders.Apply(fresh2, sys) == 0, "whole-PC setup adds each folder once");

        // ========================================================================
        Section("Safety rails");
        Check(Safety.IsProtected(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) && Safety.IsProtected(@"C:\Program Files\X"), "Windows and Program Files are protected");
        Check(Safety.IsProtected(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)), "AppData is protected");
        {
            var installRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sortwise") + Path.DirectorySeparatorChar;
            Check(!(AppPaths.InstalledDataRoot + Path.DirectorySeparatorChar).StartsWith(installRoot, StringComparison.OrdinalIgnoreCase)
                  && !AppPaths.Settings.StartsWith(installRoot, StringComparison.OrdinalIgnoreCase),
                  "licence, history and settings live outside the install folder (reinstalling keeps them)");
        }
        Check(!Safety.IsProtected(SystemFolders.Downloads) && !Safety.IsProtected(SystemFolders.Desktop), "Downloads and Desktop are allowed");
        Check(Safety.WhyNotWatchable(@"C:\") != null && Safety.WhyNotWatchable(SystemFolders.Downloads) == null, "the whole C: drive can't be watched");
        Check(Safety.HasRecycleBin(root) && !Safety.HasRecycleBin(@"\\server\share\file.txt"), "Recycle Bin: local drive yes, network share no");
        Throws(() => NativeFile.Recycle(@"\\nonexistent-server\share\file.txt"), "deleting on a network share is refused (would be permanent)");
        Check(!DuplicateScanner.SafeFiles(Environment.GetFolderPath(Environment.SpecialFolder.Windows), CancellationToken.None).Any(), "duplicate scan never enters Windows");
        Check(Safety.IsCloudOnly((FileAttributes)0x00400000) && !Safety.IsCloudOnly(FileAttributes.Normal), "OneDrive cloud-only files detected");

        // ========================================================================
        Section("Duplicate Finder");
        var dupDir = Dir("dups"); Directory.CreateDirectory(Path.Combine(dupDir, "sub"));
        var bytes = new byte[300_000]; new Random(1).NextBytes(bytes);
        File.WriteAllBytes(Path.Combine(dupDir, "report.pdf"), bytes);
        File.WriteAllBytes(Path.Combine(dupDir, "sub", "report (1).pdf"), bytes);
        var near = (byte[])bytes.Clone(); near[150_000] ^= 0xFF; File.WriteAllBytes(Path.Combine(dupDir, "report-edited.pdf"), near);
        File.WriteAllBytes(Path.Combine(dupDir, "small-a.txt"), new byte[] { 1, 2, 3 }); File.WriteAllBytes(Path.Combine(dupDir, "small-b.txt"), new byte[] { 1, 2, 3 });
        MakeImage(Path.Combine(dupDir, "beach.jpg"), 1600, 1200, Colors.SkyBlue, Colors.SandyBrown);
        MakeImage(Path.Combine(dupDir, "sub", "beach-small.jpg"), 800, 600, Colors.SkyBlue, Colors.SandyBrown);
        MakeImage(Path.Combine(dupDir, "forest.jpg"), 1600, 1200, Colors.DarkGreen, Colors.Black);
        var groups = DuplicateScanner.ScanAsync(dupDir, true, 1, new Progress<ScanProgress>(_ => { }), CancellationToken.None).Result;
        var exact = groups.Where(g => !g.LookAlike).ToList();
        Check(exact.Any(g => g.Files.Count == 2 && g.Files[0].Size == 300_000) && !exact.SelectMany(g => g.Files).Any(f => f.Path.Contains("edited")), "exact copies found; edited file is not a duplicate");
        Check(exact.Any(g => g.Files[0].Size == 3), "tiny duplicates found when size limit is 'any'");
        var groupsMin = DuplicateScanner.ScanAsync(dupDir, false, 1024, new Progress<ScanProgress>(_ => { }), CancellationToken.None).Result;
        Check(!groupsMin.Any(g => g.Files[0].Size == 3) && !groupsMin.Any(g => g.LookAlike), "size limit and look-alike switch respected");
        foreach (var f in Directory.GetFiles(dupDir, "*.jpg", SearchOption.AllDirectories))
            Console.WriteLine($"      {Path.GetFileName(f)}: {new FileInfo(f).Length / 1024} KB  dHash {DuplicateScanner.DHash(f):X16}");
        foreach (var g in groups.Where(g => g.LookAlike)) Console.WriteLine("      look-alike group: " + string.Join(", ", g.Files.Select(f => Path.GetFileName(f.Path))));
        Check(groups.Count(g => g.LookAlike) == 1 && groups.First(g => g.LookAlike).Files.Count == 2, "look-alike photos: resized copy matched, different photo not");
        var cts = new CancellationTokenSource(); cts.Cancel();
        Throws(() => DuplicateScanner.ScanAsync(dupDir, true, 1, new Progress<ScanProgress>(_ => { }), cts.Token).Wait(), "scan can be stopped");

        // ========================================================================
        Section("Bulk Renamer");
        var rd = Dir("rename");
        var files = new[] { "IMG_001.jpg", "IMG_002.jpg", "IMG_003.jpg" }.Select(n => Touch(rd, n)).ToList();
        var plans = BulkRename.Plan(files, new RenameOptions { Pattern = "Holiday {n:00}", Case = NameCase.Kebab });
        Check(plans.Select(p => Path.GetFileName(p.To)).SequenceEqual(new[] { "holiday-01.jpg", "holiday-02.jpg", "holiday-03.jpg" }), "pattern + numbering + kebab-case");
        Check(BulkRename.Plan(files, new RenameOptions { Pattern = "{name}", Find = "IMG_", Replace = "Trip " }).All(p => Path.GetFileName(p.To).StartsWith("Trip 0")), "find & replace");
        Check(BulkRename.Plan(files, new RenameOptions { Pattern = "{name}", Find = @"IMG_(\d+)", Replace = "$1-pic", UseRegex = true })[0].To.EndsWith("001-pic.jpg"), "regex find & replace with groups");
        Check(BulkRename.Plan(files, new RenameOptions { Pattern = "my file", Case = NameCase.Title, Start = 1 }).Count(p => p.Problem != null) >= 2, "clashes flagged");
        Check(BulkRename.Plan(files, new RenameOptions { Pattern = "{name}", Find = "((", UseRegex = true }).All(p => p.Problem != null), "invalid regex reported, nothing applied");
        Check(Path.GetFileName(BulkRename.Plan(files, new RenameOptions { Pattern = "X", Case = NameCase.Upper, Start = 5 }.Also(o => o.Pattern = "pic {n}"))[0].To) == "PIC 5.jpg", "uppercase + custom start number");
        var applied = BulkRename.Apply(plans);
        Check(applied.Count == 3 && files.All(f => !File.Exists(f)), "rename applied");
        foreach (var e in Enumerable.Reverse(applied)) RuleEngine.Undo(e);
        Check(files.All(File.Exists), "undo restores every name");
        var sa = Touch(rd, "a.txt", "A"); var sb = Touch(rd, "b.txt", "B");
        BulkRename.Apply(new[] { new RenamePlan(sa, sb, null), new RenamePlan(sb, sa, null) });
        Check(File.ReadAllText(sa) == "B" && File.ReadAllText(sb) == "A", "swapping two names works (two-step rename)");

        // ========================================================================
        Section("Image Tools");
        var id = Dir("images");
        MakeImage(Path.Combine(id, "screenshot.png"), 2400, 1600, Colors.White, Colors.LightGray, "png");
        MakeImage(Path.Combine(id, "photo.jpg"), 3000, 2000, Colors.Orange, Colors.Purple);
        MakeImage(Path.Combine(id, "web.webp"), 1200, 800, Colors.Teal, Colors.Navy, "webp");
        var inputs = Directory.GetFiles(id).ToList();
        foreach (var fmt in ImageProcessor.OutputFormats)
        {
            var r = ImageProcessor.ProcessAsync(inputs, new ImageOptions { Format = fmt, MaxSide = 1000, Quality = 80 }, new Progress<int>(_ => { }), CancellationToken.None).Result;
            var outs = Directory.GetFiles(Path.Combine(id, "Converted"), "*." + fmt);
            bool decodable = outs.All(o => { var b = ImageProcessor.Decode(o); return Math.Max(b.PixelWidth, b.PixelHeight) == 1000; });
            Check(r.Ok == 3 && r.Failed == 0 && outs.Length >= 3 && decodable, $"PNG + JPG + WebP → {fmt.ToUpper()} at 1000 px, files open correctly");
        }
        Check(inputs.All(File.Exists), "originals untouched in copy mode");
        var keep = ImageProcessor.ProcessAsync(new[] { Path.Combine(id, "web.webp") }, new ImageOptions { Format = "same" }, new Progress<int>(_ => { }), CancellationToken.None).Result;
        Check(keep.Ok == 1, "'keep format' works for WebP");
        var rid = Dir("images-replace"); var rp = Path.Combine(rid, "big.png"); MakeImage(rp, 2000, 2000, Colors.Gold, Colors.Brown, "png");
        var rr = ImageProcessor.ProcessAsync(new[] { rp }, new ImageOptions { Format = "jpg", MaxSide = 500, ReplaceOriginals = true }, new Progress<int>(_ => { }), CancellationToken.None).Result;
        Check(rr.Ok == 1 && !File.Exists(rp) && File.Exists(Path.Combine(rid, "big.jpg")) && rr.BytesAfter < rr.BytesBefore, "replace originals (old one to Recycle Bin), smaller file");
        var bad = Touch(id, "broken.jpg", "not an image");
        var br = ImageProcessor.ProcessAsync(new[] { bad }, new ImageOptions(), new Progress<int>(_ => { }), CancellationToken.None).Result;
        Check(br.Failed == 1 && br.FirstError != null, "damaged image reported, not crashing");

        // ========================================================================
        Section("PDF Tools");
        var pd = Dir("pdf");
        var p1 = MakePdf(Path.Combine(pd, "part1.pdf"), 2); var p2 = MakePdf(Path.Combine(pd, "part2.pdf"), 3);
        var scan = Path.Combine(pd, "scan.jpg"); MakeImage(scan, 1200, 1700, Colors.White, Colors.Gray);
        var wide = Path.Combine(pd, "wide.png"); MakeImage(wide, 1600, 900, Colors.Pink, Colors.Red, "png");
        var merged = PdfTools.CombineAsync(new[] { p1, p2 }, Path.Combine(pd, "merged.pdf"), PdfPageSize.A4).Result;
        Check(merged.Pages == 5 && PdfTools.CountPages(merged.OutputPath) == 5, "merge PDFs (2 + 3 = 5 pages)");
        var fromImgs = PdfTools.CombineAsync(new[] { scan, wide }, Path.Combine(pd, "images.pdf"), PdfPageSize.A4).Result;
        using (var d = PdfSharp.Pdf.IO.PdfReader.Open(fromImgs.OutputPath, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import))
            Check(d.PageCount == 2 && Math.Abs(d.Pages[0].Width.Point - 595) < 1 && d.Pages[1].Width.Point > d.Pages[1].Height.Point, "images → A4 PDF; landscape image gets a landscape page");
        var fit = PdfTools.CombineAsync(new[] { wide }, Path.Combine(pd, "fit.pdf"), PdfPageSize.FitImage).Result;
        using (var d = PdfSharp.Pdf.IO.PdfReader.Open(fit.OutputPath, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import))
            Check(Math.Abs(d.Pages[0].Width.Point - 1200) < 1, "'same size as image' page size");
        var mixed = PdfTools.CombineAsync(new[] { scan, p1, Touch(pd, "broken.pdf", "garbage") }, Path.Combine(pd, "mixed.pdf"), PdfPageSize.Letter).Result;
        Check(mixed.Pages == 3 && mixed.Skipped == 1 && mixed.FirstError != null, "mixed images + PDFs in order; damaged PDF skipped with a message");
        Throws(() => PdfTools.CombineAsync(new[] { Touch(pd, "only-bad.pdf", "nope") }, Path.Combine(pd, "none.pdf"), PdfPageSize.A4).Wait(), "nothing usable → clear error, no empty PDF");

        // ========================================================================
        Section("Storage Cleaner + insights");
        var cats = StorageScanner.ScanAsync(CancellationToken.None).Result;
        Check(cats.Select(c => c.Id).SequenceEqual(new[] { "big", "installers", "olddownloads", "temp", "wintemp", "winupdate", "crash", "delivery", "thumbs", "bin" }),
              "scan returns all 10 categories incl. Windows clean-ups (read-only on this PC)");
        Check(cats.Where(c => SystemCleanup.IsSystemCategory(c.Id)).All(c => c.Permanent) && !cats.First(c => c.Id == "thumbs").SelectedByDefault,
              "Windows clean-ups marked 'deleted for good'; thumbnail cache unticked by default");
        Check(cats.First(c => c.Id == "winupdate").Items.All(i => i.Admin) && cats.First(c => c.Id == "thumbs").Items.All(i => !i.Admin),
              "admin-only items flagged (one permission prompt), user items not");
        Check(!cats.Any(c => c.Items.Any(i => i.Path.Contains("Prefetch", StringComparison.OrdinalIgnoreCase))), "Prefetch is never offered (it would slow app start-up)");
        Check(SystemCleanup.Resolve("winupdate:0") != null && SystemCleanup.Resolve("winupdate:9") == null && SystemCleanup.Resolve(@"C:\Windows\System32:0") == null
              && SystemCleanup.Resolve("evil") == null, "elevated helper accepts only fixed category references, never paths");
        var outside = Path.Combine(root, "evil.req"); File.WriteAllText(outside, "winupdate:0");
        Check(SystemCleanup.RunElevated(outside, Path.Combine(root, "evil.res")) == 2 && !File.Exists(Path.Combine(root, "evil.res")),
              "elevated helper refuses request files outside Sortwise's data folder");
        var reqIn = Path.Combine(AppPaths.Local, "t.req"); File.WriteAllLines(reqIn, new[] { "not-a-category", "../../x:0" });
        Check(SystemCleanup.RunElevated(reqIn, Path.Combine(AppPaths.Local, "t.res")) == 0 && File.ReadAllText(Path.Combine(AppPaths.Local, "t.res")) == "0",
              "elevated helper ignores anything not on the list (deletes nothing)");
        var sysSandbox = Dir("syscleanup"); var oldTmp = Touch(sysSandbox, "old.tmp", new string('x', 1000)); Age(oldTmp, 5);
        Touch(sysSandbox, "new.tmp", "y"); var sub = Path.Combine(sysSandbox, "olddir"); Directory.CreateDirectory(sub); Touch(sub, "a.log", new string('z', 500));
        Directory.SetLastWriteTime(sub, DateTime.Now.AddDays(-5));
        var tgt = new SystemCleanup.Target(sysSandbox, Recursive: true, MinAgeDays: 2);
        var (mb, mc, mk) = SystemCleanup.Measure(tgt);
        Check(mk && mc == 2 && mb == 1500, "measure: counts only items older than the age limit");
        Check(SystemCleanup.Delete(tgt) == 1500 && !File.Exists(oldTmp) && !Directory.Exists(sub) && File.Exists(Path.Combine(sysSandbox, "new.tmp")),
              "delete: removes old items and folders, keeps recent ones");
        var thumbsLike = Dir("thumbs"); Touch(thumbsLike, "thumbcache_96.db", "1234"); Touch(thumbsLike, "keep.txt");
        Check(SystemCleanup.Delete(new SystemCleanup.Target(thumbsLike, false, "thumbcache_*.db")) == 4 && File.Exists(Path.Combine(thumbsLike, "keep.txt")),
              "pattern targets delete only matching files");
        {
            // A folder being cleaned holds a junction to somewhere else: the link goes, what it points to stays.
            var outsideDir = Dir("precious"); var precious = Touch(outsideDir, "keep-me.txt", "important");
            var jtSandbox = Dir("junctiontrap"); var trapDir = Path.Combine(jtSandbox, "olddir"); Directory.CreateDirectory(trapDir);
            var link = Path.Combine(trapDir, "link");
            Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{outsideDir}\"") { CreateNoWindow = true, UseShellExecute = false })!.WaitForExit();
            var ro = Touch(trapDir, "readonly.log", new string('r', 300)); File.SetAttributes(ro, FileAttributes.ReadOnly);
            Directory.SetLastWriteTime(trapDir, DateTime.Now.AddDays(-5));
            bool linkMade = Directory.Exists(link) && (File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0;
            long freedJ = SystemCleanup.Delete(new SystemCleanup.Target(jtSandbox, Recursive: true, MinAgeDays: 2));
            Check(linkMade && File.Exists(precious) && !Directory.Exists(link), "cleanup removes a planted link but never deletes what it points to");
            Check(freedJ == 300 && !File.Exists(ro) && !Directory.Exists(trapDir), "cleanup removes read-only files and the emptied folder");
        }
        {
            Check(!Packaging.IsStore, "test run is not a Store package");
            Packaging.Override = true; // Store rules: nothing may need administrator rights
            var storeCats = SystemCleanup.Scan();
            Check(storeCats.SelectMany(c => c.Items).All(i => !i.Admin) && storeCats.All(c => c.Id is not ("wintemp" or "winupdate" or "delivery"))
                  && storeCats.Any(c => c.Id == "thumbs") && SystemCleanup.Resolve("winupdate:0") == null && SystemCleanup.Resolve("thumbs:0") != null,
                  "Store build offers no clean-up that needs administrator rights");
            Packaging.Override = null;
            Check(SystemCleanup.Resolve("winupdate:0") != null, "website build keeps the Windows-level clean-ups");
        }
        Check(!cats.First(c => c.Id == "big").SelectedByDefault && cats.First(c => c.Id == "temp").Permanent && cats.First(c => c.Id == "bin").Permanent, "risky categories unticked / marked permanent");
        var cl = Dir("cleaner");
        var rec = new[] { Touch(cl, "old-setup.exe"), Touch(cl, "old2.exe") };
        var freed = StorageScanner.CleanAsync(new CleanCategory { Id = "installers" }, rec.Select(p => new CleanItem(p, 1, DateTime.Now)).ToList()).Result;
        Check(freed == 2 && rec.All(p => !File.Exists(p)), "clean (recycle) category removes chosen files");
        var tmpDir = Path.Combine(cl, "tmpfolder"); Directory.CreateDirectory(tmpDir); Touch(tmpDir, "a.tmp");
        var locked = Touch(cl, "locked.tmp");
        using (File.Open(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var pf = StorageScanner.CleanAsync(new CleanCategory { Id = "temp", Permanent = true },
                new[] { new CleanItem(tmpDir, 5, DateTime.Now, true), new CleanItem(locked, 7, DateTime.Now) }).Result;
            Check(pf == 5 && !Directory.Exists(tmpDir) && File.Exists(locked), "permanent clean deletes folders, skips files in use");
        }
        var daily = Insights.DailyActivity(new[] { new ActivityEntry { Time = DateTime.Now }, new ActivityEntry { Time = DateTime.Now.AddDays(-1) }, new ActivityEntry { Time = DateTime.Now, Undone = true } });
        Check(daily[^1] == 1 && daily[^2] == 1 && daily.Sum() == 2, "14-day activity counts (undone ignored)");
        var tidy = Insights.TidinessAsync(new AppSettings()).Result;
        Check(tidy.Score is >= 0 and <= 100 && tidy.Tips.Any(t => t.Action == "wholepc"), $"tidiness score {tidy.Score}/100 with fixes");
        var disk = Insights.DiskAsync(force: true).Result;
        Check(disk.Total > 0 && disk.Free > 0 && disk.Free < disk.Total && disk.Folders.Count > 0, $"disk report {disk.Drive} {disk.Free / 1073741824} GB free");

        Section("Weekly clean-up + low-disk warning");
        var gb = 1073741824L; var now = DateTime.UtcNow;
        Check(Maintenance.ShouldWarnLowDisk(5 * gb, 500 * gb, default, now), "warns below 10 GB free");
        Check(Maintenance.ShouldWarnLowDisk(40 * gb, 500 * gb, default, now), "warns below 10% free");
        Check(!Maintenance.ShouldWarnLowDisk(200 * gb, 500 * gb, default, now), "no warning with plenty of space");
        Check(!Maintenance.ShouldWarnLowDisk(5 * gb, 500 * gb, now.AddHours(-3), now), "warns at most once a day");
        Check(Maintenance.AutoCleanDue(true, now.AddDays(-8), now) && !Maintenance.AutoCleanDue(true, now.AddDays(-2), now) && !Maintenance.AutoCleanDue(false, default, now),
              "weekly clean-up runs once a week, only when switched on");
        Check(Maintenance.AutoCleanCategories.SequenceEqual(new[] { "temp", "installers" }), "automatic clean-up only touches old temp files and installers");
        // ========================================================================
        Section("Single instance messaging");
        string[]? got = null;
        Ipc.Listen(".test", m => got = m);
        Thread.Sleep(300);
        Check(Ipc.TrySend(".test", new[] { "--rename", @"C:\a b\c.jpg" }) && SpinWait.SpinUntil(() => got != null, 3000) && got!.SequenceEqual(new[] { "--rename", @"C:\a b\c.jpg" }), "second launch hands its arguments to the running copy");
        Check(Ipc.TrySend(".nobody-listening", new[] { "x" }) == false, "no running copy → hand-off reports failure");

        // ========================================================================
        Section("Files helpers");
        var fh = Dir("helpers"); Touch(fh, "n.txt");
        Check(Path.GetFileName(NativeFile.FreePath(fh, "n.txt")) == "n-2.txt" && Path.GetFileName(NativeFile.FreePath(fh, "m.txt")) == "m.txt", "free name picks -2 only when needed");
        var lk = Touch(fh, "busy.txt"); Age(lk, 1);
        using (File.Open(lk, FileMode.Open, FileAccess.Read, FileShare.None)) Check(!NativeFile.IsReady(new FileInfo(lk), 1), "locked (still downloading) file isn't ready");
        Check(NativeFile.IsReady(new FileInfo(lk), 1), "released file is ready");
        var fresh3 = Touch(fh, "just-written.txt");
        Check(!NativeFile.IsReady(new FileInfo(fresh3), 3), "file written seconds ago waits for the settle time");

        // ========================================================================
        Section("Licensing (local licence server)");
        Check(LicenseConfig.Server.StartsWith("https://") && LicenseConfig.Server.EndsWith(".workers.dev"), "app ships pointed at the cloud licence server (https)");
        Environment.SetEnvironmentVariable("SORTWISE_LICENSE_SERVER", "http://127.0.0.1:8787"); // tests never touch the real server
        bool serverUp;
        try { using var hc = new System.Net.Http.HttpClient(); serverUp = hc.GetStringAsync(LicenseConfig.Server + "/health").Result.Contains("ok"); } catch { serverUp = false; }
        // CI never gets the private signing key, so these checks run locally only (run the dev server, then the tests).
        if (Environment.GetEnvironmentVariable("SORTWISE_SKIP_LICENSING") == "1") Console.WriteLine("SKIP  licence activation checks (no signing key in CI; they run locally)");
        else if (!serverUp) { Check(false, "licence server not running — start node license-server/src/dev-server.mjs"); }
        else
        {
            var ls = new SettingsStore(); ls.Load();
            var lm = new LicenseManager(ls); lm.Load();
            Check(lm.State.Status is LicenseStatus.Trial or LicenseStatus.TrialExpired, $"fresh install starts on the trial ({lm.State.TrialDaysLeft} days left)");
            Check(lm.ActivateAsync("hello").Result!.Contains("doesn't look like"), "malformed key rejected before contacting the server");
            Check(lm.ActivateAsync("SW-00000-00000-00000-00000").Result!.Contains("does not exist"), "unknown key rejected by the server");
            var pro = Mint("pro");
            Check(lm.ActivateAsync(pro).Result == null && lm.State.Status == LicenseStatus.Licensed && lm.State.IsPro, "Pro key activates; all tools unlocked");
            Check(lm.State.MaskedKey.StartsWith(pro[..8]) && !lm.State.MaskedKey.Contains(pro[^10..^6]), "key is shown masked");
            var lm2 = new LicenseManager(ls); lm2.Load();
            Check(lm2.State.Status == LicenseStatus.Licensed, "activation survives restart (works offline)");
            lm2.RevalidateIfDueAsync(force: true).Wait();
            Check(lm2.State.Status == LicenseStatus.Licensed, "online re-check refreshes the licence");
            var licFile = AppPaths.License; var orig = File.ReadAllText(licFile);
            File.WriteAllText(licFile, orig.Replace(pro, Mint("pro")));
            var lm3 = new LicenseManager(ls); lm3.Load();
            Check(lm3.State.Status != LicenseStatus.Licensed, "licence file edited by hand → rejected");
            File.WriteAllText(licFile, orig);
            var tok = System.Text.Json.JsonDocument.Parse(orig).RootElement.GetProperty("Token").GetString()!;
            File.WriteAllText(licFile, orig.Replace(tok, tok[..^4] + "AAAA"));
            var lm4 = new LicenseManager(ls); lm4.Load();
            Check(lm4.State.Status != LicenseStatus.Licensed, "tampered signature → rejected");
            File.WriteAllText(licFile, orig);
            var lm5 = new LicenseManager(ls); lm5.Load();
            Check(lm5.DeactivateAsync().Result == null && lm5.State.Status != LicenseStatus.Licensed, "deactivate frees this PC");
            var basic = Mint("basic");
            Check(lm5.ActivateAsync(basic).Result == null && lm5.State.Status == LicenseStatus.Licensed && !lm5.State.IsPro, "Basic key: sorting unlocked, Pro tools locked");
            lm5.DeactivateAsync().Wait();
            var single = Mint("pro", 1);
            using (var hc = new System.Net.Http.HttpClient())
                hc.PostAsync(LicenseConfig.Server + "/v1/activate", new System.Net.Http.StringContent(
                    $"{{\"key\":\"{single}\",\"machineId\":\"{new string('c', 64)}\",\"machineName\":\"FRIEND-PC\"}}", Encoding.UTF8, "application/json")).Wait();
            var msg = lm5.ActivateAsync(single).Result;
            Check(msg != null && msg.Contains("FRIEND-PC"), "key already used on another PC → refused (sharing blocked)");
        }
    }
    catch (Exception ex) { fail++; Console.WriteLine($"CRASH in {section}: {ex}"); }
});
thread.SetApartmentState(ApartmentState.STA);
thread.Start();
thread.Join();

try { Directory.Delete(root, true); } catch { }
Console.WriteLine($"\n{pass} passed, {fail} failed");
return fail == 0 ? 0 : 1;

static class Ext
{
    public static T Also<T>(this T o, Action<T> a) { a(o); return o; }
}
