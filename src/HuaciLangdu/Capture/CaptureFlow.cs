namespace HuaciLangdu.Capture;

/// <summary>
/// 借取选区的决策流程（纯逻辑，可注入端口做确定性测试）。
///
/// 修复的三个根因：
/// 1. 用户在划词后自己复制过 → 直接读用户的复制，绝不碰剪贴板（旧版会把用户复制冲掉）；
/// 2. 用户正按着 Ctrl → 等他完成或放弃，绝不替用户松开 Ctrl、绝不注入（旧版无脑发 Ctrl 抬起）；
/// 3. 我们的模拟复制没产生新内容 → 不读旧剪贴板（旧版会把剪贴板残留念出来）。
/// 还原剪贴板仅在「我们复制之后没再被任何人写过」时进行——用户的内容永远优先。
/// </summary>
internal static class CaptureFlow
{
    public static void Run(
        IClipboardPort port,
        uint seqTrigger,
        Action<int> settle,
        Action<string> log,
        Action<string> emit)
    {
        settle(120); // 等应用把选区落实

        // 路径1：触发后剪贴板已被改（很可能是用户自己 Ctrl+C）→ 直接读，全程不碰剪贴板
        if (port.SequenceNumber != seqTrigger)
        {
            var theirs = port.ReadText();
            log($"检测到剪贴板已被用户改动，直接朗读（不碰剪贴板）文本空={string.IsNullOrEmpty(theirs)}");
            if (!string.IsNullOrEmpty(theirs)) emit(theirs);
            return;
        }

        // 路径2：用户正按着 Ctrl（准备自己复制/用组合键）→ 等他完成，最多 800ms
        if (port.CtrlHeld)
        {
            log("用户正按住 Ctrl，等待其完成");
            var deadline = Environment.TickCount64 + 800;
            while (port.CtrlHeld && Environment.TickCount64 < deadline)
                settle(50);

            if (port.SequenceNumber != seqTrigger)
            {
                var theirs = port.ReadText();
                log($"用户完成复制，直接朗读（不碰剪贴板）文本空={string.IsNullOrEmpty(theirs)}");
                if (!string.IsNullOrEmpty(theirs)) emit(theirs);
                return;
            }
            if (port.CtrlHeld)
            {
                log("用户仍按着 Ctrl，放弃本次（不碰剪贴板、不注入）");
                return;
            }
        }

        // 路径3：模拟借取
        var backup = port.Backup();

        // 备份期间若有人写入 → 放弃模拟，改为直接读（绝不覆盖别人刚复制的内容）
        if (port.SequenceNumber != seqTrigger)
        {
            var theirs = port.ReadText();
            log("备份期间剪贴板被改，放弃模拟、直接朗读");
            if (!string.IsNullOrEmpty(theirs)) emit(theirs);
            return;
        }
        if (port.CtrlHeld)
        {
            log("Ctrl 刚被按下，放弃模拟");
            return;
        }

        port.SendCtrlC();
        var seqAfterSend = port.SequenceNumber;

        settle(180);
        var text = port.ReadText();
        if (string.IsNullOrEmpty(text))
        {
            settle(250);
            text = port.ReadText();
        }

        // 我们的 Ctrl+C 没产生任何新内容（没选中/注入被拦）→ 不读旧剪贴板，也不用还原
        if (port.SequenceNumber == seqTrigger)
        {
            log("无新内容（未选中或注入未生效），跳过");
            return;
        }

        // 还原守卫：等 50ms 让异步剪贴板写入落地，再做最终检查
        settle(50);
        if (backup != null && port.SequenceNumber == seqAfterSend)
        {
            port.Restore(backup);
            log("已还原剪贴板");
        }
        else
        {
            log("我们复制之后剪贴板又被写过，跳过还原（保留最新内容）");
        }

        if (!string.IsNullOrEmpty(text)) emit(text);
    }
}
