// --== SETTINGS WINDOW ==--
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SnippingTool
{
    class SettingsWindow : Form
    {
        // --== VARIABLES ==--
        public const string Title = "Snipping-Tool";
        readonly float scale;
        readonly Font font;
        readonly List<KeyValuePair<string, int>> rows = new List<KeyValuePair<string, int>>();
        readonly Key update;
        int y;

        public SettingsWindow(Settings cfg, Rectangle work, float scale, Action changed, Func<bool, bool> overAdmin, Action updateClick)
        {
            this.scale = scale;
            font = Look.Font(17 * scale);
            Text = Title;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Look.Back;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            KeyPreview = true;
            y = Px(16);

            Toggle("START WITH WINDOWS", () => Startup.On, v => Startup.On = v);
            Toggle("PRINT SCREEN KEY TOO", () => cfg.PrintScreen, v => { cfg.PrintScreen = v; changed(); });
            Toggle("WORK OVER ADMIN PROGRAMS", () => cfg.OverAdmin, v => { if (overAdmin(v)) changed(); });
            Toggle("SHOW THUMBNAIL", () => cfg.Thumbnail, v => { cfg.Thumbnail = v; changed(); });
            Toggle("SAVE EVERY SNIP", () => cfg.Save, v => { cfg.Save = v; changed(); });
            var at = Row(cfg.Target);
            Put(new Key("FOLDER", scale, (s, e) =>
            {
                using (var d = new FolderBrowserDialog { SelectedPath = cfg.Target })
                    if (d.ShowDialog(this) == DialogResult.OK) { cfg.Folder = d.SelectedPath; rows[at] = new KeyValuePair<string, int>(cfg.Target, rows[at].Value); changed(); Invalidate(); }
            }, true));
            Toggle("UPDATE AUTOMATICALLY", () => cfg.AutoUpdate, v => { cfg.AutoUpdate = v; changed(); });
            Row("VERSION " + Updater.Now);
            update = Put(new Key("CHECK FOR UPDATE", scale, (s, e) => updateClick(), true));
            ClientSize = new Size(Px(560), y + Px(8));
            Location = new Point(work.X + (work.Width - Width) / 2, work.Y + (work.Height - Height) / 2);
        }

        int Px(float v) { return (int)Math.Round(v * scale); }
        int Row(string text) { rows.Add(new KeyValuePair<string, int>(text, y)); y += Px(42); return rows.Count - 1; }

        Key Put(Key k)
        {
            k.Location = new Point(Px(544) - k.Width, rows[rows.Count - 1].Value);
            Controls.Add(k);
            return k;
        }

        void Toggle(string text, Func<bool> get, Action<bool> set)
        {
            Row(text);
            Key k = null;
            void Show() { k.Text = get() ? "ON" : "OFF"; k.On = get(); }
            k = new Key("OFF", scale, (s, e) => { set(!get()); Show(); }, true) { AccessibleName = text };
            k.Width = Px(70);
            Show();
            Put(k);
        }

        public void Update(string text)
        {
            update.Text = text;
            update.Fit(scale);
            update.Left = Px(544) - update.Width;
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.DarkTitle(Handle); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); base.OnKeyDown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            using (var b = new SolidBrush(Look.Ink))
            using (var p = new Pen(Look.Frame) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash })
                for (var i = 0; i < rows.Count; i++)
                {
                    e.Graphics.DrawString(rows[i].Key, font, b, new RectangleF(Px(16), rows[i].Value, Px(410), Px(30)), Look.Left);
                    if (i > 0) e.Graphics.DrawLine(p, Px(16), rows[i].Value - Px(6), Px(544), rows[i].Value - Px(6));
                }
        }

        protected override void Dispose(bool all) { if (all) font.Dispose(); base.Dispose(all); }
    }
}
