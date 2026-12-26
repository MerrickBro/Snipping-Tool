// --== PINNED SNIP ==--
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SnippingTool
{
    class Pin : Form
    {
        // --== VARIABLES ==--
        public new const string Name = "SNIP PINNED";
        readonly Bitmap snip;
        readonly Font font;
        readonly float scale;
        Size natural;
        float zoom = 1;
        Point grip;
        bool over, moving;

        public Pin(Bitmap snip, Rectangle at, Rectangle work, float scale)
        {
            this.snip = snip;
            this.scale = scale;
            font = Look.Font(16 * scale);
            natural = snip.Size;
            if (natural.Width > work.Width * 0.9 || natural.Height > work.Height * 0.9)
            {
                zoom = Math.Min(work.Width * 0.5f / natural.Width, work.Height * 0.5f / natural.Height);
                var fit = Fit(zoom);
                at = new Rectangle(work.X + (work.Width - fit.Width) / 2, work.Y + (work.Height - fit.Height) / 2, fit.Width, fit.Height);
            }
            Text = Name;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Look.Back;
            Cursor = Cursors.SizeAll;
            Bounds = at;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        Size Fit(float z) { return new Size(Math.Max(1, (int)Math.Round(natural.Width * z)), Math.Max(1, (int)Math.Round(natural.Height * z))); }
        Rectangle Cross { get { var n = (int)(28 * scale); return new Rectangle(Width - n, 0, n, n); } }

        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80; return p; } }

        // -= Keeps its size on any scaling =-
        protected override void WndProc(ref Message m) { if (m.Msg != 0x02E0) base.WndProc(ref m); }

        // --== MOUSE AND KEYS ==--
        protected override void OnMouseEnter(EventArgs e) { over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { over = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); base.OnKeyDown(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (Cross.Contains(e.Location)) { Close(); return; }
            moving = true;
            grip = e.Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (moving) Follow();
            else Cursor = Cross.Contains(e.Location) ? Cursors.Hand : Cursors.SizeAll;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (moving) Follow();
            moving = false;
        }

        void Follow() { var p = MousePosition; Location = new Point(p.X - grip.X, p.Y - grip.Y); }

        // -= The wheel resizes around the mouse =-
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            var next = zoom * (e.Delta > 0 ? 1.1f : 1 / 1.1f);
            var size = Fit(next);
            if (next > 8 || size.Width > 8000 || size.Height > 8000 || (next < zoom && Math.Min(size.Width, size.Height) < 30 * scale)) return;
            float x = e.X / (float)Width, y = e.Y / (float)Height;
            zoom = next;
            Bounds = new Rectangle(Left + e.X - (int)(x * size.Width), Top + e.Y - (int)(y * size.Height), size.Width, size.Height);
        }

        // --== DRAWING ==--
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.InterpolationMode = Size == natural ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(snip, ClientRectangle);
            g.PixelOffsetMode = PixelOffsetMode.Default;
            using (var p = new Pen(over ? Look.High : Look.Frame)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            if (over) Look.Button(g, Cross, "X", font, false, true);
        }

        protected override void Dispose(bool all) { if (all) { snip.Dispose(); font.Dispose(); } base.Dispose(all); }
    }
}
