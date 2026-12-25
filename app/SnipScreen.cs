// --== SNIP SCREEN ==--
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

namespace SnippingTool
{
    enum Mode { Rectangle, Freeform, Window, Screen, Text, Color, All }

    class SnipScreen : Form
    {
        // --== VARIABLES ==--
        static readonly string[] Names = { "RECTANGLE", "FREEFORM", "WINDOW", "SCREEN", "TEXT", "COLOR", "ALL SCREENS" };
        readonly Bitmap frame, dim;
        readonly Rectangle area;
        readonly List<Rectangle> windows, screens, keys = new List<Rectangle>();
        readonly List<Point> path = new List<Point>();
        readonly Font font;
        readonly float scale;
        Rectangle bar, sel;
        Point from, eye;
        bool dragging;
        int hover = -1;
        public Mode Mode;
        public Bitmap Snip { get; private set; }
        public Point Where { get; private set; }
        public Rectangle Area { get; private set; }
        public Color? Picked { get; private set; }

        public SnipScreen(Bitmap frame, Rectangle area, IEnumerable<Rectangle> windows, IEnumerable<Rectangle> screens, Rectangle home, float scale, Mode mode)
        {
            this.frame = frame;
            this.area = area;
            this.scale = scale;
            this.windows = windows.Select(Local).Where(r => r.Width > 0 && r.Height > 0).ToList();
            this.screens = screens.Select(Local).ToList();
            Mode = mode;
            font = Look.Font(17 * scale);
            dim = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppRgb);
            using (var g = Graphics.FromImage(dim))
            using (var b = new SolidBrush(Color.FromArgb(135, Look.Back)))
            {
                g.DrawImageUnscaled(frame, 0, 0);
                g.FillRectangle(b, 0, 0, dim.Width, dim.Height);
            }
            Text = "SNIP";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            Bounds = area;
            Cursor = Cursors.Cross;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
            Layout(Local(home));
        }

        Rectangle Local(Rectangle r) { r.Offset(-area.X, -area.Y); return Rectangle.Intersect(r, new Rectangle(Point.Empty, area.Size)); }
        int Px(float v) { return (int)Math.Round(v * scale); }

        // -= Mode bar at the top of the screen in use =-
        new void Layout(Rectangle home)
        {
            var count = screens.Count > 1 ? 7 : 6;
            var x = Px(8);
            using (var g = Graphics.FromHwnd(IntPtr.Zero))
                for (var i = 0; i <= count; i++)
                {
                    var w = (int)g.MeasureString(Label(i, count), font, 9999, StringFormat.GenericTypographic).Width + Px(24);
                    keys.Add(new Rectangle(x, Px(8), w, Px(34)));
                    x += w + Px(6);
                }
            bar = new Rectangle(home.X + (home.Width - x - Px(2)) / 2, home.Y + Px(20), x + Px(2), Px(50));
            for (var i = 0; i < keys.Count; i++) keys[i] = new Rectangle(bar.X + keys[i].X, bar.Y + keys[i].Y, keys[i].Width, keys[i].Height);
        }

        static string Label(int i, int count) { return i == count ? "X" : (i + 1) + " " + Names[i]; }

        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80; return p; } }

        // -= Covers several screens, so it keeps its size on any scaling =-
        protected override void WndProc(ref Message m) { if (m.Msg != 0x02E0) base.WndProc(ref m); }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Native.Cover(Handle, area);
            Native.Front(Handle);
            Aim(PointToClient(MousePosition));
        }

        // --== KEYS ==--
        protected override void OnKeyDown(KeyEventArgs e) { Hit(e.KeyCode); base.OnKeyDown(e); }

        public void Hit(Keys k)
        {
            if (k == Keys.Escape) Finish(null);
            else if (k >= Keys.D1 && k < Keys.D1 + keys.Count - 1) Pick(k - Keys.D1);
        }

        void Pick(int i)
        {
            if (i == keys.Count - 1) { Finish(null); return; }
            if (i == (int)Mode.All) { Finish(Cut(new Rectangle(Point.Empty, area.Size))); return; }
            Mode = (Mode)i;
            dragging = false;
            sel = Rectangle.Empty;
            path.Clear();
            Aim(PointToClient(MousePosition));
            Invalidate();
        }

        // --== MOUSE ==--
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { Finish(null); return; }
            if (e.Button != MouseButtons.Left) return;
            var k = keys.FindIndex(r => r.Contains(e.Location));
            if (k >= 0) { Pick(k); return; }
            if (bar.Contains(e.Location)) return;
            if (Mode == Mode.Color) { Picked = At(e.Location); Finish(null); return; }
            if (Mode == Mode.Window || Mode == Mode.Screen) { if (!sel.IsEmpty) Finish(Cut(sel)); return; }
            dragging = true;
            from = e.Location;
            path.Clear();
            path.Add(from);
        }

        protected override void OnMouseMove(MouseEventArgs e) { Aim(e.Location); }

        void Aim(Point p)
        {
            var k = dragging ? -1 : keys.FindIndex(r => r.Contains(p));
            if (k != hover) { hover = k; Invalidate(bar); Cursor = k >= 0 ? Cursors.Hand : Cursors.Cross; }
            if (Mode == Mode.Color) { Invalidate(Lens(eye)); eye = p; Invalidate(Lens(eye)); return; }
            var next = sel;
            if (dragging && Mode != Mode.Freeform) next = Rectangle.FromLTRB(Math.Min(from.X, p.X), Math.Min(from.Y, p.Y), Math.Max(from.X, p.X), Math.Max(from.Y, p.Y));
            else if (dragging)
            {
                path.Add(p);
                var x = path.Min(q => q.X); var y = path.Min(q => q.Y);
                next = Rectangle.FromLTRB(x, y, path.Max(q => q.X), path.Max(q => q.Y));
                Redraw(next);
            }
            else if (Mode == Mode.Window || Mode == Mode.Screen) next = bar.Contains(p) ? Rectangle.Empty : (Mode == Mode.Window ? windows : screens).FirstOrDefault(r => r.Contains(p));
            next.Intersect(new Rectangle(Point.Empty, area.Size));
            if (next == sel) return;
            Redraw(sel);
            sel = next;
            Redraw(sel);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!dragging || e.Button != MouseButtons.Left) return;
            Aim(e.Location);
            dragging = false;
            if (sel.Width > 3 && sel.Height > 3) Finish(Mode == Mode.Freeform ? CutPath() : Cut(sel));
            else { Redraw(sel); sel = Rectangle.Empty; path.Clear(); Invalidate(bar); }
        }

        void Redraw(Rectangle r) { if (!r.IsEmpty) { r.Inflate(Px(4), Px(34)); r.Width += Px(160); Invalidate(r); } }

        // --== RESULT ==--
        Bitmap Cut(Rectangle r) { Area = Place(r); return frame.Clone(r, PixelFormat.Format24bppRgb); }

        Bitmap CutPath()
        {
            Area = Place(sel);
            var b = new Bitmap(sel.Width, sel.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            using (var t = new TextureBrush(frame))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TranslateTransform(-sel.X, -sel.Y);
                g.FillPolygon(t, path.ToArray());
            }
            return b;
        }

        Rectangle Place(Rectangle r) { r.Offset(area.Location); return r; }

        void Finish(Bitmap b)
        {
            Snip = b;
            Where = MousePosition;
            Close();
        }

        // --== DRAWING ==--
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var clip = Rectangle.Intersect(e.ClipRectangle, new Rectangle(Point.Empty, area.Size));
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(Mode == Mode.Color ? frame : dim, clip, clip, GraphicsUnit.Pixel);
            var part = Rectangle.Intersect(clip, sel);
            if (Mode != Mode.Freeform && !part.IsEmpty) g.DrawImage(frame, part, part, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;
            using (var pen = new Pen(Look.High, Math.Max(1, Px(1.5f))))
            {
                if (Mode == Mode.Freeform && path.Count > 1)
                {
                    using (var t = new TextureBrush(frame)) g.FillPolygon(t, path.ToArray());
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.DrawLines(pen, path.ToArray());
                    g.SmoothingMode = SmoothingMode.None;
                }
                else if (!sel.IsEmpty) g.DrawRectangle(pen, sel.X, sel.Y, sel.Width - 1, sel.Height - 1);
            }
            if (!sel.IsEmpty) Size(g);
            if (!dragging && clip.IntersectsWith(bar)) Bar(g);
            if (Mode == Mode.Color && !bar.Contains(eye)) Loupe(g);
        }

        // --== COLOR ==--
        Color At(Point p) { return frame.GetPixel(Math.Max(0, Math.Min(frame.Width - 1, p.X)), Math.Max(0, Math.Min(frame.Height - 1, p.Y))); }

        public static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        // -= Beside the mouse, flipped at the edges of its screen =-
        Rectangle Lens(Point p)
        {
            var home = screens.FirstOrDefault(r => r.Contains(p));
            if (home.IsEmpty) home = new Rectangle(Point.Empty, area.Size);
            int w = 11 * Px(12), h = w + Px(32), gap = Px(22);
            return new Rectangle(p.X + gap + w > home.Right ? p.X - gap - w : p.X + gap, p.Y + gap + h > home.Bottom ? p.Y - gap - h : p.Y + gap, w, h);
        }

        void Loupe(Graphics g)
        {
            var r = Lens(eye);
            var cell = Px(12);
            for (var y = 0; y < 11; y++)
                for (var x = 0; x < 11; x++)
                    using (var b = new SolidBrush(At(new Point(eye.X + x - 5, eye.Y + y - 5)))) g.FillRectangle(b, r.X + x * cell, r.Y + y * cell, cell, cell);
            using (var p = new Pen(Look.Back)) g.DrawRectangle(p, r.X + 5 * cell - 1, r.Y + 5 * cell - 1, cell + 1, cell + 1);
            using (var p = new Pen(Look.High)) { g.DrawRectangle(p, r.X + 5 * cell - 2, r.Y + 5 * cell - 2, cell + 3, cell + 3); g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1); }
            Look.Button(g, new Rectangle(r.X, r.Bottom - Px(32), r.Width, Px(32)), Hex(At(eye)), font, false, true);
        }

        new void Size(Graphics g)
        {
            var text = sel.Width + " x " + sel.Height;
            var w = (int)g.MeasureString(text, font, 9999, StringFormat.GenericTypographic).Width + Px(14);
            var h = Px(26);
            var y = sel.Bottom + Px(5);
            if (y + h > area.Height) y = sel.Bottom - h - Px(5);
            var r = new Rectangle(Math.Min(sel.X, area.Width - w), y, w, h);
            Look.Button(g, r, text, font, false, false);
        }

        void Bar(Graphics g)
        {
            using (var b = new SolidBrush(Look.Back)) g.FillRectangle(b, bar);
            using (var p = new Pen(Look.Frame)) g.DrawRectangle(p, bar.X, bar.Y, bar.Width - 1, bar.Height - 1);
            for (var i = 0; i < keys.Count; i++) Look.Button(g, keys[i], Label(i, keys.Count - 1), font, i == (int)Mode, i == hover);
        }

        protected override void Dispose(bool all) { if (all) { frame.Dispose(); dim.Dispose(); font.Dispose(); } base.Dispose(all); }
    }
}
