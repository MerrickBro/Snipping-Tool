// --== SETTINGS, FILES, CLIPBOARD ==--
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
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

        public static Settings Read()
        {
            try { return new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(Where)) ?? new Settings(); }
            catch (Exception) { return new Settings(); }
        }

        public void Write()
        {
            try { Directory.CreateDirectory(Dir); File.WriteAllText(Where, new JavaScriptSerializer().Serialize(this)); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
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
