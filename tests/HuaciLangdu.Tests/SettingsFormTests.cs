using System.Reflection;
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
            finally { }
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        if (!t.Join(15000))
            throw new TimeoutException("STA 测试线程超时");
        if (error != null)
            throw new Xunit.Sdk.XunitException($"STA 线程内失败: {error}");
    }

    [Fact]
    public void 音色库页_默认只收藏晓晓和云希_全部音色可见可搜()
    {
        OnStaThread(() =>
        {
            var fakeVoices = new List<EdgeVoice>
            {
                new("zh-CN-XiaoxiaoNeural", "Female", "Microsoft Xiaoxiao Online"),
                new("zh-CN-YunxiNeural", "Male", "Microsoft Yunxi Online"),
                new("ja-JP-NanamiNeural", "Female", "Microsoft Nanami Online"),
            };
            using var form = new SettingsForm(new AppConfig(), new SpeakerRouter(),
                new SelectionCapture(), () => Task.FromResult(fakeVoices));
            form.CreateControl();

            var tabPages = Walk(form).OfType<TabPage>().Select(p => p.Text).ToList();
            Assert.Contains("基本", tabPages);
            Assert.Contains("音色库", tabPages);

            var lists = Walk(form).OfType<ListBox>().ToList();
            Assert.Equal(2, lists.Count);

            // 我的音色：默认只有晓晓、云希
            var mine = lists[0].Items.Cast<EdgeVoice>().Select(v => v.Name).ToList();
            Assert.Equal(new[] { "zh-CN-XiaoxiaoNeural", "zh-CN-YunxiNeural" }, mine);

            // 在线音色库：全部可见
            Assert.Equal(3, lists[1].Items.Count);

            // 当前音色标签显示晓晓
            var label = Walk(form).OfType<Label>()
                .First(l => l.Text.Contains("当前音色"));
            Assert.Contains("晓晓", label.Text);

            // 音色名显示中文别名
            Assert.Contains("晓晓", lists[0].Items[0]!.ToString());
            Assert.Contains("云希", lists[0].Items[1]!.ToString());
        });
    }

    [Fact]
    public void 搜索框输入后_在线列表被过滤()
    {
        OnStaThread(() =>
        {
            var fakeVoices = new List<EdgeVoice>
            {
                new("zh-CN-XiaoxiaoNeural", "Female", "Microsoft Xiaoxiao Online"),
                new("zh-CN-YunxiNeural", "Male", "Microsoft Yunxi Online"),
                new("ja-JP-NanamiNeural", "Female", "Microsoft Nanami Online"),
            };
            using var form = new SettingsForm(new AppConfig(), new SpeakerRouter(),
                new SelectionCapture(), () => Task.FromResult(fakeVoices));
            form.CreateControl();

            var lists = Walk(form).OfType<ListBox>().ToList();
            var search = Walk(form).OfType<TextBox>()
                .Single(t => t.PlaceholderText.Contains("搜索"));

            search.Text = "ja-JP";
            Assert.Single(lists[1].Items);

            search.Text = "Nanami";
            Assert.Single(lists[1].Items);

            search.Text = "";
            Assert.Equal(3, lists[1].Items.Count);
        });
    }

    [Fact]
    public void 配置缺省_我的音色为晓晓和云希()
    {
        var cfg = new AppConfig();
        Assert.Equal(new[] { "zh-CN-XiaoxiaoNeural", "zh-CN-YunxiNeural" }, cfg.GetMyVoices());
        // 再取一次仍是同一份
        Assert.Same(cfg.MyVoices, cfg.GetMyVoices());
    }
}
