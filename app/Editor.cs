// --== EDITOR ==--
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace SnippingTool
{
    enum Tool { Pen, Marker, Arrow, Box, Text, Blur, Crop }

    class Mark
    {
        public Tool Tool;
        public Color Color;
        public int Size;
        public List<Point> Points = new List<Point>();
        public string Text = "";
        public Rectangle Area { get { Point a = Points[0], b = Points[Points.Count - 1]; return Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)); } }
    }

    // --== PICTURE WITH MARKS ==--
    class Sheet : IDisposable
    {
        // --== VARIABLES ==--
        static readonly int[] Widths = { 3, 6, 12 };
        readonly Bitmap start;
        readonly List<Mark> marks = new List<Mark>(), undone = new List<Mark>();
        public Bitmap Now { get; private set; }
        public Rectangle View { get; private set; }
        public Rectangle Whole => new Rectangle(Point.Empty, start.Size);
        public bool CanUndo => marks.Count > 0;
        public bool CanRedo => undone.Count > 0;

        public Sheet(Bitmap b) { start = b; Rebuild(); }

        public void Add(Mark m) { marks.Add(m); undone.Clear(); Apply(m); }
        public void Undo() { if (CanUndo) { undone.Add(marks.Last()); marks.RemoveAt(marks.Count - 1); Rebuild(); } }
        public void Redo() { if (CanRedo) { var m = undone.Last(); undone.RemoveAt(undone.Count - 1); marks.Add(m); Apply(m); } }

        void Rebuild()
        {
            Now?.Dispose();
            Now = new Bitmap(start.Width, start.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(Now)) g.DrawImage(start, Whole);
            View = Whole;
            foreach (var m in marks) Apply(m);
        }

        void Apply(Mark m)
        {
            if (m.Tool == Tool.Crop) View = Rectangle.Intersect(View, m.Area);
            else if (m.Tool == Tool.Blur) Blur(Rectangle.Intersect(View, m.Area));
            else using (var g = Graphics.FromImage(Now)) Draw(g, m);
        }

        public static Font TextFont(int size) { return new Font("Segoe UI", 12 + Widths[size] * 4, FontStyle.Bold, GraphicsUnit.Pixel); }

        // -= Draw one mark in picture coordinates =-
        public static void Draw(Graphics g, Mark m)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            float w = Widths[m.Size];
            Point a = m.Points[0], b = m.Points[m.Points.Count - 1];
            if (m.Tool == Tool.Text)
            {
                using (var f = TextFont(m.Size)) using (var br = new SolidBrush(m.Color)) g.DrawString(m.Text, f, br, a);
                return;
            }
            var color = m.Tool == Tool.Marker ? Color.FromArgb(110, m.Color) : m.Color;
            if (m.Tool == Tool.Marker) w *= 5;
            using (var p = new Pen(color, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if (m.Tool == Tool.Box) g.DrawRectangle(p, m.Area);
                else if (m.Tool == Tool.Arrow) Arrow(g, p, a, b, w);
                else if (m.Points.Count == 1) using (var br = new SolidBrush(color)) g.FillEllipse(br, a.X - w / 2, a.Y - w / 2, w, w);
                else g.DrawLines(p, m.Points.ToArray());
            }
        }

        static void Arrow(Graphics g, Pen p, Point a, Point b, float w)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1) return;
            dx /= len; dy /= len;
            var head = Math.Min(len, w * 4 + 6);
            var neck = new PointF((float)(b.X - dx * head), (float)(b.Y - dy * head));
            var half = head * 0.55;
            p.EndCap = LineCap.Flat;
            g.DrawLine(p, a, neck);
            using (var br = new SolidBrush(p.Color)) g.FillPolygon(br, new[] { (PointF)b, new PointF((float)(neck.X - dy * half), (float)(neck.Y + dx * half)), new PointF((float)(neck.X + dy * half), (float)(neck.Y - dx * half)) });
        }

        // -= Averages big blocks so the text under it is gone =-
        void Blur(Rectangle r)
        {
            if (r.Width < 1 || r.Height < 1) return;
            var step = Math.Max(16, Math.Min(r.Width, r.Height) / 6);
            using (var few = new Bitmap(Math.Max(1, r.Width / step), Math.Max(1, r.Height / step)))
            using (var edge = new ImageAttributes())
            {
                edge.SetWrapMode(WrapMode.TileFlipXY);
                using (var g = Graphics.FromImage(few))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(Now, new Rectangle(Point.Empty, few.Size), r.X, r.Y, r.Width, r.Height, GraphicsUnit.Pixel, edge);
                }
                using (var g = Graphics.FromImage(Now))
                {
                    g.SetClip(r);
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(few, r, 0, 0, few.Width, few.Height, GraphicsUnit.Pixel, edge);
                }
            }
        }

        public Bitmap Result() { return Now.Clone(View, PixelFormat.Format32bppArgb); }
        public void Dispose() { start.Dispose(); Now.Dispose(); }
    }

    // --== WINDOW ==--
    class Editor : Form
    {
        // --== VARIABLES ==--
        static readonly Color[] Colors = { Color.FromArgb(255, 70, 85), Color.FromArgb(255, 210, 60), Look.High, Look.Ink, Color.White, Color.Black };
        static readonly Keys[] ToolKeys = { Keys.P, Keys.H, Keys.A, Keys.B, Keys.T, Keys.U, Keys.C };
        static readonly string[] ToolNames = { "PEN", "MARKER", "ARROW", "BOX", "TEXT", "BLUR", "CROP" };
        readonly Sheet sheet;
        readonly List<Key> tools = new List<Key>(), sizes = new List<Key>();
        readonly List<Panel> swatches = new List<Panel>();
        readonly Canvas canvas = new Canvas();
        readonly FlowLayoutPanel bar = new FlowLayoutPanel();
        readonly Key undo, redo;
        readonly Label note = new Label();
        readonly float scale;
        string file;
        Tool tool = Tool.Pen;
        Mark live;
        int color, size = 1;
        bool drawing, dirty;

        class Canvas : Control
        {
            public Canvas() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        }

        public Editor(Bitmap snip, string file, Rectangle work, float scale)
        {
            this.file = file;
            this.scale = scale;
            sheet = new Sheet(snip);
            int Px(float v) => (int)Math.Round(v * scale);
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Look.Back;
            ForeColor = Look.Ink;
            KeyPreview = true;
            StartPosition = FormStartPosition.Manual;
            MinimumSize = new Size(Px(560), Px(360));

            bar.Dock = DockStyle.Top;
            bar.AutoSize = true;
            bar.Padding = new Padding(Px(8), Px(8), Px(8), Px(4));
            Key Add(string t, EventHandler a) { var k = new Key(t, scale, a) { Margin = new Padding(0, 0, Px(6), Px(6)) }; bar.Controls.Add(k); return k; }
            for (var i = 0; i < ToolNames.Length; i++) { var t = (Tool)i; tools.Add(Add(ToolNames[i], (s, e) => Use(t))); }
            for (var i = 0; i < Colors.Length; i++)
            {
                var n = i;
                var p = new Panel { Size = new Size(Px(30), Px(30)), Margin = new Padding(i == 0 ? Px(10) : 0, 0, Px(4), Px(6)), Cursor = Cursors.Hand };
                p.Paint += (s, e) => Swatch(e.Graphics, p.ClientRectangle, n);
                p.Click += (s, e) => { color = n; if (live != null) live.Color = Colors[n]; Marks(); };
                swatches.Add(p);
                bar.Controls.Add(p);
            }
            foreach (var t in new[] { "S", "M", "L" }) { var n = sizes.Count; var k = Add(t, (s, e) => { size = n; if (live != null) live.Size = n; Marks(); }); if (n == 0) k.Margin = new Padding(Px(10), 0, Px(6), Px(6)); sizes.Add(k); }
            undo = Add("UNDO", (s, e) => Undo());
            undo.Margin = new Padding(Px(10), 0, Px(6), Px(6));
            redo = Add("REDO", (s, e) => Redo());
            Add("COPY", (s, e) => Copy()).Margin = new Padding(Px(10), 0, Px(6), Px(6));
            Add("SAVE", (s, e) => Save());
            Add("SAVE AS", (s, e) => SaveAs());

            note.Dock = DockStyle.Bottom;
            note.Height = Px(28);
            note.Paint += (s, e) => { e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; using (var b = new SolidBrush(Look.Dim)) using (var f = Look.Font(15 * scale)) e.Graphics.DrawString((string)note.Tag, f, b, new RectangleF(Px(10), 0, note.Width - Px(20), note.Height), Look.Left); };

            canvas.Dock = DockStyle.Fill;
            canvas.Paint += Paint;
            canvas.MouseDown += Down;
            canvas.MouseMove += Move;
            canvas.MouseUp += Up;
            Controls.Add(canvas);
            Controls.Add(note);
            Controls.Add(bar);

            var want = new Size(Math.Min(work.Width * 9 / 10, Math.Max(Px(1160), snip.Width + Px(60))), Math.Min(work.Height * 9 / 10, Math.Max(Px(480), snip.Height + Px(170))));
            Bounds = new Rectangle(work.X + (work.Width - want.Width) / 2, work.Y + (work.Height - want.Height) / 2, want.Width, want.Height);
            Say(file == null ? "NOT SAVED" : file);
            Use(Tool.Pen);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.DarkTitle(Handle); }

        void Say(string s) { note.Tag = s; note.Invalidate(); Title(); }
        void Title() { Text = (dirty ? "* " : "") + (file == null ? "Snip" : Path.GetFileName(file)) + " - Snipping-Tool"; }

        void Swatch(Graphics g, Rectangle r, int n)
        {
            using (var p = new Pen(n == color ? Look.High : Look.Frame, n == color ? 3 * scale : 1)) { p.Alignment = PenAlignment.Inset; g.DrawRectangle(p, 0, 0, r.Width - 1, r.Height - 1); }
            r.Inflate((int)(-6 * scale), (int)(-6 * scale));
            using (var b = new SolidBrush(Colors[n])) g.FillRectangle(b, r);
        }

        void Marks()
        {
            for (var i = 0; i < tools.Count; i++) tools[i].On = i == (int)tool;
            for (var i = 0; i < sizes.Count; i++) sizes[i].On = i == size;
            foreach (var s in swatches) s.Invalidate();
            undo.Enabled = sheet.CanUndo;
            redo.Enabled = sheet.CanRedo;
            canvas.Invalidate();
        }

        void Use(Tool t)
        {
            Commit();
            tool = t;
            canvas.Cursor = t == Tool.Text ? Cursors.IBeam : Cursors.Cross;
            Marks();
        }

        // --== DRAWING ==--
        float Zoom()
        {
            var v = sheet.View;
            return Math.Max(0.01f, Math.Min(1f, Math.Min((canvas.Width - 24 * scale) / v.Width, (canvas.Height - 24 * scale) / v.Height)));
        }

        PointF Corner(float z) { return new PointF((float)Math.Floor((canvas.Width - sheet.View.Width * z) / 2), (float)Math.Floor((canvas.Height - sheet.View.Height * z) / 2)); }

        Point ToPicture(Point p)
        {
            var z = Zoom(); var c = Corner(z); var v = sheet.View;
            return new Point(Math.Max(v.Left, Math.Min(v.Right, (int)Math.Round((p.X - c.X) / z) + v.X)), Math.Max(v.Top, Math.Min(v.Bottom, (int)Math.Round((p.Y - c.Y) / z) + v.Y)));
        }

        new void Paint(object s, PaintEventArgs e)
        {
            var g = e.Graphics; var z = Zoom(); var c = Corner(z); var v = sheet.View;
            g.Clear(Look.Back);
            var to = new RectangleF(c.X, c.Y, v.Width * z, v.Height * z);
            using (var p = new Pen(Look.Frame)) g.DrawRectangle(p, to.X - 1, to.Y - 1, to.Width + 1, to.Height + 1);
            g.InterpolationMode = z < 1 ? InterpolationMode.HighQualityBilinear : InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(sheet.Now, to, v, GraphicsUnit.Pixel);
            if (live == null) return;
            g.SetClip(to);
            g.TranslateTransform(c.X, c.Y);
            g.ScaleTransform(z, z);
            g.TranslateTransform(-v.X, -v.Y);
            if (live.Tool == Tool.Crop || live.Tool == Tool.Blur)
            {
                using (var p = new Pen(Look.High, 1.5f * scale / z) { DashStyle = DashStyle.Dash }) g.DrawRectangle(p, live.Area);
                if (live.Tool != Tool.Crop) return;
                using (var rest = new Region(v)) using (var b = new SolidBrush(Color.FromArgb(150, Look.Back))) { rest.Exclude(live.Area); g.FillRegion(b, rest); }
                return;
            }
            Sheet.Draw(g, live);
            if (live.Tool == Tool.Text) using (var f = Sheet.TextFont(live.Size))
            {
                var box = g.MeasureString(live.Text.Length == 0 ? " " : live.Text, f);
                using (var p = new Pen(Look.High, scale / z) { DashStyle = DashStyle.Dash }) g.DrawRectangle(p, live.Points[0].X, live.Points[0].Y, box.Width, box.Height);
            }
        }

        // --== MOUSE ==--
        void Down(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            Commit();
            var at = ToPicture(e.Location);
            live = new Mark { Tool = tool, Color = Colors[color], Size = size };
            live.Points.Add(at);
            drawing = tool != Tool.Text;
            canvas.Invalidate();
        }

        new void Move(object s, MouseEventArgs e)
        {
            if (!drawing) return;
            var p = ToPicture(e.Location);
            if (tool == Tool.Pen || tool == Tool.Marker) { if (p != live.Points[live.Points.Count - 1]) live.Points.Add(p); }
            else if (live.Points.Count == 1) live.Points.Add(p);
            else live.Points[1] = p;
            canvas.Invalidate();
        }

        void Up(object s, MouseEventArgs e) { if (drawing && e.Button == MouseButtons.Left) { Move(s, e); drawing = false; Commit(); } }

        // -= Keep the mark being made, if there is anything to it =-
        void Commit()
        {
            if (live == null) return;
            var m = live;
            live = null;
            drawing = false;
            var keep = m.Tool == Tool.Text ? m.Text.Trim().Length > 0 : m.Tool == Tool.Pen || m.Tool == Tool.Marker || (m.Tool == Tool.Arrow ? m.Points.Count > 1 : m.Area.Width > 2 && m.Area.Height > 2);
            if (keep) { sheet.Add(m); dirty = true; Title(); }
            Marks();
        }

        void Undo() { if (live != null) { live = null; drawing = false; } else if (sheet.CanUndo) { sheet.Undo(); dirty = true; } Title(); Marks(); }
        void Redo() { if (live == null && sheet.CanRedo) { sheet.Redo(); dirty = true; } Title(); Marks(); }

        // --== KEYS ==--
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k == (Keys.Control | Keys.Z)) Undo();
            else if (k == (Keys.Control | Keys.Y) || k == (Keys.Control | Keys.Shift | Keys.Z)) Redo();
            else if (k == (Keys.Control | Keys.C)) Copy();
            else if (k == (Keys.Control | Keys.S)) Save();
            else if (k == (Keys.Control | Keys.Shift | Keys.S)) SaveAs();
            else if (k == Keys.Escape) { if (live?.Tool == Tool.Text) Commit(); else if (live != null) { live = null; drawing = false; Marks(); } else Close(); }
            else if (live == null && Array.IndexOf(ToolKeys, k) >= 0) Use((Tool)Array.IndexOf(ToolKeys, k));
            else return base.ProcessCmdKey(ref m, k);
            return true;
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (live?.Tool == Tool.Text)
            {
                if (e.KeyChar == '\b') { if (live.Text.Length > 0) live.Text = live.Text.Substring(0, live.Text.Length - 1); }
                else if (e.KeyChar == '\r') live.Text += "\n";
                else if (!char.IsControl(e.KeyChar)) live.Text += e.KeyChar;
                canvas.Invalidate();
                e.Handled = true;
            }
            base.OnKeyPress(e);
        }

        // --== OUTPUT ==--
        void Copy()
        {
            Commit();
            using (var b = sheet.Result()) Say(Store.Copy(b, Store.Png(b)) ? "COPIED  " + b.Width + " x " + b.Height : "CLIPBOARD IS BUSY, TRY AGAIN");
        }

        bool Save() { return file == null ? SaveAs() : Write(file); }

        bool SaveAs()
        {
            using (var d = new SaveFileDialog { Filter = "PNG|*.png|JPEG|*.jpg", FileName = file == null ? "Snip" : Path.GetFileNameWithoutExtension(file) })
                return d.ShowDialog(this) == DialogResult.OK && Write(d.FileName);
        }

        bool Write(string to)
        {
            Commit();
            try
            {
                using (var b = sheet.Result())
                    if (Path.GetExtension(to).ToLowerInvariant() == ".jpg")
                        using (var flat = new Bitmap(b.Width, b.Height, PixelFormat.Format24bppRgb))
                        using (var how = new EncoderParameters(1))
                        {
                            using (var g = Graphics.FromImage(flat)) { g.Clear(Color.White); g.DrawImage(b, new Rectangle(Point.Empty, b.Size)); }
                            how.Param[0] = new EncoderParameter(Encoder.Quality, 92L);
                            flat.Save(to, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), how);
                        }
                    else File.WriteAllBytes(to, Store.Png(b));
            }
            catch (Exception x) when (x is IOException || x is UnauthorizedAccessException || x is System.Runtime.InteropServices.ExternalException) { Say("COULD NOT SAVE: " + x.Message); return false; }
            file = to;
            dirty = false;
            Say("SAVED  " + to);
            return true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            Commit();
            if (dirty && e.CloseReason == CloseReason.UserClosing)
            {
                var a = MessageBox.Show(this, "Save your changes?", "Snipping-Tool", MessageBoxButtons.YesNoCancel);
                e.Cancel = a == DialogResult.Cancel || (a == DialogResult.Yes && !Save());
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool all) { if (all) sheet.Dispose(); base.Dispose(all); }
    }
}
