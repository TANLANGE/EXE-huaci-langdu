using System.Net;
using HuaciLangdu.Update;

namespace HuaciLangdu.LogicTests;

public class UpdateCheckTests
{
    private const string Page = "https://github.com/TANLANGE/EXE-huaci-langdu/releases/tag/v0.2.2";
    private const string Exe = "https://github.com/TANLANGE/EXE-huaci-langdu/releases/download/v0.2.4/HuaciLangdu-v0.2.4-x64-setup.exe";
    private const string BareExe = "https://github.com/TANLANGE/EXE-huaci-langdu/releases/download/v0.2.3/HuaciLangdu-v0.2.3-x64.exe";
    private const string ExeX86 = "https://github.com/TANLANGE/EXE-huaci-langdu/releases/download/v0.2.4/HuaciLangdu-v0.2.4-x86-setup.exe";

    [Theory]
    [InlineData("v0.2.2", "v0.2.1", 1)]
    [InlineData("v0.10.0", "v0.9.0", 1)]
    [InlineData("0.10.0", "v0.9.0", 1)]
    [InlineData("V0.2.2", "0.2.1", 1)]
    [InlineData("v0.2.1", "0.2.1", 0)]
    [InlineData("0.2.2.0", "v0.2.2", 0)]
    [InlineData("v0.2.1", "v0.2.2", -1)]
    [InlineData("v0.2.2-beta", "v0.2.2", -1)]
    [InlineData("v0.2.2", "v0.2.2-rc.1", 1)]
    [InlineData("v0.2.2-alpha", "v0.2.2-beta", -1)]
    [InlineData("v0.2.2-rc.1", "v0.2.2-rc.2", -1)]
    [InlineData("v0.2.2-rc.2", "v0.2.2-rc.10", -1)]
    [InlineData("v0.2.2-alpha.1", "v0.2.2-alpha", 1)]
    [InlineData("0.2.2+sha", "v0.2.2", 0)]
    [InlineData("v0.3.0-beta.1", "v0.2.9", 1)]
    public void 版本比较_数值段_v前缀_预发布和构建元数据(string left, string right, int expectedSign)
    {
        Assert.True(AppVersion.TryParse(left, out var a));
        Assert.True(AppVersion.TryParse(right, out var b));
        Assert.Equal(expectedSign, Math.Sign(a.CompareTo(b)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("v")]
    [InlineData("latest")]
    [InlineData("v0.2.x")]
    public void 无法识别的版本号不当成更新(string? text)
    {
        Assert.False(AppVersion.TryParse(text, out _));
    }

    [Theory]
    [InlineData("v0.2.2", "v0.2.2")]
    [InlineData("0.2.2", "v0.2.2")]
    [InlineData("V0.2.2-beta.1", "v0.2.2-beta.1")]
    [InlineData("0.2.2+abc", "v0.2.2")]
    public void 展示标签统一带v前缀并去掉构建元数据(string raw, string expected)
    {
        Assert.Equal(expected, AppVersion.ToDisplayTag(raw));
    }

    [Fact]
    public void 解析latest时取出发行页和x64安装包()
    {
        var json = ReleaseJson("v0.2.2", Page, ("README.txt", Page + "/README.txt"), ("HuaciLangdu-v0.2.2-x64.exe", BareExe), ("HuaciLangdu-v0.2.4-x86-setup.exe", ExeX86), ("HuaciLangdu-v0.2.4-x64-setup.exe", Exe));
        Assert.True(LatestReleaseParser.TryParse(json, out var release));
        Assert.Equal("v0.2.2", release.DisplayVersion);
        Assert.Equal(Page, release.PageUrl);
        Assert.Equal(Exe, release.DownloadUrl);
    }

    [Fact]
    public void 没有x64时退回任意setup安装包_没有html_url时自己拼发行页()
    {
        var json = """
            {
              "tag_name": "v0.3.0",
              "assets": [
                { "name": "README.txt", "browser_download_url": "https://example.com/README.txt" },
                { "name": "HuaciLangdu-setup.exe", "browser_download_url": "https://example.com/HuaciLangdu-setup.exe" }
              ]
            }
            """;
        Assert.True(LatestReleaseParser.TryParse(json, out var release));
        Assert.Equal("https://github.com/TANLANGE/EXE-huaci-langdu/releases/tag/v0.3.0", release.PageUrl);
        Assert.Equal("https://example.com/HuaciLangdu-setup.exe", release.DownloadUrl);
    }

    [Fact]
    public void 非网页地址的发行页链接不采用()
    {
        var json = """
            { "tag_name": "v0.4.0", "html_url": "javascript:alert(1)", "assets": [] }
            """;
        Assert.True(LatestReleaseParser.TryParse(json, out var release));
        Assert.Equal("https://github.com/TANLANGE/EXE-huaci-langdu/releases/tag/v0.4.0", release.PageUrl);
        Assert.Null(release.DownloadUrl);
    }

    [Fact]
    public void 比当前新就给出发现新版本和两个链接()
    {
        var offer = UpdateChecker.Evaluate("0.2.1", ReleaseJson("v0.2.2", Page, ("HuaciLangdu-v0.2.4-x64-setup.exe", Exe)));
        Assert.Equal(UpdateAvailability.Newer, offer.Availability);
        Assert.Equal("发现新版本 v0.2.2", offer.Headline);
        Assert.Equal(Page, offer.ReleasePageUrl);
        Assert.Equal(Exe, offer.DownloadUrl);
        Assert.True(offer.ShouldNotify(interactive: false));
        Assert.True(offer.ShouldNotify(interactive: true));
        Assert.Contains("发现新版本 v0.2.2", offer.BalloonText());
        Assert.Contains(Page, offer.BalloonText());
        Assert.Contains(Exe, offer.BalloonText());
    }

    [Fact]
    public void 预发布标签高于当前正式版时也提示()
    {
        var offer = UpdateChecker.Evaluate("v0.2.2", ReleaseJson("v0.2.3-beta.1", Page));
        Assert.Equal(UpdateAvailability.Newer, offer.Availability);
        Assert.Equal("发现新版本 v0.2.3-beta.1", offer.Headline);
    }

    [Fact]
    public void 已是最新时自动检查不提示_手动检查才提示()
    {
        var same = UpdateChecker.Evaluate("v0.2.2", ReleaseJson("v0.2.2", Page, ("HuaciLangdu-v0.2.4-x64-setup.exe", Exe)));
        Assert.Equal(UpdateAvailability.UpToDate, same.Availability);
        Assert.Equal("已是最新版本", same.Headline);
        Assert.False(same.ShouldNotify(interactive: false));
        Assert.True(same.ShouldNotify(interactive: true));

        var ahead = UpdateChecker.Evaluate("0.2.3", ReleaseJson("v0.2.2", Page));
        Assert.Equal(UpdateAvailability.UpToDate, ahead.Availability);
        Assert.False(ahead.ShouldNotify(interactive: false));
        Assert.Equal("已是最新版本", ahead.Headline);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-json")]
    [InlineData("<html>rate limit</html>")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"tag_name\": \"latest\"}")]
    [InlineData("{\"name\": \"v0.2.2\"}")]
    public void 返回格式不对时安静(string? json)
    {
        var offer = UpdateChecker.Evaluate("0.2.2", json);
        Assert.Equal(UpdateAvailability.Unavailable, offer.Availability);
        Assert.Null(offer.Headline);
        Assert.False(offer.ShouldNotify(interactive: false));
        Assert.False(offer.ShouldNotify(interactive: true));
    }

    [Fact]
    public void 当前版本无法比较时安静()
    {
        var offer = UpdateChecker.Evaluate("latest", ReleaseJson("v0.2.2", Page));
        Assert.Equal(UpdateAvailability.Unavailable, offer.Availability);
        Assert.False(offer.ShouldNotify(interactive: true));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task 限流和错误状态安静跳过(HttpStatusCode status)
    {
        var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent("{\"message\":\"nope\"}"),
        }));
        var offer = await UpdateChecker.CheckAsync("0.2.2", TimeSpan.FromSeconds(5), handler);
        Assert.Equal(UpdateAvailability.Unavailable, offer.Availability);
        Assert.False(offer.ShouldNotify(interactive: true));
        Assert.Equal(UpdateChecker.LatestReleaseUrl, handler.Uri?.ToString());
        Assert.Contains("HuaciLangdu", handler.UserAgent);
    }

    [Fact]
    public async Task 成功响应走同一套比较()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(ReleaseJson("v0.9.0", Page, ("HuaciLangdu-v0.9.0-x64-setup.exe", Exe))),
        }));
        var offer = await UpdateChecker.CheckAsync("v0.2.2", TimeSpan.FromSeconds(5), handler);
        Assert.Equal(UpdateAvailability.Newer, offer.Availability);
        Assert.Equal("发现新版本 v0.9.0", offer.Headline);
        Assert.Equal(Exe, offer.DownloadUrl);
    }

    [Fact]
    public async Task 超时安静不抛出()
    {
        var handler = new StubHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var offer = await UpdateChecker.CheckAsync("0.2.2", TimeSpan.FromMilliseconds(200), handler);
        Assert.Equal(UpdateAvailability.Unavailable, offer.Availability);
        Assert.False(offer.ShouldNotify(interactive: true));
    }

    [Fact]
    public async Task 网络异常安静不抛出()
    {
        var handler = new StubHandler((_, _) => throw new HttpRequestException("offline"));
        var offer = await UpdateChecker.CheckAsync("0.2.2", TimeSpan.FromSeconds(5), handler);
        Assert.Equal(UpdateAvailability.Unavailable, offer.Availability);
        Assert.Null(offer.BalloonText());
    }

    [Fact]
    public void 只有旧的单文件exe时不给下载链接_只给发行页()
    {
        var json = ReleaseJson("v0.9.0", Page, ("README.txt", Page), ("HuaciLangdu-v0.9.0-x64.exe", BareExe));
        Assert.True(LatestReleaseParser.TryParse(json, out var release));
        Assert.Null(release.DownloadUrl);
        Assert.Equal(Page, release.PageUrl);

        var offer = UpdateChecker.Evaluate("0.2.4", json);
        Assert.Equal(UpdateAvailability.Newer, offer.Availability);
        Assert.Null(offer.DownloadUrl);
        Assert.DoesNotContain(BareExe, offer.BalloonText());
        Assert.Contains(Page, offer.BalloonText());
    }

    [Theory]
    [InlineData("HuaciLangdu-v0.2.4-x64-setup.exe", true)]
    [InlineData("HuaciLangdu-v0.2.4-x64-SETUP.EXE", true)]
    [InlineData("HuaciLangdu-v0.2.3-x64.exe", false)]
    [InlineData("HuaciLangdu.exe", false)]
    [InlineData("setup.zip", false)]
    [InlineData("README.txt", false)]
    public void 只有带setup的exe才算安装包(string name, bool expected)
    {
        Assert.Equal(expected, LatestReleaseParser.IsSetupName(name));
    }

    private static string ReleaseJson(string tag, string page, params (string Name, string Url)[] assets)
    {
        var assetJson = string.Join(",", assets.Select(a =>
            "{\"name\":" + System.Text.Json.JsonSerializer.Serialize(a.Name) +
            ",\"browser_download_url\":" + System.Text.Json.JsonSerializer.Serialize(a.Url) + "}"));
        return "{\"tag_name\":" + System.Text.Json.JsonSerializer.Serialize(tag) +
               ",\"html_url\":" + System.Text.Json.JsonSerializer.Serialize(page) +
               ",\"assets\":[" + assetJson + "]}";
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _send;
        public Uri? Uri { get; private set; }
        public string? UserAgent { get; private set; }

        public StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) => _send = send;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uri = request.RequestUri;
            UserAgent = request.Headers.UserAgent.ToString();
            return _send(request, cancellationToken);
        }
    }
}
