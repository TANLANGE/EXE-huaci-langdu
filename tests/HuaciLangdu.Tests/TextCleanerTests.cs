using HuaciLangdu.Text;

namespace HuaciLangdu.Tests;

public class TextCleanerTests
{
    [Fact]
    public void 普通中文_只去标点_保留逗号句号停顿()
    {
        Assert.Equal("你好，世界。", TextCleaner.Clean("你好，世界。"));
        Assert.Equal("去吗走吧", TextCleaner.Clean("去吗？走吧！")); // 问号叹号删除
        Assert.Equal("他说开工", TextCleaner.Clean("他说：开工")); // 冒号删除
    }

    [Fact]
    public void 网址_替换为链接()
    {
        Assert.Equal("看看 链接 这个", TextCleaner.Clean("看看 https://example.com/x?a=1 这个"));
        Assert.Equal("访问 链接 网站", TextCleaner.Clean("访问 www.baidu.com 网站"));
        Assert.Equal("链接", TextCleaner.Clean("https://example.com"));
    }

    [Fact]
    public void 裸域名_也替换为链接_但不误伤版本号和文件名()
    {
        Assert.Equal("去 链接 看看", TextCleaner.Clean("去 baidu.com 看看"));
        Assert.Equal("去 链接 看看", TextCleaner.Clean("去 github.com/user/repo 看看"));
        Assert.Equal("版本 3.5.2 发布了", TextCleaner.Clean("版本 3.5.2 发布了"));
        Assert.Equal("改一下 main.js 文件", TextCleaner.Clean("改一下 main.js 文件"));
    }

    [Fact]
    public void 邮箱_替换为链接()
    {
        Assert.Equal("发邮件 链接 试试", TextCleaner.Clean("发邮件 test@example.com 试试"));
        Assert.Equal("联系 链接 即可", TextCleaner.Clean("联系 foo.bar+tag@sub.domain.cn 即可"));
    }

    [Fact]
    public void 网址带中文括号_只吞网址()
    {
        Assert.Equal("看 链接 就行", TextCleaner.Clean("看（https://a.com/x）就行"));
    }

    [Fact]
    public void 装饰符号和markdown_全删()
    {
        Assert.Equal("标题 正文", TextCleaner.Clean("★ ※ ──── 标题 正文"));
        Assert.Equal("加粗 和 标题", TextCleaner.Clean("**加粗** 和 # 标题"));
        Assert.Equal("第一项", TextCleaner.Clean("- 第一项"));
        Assert.Equal("列 表", TextCleaner.Clean("| 列 | 表 |")); // 竖线删除，空格保留
    }

    [Fact]
    public void emoji_全删()
    {
        Assert.Equal("真棒", TextCleaner.Clean("真棒😂👍🎉"));
        Assert.Equal("ok", TextCleaner.Clean("ok 👌🏽"));
    }

    [Fact]
    public void 换行和多空格_合并()
    {
        Assert.Equal("第一行 第二行", TextCleaner.Clean("第一行\n第二行"));
        Assert.Equal("你好 世界", TextCleaner.Clean("你好    世界"));
    }

    [Fact]
    public void 英文_保留单词和英文标点()
    {
        Assert.Equal("Hello, world", TextCleaner.Clean("Hello, world!"));
        Assert.Equal("v3.5 发布", TextCleaner.Clean("v3.5 发布"));
    }

    [Fact]
    public void 无内容_返回null()
    {
        Assert.Null(TextCleaner.Clean(null));
        Assert.Null(TextCleaner.Clean(""));
        Assert.Null(TextCleaner.Clean("   "));
        Assert.Null(TextCleaner.Clean("🎉🎉🎉"));
        Assert.Null(TextCleaner.Clean("！！！……"));
        Assert.Null(TextCleaner.Clean("**##--"));
    }

    [Fact]
    public void 混合长文_综合清洗()
    {
        var raw = "第一行，很重要！！！\n详情见 https://example.com/a_b?c=d\n或者访问 www.test.cn/page ，谢谢👍";
        Assert.Equal("第一行，很重要 详情见 链接 或者访问 链接 ，谢谢", TextCleaner.Clean(raw));
    }
}
