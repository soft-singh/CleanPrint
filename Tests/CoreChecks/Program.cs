using CleanPrint.Core.Models;
using CleanPrint.Core.Theming;
using CleanPrint.Core.Export;
using CleanPrint.Core.Paths;

int fails = 0, passes = 0;
void C(bool ok, string what) { if (ok) { passes++; Console.WriteLine("PASS  " + what); } else { fails++; Console.WriteLine("FAIL  " + what); } }
double Near(double a, double b) => Math.Abs(a - b);
GeoPoint G(double x, double y) => new(x, y);

// ======================= themes: colour maths and every palette =======================
{
    C(Rgb.Parse("#1E90FF", Rgb.Black) == new Rgb(0x1E, 0x90, 0xFF) && Rgb.Parse("1e90ff", Rgb.Black) == new Rgb(0x1E, 0x90, 0xFF) && Rgb.Parse("#FFF", Rgb.Black) == Rgb.White && Rgb.Parse("#FF112233", Rgb.Black) == new Rgb(0x11, 0x22, 0x33), "colours parse: #RRGGBB, without #, #RGB, and #AARRGGBB (alpha ignored)");
    C(Rgb.Parse("nonsense", Rgb.White) == Rgb.White && Rgb.Parse("", Rgb.White) == Rgb.White && Rgb.Parse(null, Rgb.White) == Rgb.White, "unparseable text gives the fallback");
    C(ColourMath.Mix(Rgb.Black, Rgb.White, 0) == Rgb.Black && ColourMath.Mix(Rgb.Black, Rgb.White, 1) == Rgb.White && ColourMath.Mix(Rgb.Black, Rgb.White, 0.5) == new Rgb(128, 128, 128), "Mix: 0 is the first colour, 1 the second, half is the middle");
    C(Near(ColourMath.Contrast(Rgb.Black, Rgb.White), 21) < 1e-6 && Near(ColourMath.Contrast(Rgb.White, Rgb.White), 1) < 1e-9, "contrast: black on white is 21:1, a colour on itself 1:1");
    C(ThemeCatalog.Resolve("", false) == "Classic" && ThemeCatalog.Resolve(null, true) == "Dark" && ThemeCatalog.Resolve("violet", true) == "Violet" && ThemeCatalog.Resolve("NoSuchTheme", false) == "Classic", "an old settings file's Dark mode switch becomes Dark or Classic; a saved name wins (any case); an unknown name falls back to Classic");
    C(ThemeCatalog.All.Select(t => t.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == ThemeCatalog.All.Count && ThemeCatalog.All[0].Name == "Classic", $"{ThemeCatalog.All.Count} themes, every name different, Classic first");

    foreach (var info in ThemeCatalog.All)
    {
        var t = info.Create(); string n = info.Name;
        Rgb R(string h) => Rgb.Parse(h, Rgb.Black);
        bool allValid = new[] { t.Accent, t.Window, t.Chrome, t.Page, t.Border, t.Header, t.Selection, t.Tab, t.Canvas, t.Input, t.Text }.All(h => Rgb.Parse(h, new Rgb(1, 2, 3)) != new Rgb(1, 2, 3));
        C(allValid, $"{n}: every colour is a valid hex value");
        Rgb text = R(t.Text), window = R(t.Window), page = R(t.Page), input = R(t.Input), chrome = R(t.Chrome), sel = R(t.Selection), header = R(t.Header), accent = R(t.Accent), border = R(t.Border), canvas = R(t.Canvas);
        double worstText = new[] { ColourMath.Contrast(text, window), ColourMath.Contrast(text, page), ColourMath.Contrast(text, input), ColourMath.Contrast(text, chrome), ColourMath.Contrast(text, header), ColourMath.Contrast(text, sel) }.Min();
        C(worstText >= 4.5, $"{n}: text reads on the window, panel, input, toolbar, header AND selection (worst {worstText:0.0}:1, bar 4.5)");
        var second = ColourMath.Mix(text, window, 0.41);
        double sec = Math.Min(ColourMath.Contrast(second, window), ColourMath.Contrast(second, page));
        C(sec >= 3.0, $"{n}: secondary (dimmer) text still reads ({sec:0.0}:1, bar 3)");
        var label = ColourMath.LabelOn(accent); double onAccent = ColourMath.Contrast(label, accent);
        C(onAccent >= 3.0 && label == Rgb.White, $"{n}: the label on an accent-filled button is WHITE and reads ({onAccent:0.0}:1, bar 3)");
        double ring = ColourMath.Contrast(accent, page);
        C(ring >= 2.0, $"{n}: the accent stands out against panels, so a focus ring is visible ({ring:0.0}:1, bar 2)");
        double edge = Math.Max(ColourMath.Contrast(border, page), ColourMath.Contrast(border, window));
        C(edge >= 1.3, $"{n}: borders are visible against the surfaces ({edge:0.00}:1)");
        double winLum = ColourMath.Luminance(window);
        C(t.IsDark ? winLum < 0.15 : winLum > 0.5, $"{n}: a {(t.IsDark ? "dark" : "light")} theme has a {(t.IsDark ? "dark" : "light")} window");
        if (t.IsDark)
        {
            C(ColourMath.Luminance(input) <= ColourMath.Luminance(page), $"{n}: inputs are inset (no lighter than the panel), like Photoshop");
            C(ColourMath.Luminance(canvas) < 0.20 && ColourMath.Contrast(Rgb.White, canvas) >= 4.0, $"{n}: the preview background is dark but not black, and a white page stands out from it ({ColourMath.Contrast(Rgb.White, canvas):0.0}:1)");
        }
        // The highlight (selected row / drop-down / menu item) must be clearly visible against the surface it sits on, not a faint tint — and the text on it must still read.
        double selVisible = Math.Max(ColourMath.Contrast(sel, page), ColourMath.Contrast(sel, window));
        C(selVisible >= (t.IsDark ? 1.5 : 1.7), $"{n}: the highlight stands out from the panel ({selVisible:0.00}:1)");
    }
}

// ======================= icon colour: a variation of the theme, with a lightness slider =======================
{
    C(ColourMath.LabelOn(new Rgb(0xFF, 0xF1, 0x76)) == Rgb.Black && ColourMath.LabelOn(new Rgb(0x2D, 0x8C, 0xEB)) == Rgb.White && ColourMath.LabelOn(new Rgb(0xD9, 0x77, 0x06)) == Rgb.White, "a very pale accent gets a black label; blue and amber get white");
    var dark = ThemeCatalog.Find("Dark").Create();
    C(ThemeCatalog.IconColour(dark, 0) == new Rgb(0xC8, 0xC8, 0xC8), $"the Dark theme's default icon colour is light grey #C8C8C8 (got {ThemeCatalog.IconColour(dark, 0).ToHex()})");
    var classic = ThemeCatalog.Find("Classic").Create();
    C(ThemeCatalog.IconColour(classic, 0) == new Rgb(0x59, 0x59, 0x59), "Classic keeps its medium-dark grey");
    var vi = ThemeCatalog.IconColour(ThemeCatalog.Find("Violet").Create(), 0);
    C(vi.B > vi.G && vi != ThemeCatalog.IconColour(classic, 0), $"a coloured theme tints its icons with its accent ({vi.ToHex()})");
    foreach (var info in ThemeCatalog.All)
    {
        var t = info.Create(); var chrome = Rgb.Parse(t.Chrome, Rgb.Black);
        bool readable = true; double worst = 99;
        foreach (int v in new[] { -100, -75, -50, -25, 0, 25, 50, 75, 100 })
        {
            double contrast = ColourMath.Contrast(ThemeCatalog.IconColour(t, v), chrome); worst = Math.Min(worst, contrast);
            if (contrast < 3.0) readable = false;
        }
        C(readable, $"{info.Name}: icons stay readable against the toolbar at every slider position (worst {worst:0.0}:1)");
        var mid = new[] { -20, 0, 20 }.Select(v => ColourMath.Luminance(ThemeCatalog.IconColour(t, v))).ToArray();
        C(mid[0] <= mid[1] + 1e-9 && mid[1] <= mid[2] + 1e-9, $"{info.Name}: sliding towards lighter never makes icons darker");
    }
    C(ThemeCatalog.IconColour(dark, 1000) == ThemeCatalog.IconColour(dark, 100) && ThemeCatalog.IconColour(dark, -1000) == ThemeCatalog.IconColour(dark, -100), "slider values outside -100..100 are clamped");
}

// ======================= perspective (skew) correction and straighten =======================
{
    var rect = new Quad(G(100, 50), G(500, 50), G(500, 350), G(100, 350));
    C(PerspectiveMath.OutputSize(rect) == (400, 300), "a 400 x 300 rectangle gives a 400 x 300 page");
    var rnd = new Random(8); bool corners = true; double worstCorner = 0;
    for (int t = 0; t < 3000; t++)
    {
        var q = new Quad(G(30 + rnd.NextDouble() * 80, 20 + rnd.NextDouble() * 60), G(400 + rnd.NextDouble() * 90, 10 + rnd.NextDouble() * 70), G(380 + rnd.NextDouble() * 110, 300 + rnd.NextDouble() * 80), G(10 + rnd.NextDouble() * 90, 310 + rnd.NextDouble() * 70));
        if (!PerspectiveMath.IsConvex(q)) continue;
        var (w, h) = PerspectiveMath.OutputSize(q); var H = PerspectiveMath.Homography(q, w, h);
        var want = new[] { G(0, 0), G(w, 0), G(w, h), G(0, h) }; var src = q.Points;
        for (int i = 0; i < 4; i++) { var got = PerspectiveMath.Apply(H, src[i]); double d = Math.Sqrt((got.X - want[i].X) * (got.X - want[i].X) + (got.Y - want[i].Y) * (got.Y - want[i].Y)); worstCorner = Math.Max(worstCorner, d); if (d > 1e-6) corners = false; }
    }
    C(corners, $"over 3000 random shapes each corner goes exactly to its corner of the corrected page (worst {worstCorner:E1} px)");

    // THE QUAD MAY REACH PAST THE IMAGE: corners with negative or too-large coordinates are just as valid
    var beyond = new Quad(G(-120, -80), G(1150, -60), G(1210, 900), G(-90, 940));   // an 1000 x 800 image; every corner outside it
    var (bw, bh) = PerspectiveMath.OutputSize(beyond); var bH = PerspectiveMath.Homography(beyond, bw, bh);
    var back = new[] { beyond.TopLeft, beyond.TopRight, beyond.BottomRight, beyond.BottomLeft }.Select(p => PerspectiveMath.Apply(bH, p)).ToArray();
    C(PerspectiveMath.IsConvex(beyond) && Near(back[0].X, 0) < 1e-6 && Near(back[2].X, bw) < 1e-6 && Near(back[2].Y, bh) < 1e-6, "a quad whose corners lie OUTSIDE the image (negative / past the edge) is a valid correction, and its corners still map to the page's corners");
    var partly = new Quad(G(-50, 40), G(900, 20), G(950, 780), G(30, 830));
    var inv = PerspectiveMath.Invert(PerspectiveMath.Homography(partly, PerspectiveMath.OutputSize(partly).Width, PerspectiveMath.OutputSize(partly).Height));
    var corner = PerspectiveMath.Apply(inv, G(0, 0));
    C(Near(corner.X, -50) < 1e-6 && Near(corner.Y, 40) < 1e-6, "the page's top-left maps back to a point outside the image: the white margin comes from beyond it");
    C(PerspectiveMath.IsConvex(rect) && !PerspectiveMath.IsConvex(new Quad(G(0, 0), G(100, 100), G(100, 0), G(0, 100))) && !PerspectiveMath.IsConvex(new Quad(G(0, 0), G(50, 0), G(100, 0), G(0, 100))), "a rectangle is fine; a bow-tie and a flat shape are refused");

    C(Near(PerspectiveMath.StraightenAngle(G(0, 0), G(100, 10)), -5.7106) < 1e-3 && Near(PerspectiveMath.StraightenAngle(G(100, 10), G(0, 0)), PerspectiveMath.StraightenAngle(G(0, 0), G(100, 10))) < 1e-9, "straighten: a line sloping down 10 in 100 is turned back by 5.71 degrees, whichever way it was drawn");
    var rr = new Random(3); bool ok = true;
    for (int t = 0; t < 5000; t++)
    {
        var pa = G(rr.NextDouble() * 500, rr.NextDouble() * 500); var pb = G(rr.NextDouble() * 500, rr.NextDouble() * 500); if (Math.Abs(pa.X - pb.X) + Math.Abs(pa.Y - pb.Y) < 1) continue;
        double turn = PerspectiveMath.StraightenAngle(pa, pb); double dir = Math.Atan2(pb.Y - pa.Y, pb.X - pa.X) * 180 / Math.PI + turn; double mod = ((dir % 90) + 90) % 90;
        if (Math.Min(mod, 90 - mod) > 1e-7 || Math.Abs(turn) > 45.0000001) ok = false;
    }
    C(ok, "straighten: over 5000 random lines the line ends exactly level or upright, never turned more than 45 degrees");
}

// ======================= text frame model =======================
{
    C(FrameLineStyles.DashArray(FrameLineStyle.Solid).Length == 0 && FrameLineStyles.DashArray(FrameLineStyle.Dash).SequenceEqual(new[] { 4.0, 3.0 }), "frame line styles: solid has no pattern, dashed is 4/3");
    var old = System.Text.Json.JsonSerializer.Deserialize<PolygonAnnotation>("{\"Kind\":1,\"Text\":\"hi\"}")!;
    C(!old.FrameVisible && old.FrameFillColorHex is null && old.FrameOpacity == 100, "a file from before frames has no frame");
}


// ======================= silent export: names, formats, settings =======================
{
    var now = new DateTime(2026, 10, 29, 14, 5, 33);
    C(SilentExportNaming.Build("", now, "job1", 1, 1) == "CleanPrint-2026-10-29-14-05-33" && SilentExportNaming.Build("   ", now, "job1", 1, 1) == "CleanPrint-2026-10-29-14-05-33", "an empty name pattern means the default: CleanPrint-{date}-{time}");
    C(SilentExportNaming.Build("Scan {date}", now, "job1", 1, 1) == "Scan 2026-10-29", "a one-page job uses the pattern as typed ({date} filled in)");
    C(SilentExportNaming.Build("{DATE}_{Time}", now, "j", 1, 1) == "2026-10-29_14-05-33", "tokens are case-insensitive");
    C(SilentExportNaming.Build("{datetime}-{job}", now, "155307-2026", 1, 1) == "2026-10-29_14-05-33-155307-2026", "{datetime} and {job}");
    C(SilentExportNaming.Build("Report", now, "j", 2, 12) == "Report-02" && SilentExportNaming.Build("Report", now, "j", 11, 12) == "Report-11", "several pages and no {page} in the pattern: -NN is added, padded to the width of the page count");
    C(SilentExportNaming.Build("Report", now, "j", 3, 5) == "Report-3", "…and a single digit when there are fewer than ten pages");
    C(SilentExportNaming.Build("P{page}of{pages}", now, "j", 4, 9) == "P4of9", "{page} and {pages} where the user put them (no extra suffix then)");
    var names = Enumerable.Range(1, 12).Select(p => SilentExportNaming.Build("Doc", now, "j", p, 12)).ToList();
    C(names.Distinct().Count() == 12, "the twelve pages of a job get twelve different names");
    C(SilentExportNaming.Build("a/b\\c:d*e?f\"g<h>i|j", now, "j", 1, 1) == "a_b_c_d_e_f_g_h_i_j", "characters a file name can't hold become underscores");
    C(SilentExportNaming.Build("CON", now, "j", 1, 1) == "CON_" && SilentExportNaming.Build("nul", now, "j", 1, 1) == "nul_" && SilentExportNaming.Build("COM3", now, "j", 1, 1) == "COM3_", "names Windows reserves are made safe");
    C(SilentExportNaming.Build("...", now, "j", 1, 1) == "CleanPrint" && SilentExportNaming.Build("  name. . ", now, "j", 1, 1) == "name", "trailing dots/spaces are dropped; nothing left means CleanPrint");
    C(SilentExportNaming.Build(new string('x', 400), now, "j", 1, 1).Length <= 150, "an absurdly long name is cut short");
    C(SilentExportNaming.Build("{unknown}", now, "j", 1, 1) == "{unknown}", "an unknown token is left as it was typed");

    string tmp = Path.Combine(Path.GetTempPath(), "cleanprint-check-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(tmp);
    try
    {
        string p1 = SilentExportNaming.UniquePath(tmp, "scan", ".png"); File.WriteAllText(p1, "x");
        string p2 = SilentExportNaming.UniquePath(tmp, "scan", ".png"); File.WriteAllText(p2, "x");
        string p3 = SilentExportNaming.UniquePath(tmp, "scan", ".png");
        C(Path.GetFileName(p1) == "scan.png" && Path.GetFileName(p2) == "scan (2).png" && Path.GetFileName(p3) == "scan (3).png", "an export never overwrites an earlier one: scan.png, scan (2).png, scan (3).png");
    }
    finally { Directory.Delete(tmp, true); }

    C(ImageFormats.Find(ImageFormats.Silent, "TIF").Extension == ".tif" && ImageFormats.Find(ImageFormats.Silent, "tiff").Id == "tif" && ImageFormats.Find(ImageFormats.Silent, ".jpeg").Id == "jpg" && ImageFormats.Find(ImageFormats.Silent, "weird").Id == "png" && ImageFormats.Find(ImageFormats.Silent, null).Id == "png", "format lookup: any case, jpeg/tiff spellings, a leading dot; unknown or missing = the first (PNG)");
    C(ImageFormats.Manual.Select(f => f.Id).SequenceEqual(new[] { "png", "jpg" }) && ImageFormats.Silent.Select(f => f.Id).SequenceEqual(new[] { "png", "jpg", "bmp", "tif" }), "Export offers PNG and JPEG; silent export also BMP and TIFF");

    var settings = new SilentExportSettings { Enabled = true, Folder = "D:\\Scans", Format = "tif", NamePattern = "S-{date}", KeepJob = false };
    var back = System.Text.Json.JsonSerializer.Deserialize<SilentExportSettings>(System.Text.Json.JsonSerializer.Serialize(settings))!;
    C(back.Enabled && back.Folder == "D:\\Scans" && back.Format == "tif" && back.NamePattern == "S-{date}" && !back.KeepJob, "every silent export setting survives save and load");
    var fresh = new SilentExportSettings();
    C(!fresh.Enabled && fresh.KeepJob && fresh.Format == "png" && fresh.NamePattern == SilentExportNaming.DefaultPattern, "silent export is OFF by default, keeps the job, PNG, default name");
    C(new SilentExportSettings { Folder = "" }.EffectiveFolder.EndsWith("CleanPrint") && new SilentExportSettings { Folder = " C:\\Out " }.EffectiveFolder == "C:\\Out", "an empty folder means Pictures\\CleanPrint; a typed one is trimmed");
    Environment.SetEnvironmentVariable("CP_CHECK_DIR", "Z:\\Expanded");
    C(new SilentExportSettings { Folder = "%CP_CHECK_DIR%\\x" }.EffectiveFolder == "Z:\\Expanded\\x", "environment variables in the folder are expanded");
    C(new ExportQualitySettings().DefaultExportFormat == "png", "the default export format is PNG");
}

// ======================= private mode: where jobs live =======================
{
    C(CleanPrintPaths.IsPrivateJobId("private-155307") && CleanPrintPaths.IsPrivateJobId("PRIVATE-x") && !CleanPrintPaths.IsPrivateJobId("155307-2026") && !CleanPrintPaths.IsPrivateJobId(null) && !CleanPrintPaths.IsPrivateJobId("my-private-job"), "a job id is private only if it STARTS with private-");
    C(CleanPrintPaths.JobFolder("private-abc") == Path.Combine(CleanPrintPaths.PrivateJobsRoot, "private-abc") && CleanPrintPaths.JobFolder("abc") == Path.Combine(CleanPrintPaths.JobsRoot, "abc"), "a private job's folder is in the private area, any other job's in the job cache");
    C(!CleanPrintPaths.PrivateJobsRoot.StartsWith(CleanPrintPaths.JobsRoot, StringComparison.OrdinalIgnoreCase) && !CleanPrintPaths.JobsRoot.StartsWith(CleanPrintPaths.PrivateJobsRoot, StringComparison.OrdinalIgnoreCase), "the private area is nowhere inside the job cache (and the cache is not inside it)");
    C(CleanPrintPaths.PrivateModeFlagPath.StartsWith(CleanPrintPaths.LocalAppDataRoot), "the private-mode marker file sits in the CleanPrint data folder (where the Watcher can see it)");
    string a = CleanPrintPaths.NewJobFolder("Blank-A4-20261029-1", isPrivate: true);
    string b = CleanPrintPaths.NewJobFolder("Blank-A4-20261029-1", isPrivate: true);
    try
    {
        C(Directory.Exists(a) && Directory.Exists(b) && a != b && Path.GetFileName(a).StartsWith("private-") && Path.GetDirectoryName(a) == CleanPrintPaths.PrivateJobsRoot, "new private jobs get their own folders in the private area, with the private prefix, even in the same second");
        C(Path.GetFileName(b) == Path.GetFileName(a) + "-2", "the second one in the same second is numbered");
        C(CleanPrintPaths.JobFolder(Path.GetFileName(a)) == a, "JobFolder finds a job NewJobFolder made");
    }
    finally { try { Directory.Delete(CleanPrintPaths.PrivateJobsRoot, true); } catch { } }
}


// ======================= the dark theme is medium-dark, not near-black =======================
{
    Rgb R(string h) => Rgb.Parse(h, Rgb.Black);
    var dark = ThemeCatalog.Find("Dark").Create(); var darker = ThemeCatalog.Find("Darker").Create();
    C(ColourMath.Luminance(R(dark.Window)) > ColourMath.Luminance(R("#323232")) && ColourMath.Luminance(R(dark.Canvas)) > ColourMath.Luminance(R("#1E1E1E")) * 2, "Dark is lighter than the first version: its window and (much more) its preview background");
    C(ColourMath.Luminance(R(dark.Canvas)) > ColourMath.Luminance(R(darker.Canvas)) && ColourMath.Luminance(R(dark.Window)) > ColourMath.Luminance(R(darker.Window)), "Dark stays lighter than Darker, which is the near-black one");
    foreach (var name in new[] { "Modern", "Emerald", "Teal", "Violet", "Rose", "Amber", "Slate", "Classic" })
    {
        var t = ThemeCatalog.Find(name).Create(); var sel = R(t.Selection);
        C(ColourMath.Contrast(sel, Rgb.White) >= 1.7, $"{name}: the highlight is clearly darker than white (was a faint tint) - {ColourMath.Contrast(sel, Rgb.White):0.0}:1 against white");
    }
    C(ThemeCatalog.Find("Modern").Create().Selection != "#A9CBEE", "Modern's highlight is no longer the pale #A9CBEE");
}

// ======================= deleting a page from ANY job: rename by name, keeping each file's digit count =======================
{
    var captured = new[] { "page_001.png", "page_002.png", "page_003.png", "page_004.png" };
    var plan = PageRenumbering.PlanDeleteRenamesByName(captured, 1);
    C(plan.SequenceEqual(new[] { ("page_003.png", "page_002.png"), ("page_004.png", "page_003.png") }), "captured job (3 digits): deleting page 2 moves 3->2 and 4->3, still 3 digits");
    var opened = new[] { "page_0001.jpg", "page_0002.png", "page_0003.jpg" };
    C(PageRenumbering.PlanDeleteRenamesByName(opened, 0).SequenceEqual(new[] { ("page_0002.png", "page_0001.png"), ("page_0003.jpg", "page_0002.jpg") }), "mixed extensions keep their own extension");
    C(PageRenumbering.PlanDeleteRenamesByName(captured, 3).Count == 0, "deleting the last page renames nothing");
    C(PageRenumbering.RenumberedName("scan.png", 7) == "page_0007.png" && PageRenumbering.RenumberedName("page_12345.png", 2) == "page_00002.png", "odd names become page_NNNN; long numbers keep their width");
    // Simulate: delete each page of a 12-page 3-digit job with the two-step rename; the result must be 11 names, sorted by name = in page order, contiguous, same digit count.
    bool allOk = true;
    for (int del = 0; del < 12; del++)
    {
        var names = Enumerable.Range(1, 12).Select(n => $"page_{n:D3}.png").ToList();
        var survivors = names.Where((_, i) => i != del).ToList();
        var files = new HashSet<string>(survivors);
        var steps = PageRenumbering.PlanDeleteRenamesByName(names, del);
        foreach (var (f, _) in steps) { files.Remove(f); files.Add("tmp_" + f); }
        foreach (var (f, t) in steps) { files.Remove("tmp_" + f); if (!files.Add(t)) allOk = false; }
        var sorted = files.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        if (!sorted.SequenceEqual(Enumerable.Range(1, 11).Select(n => $"page_{n:D3}.png"))) allOk = false;
    }
    C(allOk, "deleting any page of a 12-page captured job leaves page_001..page_011, no collisions, sorted in page order");
}

// ======================= deleting SEVERAL pages at once =======================
{
    var names = Enumerable.Range(1, 6).Select(n => $"page_{n:D3}.png").ToList();
    var plan = PageRenumbering.PlanDeleteRenamesByName(names, new[] { 3, 1, 1, 99 });
    C(plan.SequenceEqual(new[] { ("page_003.png", "page_002.png"), ("page_005.png", "page_003.png"), ("page_006.png", "page_004.png") }), "deleting pages 2 and 4 of 6 (any order, duplicates and out-of-range ignored): 3->2, 5->3, 6->4");
    var del = new[] { 2, 4 };
    C(PageRenumbering.AfterDeleteMany(1, del) == 1 && PageRenumbering.AfterDeleteMany(2, del) == null && PageRenumbering.AfterDeleteMany(3, del) == 2 && PageRenumbering.AfterDeleteMany(4, del) == null && PageRenumbering.AfterDeleteMany(6, del) == 4, "page numbers follow the files: 1 stays, 3->2, 6->4, deleted ones drop");
    C(PageRenumbering.IndexToShowAfterDeleteMany(new[] { 1, 3 }, 6) == 1 && PageRenumbering.IndexToShowAfterDeleteMany(new[] { 4, 5 }, 6) == 3, "after deleting, the page that took the first deleted one's place is shown (or the new last page)");
    // Every subset of an 8-page job (except all pages): two-step rename has no collisions, the result is contiguous, and each survivor ends up where AfterDeleteMany says.
    bool ok = true;
    for (int mask = 1; mask < (1 << 8) - 1; mask++)
    {
        var all = Enumerable.Range(1, 8).Select(n => $"page_{n:D3}.png").ToList();
        var dIdx = Enumerable.Range(0, 8).Where(i => (mask & (1 << i)) != 0).ToList();
        var files = new Dictionary<string, int>(); // name -> ORIGINAL page number
        for (int i = 0; i < 8; i++) if (!dIdx.Contains(i)) files[all[i]] = i + 1;
        var steps = PageRenumbering.PlanDeleteRenamesByName(all, dIdx);
        foreach (var (f, _) in steps) { int o = files[f]; files.Remove(f); files["tmp_" + f] = o; }
        foreach (var (f, t) in steps) { int o = files["tmp_" + f]; files.Remove("tmp_" + f); if (files.ContainsKey(t)) ok = false; files[t] = o; }
        var sorted = files.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).ToList();
        var dNums = dIdx.Select(i => i + 1).ToList();
        for (int k = 0; k < sorted.Count; k++)
            if (sorted[k].Key != $"page_{k + 1:D3}.png" || PageRenumbering.AfterDeleteMany(sorted[k].Value, dNums) != k + 1) ok = false;
    }
    C(ok, "every way of deleting pages from an 8-page job (254 cases): no collisions, page_001.. contiguous, each page lands where its annotations are moved to");
    C(PrintPageRange.Parse("1-999999999", 5).Count == 5 && PrintPageRange.Parse("-3-2", 5).Count == 0, "a huge typed range is clamped to the job at once");
}

// ======================= Page Manager: reorder, delete and add pages in one go =======================
{
    var names = new[] { "page_001.png", "page_002.png", "page_003.png", "page_004.png" };
    var plan = PageArrangement.Build(names, new[] { 2, PageArrangement.NewPage, 0, 3 });
    C(plan.DeletedIndices.SequenceEqual(new[] { 1 }) && plan.NewPages.SequenceEqual(new[] { (1, "page_002.png") }), "3, new, 1, 4: page 2 is deleted, the new page is page_002.png (3 digits like the job)");
    C(plan.NewNumberOf(3) == 1 && plan.NewNumberOf(1) == 3 && plan.NewNumberOf(4) == 4 && plan.NewNumberOf(2) == null, "old 3 -> 1, old 1 -> 3, old 4 stays 4, old 2 gone");
    C(plan.Renames.SequenceEqual(new[] { ("page_003.png", "page_001.png"), ("page_001.png", "page_003.png") }), "only the moved pages are renamed (a swap needs the two-step rename)");
    C(!PageArrangement.Build(names, new[] { 0, 1, 2, 3 }).ChangesAnything, "the same order changes nothing");
    C(PageArrangement.Validate(4, Array.Empty<int>()) != null && PageArrangement.Validate(4, new[] { 1, 1 }) != null && PageArrangement.Validate(4, new[] { 9 }) != null && PageArrangement.Validate(4, new[] { PageArrangement.NewPage }) == null,
      "refused: no pages, a page twice, a page not in the job; allowed: only new pages");
    C(PageArrangement.DigitWidth(new[] { "page_0001.jpg" }) == 4 && PageArrangement.DigitWidth(Array.Empty<string>()) == 4 && PageArrangement.DigitWidth(names) == 3, "digit width follows the job's first page");

    // 3000 random arrangements of random jobs (3 or 4 digits, mixed png/jpg): carry the plan out on a simulated folder exactly as the App does, then check the folder.
    var rnd = new Random(24); bool ok = true; string firstFailure = "";
    for (int trial = 0; trial < 3000 && ok; trial++)
    {
        int n = rnd.Next(1, 10); int width = rnd.Next(3, 5);
        var old = Enumerable.Range(1, n).Select(i => $"page_{i.ToString("D" + width)}.{(rnd.Next(3) == 0 ? "jpg" : "png")}").ToList();
        var slots = Enumerable.Range(0, n).Where(_ => rnd.Next(4) != 0).OrderBy(_ => rnd.Next()).ToList();
        int adds = rnd.Next(0, 3);
        for (int a = 0; a < adds; a++) slots.Insert(rnd.Next(slots.Count + 1), PageArrangement.NewPage);
        if (slots.Count == 0) slots.Add(PageArrangement.NewPage);

        var p = PageArrangement.Build(old, slots);
        var folder = old.ToDictionary(x => x, x => x);                                      // file name -> identity (original name, or "NEW k")
        foreach (int d in p.DeletedIndices) { folder.Remove(old[d]); folder["deleting-" + old[d]] = old[d]; }
        foreach (var (f, _) in p.Renames) { var id = folder[f]; folder.Remove(f); folder["renumber-" + f] = id; }
        foreach (var (f, t) in p.Renames) { var id = folder["renumber-" + f]; folder.Remove("renumber-" + f); if (folder.ContainsKey(t)) ok = false; folder[t] = id; }
        foreach (var (slot, name) in p.NewPages) { if (folder.ContainsKey(name)) ok = false; folder[name] = "NEW " + slot; }
        foreach (var key in folder.Keys.Where(k => k.StartsWith("deleting-")).ToList()) folder.Remove(key);

        var pages = folder.Where(kv => kv.Key.StartsWith("page_")).OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).ToList();
        if (pages.Count != slots.Count) ok = false;
        for (int k = 0; ok && k < slots.Count; k++)
        {
            string expected = slots[k] == PageArrangement.NewPage ? "NEW " + k : old[slots[k]];
            if (pages[k].Value != expected) ok = false;
            if (slots[k] != PageArrangement.NewPage && p.NewNumberOf(slots[k] + 1) != k + 1) ok = false;
        }
        if (!ok) firstFailure = $"old [{string.Join(",", old)}] slots [{string.Join(",", slots)}]";
    }
    C(ok, $"3000 random reorder/delete/add plans carried out on a simulated folder: no collisions, the folder sorts into exactly the chosen order, annotations follow {firstFailure}");
}

//@@NEW-CHECKS@@

Console.WriteLine($"\n{passes} passed, {fails} failed");
Console.WriteLine(fails == 0 ? "ALL PASSED" : "SOME FAILED");
return fails == 0 ? 0 : 1;
