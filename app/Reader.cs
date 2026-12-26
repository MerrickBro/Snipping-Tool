// --== TEXT IN A PICTURE ==--
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace SnippingTool
{
    static class Reader
    {
        public static string Read(Bitmap snip)
        {
            int w = snip.Width, h = snip.Height;
            var pixels = new byte[w * h * 3];
            using (var flat = new Bitmap(w, h, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(flat)) { g.Clear(Color.White); g.DrawImage(snip, new Rectangle(0, 0, w, h)); }
                var d = flat.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                for (var y = 0; y < h; y++) Marshal.Copy(d.Scan0 + y * d.Stride, pixels, y * w * 3, w * 3);
                flat.UnlockBits(d);
            }
            var dir = AppDomain.CurrentDomain.BaseDirectory;
            using (var lines = new Lines(Path.Combine(dir, "find.onnx"), Path.Combine(dir, "read.onnx"))) return lines.Read(pixels, w, h);
        }
    }
}
