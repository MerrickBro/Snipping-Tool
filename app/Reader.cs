// --== TEXT IN A PICTURE ==--
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace SnippingTool
{
    static class Reader
    {
        // -= The reader built into Windows; null when it has no language installed =-
        public static async Task<string> Read(Bitmap snip)
        {
            var engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null)
            {
                var any = OcrEngine.AvailableRecognizerLanguages.FirstOrDefault();
                if (any == null) return null;
                engine = OcrEngine.TryCreateFromLanguage(any);
            }
            using (var big = Enlarge(snip, (int)OcrEngine.MaxImageDimension))
            {
                var d = big.LockBits(new Rectangle(Point.Empty, big.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                var bytes = new byte[d.Stride * d.Height];
                Marshal.Copy(d.Scan0, bytes, 0, bytes.Length);
                big.UnlockBits(d);
                using (var picture = SoftwareBitmap.CreateCopyFromBuffer(bytes.AsBuffer(), BitmapPixelFormat.Bgra8, big.Width, big.Height, BitmapAlphaMode.Ignore))
                    return string.Join(Environment.NewLine, (await engine.RecognizeAsync(picture)).Lines.Select(l => l.Text));
            }
        }

        // -= Screen text is small for the reader, so double it and leave a margin =-
        static Bitmap Enlarge(Bitmap b, int most)
        {
            const int edge = 24;
            var zoom = Math.Min(2f, (most - 2 * edge) / (float)Math.Max(b.Width, b.Height));
            int w = Math.Max(1, (int)(b.Width * zoom)), h = Math.Max(1, (int)(b.Height * zoom));
            var to = new Bitmap(w + 2 * edge, h + 2 * edge, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(to))
            {
                var back = b.GetPixel(0, 0);
                g.Clear(back.A == 0 ? Color.White : back);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(b, new Rectangle(edge, edge, w, h));
            }
            return to;
        }
    }
}
