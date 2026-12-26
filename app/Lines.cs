// --== TEXT LINES IN PIXELS ==--
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace SnippingTool
{
    // -= Two small models that run on the PC: one finds lines of text, one reads a line =-
    class Lines : IDisposable
    {
        // --== VARIABLES ==--
        const int Edge = 32, Tall = 48, Tile = 736, Rim = 64;
        readonly InferenceSession find, read;
        readonly string[] letters;

        class Box { public int L, T, R, B; public string Text; public float Sure; public int High => B - T; }

        public Lines(string finder, string reader)
        {
            using (var o = new SessionOptions { EnableCpuMemArena = false })
            {
                find = new InferenceSession(finder, o);
                read = new InferenceSession(reader, o);
            }
            letters = read.ModelMetadata.CustomMetadataMap["character"].Split('\n');
        }

        // -= Pixels are blue, green, red with no gaps between rows =-
        public string Read(byte[] pixels, int w, int h)
        {
            var boxes = Find(pixels, w, h);
            foreach (var b in boxes) b.Text = ReadLine(pixels, w, b);
            var rows = new List<List<Box>>();
            foreach (var b in boxes.Where(x => x.Text != null && (boxes.Count < 4 || !IsIcon(x))).OrderBy(x => x.T + x.B))
            {
                var row = rows.LastOrDefault();
                if (row == null || Math.Min(row[0].B, b.B) - Math.Max(row[0].T, b.T) < 0.5 * Math.Min(row[0].High, b.High)) rows.Add(row = new List<Box>());
                row.Add(b);
            }
            return string.Join(Environment.NewLine, rows.Select(r => string.Join(" ", r.OrderBy(b => b.L).Select(b => b.Text))));
        }

        // -= On a busy screen, a lone letter or an unsure scrap is a picture =-
        static bool IsIcon(Box b)
        {
            if (b.Text.Length == 1) return char.IsLetter(b.Text[0]) || b.Text[0] > 0x7F || (char.IsDigit(b.Text[0]) && b.Sure < 0.9f);
            return b.Text.Length == 2 && b.Sure < 0.8f;
        }

        // --== FIND ==--
        List<Box> Find(byte[] p, int w, int h)
        {
            var zoom = w * (long)h < 1500000 ? 2f : w * (long)h < 2500000 ? 1.5f : 1f;
            int W = ((int)(w * zoom) + 2 * Edge + 31) / 32 * 32, H = ((int)(h * zoom) + 2 * Edge + 31) / 32 * 32;
            var map = new float[W * H];
            for (var ty = 0; ty == 0 || ty + 2 * Rim < H; ty += Tile - 2 * Rim)
                for (var tx = 0; tx == 0 || tx + 2 * Rim < W; tx += Tile - 2 * Rim)
                    Look(p, w, h, zoom, map, W, H, tx, ty);

            var list = new List<Box>();
            var stack = new Stack<int>();
            for (var i = 0; i < map.Length; i++)
            {
                if (map[i] <= 0.3f) continue;
                int l = W, t = H, rt = 0, bt = 0, count = 0;
                double sum = 0;
                void Take(int at) { count++; sum += map[at]; map[at] = 0; stack.Push(at); }
                Take(i);
                while (stack.Count > 0)
                {
                    int at = stack.Pop(), x = at % W, y = at / W;
                    l = Math.Min(l, x); rt = Math.Max(rt, x + 1); t = Math.Min(t, y); bt = Math.Max(bt, y + 1);
                    for (var ny = Math.Max(0, y - 1); ny <= Math.Min(H - 1, y + 1); ny++)
                        for (var nx = Math.Max(0, x - 1); nx <= Math.Min(W - 1, x + 1); nx++)
                            if (map[ny * W + nx] > 0.3f) Take(ny * W + nx);
                }
                if (count < 12 || sum / count < 0.5) continue;
                var grow = (rt - l) * (bt - t) * 0.8 / (rt - l + bt - t);
                var b = new Box
                {
                    L = Math.Max(0, (int)Math.Floor((l - grow - Edge) / zoom)),
                    T = Math.Max(0, (int)Math.Floor((t - grow - Edge) / zoom)),
                    R = Math.Min(w, (int)Math.Ceiling((rt + grow - Edge) / zoom)),
                    B = Math.Min(h, (int)Math.Ceiling((bt + grow - Edge) / zoom))
                };
                if (b.R - b.L > 2 && b.High > 4) list.Add(b);
            }
            return list;
        }

        // -= One tile at a time keeps memory low; the rim gives each tile its surroundings =-
        void Look(byte[] p, int w, int h, float zoom, float[] map, int W, int H, int left, int top)
        {
            int tw = Math.Min(Tile, W - left), th = Math.Min(Tile, H - top);
            var data = new float[3 * tw * th];
            for (var y = 0; y < th; y++)
                for (var x = 0; x < tw; x++)
                {
                    float sx = Math.Max(0, Math.Min(w - 1, (left + x - Edge + 0.5f) / zoom - 0.5f)), sy = Math.Max(0, Math.Min(h - 1, (top + y - Edge + 0.5f) / zoom - 0.5f));
                    Put(data, y * tw + x, tw * th, p, w, h, sx, sy);
                }
            float[] part;
            using (var r = find.Run(new[] { NamedOnnxValue.CreateFromTensor("x", new DenseTensor<float>(data, new[] { 1, 3, th, tw })) })) part = r.First().AsTensor<float>().ToArray();
            int x0 = left == 0 ? 0 : Rim, y0 = top == 0 ? 0 : Rim;
            for (var y = y0; y < th; y++) Array.Copy(part, y * tw + x0, map, (top + y) * W + left + x0, tw - x0);
        }

        // --== READ ==--
        string ReadLine(byte[] p, int stride, Box b)
        {
            int w = b.R - b.L, h = b.High, W = Math.Max(Tall, (int)Math.Ceiling(w * Tall / (double)h));
            var part = new byte[w * h * 3];
            for (var y = 0; y < h; y++) Buffer.BlockCopy(p, ((b.T + y) * stride + b.L) * 3, part, y * w * 3, w * 3);
            while (h >= Tall * 2) { part = Half(part, w, h); w /= 2; h /= 2; }
            var data = new float[3 * W * Tall];
            for (var y = 0; y < Tall; y++)
                for (var x = 0; x < W; x++)
                {
                    float sx = Math.Max(0, Math.Min(w - 1, (x + 0.5f) * h / Tall - 0.5f)), sy = Math.Max(0, Math.Min(h - 1, (y + 0.5f) * h / Tall - 0.5f));
                    Put(data, y * W + x, W * Tall, part, w, h, sx, sy);
                }
            float[] odds;
            int kinds;
            using (var r = read.Run(new[] { NamedOnnxValue.CreateFromTensor("x", new DenseTensor<float>(data, new[] { 1, 3, Tall, W })) }))
            {
                var t = r.First().AsTensor<float>();
                kinds = t.Dimensions[2];
                odds = t.ToArray();
            }
            var text = new StringBuilder();
            int last = 0, count = 0;
            float sum = 0;
            for (var i = 0; i < odds.Length; i += kinds)
            {
                var best = 0;
                for (var k = 1; k < kinds; k++) if (odds[i + k] > odds[i + best]) best = k;
                if (best != 0 && best != last) { text.Append(best <= letters.Length ? letters[best - 1] : " "); sum += odds[i + best]; count++; }
                last = best;
            }
            var line = Regex.Replace(text.ToString().Trim(), @"(?<=\p{L})×|×(?=\p{L})", "x");
            line = Regex.Replace(line, @"[.…]{2,}$", "...");
            b.Sure = count == 0 ? 0 : sum / count;
            return line.Length == 0 || b.Sure < 0.5f ? null : line;
        }

        // --== PIXELS ==--
        static byte[] Half(byte[] p, int w, int h)
        {
            int W = w / 2, H = h / 2;
            var to = new byte[W * H * 3];
            for (var y = 0; y < H; y++)
                for (var x = 0; x < W; x++)
                    for (var c = 0; c < 3; c++)
                    {
                        var at = (2 * y * w + 2 * x) * 3 + c;
                        to[(y * W + x) * 3 + c] = (byte)((p[at] + p[at + 3] + p[at + w * 3] + p[at + w * 3 + 3]) / 4);
                    }
            return to;
        }

        // -= One smooth sample, scaled to -1..1 =-
        static void Put(float[] to, int at, int plane, byte[] p, int w, int h, float x, float y)
        {
            int x0 = (int)x, y0 = (int)y, x1 = Math.Min(w - 1, x0 + 1), y1 = Math.Min(h - 1, y0 + 1);
            float fx = x - x0, fy = y - y0;
            int a = (y0 * w + x0) * 3, b = (y0 * w + x1) * 3, c = (y1 * w + x0) * 3, d = (y1 * w + x1) * 3;
            for (var i = 0; i < 3; i++) to[at + i * plane] = ((p[a + i] * (1 - fx) + p[b + i] * fx) * (1 - fy) + (p[c + i] * (1 - fx) + p[d + i] * fx) * fy) / 127.5f - 1;
        }

        public void Dispose() { find.Dispose(); read.Dispose(); }
    }
}
