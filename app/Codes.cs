// --== QR CODE IN A PICTURE ==--
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using ZXing;

namespace SnippingTool
{
    static class Codes
    {
        // -= What the code says, or null when there is none =-
        public static string Read(Bitmap snip) { return Read(snip, out _); }

        // -= Main is true when the code fills a good part of the snip =-
        public static string Read(Bitmap snip, out bool main)
        {
            main = false;
            int w = snip.Width, h = snip.Height;
            var bytes = new byte[w * h * 4];
            var d = snip.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            for (var y = 0; y < h; y++) Marshal.Copy(d.Scan0 + y * d.Stride, bytes, y * w * 4, w * 4);
            snip.UnlockBits(d);
            var reader = new BarcodeReaderGeneric();
            reader.Options.PossibleFormats = new List<BarcodeFormat> { BarcodeFormat.QR_CODE };
            reader.Options.TryHarder = true;
            reader.Options.TryInverted = true;
            var found = reader.Decode(new RGBLuminanceSource(bytes, w, h, RGBLuminanceSource.BitmapFormat.BGRA32));
            if (string.IsNullOrEmpty(found?.Text)) return null;
            var p = found.ResultPoints.Where(x => x != null).ToList();
            main = (p.Max(x => x.X) - p.Min(x => x.X)) * (p.Max(x => x.Y) - p.Min(x => x.Y)) > 0.12f * w * h;
            return found.Text;
        }

        // -= Only web links open, anything else is just text =-
        public static bool IsLink(string text)
        {
            return Uri.TryCreate(text, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);
        }
    }
}
