using System.Drawing;

namespace HuaciLangdu.Ui;

/// <summary>
/// 停止圆点的位置：默认在主屏工作区右下角，拖动或设置改过的坐标会再夹回可见范围，
/// 避免分辨率变小后跑到屏幕外面。
/// </summary>
internal static class StopButtonPlacement
{
    public const int ButtonSize = 56;
    public const int DragThresholdPx = 4;
    public const int DefaultMargin = 24;

    public static Point DefaultTopLeft(Rectangle workArea, int size = ButtonSize)
    {
        if (workArea.Width <= 0 || workArea.Height <= 0)
            return new Point(0, 0);
        var desired = new Point(
            workArea.Right - size - DefaultMargin,
            workArea.Bottom - size - DefaultMargin);
        return Clamp(desired, workArea, size);
    }

    /// <summary>配置里两个坐标都有才用自定义位置，否则用默认右下角。</summary>
    public static Point Resolve(int? x, int? y, Rectangle workArea, int size = ButtonSize)
    {
        if (x is int px && y is int py)
            return Clamp(new Point(px, py), workArea, size);
        return DefaultTopLeft(workArea, size);
    }

    public static Point Clamp(Point topLeft, Rectangle workArea, int size = ButtonSize)
    {
        if (workArea.Width <= 0 || workArea.Height <= 0)
            return topLeft;
        var maxX = workArea.Right - size;
        var maxY = workArea.Bottom - size;
        if (maxX < workArea.Left) maxX = workArea.Left;
        if (maxY < workArea.Top) maxY = workArea.Top;
        return new Point(
            Math.Clamp(topLeft.X, workArea.Left, maxX),
            Math.Clamp(topLeft.Y, workArea.Top, maxY));
    }

    /// <summary>移动距离超过阈值才算拖拽，否则视为原地单击。</summary>
    public static bool ExceedsDragThreshold(Point down, Point current, int threshold = DragThresholdPx)
    {
        long dx = current.X - down.X;
        long dy = current.Y - down.Y;
        return dx * dx + dy * dy > (long)threshold * threshold;
    }
}
