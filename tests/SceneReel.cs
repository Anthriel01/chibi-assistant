using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using Chibi;

class SceneReel
{
    const int StageHeight = 148;
    const double NearMargin = 1.45;
    const double FarMargin = 3.55;
    const double UpMax = 2.15;
    const double DownMargin = 0.15;
    const double DefaultNear = 1.4;
    const double DefaultFar = 10.0;

    const int TileW = 420;
    const int TileH = 193;
    const int CaptionH = 22;
    const int Pad = 14;
    const int Gap = 10;
    const int HeaderH = 40;
    const int SectionH = 26;

    static readonly Color SheetBg = Color.FromArgb(40, 40, 44);
    static readonly Color TileBg = Color.FromArgb(156, 156, 156);
    static readonly Color TileBorder = Color.FromArgb(78, 78, 84);
    static readonly Color CaptionBg = Color.FromArgb(52, 52, 58);
    static readonly Color BaselineColor = Color.FromArgb(124, 124, 128);
    static readonly Color EdgeLineColor = Color.FromArgb(118, 118, 124);
    static readonly Color TickColor = Color.FromArgb(44, 44, 48);
    static readonly Color HeaderText = Color.FromArgb(238, 238, 242);
    static readonly Color SubHeaderText = Color.FromArgb(204, 208, 216);
    static readonly Color CaptionText = Color.FromArgb(224, 226, 232);

    struct DrawCall
    {
        public int Actor;
        public Cel Cel;
        public double X;
        public double Up;
        public double Size;
        public bool Flip;
        public double FrameTime;
    }

    struct ReelJob
    {
        public Scene Scene;
        public int Style;
        public bool HasStyle;
        public string FileName;
    }

    struct LayoutSpec
    {
        public double Left;
        public double Right;
        public string Label;
    }

    sealed class Options
    {
        public string SceneArg;
        public string StyleArg;
        public string OutDir;
        public string Pack = "Mavi";
        public Cel Rest = Cel.Sit;
        public int Frames = 10;
        public int Cols = 5;
        public bool ShowHelp;
        public int Film;
    }

    static int Main(string[] args)
    {
        try
        {
            Options opt = ParseArgs(args);
            if (opt.ShowHelp)
            {
                PrintUsage();
                return 0;
            }

            string outDir = string.IsNullOrEmpty(opt.OutDir)
                ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "review")
                : Path.GetFullPath(opt.OutDir);
            Directory.CreateDirectory(outDir);

            string packFolder = Directory.Exists(opt.Pack)
                ? Path.GetFullPath(opt.Pack)
                : Path.Combine(Art.Root, opt.Pack);

            List<ReelJob> jobs = BuildJobs(opt);
            if (jobs.Count == 0)
            {
                Console.Error.WriteLine("No matching scenes selected.");
                return 2;
            }

            LayoutSpec[] layouts = new[]
            {
                new LayoutSpec { Left = DefaultNear, Right = DefaultFar, Label = "Left=1.4, Right=10.0 (guest right, near edge left)" },
                new LayoutSpec { Left = DefaultFar, Right = DefaultNear, Label = "Left=10.0, Right=1.4 (guest left, near edge right)" }
            };

            using (var art = new Art(packFolder))
            {
                art.Validate();
                bool articulated = IsArticulated(packFolder, art);
                using (Puppet puppet = articulated ? new Puppet(art) : null)
                {
                    foreach (ReelJob job in jobs)
                    {

                        if (opt.Film > 0)
                        {
                            RenderFilm(art, puppet, articulated, opt, job, layouts, outDir);
                            continue;
                        }
                        string outputPath = Path.Combine(outDir, job.FileName);
                        RenderSheet(art, puppet, articulated, opt, job, layouts, outputPath);
                        Console.WriteLine("Wrote {0}", outputPath);
                    }
                }
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("SceneReel error: " + ex.Message);
            return 1;
        }
    }

    static bool IsArticulated(string folder, Art art)
    {
        return string.Equals(
            Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar),
            Path.Combine(Art.Root, "Mavi"),
            StringComparison.OrdinalIgnoreCase)
            && art.HasActions
            && art.Measure(Cel.Stand) == new Size(117, 192)
            && art.Measure(Cel.Run).Width >= 135
            && art.Measure(Cel.Run).Width <= 149;
    }

    static Options ParseArgs(string[] args)
    {
        var opt = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            string raw = args[i];
            if (raw == "-h" || raw == "--help" || raw == "/?")
            {
                opt.ShowHelp = true;
                return opt;
            }

            string key, val;
            int eq = raw.IndexOf('=');
            if (eq > 0 && raw.StartsWith("-", StringComparison.Ordinal))
            {
                key = raw.Substring(0, eq).ToLowerInvariant();
                val = raw.Substring(eq + 1);
            }
            else if (raw.StartsWith("-", StringComparison.Ordinal))
            {
                key = raw.ToLowerInvariant();
                if (i + 1 >= args.Length) throw new ArgumentException("Missing value for " + raw);
                val = args[++i];
            }
            else
            {
                throw new ArgumentException("Unexpected positional argument: " + raw + " (use named args like --scene, --style, --out)");
            }

            switch (key)
            {
                case "--scene":
                case "--scenes":
                case "-s":
                    opt.SceneArg = val;
                    break;
                case "--style":
                case "--styles":
                    opt.StyleArg = val;
                    break;
                case "--out":
                case "--output":
                case "--outdir":
                case "-o":
                    opt.OutDir = val;
                    break;
                case "--pack":
                    opt.Pack = val;
                    break;
                case "--rest":
                    opt.Rest = ParseRest(val);
                    break;
                case "--frames":
                    int f;
                    if (!int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out f) || f < 2 || f > 24)
                        throw new ArgumentException("--frames must be an integer between 2 and 24.");
                    opt.Frames = f;
                    break;
                case "--film":
                    opt.Film = Math.Max(10, Math.Min(60, int.Parse(val, CultureInfo.InvariantCulture)));
                    break;
                case "--cols":
                    int c;
                    if (!int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out c) || c < 1 || c > 10)
                        throw new ArgumentException("--cols must be an integer between 1 and 10.");
                    opt.Cols = c;
                    break;
                default:
                    throw new ArgumentException("Unknown option: " + key);
            }
        }
        return opt;
    }

    static Cel ParseRest(string text)
    {
        Cel cel;
        if (!Enum.TryParse(text, true, out cel) ||
            (cel != Cel.Sit && cel != Cel.Think && cel != Cel.Sleep && cel != Cel.Stand))
            throw new ArgumentException("--rest must be one of Sit, Think, Sleep, Stand.");
        return cel;
    }

    static int[] ParseStyles(string styleArg)
    {
        if (string.IsNullOrEmpty(styleArg) || styleArg.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            int count = Math.Max(1, Scenes.DuelStyles.Length);
            var defaults = new int[count];
            for (int i = 0; i < count; i++) defaults[i] = i;
            return defaults;
        }

        var list = new List<int>();
        string[] parts = styleArg.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (string partRaw in parts)
        {
            string part = partRaw.Trim();
            int dots = part.IndexOf("..", StringComparison.Ordinal);
            if (dots > 0)
            {
                int a, b;
                if (!int.TryParse(part.Substring(0, dots), NumberStyles.Integer, CultureInfo.InvariantCulture, out a) ||
                    !int.TryParse(part.Substring(dots + 2), NumberStyles.Integer, CultureInfo.InvariantCulture, out b) ||
                    a < 0 || b < a || b >= Scenes.DuelStyles.Length)
                    throw new ArgumentException("Invalid style range: " + part);
                for (int s = a; s <= b; s++) if (!list.Contains(s)) list.Add(s);
            }
            else
            {
                int s;
                if (!int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out s) || s < 0 || s >= Scenes.DuelStyles.Length)
                    throw new ArgumentException("Invalid style index: " + part);
                if (!list.Contains(s)) list.Add(s);
            }
        }
        return list.ToArray();
    }

    static List<ReelJob> BuildJobs(Options opt)
    {
        int[] duelStyles = ParseStyles(opt.StyleArg);
        var selected = new List<Scene>();

        if (string.IsNullOrEmpty(opt.SceneArg) || opt.SceneArg.Equals("default", StringComparison.OrdinalIgnoreCase))
        {
            selected.AddRange(new[]
            {
                Scene.Duel, Scene.Pizza, Scene.Doors, Scene.Reunion, Scene.Hideaway, Scene.Roll,
                Scene.Aard, Scene.Igni, Scene.Quen, Scene.Yrden, Scene.Axii
            });
        }
        else if (opt.SceneArg.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            selected.AddRange((Scene[])Enum.GetValues(typeof(Scene)));
        }
        else
        {
            string[] tokens = opt.SceneArg.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in tokens)
            {
                string tok = raw.Trim();
                if (tok.Equals("signs", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (Scene s in new[] { Scene.Aard, Scene.Igni, Scene.Quen, Scene.Yrden, Scene.Axii })
                        if (!selected.Contains(s)) selected.Add(s);
                    continue;
                }
                Scene parsed;
                if (!Enum.TryParse(tok, true, out parsed) || !Enum.IsDefined(typeof(Scene), parsed))
                    throw new ArgumentException("Unknown scene: " + tok);
                if (!selected.Contains(parsed)) selected.Add(parsed);
            }
        }

        var jobs = new List<ReelJob>();
        foreach (Scene scene in selected)
        {
            if (scene == Scene.Duel)
            {
                foreach (int style in duelStyles)
                {
                    jobs.Add(new ReelJob
                    {
                        Scene = Scene.Duel,
                        Style = style,
                        HasStyle = true,
                        FileName = string.Format(CultureInfo.InvariantCulture, "duel_style{0}.png", style)
                    });
                }
            }
            else
            {
                jobs.Add(new ReelJob
                {
                    Scene = scene,
                    Style = 0,
                    HasStyle = false,
                    FileName = scene.ToString().ToLowerInvariant() + ".png"
                });
            }
        }
        return jobs;
    }

    // Real-time playback with the resting pose before and after it. Raw frames are piped to ffmpeg on PATH.
    static void RenderFilm(Art art, Puppet puppet, bool articulated, Options opt, ReelJob job, LayoutSpec[] layouts, string outDir)
    {
        int width = (int)Math.Round(StageHeight * (NearMargin + FarMargin)) & ~1;
        int height = (int)Math.Round(StageHeight * (UpMax + DownMargin)) & ~1;
        const double lead = .6;
        for (int li = 0; li < layouts.Length; li++)
        {
            LayoutSpec layout = layouts[li];
            string path = Path.Combine(outDir, Path.GetFileNameWithoutExtension(job.FileName) + (li == 0 ? "_right" : "_left") + ".mp4");
            var start = new System.Diagnostics.ProcessStartInfo("ffmpeg",
                string.Format(CultureInfo.InvariantCulture, "-v error -y -f rawvideo -pix_fmt bgra -s {0}x{1} -r {2} -i - -c:v libx264 -preset veryfast -crf 20 -pix_fmt yuv420p \"{3}\"", width, height, opt.Film, path));
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            start.RedirectStandardInput = true;
            var calls = new List<DrawCall>(8);
            var scenes = new Scenes(delegate(int actor, Cel cel, double x, double up, double size, bool flip)
            {
                calls.Add(new DrawCall { Actor = actor, Cel = cel, X = x, Up = up, Size = size, Flip = flip });
            });
            scenes.Current = job.Scene; scenes.Style = job.Style; scenes.Mavi = scenes.FacesLeft = articulated;
            scenes.PixelArt = art.PixelArt;
            scenes.ArrivalPose = opt.Rest == Cel.Stand ? Cel.Sit : opt.Rest; scenes.Rest = opt.Rest;
            scenes.Left = layout.Left; scenes.Right = layout.Right;
            var rest = new DrawCall { Actor = 0, Cel = opt.Rest, Size = opt.Rest == Cel.Stand ? 1 : .88, Flip = scenes.RestFlip(opt.Rest) };
            int homeX = (int)Math.Round(StageHeight * (layout.Right >= layout.Left ? NearMargin : FarMargin));
            int homeY = (int)Math.Round(StageHeight * UpMax);
            using (var ffmpeg = System.Diagnostics.Process.Start(start))
            using (var frame = new Bitmap(width, height, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(frame))
            {
                var bytes = new byte[width * height * 4];
                bool alive = true;
                double ended = 0;
                for (int f = 0; f < 60 * opt.Film; f++)
                {
                    double t = (double)f / opt.Film - lead;
                    calls.Clear();
                    if (t >= 0 && alive)
                    {
                        alive = scenes.Play(t);
                        if (!alive)
                        {
                            ended = t; calls.Clear();
                            rest.Cel = job.Scene == Scene.Axii ? Cel.Sleep : Cel.Sit;
                            rest.Flip = scenes.RestFlip(rest.Cel);
                            rest.Size = .88;
                        }
                    }
                    if (!alive && job.Scene == Scene.Hideaway) scenes.Perch();
                    else if (calls.Count == 0 && (t < 0 || !alive)) calls.Add(rest);
                    for (int c = 0; c < calls.Count; c++) { DrawCall dc = calls[c]; dc.FrameTime = scenes.FrameTime; calls[c] = dc; }
                    RenderStageFrame(g, width, height, homeX, homeY, layout, job.Scene, calls, art, puppet, articulated);
                    g.Flush();
                    var data = frame.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                    System.Runtime.InteropServices.Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
                    frame.UnlockBits(data);
                    ffmpeg.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
                    if (!alive && t > ended + lead) break;
                }
                ffmpeg.StandardInput.Close();
                ffmpeg.WaitForExit();
                if (ffmpeg.ExitCode != 0) throw new InvalidOperationException("ffmpeg failed for " + path);
            }
            Console.WriteLine("Wrote {0}", path);
        }
    }

    static double MeasureDuration(Scene scene, int style, Cel rest, double left, double right)
    {
        var probe = new Scenes(delegate(int a, Cel c, double x, double u, double sz, bool fl) { });
        probe.Current = scene;
        probe.Style = style;
        probe.ArrivalPose = rest == Cel.Stand ? Cel.Sit : rest;
        probe.Rest = rest;
        probe.Left = left;
        probe.Right = right;
        int f = 0;
        while (f < 1800 && probe.Play(f / 60.0)) f++;
        return Math.Max(0.1, (f - 1) / 60.0);
    }

    static double[] PickTimestamps(Scene scene, double duration, int count, Cel rest)
    {
        if (count == 10 && rest != Cel.Sleep)
        {
            switch (scene)
            {
                case Scene.Duel:
                    return ClampTimes(new[] { 0.45, 1.25, 1.98, 2.95, 3.98, 5.00, 6.02, 7.05, 7.80, 8.30 }, duration);
                case Scene.Pizza:
                    return ClampTimes(new[] { 0.40, 0.95, 1.52, 2.22, 2.95, 3.60, 4.40, 5.25, 6.05, 7.05 }, duration);
                case Scene.Doors:
                    return ClampTimes(new[] { 0.30, 0.72, 1.12, 1.78, 2.22, 2.62, 3.22, 3.68, 4.58, 5.20 }, duration);
                case Scene.Aard:
                    return ClampTimes(new[] { 0.40, 1.15, 1.72, 2.05, 2.38, 2.78, 3.55, 4.55, 5.35, 5.75 }, duration);
                case Scene.Igni:
                    return ClampTimes(new[] { 0.40, 1.15, 1.75, 2.35, 2.95, 3.35, 3.65, 4.40, 5.35, 5.75 }, duration);
                case Scene.Quen:
                    return ClampTimes(new[] { 0.40, 1.15, 1.65, 2.05, 2.35, 2.95, 3.45, 4.10, 5.35, 5.75 }, duration);
                case Scene.Yrden:
                    return ClampTimes(new[] { 0.40, 1.15, 1.75, 2.30, 3.10, 3.95, 4.42, 4.95, 5.35, 5.75 }, duration);
                case Scene.Axii:
                    return ClampTimes(new[] { 0.40, 1.15, 1.85, 2.40, 2.90, 3.35, 3.85, 4.55, 5.35, 5.75 }, duration);
            }
        }

        var times = new double[count];
        for (int i = 0; i < count; i++)
        {
            double frac = count == 1 ? 0.5 : 0.04 + 0.92 * i / (count - 1);
            times[i] = Math.Round(duration * frac, 2);
        }
        return times;
    }

    static double[] ClampTimes(double[] times, double duration)
    {
        double max = Math.Max(0.05, duration - 0.02);
        var copy = new double[times.Length];
        for (int i = 0; i < times.Length; i++)
            copy[i] = Math.Min(max, times[i]);
        return copy;
    }

    static void RenderSheet(Art art, Puppet puppet, bool articulated, Options opt, ReelJob job, LayoutSpec[] layouts, string outputPath)
    {
        int cols = Math.Min(opt.Cols, opt.Frames);
        int rowsPerLayout = (opt.Frames + cols - 1) / cols;
        int cellW = TileW;
        int cellH = TileH + CaptionH;
        int sectionGap = 14;

        int sheetW = Pad * 2 + cols * cellW + (cols - 1) * Gap;
        int blockH = SectionH + rowsPerLayout * cellH + (rowsPerLayout - 1) * Gap;
        int sheetH = Pad * 2 + HeaderH + layouts.Length * blockH + (layouts.Length - 1) * sectionGap;

        int stageW = (int)Math.Round(StageHeight * (NearMargin + FarMargin));
        int stageH = (int)Math.Round(StageHeight * (UpMax + DownMargin));

        using (var sheet = new Bitmap(sheetW, sheetH, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(sheet))
        using (var stage = new Bitmap(stageW, stageH, PixelFormat.Format32bppPArgb))
        using (var stageG = Graphics.FromImage(stage))
        using (var titleFont = new Font("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var subFont = new Font("Segoe UI", 11.5f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var capFont = new Font("Consolas", 10.5f, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var headerBrush = new SolidBrush(HeaderText))
        using (var subBrush = new SolidBrush(SubHeaderText))
        using (var capBgBrush = new SolidBrush(CaptionBg))
        using (var capBrush = new SolidBrush(CaptionText))
        using (var borderPen = new Pen(TileBorder, 1f))
        {
            g.Clear(SheetBg);
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            double duration = MeasureDuration(job.Scene, job.Style, opt.Rest, layouts[0].Left, layouts[0].Right);
            double[] times = PickTimestamps(job.Scene, duration, opt.Frames, opt.Rest);

            string styleLabel = job.HasStyle && job.Style >= 0 && job.Style < Scenes.DuelStyles.Length
                ? string.Format(CultureInfo.InvariantCulture, "Style {0} ({1})", job.Style, Scenes.DuelStyles[job.Style])
                : string.Format(CultureInfo.InvariantCulture, "Style {0}", job.Style);

            string title = job.HasStyle
                ? string.Format(CultureInfo.InvariantCulture, "Scene: {0} ({1})   |   Pack: {2}   |   Rest: {3}   |   Duration: {4:F2}s   |   {5} frames/layout",
                    job.Scene, styleLabel, Path.GetFileName(opt.Pack.TrimEnd('\\', '/')), opt.Rest, duration, opt.Frames)
                : string.Format(CultureInfo.InvariantCulture, "Scene: {0}   |   Pack: {1}   |   Rest: {2}   |   Duration: {3:F2}s   |   {4} frames/layout",
                    job.Scene, Path.GetFileName(opt.Pack.TrimEnd('\\', '/')), opt.Rest, duration, opt.Frames);

            g.DrawString(title, titleFont, headerBrush, Pad, Pad + 6);

            var calls = new List<DrawCall>(8);
            var scenes = new Scenes(delegate(int actor, Cel cel, double x, double up, double size, bool flip)
            {
                calls.Add(new DrawCall
                {
                    Actor = actor,
                    Cel = cel,
                    X = x,
                    Up = up,
                    Size = size,
                    Flip = flip
                });
            });

            int cursorY = Pad + HeaderH;
            for (int li = 0; li < layouts.Length; li++)
            {
                LayoutSpec layout = layouts[li];
                g.DrawString(layout.Label, subFont, subBrush, Pad, cursorY + 4);
                cursorY += SectionH;

                bool guestRight = layout.Right >= layout.Left;
                int homeX = (int)Math.Round(StageHeight * (guestRight ? NearMargin : FarMargin));
                int homeY = (int)Math.Round(StageHeight * UpMax);

                for (int fi = 0; fi < times.Length; fi++)
                {
                    double t = times[fi];
                    calls.Clear();
                    scenes.Current = job.Scene;
                    scenes.Style = job.Style;
                    scenes.ArrivalPose = opt.Rest == Cel.Stand ? Cel.Sit : opt.Rest;
                    scenes.Rest = opt.Rest;
                    scenes.Left = layout.Left;
                    scenes.Right = layout.Right;
                    scenes.Mavi = scenes.FacesLeft = articulated;
                    scenes.PixelArt = art.PixelArt;
                    bool alive = scenes.Play(t);
                    double frameTime = scenes.FrameTime;
                    for (int ci = 0; ci < calls.Count; ci++)
                    {
                        DrawCall dc = calls[ci];
                        dc.FrameTime = frameTime;
                        calls[ci] = dc;
                    }

                    RenderStageFrame(stageG, stageW, stageH, homeX, homeY, layout, job.Scene, calls, art, puppet, articulated);

                    int row = fi / cols;
                    int col = fi % cols;
                    int dstX = Pad + col * (cellW + Gap);
                    int dstY = cursorY + row * (cellH + Gap);

                    g.DrawImage(stage, new Rectangle(dstX, dstY, TileW, TileH), 0, 0, stageW, stageH, GraphicsUnit.Pixel);
                    g.FillRectangle(capBgBrush, dstX, dstY + TileH, TileW, CaptionH);
                    g.DrawRectangle(borderPen, dstX, dstY, TileW - 1, cellH - 1);

                    string caption = BuildCaption(t, alive, calls);
                    g.DrawString(caption, capFont, capBrush, new RectangleF(dstX + 5, dstY + TileH + 4, TileW - 10, CaptionH - 4));
                }

                cursorY += rowsPerLayout * cellH + (rowsPerLayout - 1) * Gap + sectionGap;
            }

            sheet.Save(outputPath, ImageFormat.Png);
        }
    }

    static void RenderStageFrame(Graphics g, int width, int height, int homeX, int homeY, LayoutSpec layout,
        Scene scene, List<DrawCall> calls, Art art, Puppet puppet, bool articulated)
    {
        g.ResetTransform();
        g.ResetClip();
        g.CompositingMode = CompositingMode.SourceOver;
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.SmoothingMode = SmoothingMode.None;
        g.Clear(TileBg);

        // Baseline and near screen-edge reference markers.
        using (var basePen = new Pen(BaselineColor, 1f))
        {
            g.DrawLine(basePen, 0, homeY, width, homeY);
        }
        using (var edgePen = new Pen(EdgeLineColor, 1f))
        {
            edgePen.DashStyle = DashStyle.Dash;
            if (layout.Left <= NearMargin)
            {
                int ex = homeX - (int)Math.Round(StageHeight * layout.Left);
                g.DrawLine(edgePen, ex, 0, ex, height);
            }
            if (layout.Right <= NearMargin)
            {
                int ex = homeX + (int)Math.Round(StageHeight * layout.Right);
                g.DrawLine(edgePen, ex, 0, ex, height);
            }
        }

        // Match the foreground ordering of the live windows, including the dust cloud and perched guest.
        calls.Sort(delegate(DrawCall a, DrawCall b)
        {
            int za = a.Actor + 10 * (a.Actor == 0 ? 0 : Scenes.Layer(scene,a.Actor));
            int zb = b.Actor + 10 * (b.Actor == 0 ? 0 : Scenes.Layer(scene,b.Actor));
            return za.CompareTo(zb);
        });

        for (int i = 0; i < calls.Count; i++)
        {
            DrawCall call = calls[i];
            int px = homeX + (int)(StageHeight * call.X);
            int py = homeY - (int)(StageHeight * call.Up);
            int scale = (int)(StageHeight * call.Size);
            if (scale <= 0) continue;

            bool rig = articulated && puppet != null && call.Actor == 0 && (
                call.Cel == Cel.Wave || call.Cel == Cel.Jump || call.Cel == Cel.Laugh ||
                call.Cel == Cel.Run || call.Cel == Cel.Stride || call.Cel == Cel.Stand || call.Cel == Cel.Blink);

            if (art.PixelArt && call.Cel==Cel.Wave && art.Measure(call.Cel)==PixelWave.FrameSize)
            {
                var size=PixelWave.SizeAt(scale);
                PixelWave.Draw(g,art[call.Cel],px-size.Width/2,py-size.Height,size,call.Flip,call.FrameTime);
            }
            else if (rig)
            {
                int w = Math.Max(1, Puppet.Width * scale / 192);
                int h = Math.Max(1, Puppet.Height * scale / 192);
                using (var rigBmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
                using (var rigG = Graphics.FromImage(rigBmp))
                {
                    puppet.Draw(rigG, rigBmp.Size, call.Cel, call.FrameTime, call.Flip);
                    g.DrawImage(rigBmp, new Rectangle(px - w / 2, py - h, w, h), 0, 0, w, h, GraphicsUnit.Pixel);
                }
            }
            else
            {
                Bitmap frame = art[call.Cel];
                if (frame == null) continue;
                float ratio = scale / 192f;
                int w = Math.Max(1, (int)(frame.Width * ratio));
                int h = Math.Max(1, (int)(frame.Height * ratio));
                int dstX = px - w / 2;
                int dstY = py - h;
                double angle = Scenes.Spin(call.Cel,call.FrameTime);

                GraphicsState saved = g.Save();
                if (art.PixelArt && call.Cel<Cel.Dragon) g.InterpolationMode=InterpolationMode.NearestNeighbor;
                g.TranslateTransform(dstX, dstY);
                if (call.Flip)
                {
                    g.TranslateTransform(w, 0);
                    g.ScaleTransform(-1, 1);
                }
                if (angle != 0.0)
                {
                    g.TranslateTransform(w * 0.5f, h * 0.5f);
                    g.RotateTransform((float)angle);
                    g.TranslateTransform(-w * 0.5f, -h * 0.5f);
                }
                g.DrawImage(frame, new Rectangle(0, 0, w, h), 0, 0, frame.Width, frame.Height, GraphicsUnit.Pixel);
                g.Restore(saved);
            }
        }

        // Small HUD-center baseline tick at (homeX, homeY) using simple UI graphics.
        using (var tickPen = new Pen(TickColor, 2f))
        {
            g.DrawLine(tickPen, homeX - 14, homeY + 2, homeX + 14, homeY + 2);
            g.DrawLine(tickPen, homeX, homeY - 2, homeX, homeY + 12);
        }
    }

    static string BuildCaption(double t, bool alive, List<DrawCall> calls)
    {
        string hero = "-";
        string guest = "";
        int extras = 0;

        for (int i = 0; i < calls.Count; i++)
        {
            DrawCall c = calls[i];
            if (c.Actor == 0)
            {
                hero = FormatCel(c.Cel) + (c.Flip ? "[F]" : "");
            }
            else if (c.Actor == 1)
            {
                guest = FormatCel(c.Cel) + (c.Flip ? "[F]" : "");
            }
            else
            {
                extras++;
            }
        }

        string text = string.Format(CultureInfo.InvariantCulture, "t={0:F2}s{1} H:{2}", t, alive ? "" : "*", hero);
        if (guest.Length > 0) text += " G:" + guest;
        if (extras > 0) text += string.Format(CultureInfo.InvariantCulture, " +{0}", extras);
        return text;
    }

    static string FormatCel(Cel cel)
    {
        int i = (int)cel;
        if (i >= (int)Cel.Rival && i < (int)Cel.Wind)
        {
            int rel = i - (int)Cel.Rival;
            return string.Format(CultureInfo.InvariantCulture, "Rival({0}.{1})", rel / 4, rel % 4);
        }
        int pose = i - (int)Cel.Drake;
        if (pose >= 0 && pose / 8 < Art.Guests.Length)
            return Art.Guests[pose / 8] + "+" + (pose % 8).ToString(CultureInfo.InvariantCulture);
        return cel.ToString();
    }

    static void PrintUsage()
    {
        Console.WriteLine("Usage: SceneReel.exe [options]");
        Console.WriteLine("  --scene <default|all|signs|Name[,Name...]>  Default: Duel, Pizza, Doors, Reunion, Hideaway, Roll, Signs");
        Console.WriteLine("  --style <n|a..b|n,m|all>                    Duel style index/range (default: 0..4)");
        Console.WriteLine("  --out <folder>                              Output folder for PNG contact sheets (default: build\\review)");
        Console.WriteLine("  --pack <Mavi|Poyraz|Kivilcim|path>          Hero pack name or folder (default: Mavi)");
        Console.WriteLine("  --rest <Sit|Think|Sleep|Stand>              Initial hero rest pose (default: Sit)");
        Console.WriteLine("  --frames <2..24>                            Frames per mirrored layout (default: 10)");
        Console.WriteLine("  --film <10..60>                             MP4 per side, in frames/sec (requires ffmpeg on PATH)");
        Console.WriteLine("  --cols <1..10>                              Grid columns per layout (default: 5)");
    }
}
