using HuaciLangdu.Capture;

namespace HuaciLangdu.LogicTests;

public class RereadGuardTests
{
    [Fact]
    public void 停止圆点上的按下松开和拖动_都不算划词_隐藏后松开也不算()
    {
        var tracker = new MouseGestureTracker();
        var last = new ScreenPoint(10, 10);
        var lastMs = 1_000L;

        tracker.PointerDown(onStopButton: true);
        var up = tracker.PointerUp(new ScreenPoint(500, 400), new ScreenPoint(501, 401), ref last, ref lastMs, nowMs: 5_000, doubleClickMs: 500);
        Assert.Equal(GestureResult.IgnoreStopButton, up);
        Assert.Equal(new ScreenPoint(10, 10), last);
        Assert.Equal(1_000L, lastMs);

        tracker.PointerDown(true);
        up = tracker.PointerUp(new ScreenPoint(500, 400), new ScreenPoint(560, 480), ref last, ref lastMs, 6_000, 500);
        Assert.Equal(GestureResult.IgnoreStopButton, up);
        Assert.Equal(new ScreenPoint(10, 10), last);

        // 按下时已记下是圆点；松开时窗口没了，调用方不再命中测试
        tracker.PointerDown(true);
        up = tracker.PointerUp(new ScreenPoint(500, 400), new ScreenPoint(500, 400), ref last, ref lastMs, 7_000, 500);
        Assert.Equal(GestureResult.IgnoreStopButton, up);

        // 钩子坐标没命中，但圆点在自己的 MouseDown 里认领了
        tracker.PointerDown(false);
        tracker.ClaimStopButton();
        up = tracker.PointerUp(new ScreenPoint(200, 200), new ScreenPoint(230, 200), ref last, ref lastMs, 8_000, 500);
        Assert.Equal(GestureResult.IgnoreStopButton, up);
        Assert.Equal(1_000L, lastMs);
    }

    [Fact]
    public void 普通拖拽和双击仍然算划词_圆点手势不会把下一次点击变成双击()
    {
        var tracker = new MouseGestureTracker();
        var last = new ScreenPoint(0, 0);
        var lastMs = long.MinValue;

        tracker.PointerDown(false);
        var result = tracker.PointerUp(new ScreenPoint(0, 0), new ScreenPoint(20, 0), ref last, ref lastMs, 100, 500);
        Assert.Equal(GestureResult.Selection, result);
        Assert.Equal(new ScreenPoint(20, 0), last);

        var anchor = last;
        var anchorMs = lastMs;
        tracker.PointerDown(true);
        result = tracker.PointerUp(new ScreenPoint(800, 800), new ScreenPoint(800, 800), ref last, ref lastMs, 200, 500);
        Assert.Equal(GestureResult.IgnoreStopButton, result);
        Assert.Equal(anchor, last);
        Assert.Equal(anchorMs, lastMs);

        // 紧接着在圆点位置轻轻点一下：离上一次真正划词很远，不是双击，也没拖过 4 像素
        tracker.PointerDown(false);
        result = tracker.PointerUp(new ScreenPoint(800, 800), new ScreenPoint(802, 801), ref last, ref lastMs, 300, 500);
        Assert.Equal(GestureResult.IgnoreClick, result);

        // 这次点击刷新了锚点，紧跟着的第二下才是双击选词
        tracker.PointerDown(false);
        result = tracker.PointerUp(new ScreenPoint(802, 801), new ScreenPoint(803, 801), ref last, ref lastMs, 400, 500);
        Assert.Equal(GestureResult.Selection, result);
    }

    [Fact]
    public void 刚好4像素不算拖拽_再远一像素才算()
    {
        var tracker = new MouseGestureTracker();
        var last = new ScreenPoint(0, 0);
        var lastMs = long.MinValue;

        tracker.PointerDown(false);
        Assert.Equal(GestureResult.IgnoreClick,
            tracker.PointerUp(new ScreenPoint(0, 0), new ScreenPoint(4, 0), ref last, ref lastMs, 10, 500));

        tracker.PointerDown(false);
        Assert.Equal(GestureResult.Selection,
            tracker.PointerUp(new ScreenPoint(0, 0), new ScreenPoint(5, 0), ref last, ref lastMs, 20, 500));
    }

    [Fact]
    public void 停止后迟到的同一段不重读_之后重新划词可以再读()
    {
        var gate = new ReadOnceGate();
        var first = gate.BeginGesture();
        Assert.True(gate.ShouldSpeak("你好", first));
        gate.MarkSpoken("你好");

        // 停止圆点的手势在 UserStop 之前就把抓取排上了（钩子先于窗口过程）
        var late = gate.BeginGesture();
        gate.UserStop();
        gate.SpeechFinished("你好", completed: false);
        Assert.False(gate.ShouldSpeak("你好", late));
        Assert.False(gate.ShouldSpeak("你好", first));

        var again = gate.BeginGesture();
        Assert.True(gate.ShouldSpeak("你好", again));
        gate.MarkSpoken("你好");
        Assert.NotEqual(late, again);
    }

    [Fact]
    public void 自然读完不重读_换一段新的仍然会读()
    {
        var gate = new ReadOnceGate();
        var first = gate.BeginGesture();
        Assert.True(gate.ShouldSpeak("你好", first));
        gate.MarkSpoken("你好");
        gate.SpeechFinished("你好", completed: true);

        var next = gate.BeginGesture();
        Assert.False(gate.ShouldSpeak("你好", next));
        Assert.True(gate.ShouldSpeak("另一句", next));
    }

    [Fact]
    public void Esc停止后没有新划词_不会因为旧代号再读()
    {
        var gate = new ReadOnceGate();
        var id = gate.BeginGesture();
        gate.MarkSpoken("你好");
        gate.UserStop();
        gate.SpeechFinished("你好", completed: false);
        Assert.False(gate.ShouldSpeak("你好", id));

        var fresh = gate.BeginGesture();
        Assert.True(gate.ShouldSpeak("你好", fresh));
    }
}
