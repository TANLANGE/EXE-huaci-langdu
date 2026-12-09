using System.Drawing;
using HuaciLangdu.Capture;
using HuaciLangdu.Config;
using HuaciLangdu.Ui;

namespace HuaciLangdu.LogicTests;

public class StopButtonAndHotkeyTests
{
    private static readonly Rectangle Work = new(0, 0, 1920, 1080);

    [Fact]
    public void 默认位置在主屏工作区右下角内侧()
    {
        var p = StopButtonPlacement.DefaultTopLeft(Work);
        Assert.Equal(1920 - StopButtonPlacement.ButtonSize - StopButtonPlacement.DefaultMargin, p.X);
        Assert.Equal(1080 - StopButtonPlacement.ButtonSize - StopButtonPlacement.DefaultMargin, p.Y);
        Assert.True(p.X >= Work.Left && p.X + StopButtonPlacement.ButtonSize <= Work.Right);
        Assert.True(p.Y >= Work.Top && p.Y + StopButtonPlacement.ButtonSize <= Work.Bottom);
    }

    [Fact]
    public void 坐标超出工作区时夹回可见范围()
    {
        var size = StopButtonPlacement.ButtonSize;
        var p = StopButtonPlacement.Clamp(new Point(5000, -20), Work, size);
        Assert.Equal(Work.Right - size, p.X);
        Assert.Equal(Work.Top, p.Y);

        var shrunk = new Rectangle(0, 0, 1280, 720);
        var afterResize = StopButtonPlacement.Resolve(2000, 2000, shrunk, size);
        Assert.Equal(1280 - size, afterResize.X);
        Assert.Equal(720 - size, afterResize.Y);
    }

    [Fact]
    public void 工作区不在原点时仍夹在这块区域里()
    {
        var area = new Rectangle(100, 40, 800, 600);
        var p = StopButtonPlacement.Clamp(new Point(0, 0), area);
        Assert.Equal(100, p.X);
        Assert.Equal(40, p.Y);
        var far = StopButtonPlacement.Clamp(new Point(9999, 9999), area);
        Assert.Equal(area.Right - StopButtonPlacement.ButtonSize, far.X);
        Assert.Equal(area.Bottom - StopButtonPlacement.ButtonSize, far.Y);
    }

    [Fact]
    public void 屏幕比按钮还小时贴在左上角()
    {
        var p = StopButtonPlacement.Clamp(new Point(10, 10), new Rectangle(0, 0, 20, 16));
        Assert.Equal(0, p.X);
        Assert.Equal(0, p.Y);
    }

    [Fact]
    public void 只有一个坐标时用默认位置而不是半套自定义()
    {
        var custom = StopButtonPlacement.Resolve(30, null, Work);
        var fallback = StopButtonPlacement.DefaultTopLeft(Work);
        Assert.Equal(fallback, custom);
        var both = StopButtonPlacement.Resolve(30, 40, Work);
        Assert.Equal(new Point(30, 40), both);
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(4, 0, false)]
    [InlineData(3, 3, true)]
    [InlineData(5, 0, true)]
    [InlineData(-6, 1, true)]
    public void 拖拽阈值_超过才算拖(int dx, int dy, bool drag)
    {
        var down = new Point(100, 100);
        Assert.Equal(drag, StopButtonPlacement.ExceedsDragThreshold(down, new Point(100 + dx, 100 + dy)));
    }

    [Fact]
    public void 原地点击算停止_拖开再松开不算停止()
    {
        var tracker = new DragClickTracker();
        tracker.OnDown(new Point(10, 10));
        Assert.False(tracker.OnMove(new Point(12, 11)));
        Assert.True(tracker.OnUp(out var dragged));
        Assert.False(dragged);

        tracker.OnDown(new Point(0, 0));
        Assert.True(tracker.OnMove(new Point(20, 3)));
        Assert.True(tracker.IsDragEngaged);
        Assert.False(tracker.OnUp(out dragged));
        Assert.True(dragged);

        Assert.False(tracker.OnUp(out _));
    }

    [Fact]
    public void 缺少修饰键时拒绝_不产生新快捷键()
    {
        Assert.False(HotkeyInput.TryFromKey(false, false, false, "A", out var hotkey, out var hint));
        Assert.Equal("", hotkey);
        Assert.Equal(HotkeyInput.NeedModifierHint, hint);
        Assert.False(HotkeyInput.TryFromKey(true, false, false, "ControlKey", out _, out var ignored));
        Assert.Equal("", ignored);
    }

    [Fact]
    public void 冲突时保留新快捷键_只标红不要求更换()
    {
        const string previous = "Ctrl+Shift+Space";
        Assert.True(HotkeyInput.TryFromKey(true, false, true, "F8", out var proposed, out _));
        Assert.Equal("Ctrl+Alt+F8", proposed);

        var saved = proposed;
        var (hint, red) = HotkeyInput.Describe(HotkeyBindStatus.Conflict, savedButNotActive: false);
        Assert.NotEqual(previous, saved);
        Assert.Equal(proposed, saved);
        Assert.True(red);
        Assert.Equal(HotkeyInput.ConflictHint, hint);
        Assert.DoesNotContain("换一个", hint);
        Assert.Contains("保留", hint);
    }

    [Fact]
    public void 无法注册同样保留_注册成功不标红()
    {
        var (badHint, badRed) = HotkeyInput.Describe(HotkeyBindStatus.Invalid, false);
        Assert.True(badRed);
        Assert.Contains("保留", badHint);

        var (okHint, okRed) = HotkeyInput.Describe(HotkeyBindStatus.Registered, false);
        Assert.False(okRed);
        Assert.Equal(HotkeyInput.SavedHint, okHint);

        var (pending, pendingRed) = HotkeyInput.Describe(HotkeyBindStatus.NotAttempted, savedButNotActive: true);
        Assert.False(pendingRed);
        Assert.Equal(HotkeyInput.SavedPendingHint, pending);
    }

    [Theory]
    [InlineData("Ctrl+Shift+Space", HotkeyGrammar.ModControl | HotkeyGrammar.ModShift, 0x20u)]
    [InlineData("Ctrl+Alt+F5", HotkeyGrammar.ModControl | HotkeyGrammar.ModAlt, 0x74u)]
    [InlineData("Shift+A", HotkeyGrammar.ModShift, (uint)'A')]
    [InlineData("Alt+Tab", HotkeyGrammar.ModAlt, 0x09u)]
    [InlineData("Ctrl+Enter", HotkeyGrammar.ModControl, 0x0Du)]
    [InlineData("Ctrl+D1", HotkeyGrammar.ModControl, (uint)'1')]
    [InlineData("Ctrl+NumPad3", HotkeyGrammar.ModControl, 0x63u)]
    public void 能解析合法热键(string text, uint expectedMods, uint expectedVk)
    {
        Assert.True(HotkeyGrammar.TryParse(text, out var mods, out var vk));
        Assert.Equal(expectedMods, mods);
        Assert.Equal(expectedVk, vk);
    }

    [Theory]
    [InlineData("A")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Banana")]
    [InlineData("")]
    public void 无修饰键或无效输入_解析失败(string text)
    {
        Assert.False(HotkeyGrammar.TryParse(text, out _, out _));
    }

    [Fact]
    public void 停止按钮坐标写入配置后能读回_未设置则不写字段()
    {
        var dir = Path.Combine(Path.GetTempPath(), "huaci-cfg-" + Guid.NewGuid().ToString("N"));
        AppConfig.ConfigDirectoryOverride = () => dir;
        try
        {
            var fresh = new AppConfig();
            Assert.Null(fresh.StopButtonX);
            Assert.Null(fresh.StopButtonY);
            fresh.Save();
            var json = File.ReadAllText(AppConfig.ConfigPath);
            Assert.DoesNotContain("StopButtonX", json);

            fresh.StopButtonX = 120;
            fresh.StopButtonY = 80;
            fresh.Hotkey = "Ctrl+Alt+F8";
            fresh.Save();

            var loaded = AppConfig.Load();
            Assert.Equal(120, loaded.StopButtonX);
            Assert.Equal(80, loaded.StopButtonY);
            Assert.Equal("Ctrl+Alt+F8", loaded.Hotkey);
            Assert.Equal(TriggerMode.Auto, loaded.TriggerMode);
        }
        finally
        {
            AppConfig.ConfigDirectoryOverride = null;
            if (Directory.Exists(dir))
                Directory.Delete(dir, true);
        }
    }
}
