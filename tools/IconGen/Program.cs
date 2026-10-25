using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace IconGen;

/// <summary>生成划词朗读的多尺寸 .ico（与托盘图标同一套视觉：蓝渐变圆角方块+白喇叭+声波）。</summary>
internal static class Program
{
    private static Graphics NewGraphics(Bitmap bmp)
    {
        var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);
        return g;
    }

    private static GraphicsPath RoundedRect(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        var d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private static Bitmap Draw(int s)
    {
        var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb);
        using var g = NewGraphics(bmp);
        var f = s;

        // 圆角方块背景（蓝色渐变）
        var rect = new RectangleF(f * 0.02f, f * 0.02f, f * 0.96f, f * 0.96f);
        using (var path = RoundedRect(rect, f * 0.20f))
        using (var brush = new LinearGradientBrush(new Rectangle(0, 0, s, s),
            Color.FromArgb(96, 168, 242), Color.FromArgb(43, 110, 186), LinearGradientMode.Vertical))
            g.FillPath(brush, path);

        // 白色喇叭（小方块 + 扬声器三角）
        using (var white = new SolidBrush(Color.White))
        {
            g.FillRectangle(white, f * 0.20f, f * 0.375f, f * 0.20f, f * 0.25f);
            var tri = new[]
            {
                new PointF(f * 0.40f, f * 0.30f), new PointF(f * 0.60f, f * 0.155f),
                new PointF(f * 0.60f, f * 0.845f), new PointF(f * 0.40f, f * 0.70f),
            };
            g.FillPolygon(white, tri);
        }

        // 声波
        using var pen = new Pen(Color.White, Math.Max(1f, f * 0.055f))
        {
            StartCap = LineCap.Round, EndCap = LineCap.Round,
        };
        var cx = f * 0.585f;
        var cy = f * 0.5f;
        g.DrawArc(pen, cx - f * 0.145f, cy - f * 0.145f, f * 0.29f, f * 0.29f, -55, 110);
        if (s >= 32)
            g.DrawArc(pen, cx - f * 0.245f, cy - f * 0.245f, f * 0.49f, f * 0.49f, -58, 116);

        return bmp;
    }

    private static byte[] EncodePng(Bitmap b)
    {
        using var ms = new MemoryStream();
        b.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    /// <summary>32 位 BMP 条目 + AND 掩码（小尺寸用，兼容性最好）。</summary>
    private static byte[] EncodeBmpEntry(Bitmap b)
    {
        var w = b.Width;
        var h = b.Height;
        var bd = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var rows = new List<byte[]>();
        var strideMask = (w + 31) / 32 * 4;
        var mask = new byte[strideMask * h];
        for (var y = h - 1; y >= 0; y--)
        {
            var row = new byte[w * 4];
            Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), row, 0, w * 4);
            for (var x = 0; x < w; x++)
            {
                if (row[x * 4 + 3] < 128)
                    mask[(h - 1 - y) * strideMask + x / 8] |= (byte)(1 << (7 - x % 8));
            }
            rows.Add(row);
        }
        b.UnlockBits(bd);

        using var ms = new MemoryStream();
        using var wr = new BinaryWriter(ms);
        wr.Write(40);
        wr.Write(w);
        wr.Write(h * 2);
        wr.Write((short)1);
        wr.Write((short)32);
        wr.Write(0); // biCompression = BI_RGB
        wr.Write(w * h * 4 + mask.Length);
        wr.Write(0);
        wr.Write(0);
        wr.Write(0);
        wr.Write(0);
        foreach (var row in rows) wr.Write(row);
        wr.Write(mask);
        wr.Flush();
        return ms.ToArray();
    }

    private static void Build(string icoPath)
    {
        var entries = new List<(int Size, byte[] Data)>();
        foreach (var s in new[] { 16, 24, 32, 48, 64, 128 })
        {
            using var b = Draw(s);
            entries.Add((s, EncodeBmpEntry(b)));
        }
        using (var b = Draw(256))
            entries.Add((256, EncodePng(b)));

        using var fs = new FileStream(icoPath, FileMode.Create);
        using var w = new BinaryWriter(fs);
        w.Write((short)0);
        w.Write((short)1);
        w.Write((short)entries.Count);
        var offset = 6 + 16 * entries.Count;
        foreach (var e in entries)
        {
            w.Write((byte)(e.Size == 256 ? 0 : e.Size));
            w.Write((byte)(e.Size == 256 ? 0 : e.Size));
            w.Write((byte)0);
            w.Write((byte)0);
            w.Write((short)1);
            w.Write((short)32);
            w.Write(e.Data.Length);
            w.Write(offset);
            offset += e.Data.Length;
        }
        foreach (var e in entries) w.Write(e.Data);
        w.Flush();
    }

    private static void Previews(string dir)
    {
        Directory.CreateDirectory(dir);
        using var big = Draw(256);
        big.Save(Path.Combine(dir, "icon-256.png"), ImageFormat.Png);

        using var strip = new Bitmap(380, 110);
        using (var g = Graphics.FromImage(strip))
        {
            g.Clear(Color.FromArgb(245, 245, 247));
            var x = 24;
            foreach (var s in new[] { 64, 48, 32, 16 })
            {
                using var b = Draw(s);
                g.DrawImage(b, x, 23, s, s);
                x += s + 28;
            }
        }
        strip.Save(Path.Combine(dir, "icon-sizes.png"), ImageFormat.Png);
    }

    private static void Main(string[] args)
    {
        var root = args.Length > 0 ? args[0] : ".";
        Build(Path.Combine(root, "src", "HuaciLangdu", "app.ico"));
        Previews(Path.Combine(root, "docs"));
        Console.WriteLine("icon generated");
    }
}
