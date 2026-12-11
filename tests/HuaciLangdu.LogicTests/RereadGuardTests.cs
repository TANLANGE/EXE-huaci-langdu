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
        gate.MarkSpoken("你好", first);

        // 停止圆点的手势在 UserStop 之前就把抓取排上了（钩子先于窗口过程）
        var late = gate.BeginGesture();
        gate.UserStop();
        gate.SpeechFinished("你好", completed: false);
        Assert.False(gate.ShouldSpeak("你好", late));
        Assert.False(gate.ShouldSpeak("你好", first));

        var again = gate.BeginGesture();
        Assert.True(gate.ShouldSpeak("你好", again));
        gate.MarkSpoken("你好", first);
        Assert.NotEqual(late, again);
    }

    [Fact]
    public void 自然读完后没有新操作_同一代号再来也不重读()
    {
        var gate = new ReadOnceGate();
        var first = gate.BeginGesture();
        Assert.True(gate.ShouldSpeak("你好", first));
        gate.MarkSpoken("你好", first);
        gate.SpeechFinished("你好", completed: true);

        // 没有新的划词、快捷键或复制：同一个抓取结果再来一次，不读
        Assert.False(gate.ShouldSpeak("你好", first));
    }

    [Fact]
    public void 自然读完后重新划词或按快捷键_同一段可以再读()
    {
        var gate = new ReadOnceGate();
        var first = gate.BeginGesture();
        Assert.True(gate.ShouldSpeak("你好", first));
        gate.MarkSpoken("你好", first);
        gate.SpeechFinished("你好", completed: true);

        var again = gate.BeginGesture();
        Assert.True(gate.ShouldSpeak("你好", again));
        gate.MarkSpoken("你好", again);
        gate.SpeechFinished("你好", completed: true);

        // 再来一次新操作，仍然可以再读
        var third = gate.BeginGesture();
        Assert.True(gate.ShouldSpeak("你好", third));
    }

    [Fact]
    public void 换一段新的_不论新旧代号仍然会读()
    {
        var gate = new ReadOnceGate();
        var first = gate.BeginGesture();
        gate.MarkSpoken("你好", first);
        gate.SpeechFinished("你好", completed: true);

        var next = gate.BeginGesture();
        Assert.True(gate.ShouldSpeak("另一句", next));
    }

    [Fact]
    public void 停止后没有新操作_同一代号再来也不重读()
    {
        var gate = new ReadOnceGate();
        var id = gate.BeginGesture();
        gate.MarkSpoken("你好", id);
        gate.UserStop();
        gate.SpeechFinished("你好", completed: false);
        Assert.False(gate.ShouldSpeak("你好", id));
    }

    [Fact]
    public void 朗读中又安排了一次抓取_先回来的读了_后回来的较早代号不重读()
    {
        var gate = new ReadOnceGate();
        var a = gate.BeginGesture();
        var b = gate.BeginGesture();
        Assert.True(gate.ShouldSpeak("你好", b));
        gate.MarkSpoken("你好", b);
        // a 比已经开口的 b 更早，属于迟到结果
        Assert.False(gate.ShouldSpeak("你好", a));
    }

    [Fact]
    public void 用户真的又复制一次同一段_自然读完后和停掉后都可以再读()
    {
        var gate = new ReadOnceGate();
        var echo = new ClipboardEchoFilter();

        var first = gate.BeginGesture();
        gate.MarkSpoken("你好", first);
        gate.SpeechFinished("你好", completed: true);

        // 用户再复制一次：序列号是新的，不是程序写的
        Assert.False(echo.IsSelfWrite(42));
        var copy1 = gate.BeginGesture();
        Assert.True(gate.ShouldSpeak("你好", copy1));
        gate.MarkSpoken("你好", copy1);

        gate.UserStop();
        gate.SpeechFinished("你好", completed: false);
        Assert.False(echo.IsSelfWrite(43));
        var copy2 = gate.BeginGesture();
        Assert.True(gate.ShouldSpeak("你好", copy2));
    }

    [Fact]
    public void 程序还原剪贴板引起的变化_不算新复制()
    {
        var echo = new ClipboardEchoFilter();
        var port = new SelfWriteTrackingPort(new FakeClipboard { Sequence = 10, Text = "你好" }, echo);

        echo.BeginSelfCapture();
        port.SendCtrlC();            // 模拟复制：序列号 11
        Assert.True(echo.IsSelfWrite(11));
        port.Restore("旧内容");      // 还原：序列号 12
        echo.EndSelfCapture();

        Assert.True(echo.IsSelfWrite(11));
        Assert.True(echo.IsSelfWrite(12));
        // 之后用户真的复制：序列号 13，算新操作
        Assert.False(echo.IsSelfWrite(13));
    }

    [Fact]
    public void 模拟复制的内容稍后才落地_借取过程中也不算新复制()
    {
        var echo = new ClipboardEchoFilter();
        var fake = new FakeClipboard { Sequence = 20, Text = "你好", DelayCopy = true };
        var port = new SelfWriteTrackingPort(fake, echo);

        echo.BeginSelfCapture();
        port.SendCtrlC();
        fake.Land();                 // 目标程序稍后才放进剪贴板：序列号 21
        Assert.True(echo.IsSelfWrite(21));
        echo.EndSelfCapture();
        Assert.False(echo.IsSelfWrite(22));
    }

    private sealed class FakeClipboard : IClipboardPort
    {
        public uint Sequence;
        public string? Text;
        public bool DelayCopy;
        public uint SequenceNumber => Sequence;
        public bool CtrlHeld => false;
        public object? Backup() => Text;
        public void Restore(object backup) { Sequence++; Text = backup as string; }
        public string? ReadText() => Text;
        public void SendCtrlC() { if (!DelayCopy) { Sequence++; } }
        public void Land() { Sequence++; }
    }

    [Fact]
    public void Esc停止后没有新划词_不会因为旧代号再读()
    {
        var gate = new ReadOnceGate();
        var id = gate.BeginGesture();
        gate.MarkSpoken("你好", id);
        gate.UserStop();
        gate.SpeechFinished("你好", completed: false);
        Assert.False(gate.ShouldSpeak("你好", id));

        var fresh = gate.BeginGesture();
        Assert.True(gate.ShouldSpeak("你好", fresh));
    }
}
