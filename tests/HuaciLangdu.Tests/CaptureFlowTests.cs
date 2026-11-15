using HuaciLangdu.Capture;

namespace HuaciLangdu.Tests;

/// <summary>
/// 捕获流程竞态测试（假剪贴板端口）：把用户报告的「划词干扰复制粘贴」逐条钉死。
/// 每个用例对应一个真实事故场景。
/// </summary>
public class CaptureFlowTests
{
    private sealed class FakePort : IClipboardPort
    {
        public uint Seq = 100;
        public string? Content = "OLD_CLIPBOARD";
        public bool CtrlIsHeld;
        public Func<bool>? CtrlHeldProbe;
        public bool SelectionWorks = true;
        public string? UserCopyAfterBackup;
        public int SendCalls;
        public int RestoreCalls;

        public uint SequenceNumber => Seq;
        public bool CtrlHeld => CtrlHeldProbe?.Invoke() ?? CtrlIsHeld;

        public object? Backup()
        {
            var snapshot = Content;
            if (UserCopyAfterBackup != null)
            {
                Seq++;
                Content = UserCopyAfterBackup;
                UserCopyAfterBackup = null;
            }
            return snapshot;
        }

        public void Restore(object backup)
        {
            RestoreCalls++;
            Content = (string)backup;
        }

        public string? ReadText() => Content;

        public void SendCtrlC()
        {
            SendCalls++;
            if (CtrlIsHeld) return; // 真端口双保险：不注入
            if (SelectionWorks)
            {
                Seq++;
                Content = "SELECTION_TEXT";
            }
        }
    }

    private static (List<string> Emitted, List<string> Logs) Run(
        FakePort port, uint seqTrigger, Action<int>? settleHook = null)
    {
        var emitted = new List<string>();
        var logs = new List<string>();
        Action<int> settle = ms =>
        {
            Thread.Sleep(ms);
            settleHook?.Invoke(ms);
        };
        CaptureFlow.Run(port, seqTrigger, settle, logs.Add, emitted.Add);
        return (emitted, logs);
    }

    [Fact]
    public void 正常划词_模拟复制读选区并还原剪贴板()
    {
        var port = new FakePort();
        var (emitted, _) = Run(port, port.Seq);

        Assert.Equal(1, port.SendCalls);
        Assert.Equal(1, port.RestoreCalls);
        Assert.Equal(new[] { "SELECTION_TEXT" }, emitted);
        Assert.Equal("OLD_CLIPBOARD", port.Content); // 还原回旧内容
    }

    [Fact]
    public void 我们复制之后用户又自己复制_跳过还原_用户内容保留()
    {
        var port = new FakePort();
        var settleCount = 0;
        var (emitted, logs) = Run(port, port.Seq, _ =>
        {
            // 第二次 settle（等待期）里用户按下 Ctrl+C 完成自己的复制
            if (++settleCount == 2)
            {
                port.Seq++;
                port.Content = "USER_COPY_WINS";
            }
        });

        Assert.Equal(1, port.SendCalls);
        Assert.Equal(0, port.RestoreCalls); // 核心断言：绝不把用户复制冲掉
        Assert.Equal("USER_COPY_WINS", port.Content);
        Assert.Equal(new[] { "USER_COPY_WINS" }, emitted);
        Assert.Contains(logs, l => l.Contains("跳过还原"));
    }

    [Fact]
    public void 划词后用户已自己复制过_直接读用户内容_全程不碰剪贴板()
    {
        var port = new FakePort { Seq = 101, Content = "USER_ALREADY_COPIED" };
        var (emitted, logs) = Run(port, seqTrigger: 100);

        Assert.Equal(0, port.SendCalls);
        Assert.Equal(0, port.RestoreCalls);
        Assert.Equal(new[] { "USER_ALREADY_COPIED" }, emitted);
        Assert.Contains(logs, l => l.Contains("不碰剪贴板"));
    }

    [Fact]
    public void 用户按住Ctrl不放_等待超时后放弃_零注入零还原()
    {
        var port = new FakePort { CtrlIsHeld = true };
        var (emitted, logs) = Run(port, port.Seq);

        Assert.Equal(0, port.SendCalls);
        Assert.Equal(0, port.RestoreCalls);
        Assert.Empty(emitted);
        Assert.Contains(logs, l => l.Contains("放弃本次"));
    }

    [Fact]
    public void 用户按Ctrl后松开并完成复制_等待后直接读他的复制()
    {
        var port = new FakePort();
        var reads = 0;
        port.CtrlHeldProbe = () =>
        {
            reads++;
            if (reads < 3) return true; // 前两次查询：仍按着
            // 第三次查询前用户完成了复制并松手
            port.Seq++;
            port.Content = "USER_COPY_AFTER_WAIT";
            port.CtrlHeldProbe = null;
            return false;
        };
        var (emitted, _) = Run(port, port.Seq);

        Assert.Equal(0, port.SendCalls);
        Assert.Equal(0, port.RestoreCalls);
        Assert.Equal(new[] { "USER_COPY_AFTER_WAIT" }, emitted);
    }

    [Fact]
    public void 模拟复制没拿到选区_不读旧剪贴板也不还原()
    {
        var port = new FakePort { SelectionWorks = false };
        var (emitted, logs) = Run(port, port.Seq);

        Assert.Equal(1, port.SendCalls);
        Assert.Equal(0, port.RestoreCalls);
        Assert.Empty(emitted); // 旧版会把 OLD_CLIPBOARD 念出来
        Assert.Contains(logs, l => l.Contains("无新内容"));
    }

    [Fact]
    public void 备份期间用户复制_放弃模拟_不覆盖用户内容()
    {
        var port = new FakePort { UserCopyAfterBackup = "USER_DURING_BACKUP" };
        var (emitted, _) = Run(port, port.Seq);

        Assert.Equal(0, port.SendCalls);
        Assert.Equal(0, port.RestoreCalls);
        Assert.Equal(new[] { "USER_DURING_BACKUP" }, emitted);
        Assert.Equal("USER_DURING_BACKUP", port.Content);
    }

    [Fact]
    public void 备份后用户又按下Ctrl_放弃模拟不注入()
    {
        var port = new FakePort();
        var reads = 0;
        port.CtrlHeldProbe = () => ++reads == 2; // 路径2检查时没按，备份后按下
        var (emitted, _) = Run(port, port.Seq);

        Assert.Equal(0, port.SendCalls);
        Assert.Equal(0, port.RestoreCalls);
        Assert.Empty(emitted);
    }
}
