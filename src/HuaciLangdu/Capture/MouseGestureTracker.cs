namespace HuaciLangdu.Capture;

internal enum GestureResult
{
    /// <summary>普通点击，不是划词。</summary>
    IgnoreClick,

    /// <summary>按下时落在停止圆点上，整段手势都不算划词。</summary>
    IgnoreStopButton,

    /// <summary>拖拽松开或双击选词。</summary>
    Selection,
}

/// <summary>
/// 判断一次左键手势是不是划词。停止圆点上的按下、松开、拖动一律排除，
/// 并且不改双击锚点——否则点完圆点再点一下会被当成双击，把同一段又读一遍。
/// 归属在按下时记下：圆点随后消失，松开时不再做命中测试。
/// </summary>
internal sealed class MouseGestureTracker
{
    public const int DragThresholdPx = 4;

    private bool _ownedByStopButton;

    public void PointerDown(bool onStopButton) => _ownedByStopButton = onStopButton;

    /// <summary>钩子没命中、但圆点自己的 MouseDown 已经发生时补记。</summary>
    public void ClaimStopButton() => _ownedByStopButton = true;

    public GestureResult PointerUp(
        ScreenPoint down,
        ScreenPoint up,
        ref ScreenPoint lastClick,
        ref long lastClickMs,
        long nowMs,
        int doubleClickMs)
    {
        if (_ownedByStopButton)
        {
            _ownedByStopButton = false;
            return GestureResult.IgnoreStopButton;
        }

        var dragged = Math.Abs(up.X - down.X) > DragThresholdPx
                      || Math.Abs(up.Y - down.Y) > DragThresholdPx;
        var isDouble = lastClickMs != long.MinValue
                       && nowMs - lastClickMs <= doubleClickMs
                       && Math.Abs(up.X - lastClick.X) <= DragThresholdPx
                       && Math.Abs(up.Y - lastClick.Y) <= DragThresholdPx;
        lastClick = up;
        lastClickMs = nowMs;
        return dragged || isDouble ? GestureResult.Selection : GestureResult.IgnoreClick;
    }
}

internal readonly record struct ScreenPoint(int X, int Y);
