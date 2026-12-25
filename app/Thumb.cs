// --== CORNER THUMBNAIL ==--
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SnippingTool
{
    class Thumb : Form
    {
        // --== VARIABLES ==--
        readonly Bitmap small;
        readonly Rectangle pic;
        readonly Font font;
        readonly string note;
        readonly float scale;
        readonly Timer clock = new Timer { Interval = 50 };
        int left = 120;
        public event Action Edit;

        public Thumb(Bitmap snip, string note, Rectangle work, float scale, Action folder)
        {
            this.note = note;
            this.scale = scale;
            int Px(float v) => (int)Math.Round(v * scale);
            font = Look.Font(16 * scale);
            var size = new Size(Px(320), Px(230));
            var room = new Rectangle(Px(10), Px(36), size.Width - Px(20), size.Height - Px(84));
            var zoom = Math.Min(1f, Math.Min(room.Width / (float)snip.Width, room.Height / (float)snip.Height));
            var fit = new Size(Math.Max(1, (int)(snip.Width * zoom)), Math.Max(1, (int)(snip.Height * zoom)));
            small = new Bitmap(fit.Width, fit.Height);
            using (var g = Graphics.FromImage(small)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(snip, 0, 0, fit.Width, fit.Height); }
            pic = new Rectangle(room.X + (room.Width - fit.Width) / 2, room.Y + (room.Height - fit.Height) / 2, fit.Width, fit.Height);

            Text = "SNIP COPIED";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = Look.Back;
            Cursor = Cursors.Hand;
            Bounds = new Rectangle(work.Right - size.Width - Px(16), work.Bottom - size.Height - Px(16), size.Width, size.Height);

            var x = Px(10);
            void Add(string t, Action a) { var k = new Key(t, scale, (s, e) => a()) { Location = new Point(x, size.Height - Px(40)) }; Controls.Add(k); x += k.Width + Px(6); }
            Add("EDIT", () => Edit?.Invoke());
            if (folder != null) Add("FOLDER", folder);
            Add("CLOSE", Close);
            Click += (s, e) => Edit?.Invoke();
            clock.Tick += Tick;
            clock.Start();
        }

        // -= Six seconds, then fade; the mouse on it holds it =-
        void Tick(object s, EventArgs e)
        {
            if (Bounds.Contains(MousePosition)) { left = 60; Opacity = 1; return; }
            if (--left > 10) return;
            if (left <= 0) Close(); else Opacity = left / 10.0;
        }

        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000088; return p; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            using (var p = new Pen(Look.High)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            using (var b = new SolidBrush(Look.High)) g.DrawString(note, font, b, new RectangleF(10 * scale, 6 * scale, Width - 20 * scale, 26 * scale), Look.Left);
            g.DrawImageUnscaled(small, pic.Location);
            using (var p = new Pen(Look.Frame)) g.DrawRectangle(p, pic.X - 1, pic.Y - 1, pic.Width + 1, pic.Height + 1);
        }

        protected override void Dispose(bool all) { if (all) { clock.Dispose(); small.Dispose(); font.Dispose(); } base.Dispose(all); }
    }
}
