using HuaciLangdu.Config;
using HuaciLangdu.Ui;

namespace HuaciLangdu.Tests;

/// <summary>右键菜单勾选刷新：含分隔线的菜单不得崩溃且勾选正确（真实崩溃教训）。</summary>
public class MenuCheckTests
{
    [Fact]
    public void 含分隔线的菜单_刷新不崩溃且勾选正确()
    {
        using var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripSeparator());
        var autoItem = new ToolStripMenuItem("划完自动读") { Tag = TriggerMode.Auto };
        var triggerMenu = new ToolStripMenuItem("触发方式");
        triggerMenu.DropDownItems.Add(new ToolStripSeparator());
        var hotkeySub = new ToolStripMenuItem("快捷键读") { Tag = TriggerMode.Hotkey };
        var copySub = new ToolStripMenuItem("复制即读") { Tag = TriggerMode.Copy };
        triggerMenu.DropDownItems.Add(hotkeySub);
        triggerMenu.DropDownItems.Add(copySub);
        var voiceMenu = new ToolStripMenuItem("音色");
        voiceMenu.DropDownItems.Add(new ToolStripSeparator());
        voiceMenu.DropDownItems.Add(new ToolStripMenuItem("晓晓") { Tag = "zh-CN-XiaoxiaoNeural" });
        menu.Items.Add(autoItem);
        menu.Items.Add(triggerMenu);
        menu.Items.Add(voiceMenu);
        menu.Items.Add(new ToolStripSeparator());

        var config = new AppConfig
        {
            TriggerMode = TriggerMode.Hotkey,
            Voice = "zh-CN-XiaoxiaoNeural",
            Rate = 1.5,
        };

        TrayAppContext.ApplyMenuChecks(menu, config);

        Assert.False(autoItem.Checked); // 当前是 Hotkey 模式，Auto 项不该勾选
        Assert.True(hotkeySub.Checked);
        Assert.False(copySub.Checked);
        Assert.True(((ToolStripMenuItem)voiceMenu.DropDownItems[1]).Checked);
    }

    [Fact]
    public void 复制模式_勾选切换正确()
    {
        using var menu = new ContextMenuStrip();
        var copyItem = new ToolStripMenuItem("复制即读") { Tag = TriggerMode.Copy };
        menu.Items.Add(copyItem);
        TrayAppContext.ApplyMenuChecks(menu, new AppConfig { TriggerMode = TriggerMode.Copy });
        Assert.True(copyItem.Checked);
    }
}
