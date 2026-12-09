using HuaciLangdu.Config;
using HuaciLangdu.Capture;
using HuaciLangdu.Tts;
using HuaciLangdu.Ui;

namespace HuaciLangdu.Tests;

/// <summary>设置窗内容验证：直接实例化检查控件内容（比截图更可靠）。</summary>
public class SettingsFormTests
{
    private static IEnumerable<Control> Walk(Control c)
    {
        yield return c;
        foreach (Control child in c.Controls)
        {
            foreach (var x in Walk(child))
                yield return x;
        }
    }

    private static void OnStaThread(Action action)
    {
        Exception? error = null;
        var t = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ex; }
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        if (!t.Join(15000))
            throw new TimeoutException("STA 测试线程超时");
        if (error != null)
            throw new Xunit.Sdk.XunitException($"STA 线程内失败: {error}");
    }

    private static int SelectByDisplay(ComboBox box, string display)
    {
        for (var i = 0; i < box.Items.Count; i++)
        {
            if (box.Items[i]!.ToString() == display)
            {
                box.SelectedIndex = i;
                return i;
            }
        }
        return -1;
    }

    private static readonly List<EdgeVoice> FakeVoices = new()
    {
        new("zh-CN-XiaoxiaoNeural", "Female", "Microsoft Xiaoxiao Online", "zh-CN", "中文（大陆）"),
        new("zh-CN-YunxiNeural", "Male", "Microsoft Yunxi Online", "zh-CN", "中文（大陆）"),
        new("ja-JP-NanamiNeural", "Female", "Microsoft Nanami Online", "ja-JP", "日本語 (Japan)"),
    };

    [Fact]
    public void 音色库页_默认只收藏晓晓和云希_三级下拉存在()
    {
        OnStaThread(() =>
        {
            using var form = new SettingsForm(new AppConfig(), new SpeakerRouter(),
                new SelectionCapture(), () => Task.FromResult(FakeVoices));
            form.CreateControl();

            var tabPages = Walk(form).OfType<TabPage>().Select(p => p.Text).ToList();
            Assert.Contains("基本", tabPages);
            Assert.Contains("音色库", tabPages);

            // 我的音色：默认只有晓晓、云希（唯一的 ListBox）
            var lists = Walk(form).OfType<ListBox>().ToList();
            Assert.Single(lists);
            var mine = lists[0].Items.Cast<EdgeVoice>().Select(v => v.Name).ToList();
            Assert.Equal(new[] { "zh-CN-XiaoxiaoNeural", "zh-CN-YunxiNeural" }, mine);

            // 三个下拉：语言 / 性别 / 音色
            var combos = Walk(form).OfType<ComboBox>().ToList();
            Assert.Equal(3, combos.Count);
            var langBox = combos.First(c => c.Items.Cast<object>().Any(i => i.ToString() == "全部语言"));
            var genderBox = combos.First(c => c.Items.Cast<object>().Any(i => i.ToString() == "全部性别"));
            var voiceBox = combos.First(c => !ReferenceEquals(c, langBox) && !ReferenceEquals(c, genderBox));

            Assert.Contains(langBox.Items.Cast<object>(), i => i.ToString() == "中文（大陆）");
            Assert.Contains(langBox.Items.Cast<object>(), i => i.ToString()!.Contains("日本語") || i.ToString()!.Contains("日语"));
            Assert.Equal(3, voiceBox.Items.Count); // 全部条件下的三个音色

            // 当前音色标签显示晓晓
            var label = Walk(form).OfType<Label>().First(l => l.Text.Contains("当前音色"));
            Assert.Contains("晓晓", label.Text);
        });
    }

    [Fact]
    public void 语言性别搜索_逐级过滤音色下拉()
    {
        OnStaThread(() =>
        {
            using var form = new SettingsForm(new AppConfig(), new SpeakerRouter(),
                new SelectionCapture(), () => Task.FromResult(FakeVoices));
            form.CreateControl();

            var combos = Walk(form).OfType<ComboBox>().ToList();
            var langBox = combos.First(c => c.Items.Cast<object>().Any(i => i.ToString() == "全部语言"));
            var genderBox = combos.First(c => c.Items.Cast<object>().Any(i => i.ToString() == "全部性别"));
            var voiceBox = combos.First(c => !ReferenceEquals(c, langBox) && !ReferenceEquals(c, genderBox));

            // 性别 → 女声
            Assert.True(SelectByDisplay(genderBox, "女声") >= 0);
            Assert.Equal(2, voiceBox.Items.Count);

            // 语言 → 日语（在女声条件下只剩 Nanami）
            Assert.True(SelectByDisplay(langBox, langBox.Items.Cast<object>().First(i => i.ToString()!.Contains("日本語") || i.ToString()!.Contains("日语")).ToString()!) >= 0);
            Assert.Single(voiceBox.Items);
            Assert.Contains("Nanami", ((EdgeVoice)voiceBox.Items[0]!).Name);

            // 回到全部语言 + 直接输入搜索
            SelectByDisplay(langBox, "全部语言");
            SelectByDisplay(genderBox, "全部性别");
            var search = Walk(form).OfType<TextBox>().Single(t => t.PlaceholderText.Contains("输入"));
            search.Text = "Yunxi";
            Assert.Single(voiceBox.Items);
            search.Text = "晓晓";
            Assert.Single(voiceBox.Items);
            search.Text = "";
            Assert.Equal(3, voiceBox.Items.Count);
        });
    }

    [Fact]
    public void 快捷键冲突_提示标红且不改掉已填的组合键()
    {
        OnStaThread(() =>
        {
            var cfg = new AppConfig { Hotkey = "Ctrl+Alt+F8" };
            using var capture = new SelectionCapture();
            using var form = new SettingsForm(cfg, new SpeakerRouter(), capture);
            form.CreateControl();

            form.ShowHotkeyBindFeedback(HotkeyBindStatus.Conflict);

            var hint = Walk(form).OfType<Label>().Single(l => l.Text.Contains("占用"));
            Assert.Equal(Color.Red, hint.ForeColor);
            Assert.DoesNotContain("换一个", hint.Text);
            var box = Walk(form).OfType<TextBox>().Single(t => t.ReadOnly);
            Assert.Equal("Ctrl+Alt+F8", box.Text);
            Assert.Equal("Ctrl+Alt+F8", cfg.Hotkey);
        });
    }

    [Fact]
    public void 没有修饰键_不写入新快捷键()
    {
        OnStaThread(() =>
        {
            var cfg = new AppConfig { Hotkey = "Ctrl+Shift+Space" };
            using var capture = new SelectionCapture();
            using var form = new SettingsForm(cfg, new SpeakerRouter(), capture);
            form.CreateControl();

            Assert.False(form.TryCommitHotkey(false, false, false, Keys.A));
            Assert.Equal("Ctrl+Shift+Space", cfg.Hotkey);
            var hint = Walk(form).OfType<Label>().Single(l => l.Text.Contains("Ctrl / Shift / Alt"));
            Assert.Equal(Color.OrangeRed, hint.ForeColor);
        });
    }

    [Fact]
    public void 打开设置_未冲突时快捷键提示不标红()
    {
        OnStaThread(() =>
        {
            var cfg = new AppConfig { TriggerMode = TriggerMode.Hotkey, Hotkey = "Ctrl+Shift+Space" };
            using var capture = new SelectionCapture();
            using var form = new SettingsForm(cfg, new SpeakerRouter(), capture);
            form.CreateControl();

            var hint = Walk(form).OfType<Label>().Single(l => l.Text == HotkeyInput.PromptHint);
            Assert.NotEqual(Color.Red, hint.ForeColor);
            Assert.Contains("停止按钮", Walk(form).OfType<Label>().Select(l => l.Text));
        });
    }

    [Fact]
    public void 配置缺省_我的音色为晓晓和云希()
    {
        var cfg = new AppConfig();
        Assert.Equal(new[] { "zh-CN-XiaoxiaoNeural", "zh-CN-YunxiNeural" }, cfg.GetMyVoices());
        Assert.Same(cfg.MyVoices, cfg.GetMyVoices());
    }
}
