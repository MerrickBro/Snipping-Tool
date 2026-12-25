// --== TERMINAL LOOK ==--
using System;
using System.Drawing;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SnippingTool
{
    static class Look
    {
        // --== VARIABLES ==--
        public static readonly Color Ink = Color.FromArgb(0xb0, 0xe0, 0xff), High = Color.FromArgb(0xb0, 0xff, 0xe0), Back = Color.FromArgb(0x08, 0x0e, 0x16),
            Panel = Color.FromArgb(0x10, 0x18, 0x22), Frame = Color.FromArgb(0x33, 0x38, 0x3d), Dim = Color.FromArgb(0x7a, 0x9c, 0xb2), Hot = Color.FromArgb(0xff, 0xb0, 0xc0);
        static readonly PrivateFontCollection fonts = LoadFont();
        public static readonly StringFormat Middle = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        public static readonly StringFormat Left = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };

        static PrivateFontCollection LoadFont()
        {
            using (var s = typeof(Look).Assembly.GetManifestResourceStream("3270.ttf"))
            {
                var b = new byte[s.Length];
                s.Read(b, 0, b.Length);
                var p = Marshal.AllocHGlobal(b.Length);
                Marshal.Copy(b, 0, p, b.Length);
                var c = new PrivateFontCollection();
                c.AddMemoryFont(p, b.Length);
                return c;
            }
        }

        public static Font Font(float px) { return new Font(fonts.Families[0], px, FontStyle.Regular, GraphicsUnit.Pixel); }

        // -= One flat button =-
        public static void Button(Graphics g, Rectangle r, string text, Font f, bool on, bool hover, bool off = false)
        {
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            using (var b = new SolidBrush(on ? High : hover ? Frame : Panel)) g.FillRectangle(b, r);
            using (var p = new Pen(on || hover ? High : Frame)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
            using (var b = new SolidBrush(off ? Color.FromArgb(0x55, 0x66, 0x74) : on ? Back : hover ? High : Ink)) g.DrawString(text, f, b, r, Middle);
        }
    }

    // --== BUTTON ==--
    class Key : Control
    {
        bool hover, on;
        public bool On { get { return on; } set { on = value; Invalidate(); } }

        public Key(string text, float scale, EventHandler click, bool tab = false)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, tab);
            TabStop = tab;
            AccessibleRole = AccessibleRole.PushButton;
            Font = Look.Font(16 * scale);
            Text = text;
            Click += click;
            Fit(scale);
        }

        public void Fit(float scale)
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Size = new Size((int)(g.MeasureString(Text, Font, 9999, StringFormat.GenericTypographic).Width + 22 * scale), (int)(30 * scale));
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) OnClick(e); base.OnKeyDown(e); }
        protected override void OnPaint(PaintEventArgs e) { Look.Button(e.Graphics, ClientRectangle, Text, Font, On, Enabled && (hover || Focused), !Enabled); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    }

    // --== TRAY MENU ==--
    class MenuLook : ToolStripProfessionalRenderer
    {
        class Colors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => Look.Back;
            public override Color MenuBorder => Look.Frame;
            public override Color MenuItemBorder => Look.High;
            public override Color MenuItemSelected => Look.Frame;
            public override Color SeparatorDark => Look.Frame;
            public override Color SeparatorLight => Look.Back;
            public override Color ImageMarginGradientBegin => Look.Back;
            public override Color ImageMarginGradientMiddle => Look.Back;
            public override Color ImageMarginGradientEnd => Look.Back;
        }

        public MenuLook() : base(new Colors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.Graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
            using (var b = new SolidBrush(e.Item.Selected ? Look.High : Look.Ink)) e.Graphics.DrawString(e.Text, e.TextFont, b, e.TextRectangle, Look.Left);
        }
    }
}
