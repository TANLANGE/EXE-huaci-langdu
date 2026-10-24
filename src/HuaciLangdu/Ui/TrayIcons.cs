namespace HuaciLangdu.Ui;

/// <summary>运行时画托盘图标：常态蓝喇叭，朗读中绿色带音符。</summary>
internal static class TrayIcons
{
    public static Icon Create(bool speaking)
    {
        var size = 32; // 高分屏用 32，任务栏会缩放
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            var body = speaking ? Color.FromArgb(52, 199, 89) : Color.FromArgb(74, 144, 217);
            using var brush = new SolidBrush(body);
            using var pen = new Pen(body, 2.4f);

            // 喇叭本体：小方块 + 三角
            var box = new RectangleF(5, 11, 8, 10);
            g.FillRectangle(brush, box);
            var tri = new[] { new Point(13, 11), new Point(21, 5), new Point(21, 27), new Point(13, 21) };
            g.FillPolygon(brush, tri);

            // 声波弧线
            g.DrawArc(pen, 19, 9, 10, 14, -55, 110);
            if (speaking)
            {
                // 朗读中：再加一道弧 + 音符点
                g.DrawArc(pen, 23, 5, 14, 22, -60, 120);
                using var note = new SolidBrush(Color.White);
                g.FillEllipse(note, 2, 3, 5, 5);
                g.FillRectangle(note, 6, 3, 1.6f, 10);
            }
            else
            {
                g.DrawArc(pen, 23, 5, 14, 22, -60, 120);
            }
        }
        var hIcon = bmp.GetHicon();
        try
        {
            return Icon.FromHandle(hIcon);
        }
        finally
        {
            // Icon.FromHandle 不拥有句柄，这里不 DestroyIcon 会在任务栏留残影；
            // 交给系统清理即可（进程退出回收）。
        }
    }
}
