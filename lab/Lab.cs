using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows.Forms;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

static class Lab
{
    class Sample { public string Name, Group, Text; public Bitmap B; }
    static readonly PrivateFontCollection pf = new PrivateFontCollection();
    static OcrEngine engine;

    static Font F(string n, float px)
    {
        if (n != "3270") return new Font(n, px, FontStyle.Regular, GraphicsUnit.Pixel);
        return new Font(pf.Families[0], px, FontStyle.Regular, GraphicsUnit.Pixel);
    }

    static Bitmap Draw(string font, float px, string text, Color fore, Color back, bool two)
    {
        using (var f = F(font, px))
        {
            var b = new Bitmap(1100, 400, PixelFormat.Format24bppRgb);
            var w = 0f; var y = 5f;
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(back);
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                var fmt = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap };
                foreach (var line in text.Split('\n'))
                {
                    var x = 7f;
                    var parts = two ? new[] { line.Substring(0, line.IndexOf(' ') + 1), line.Substring(line.IndexOf(' ') + 1) } : new[] { line };
                    for (var i = 0; i < parts.Length; i++)
                    {
                        var c = i == 0 ? fore : Color.FromArgb((fore.R + 2 * back.R) / 3, (fore.G + 2 * back.G) / 3, (fore.B + 2 * back.B) / 3);
                        using (var br = new SolidBrush(c)) g.DrawString(parts[i], f, br, x, y, fmt);
                        x += g.MeasureString(parts[i], f, 9999, fmt).Width;
                    }
                    w = Math.Max(w, x); y += (float)Math.Ceiling(px * 1.3);
                }
            }
            var r = b.Clone(new Rectangle(0, 0, Math.Min(1100, (int)w + 8), Math.Min(400, (int)y + 4)), PixelFormat.Format24bppRgb);
            b.Dispose();
            return r;
        }
    }

    static Bitmap Prep(Bitmap s, float zoom, string mode, out float used)
    {
        int W = s.Width, H = s.Height;
        var lum = new float[W, H];
        for (var y = 0; y < H; y++) for (var x = 0; x < W; x++) { var c = s.GetPixel(x, y); lum[x, y] = (c.R * 3 + c.G * 6 + c.B) / 10f; }
        Bitmap src = s;
        if (mode != "orig")
        {
            src = new Bitmap(W, H, PixelFormat.Format24bppRgb);
            var hist = new int[256]; foreach (var v in lum) hist[(int)v]++;
            var bg = Array.IndexOf(hist, hist.Max());
            var line = new float[H];
            for (var y = 0; y < H; y++) for (var x = 0; x < W; x++)
            {
                var d = Math.Abs(lum[x, y] - bg) / 255f;
                if (mode == "local")
                {
                    var top = 0.12f; int r = H > 40 ? 9 : 9;
                    for (var yy = Math.Max(0, y - r); yy <= Math.Min(H - 1, y + r); yy += 1) for (var xx = Math.Max(0, x - 14); xx <= Math.Min(W - 1, x + 14); xx += 1) top = Math.Max(top, Math.Abs(lum[xx, yy] - bg) / 255f);
                    d = Math.Min(1, d / top);
                }
                var v = mode == "gray" ? (int)lum[x, y] : (int)(255 * (1 - d));
                src.SetPixel(x, y, Color.FromArgb(v, v, v));
            }
        }
        const int edge = 24;
        used = zoom;
        int w = (int)(W * zoom), h = (int)(H * zoom);
        var to = new Bitmap(w + 2 * edge, h + 2 * edge, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(to))
        {
            g.Clear(src.GetPixel(0, 0));
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(src, new Rectangle(edge, edge, w, h));
        }
        return to;
    }

    static OcrResult Read(Bitmap big)
    {
        var d = big.LockBits(new Rectangle(Point.Empty, big.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var bytes = new byte[d.Stride * d.Height];
        Marshal.Copy(d.Scan0, bytes, 0, bytes.Length);
        big.UnlockBits(d);
        using (var p = SoftwareBitmap.CreateCopyFromBuffer(bytes.AsBuffer(), BitmapPixelFormat.Bgra8, big.Width, big.Height, BitmapAlphaMode.Ignore))
            return engine.RecognizeAsync(p).AsTask().Result;
    }

    static int Lev(string a, string b)
    {
        var p = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++) { var q = new int[b.Length + 1]; q[0] = i; for (var j = 1; j <= b.Length; j++) q[j] = Math.Min(Math.Min(q[j - 1], p[j]) + 1, p[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1)); p = q; }
        return p[b.Length];
    }

    static void Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        pf.AddFontFile("assets/3270.ttf");
        engine = OcrEngine.TryCreateFromUserProfileLanguages();
        var texts = new[] {
            "code:using System.Linq;\npublic int getItem(int index)\n{\n    if (index < 0) return null;\n    list[i] = \"Illegal value\";\n}",
            "path:C:\\Program Files\\Snipping-Tool\\file_10.txt\nhttps://github.com/rbanffy/3270font",
            "prose:The quick brown fox will fill all 150 little jars.\nI'll ask if Bill is still in Illinois at 10:15.",
            "log:23:41:19 INFO  ReservedItemSlotCore loaded in 1.21s\n23:41:20 ERROR FlashlightFix failed: file not found" };
        var S = new List<Sample>();
        var fonts = new[] { "3270|17", "3270|18", "3270|16", "Consolas|14", "Consolas|16", "Cascadia Mono|15", "Courier New|14", "Segoe UI|12", "Segoe UI|15", "Arial|14", "Segoe UI|24", "Consolas|24" };
        foreach (var fs in fonts)
        {
            var q = fs.Split('|'); var px = float.Parse(q[1]);
            foreach (var dark in new[] { true, false })
            {
                Color fo = dark ? Color.FromArgb(232, 232, 232) : Color.FromArgb(20, 20, 20), ba = dark ? Color.FromArgb(8, 8, 8) : Color.White;
                S.Add(new Sample { Name = fs + (dark ? " dark" : " light") + " two", Group = fs, Text = "ReservedFlashlightSlot FlipMods", B = Draw(q[0], px, "ReservedFlashlightSlot FlipMods", fo, ba, true) });
                foreach (var t in texts) { var k = t.IndexOf(':'); S.Add(new Sample { Name = fs + (dark ? " dark " : " light ") + t.Substring(0, k), Group = fs, Text = t.Substring(k + 1), B = Draw(q[0], px, t.Substring(k + 1), fo, ba, false) }); }
            }
        }
        Console.WriteLine("VARIANT | total CER all / no-space | per font no-space");
        foreach (var mode in new[] { "orig", "gray", "dark", "local" })
            foreach (var z in new[] { 1f, 1.5f, 2f, 2.5f, 3f, 4f, 5f })
            {
                int e1 = 0, e2 = 0, n1 = 0, n2 = 0; var per = new Dictionary<string, int[]>();
                foreach (var s in S)
                {
                    using (var b = Prep(s.B, z, mode, out _))
                    {
                        var r = Read(b);
                        var got = string.Join("\n", r.Lines.Select(l => l.Text));
                        string sq(string v) => string.Concat(v.Where(c => !char.IsWhiteSpace(c)));
                        string one(string v) => string.Join(" ", v.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
                        int a = Lev(one(got), one(s.Text)), c2 = Lev(sq(got), sq(s.Text));
                        e1 += a; e2 += c2; n1 += one(s.Text).Length; n2 += sq(s.Text).Length;
                        if (!per.ContainsKey(s.Group)) per[s.Group] = new int[2];
                        per[s.Group][0] += c2; per[s.Group][1] += sq(s.Text).Length;
                        if (s.Name.EndsWith("dark two") && (z == 2 || z == 3 || z == 4) || s.Name.StartsWith("3270|17 dark") && z == 3) Console.WriteLine("   [" + s.Name + " " + mode + " x" + z + "] " + got.Replace("\n", " // "));
                    }
                }
                Console.WriteLine($"{mode} x{z} | {100.0 * e1 / n1:0.0} / {100.0 * e2 / n2:0.0} | " + string.Join("  ", per.Select(p => p.Key + "=" + (100.0 * p.Value[0] / p.Value[1]).ToString("0.0"))));
            }
        foreach (var z in new[] { 2f, 3f })
            using (var b = Prep(S[0].B, z, "orig", out _))
                foreach (var l in Read(b).Lines) foreach (var w in l.Words) Console.WriteLine($"WORD x{z} '{w.Text}' {(w.BoundingRect.X - 24) / z:0.0} {(w.BoundingRect.Y - 24) / z:0.0} {w.BoundingRect.Width / z:0.0} {w.BoundingRect.Height / z:0.0}");
    }
}
