// --== SETTINGS, FILES, CLIPBOARD ==--
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace SnippingTool
{
    class Settings
    {
        public bool Save = true, Thumbnail = true, AutoUpdate = true, PrintScreen, OverAdmin;
        public string Folder;
        public Mode Mode;

        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MerrickBro", "Snipping-Tool");
        static readonly string Where = Path.Combine(Dir, "settings.json");
        public string Target => string.IsNullOrEmpty(Folder) ? Native.Screenshots() : Folder;

        // -= Read by hand: the JSON library would slow every snip down =-
        public static Settings Read()
        {
            var s = new Settings();
            try
            {
                var text = File.ReadAllText(Where);
                bool Flag(string name, bool other) { var m = Regex.Match(text, "\"" + name + "\":(true|false)"); return m.Success ? m.Groups[1].Value == "true" : other; }
                s.Save = Flag("Save", s.Save);
                s.Thumbnail = Flag("Thumbnail", s.Thumbnail);
                s.AutoUpdate = Flag("AutoUpdate", s.AutoUpdate);
                s.PrintScreen = Flag("PrintScreen", s.PrintScreen);
                s.OverAdmin = Flag("OverAdmin", s.OverAdmin);
                var folder = Regex.Match(text, "\"Folder\":\"((?:[^\"\\\\]|\\\\.)*)\"");
                if (folder.Success) s.Folder = Regex.Unescape(folder.Groups[1].Value);
                var mode = Regex.Match(text, "\"Mode\":([0-3])\\b");
                if (mode.Success) s.Mode = (Mode)int.Parse(mode.Groups[1].Value);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { }
            return s;
        }

        public void Write()
        {
            string Flag(bool b) => b ? "true" : "false";
            var folder = Folder == null ? "null" : "\"" + Folder.Replace("\\", "\\\\") + "\"";
            var text = "{\"Save\":" + Flag(Save) + ",\"Thumbnail\":" + Flag(Thumbnail) + ",\"AutoUpdate\":" + Flag(AutoUpdate) + ",\"PrintScreen\":" + Flag(PrintScreen) + ",\"OverAdmin\":" + Flag(OverAdmin) + ",\"Folder\":" + folder + ",\"Mode\":" + (int)Mode + "}";
            try { Directory.CreateDirectory(Dir); File.WriteAllText(Where, text); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }
    }

    // --== LAST AREA ==--
    static class Last
    {
        static readonly string Where = Path.Combine(Settings.Dir, "last.txt");

        public static void Write(Rectangle r, bool text)
        {
            try { Directory.CreateDirectory(Settings.Dir); File.WriteAllText(Where, r.X + "," + r.Y + "," + r.Width + "," + r.Height + "," + (text ? 1 : 0)); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        public static Rectangle Read(out bool text)
        {
            text = false;
            try
            {
                var n = Array.ConvertAll(File.ReadAllText(Where).Split(','), int.Parse);
                if (n.Length != 5) return Rectangle.Empty;
                text = n[4] == 1;
                return new Rectangle(n[0], n[1], n[2], n[3]);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException || e is OverflowException) { return Rectangle.Empty; }
        }
    }

    static class Store
    {
        public static byte[] Png(Bitmap b) { using (var m = new MemoryStream()) { b.Save(m, ImageFormat.Png); return m.ToArray(); } }

        // -= Write under the date and time, never over an older snip =-
        public static string Save(byte[] png, string dir)
        {
            Directory.CreateDirectory(dir);
            var name = Path.Combine(dir, "Snip " + DateTime.Now.ToString("yyyy-MM-dd HHmmss"));
            for (var i = 1; ; i++)
            {
                var file = name + (i == 1 ? "" : " (" + i + ")") + ".png";
                try { using (var f = new FileStream(file, FileMode.CreateNew)) f.Write(png, 0, png.Length); return file; }
                catch (IOException) when (File.Exists(file)) { }
            }
        }

        public static bool Copy(string text)
        {
            try { Clipboard.SetDataObject(new DataObject(DataFormats.UnicodeText, text), true, 10, 60); return true; }
            catch (ExternalException) { return false; }
        }

        // -= PNG keeps see-through parts, the plain bitmap is for older programs =-
        public static bool Copy(Bitmap b, byte[] png)
        {
            using (var flat = new Bitmap(b.Width, b.Height, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(flat)) { g.Clear(Color.White); g.DrawImage(b, new Rectangle(Point.Empty, b.Size)); }
                var d = new DataObject();
                d.SetData("PNG", false, new MemoryStream(png));
                d.SetData(DataFormats.Bitmap, true, flat);
                try { Clipboard.SetDataObject(d, true, 10, 60); return true; }
                catch (ExternalException) { return false; }
            }
        }
    }
}
