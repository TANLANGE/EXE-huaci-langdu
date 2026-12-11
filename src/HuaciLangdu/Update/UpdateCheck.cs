using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;

namespace HuaciLangdu.Update;

internal enum UpdateAvailability
{
    /// <summary>没网、超时、限流、返回无法识别。调用方什么都不提示。</summary>
    Unavailable,
    /// <summary>远程版本不比当前新。只有手动检查才提示。</summary>
    UpToDate,
    /// <summary>远程有更新的正式或预发布标签。自动和手动都提示。</summary>
    Newer,
}

/// <summary>一次检查的结论。不含下载行为，只描述要不要告诉用户、以及两个链接。</summary>
internal readonly record struct UpdateOffer(
    UpdateAvailability Availability,
    string? DisplayVersion,
    string? ReleasePageUrl,
    string? DownloadUrl)
{
    public static UpdateOffer Silent() => new(UpdateAvailability.Unavailable, null, null, null);

    public bool ShouldNotify(bool interactive) =>
        Availability == UpdateAvailability.Newer
        || (interactive && Availability == UpdateAvailability.UpToDate);

    /// <summary>提示标题。新版本固定以「发现新版本 vX」开头。</summary>
    public string? Headline
    {
        get
        {
            if (Availability == UpdateAvailability.Newer && !string.IsNullOrEmpty(DisplayVersion))
                return "发现新版本 " + DisplayVersion;
            if (Availability == UpdateAvailability.UpToDate)
                return "已是最新版本";
            return null;
        }
    }

    /// <summary>托盘气泡正文。新版本附上发行页和安装包链接；超过气泡长度就截断。</summary>
    public string? BalloonText()
    {
        if (Headline == null) return null;
        if (Availability != UpdateAvailability.Newer) return Headline;

        var lines = new List<string> { Headline };
        if (!string.IsNullOrWhiteSpace(ReleasePageUrl)) lines.Add(ReleasePageUrl!);
        if (!string.IsNullOrWhiteSpace(DownloadUrl)) lines.Add(DownloadUrl!);
        var text = string.Join("\n", lines);
        return text.Length <= 255 ? text : text[..252] + "...";
    }
}

internal static class UpdateChecker
{
    internal const string LatestReleaseUrl =
        "https://api.github.com/repos/TANLANGE/EXE-huaci-langdu/releases/latest";

    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    internal static UpdateOffer Evaluate(string? currentVersion, string? json)
    {
        if (!AppVersion.TryParse(currentVersion, out var current))
            return UpdateOffer.Silent();
        if (!LatestReleaseParser.TryParse(json, out var release))
            return UpdateOffer.Silent();

        if (release.Version.CompareTo(current) > 0)
        {
            return new UpdateOffer(
                UpdateAvailability.Newer,
                release.DisplayVersion,
                release.PageUrl,
                release.DownloadUrl);
        }

        return new UpdateOffer(
            UpdateAvailability.UpToDate,
            release.DisplayVersion,
            release.PageUrl,
            release.DownloadUrl);
    }

    /// <summary>
    /// 读取最新 Release。任何失败都返回 <see cref="UpdateAvailability.Unavailable"/>，不向外抛。
    /// </summary>
    internal static async Task<UpdateOffer> CheckAsync(
        string? currentVersion,
        TimeSpan timeout,
        HttpMessageHandler? handler = null,
        CancellationToken cancellationToken = default)
    {
        var ownsHandler = handler == null;
        var httpHandler = handler ?? new HttpClientHandler();
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (timeout > TimeSpan.Zero)
                cts.CancelAfter(timeout);

            using var client = new HttpClient(httpHandler, disposeHandler: false);
            client.Timeout = timeout > TimeSpan.Zero ? timeout : Timeout.InfiniteTimeSpan;

            using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseUrl);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("HuaciLangdu", "0.2.4"));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

            using var response = await client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return UpdateOffer.Silent();

            var body = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            return Evaluate(currentVersion, body);
        }
        catch (Exception)
        {
            return UpdateOffer.Silent();
        }
        finally
        {
            if (ownsHandler)
                httpHandler.Dispose();
        }
    }
}

internal readonly record struct LatestRelease(
    AppVersion Version,
    string DisplayVersion,
    string PageUrl,
    string? DownloadUrl);

internal static class LatestReleaseParser
{
    private const string TagPagePrefix =
        "https://github.com/TANLANGE/EXE-huaci-langdu/releases/tag/";

    internal static bool TryParse(string? json, out LatestRelease release)
    {
        release = default;
        if (string.IsNullOrWhiteSpace(json)) return false;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            var root = doc.RootElement;
            if (!root.TryGetProperty("tag_name", out var tagEl) || tagEl.ValueKind != JsonValueKind.String)
                return false;
            var tag = tagEl.GetString();
            if (!AppVersion.TryParse(tag, out var version) || string.IsNullOrWhiteSpace(tag))
                return false;

            var page = ReadHttpUrl(root, "html_url")
                ?? TagPagePrefix + Uri.EscapeDataString(tag.Trim());
            var download = PickSetupUrl(root);
            release = new LatestRelease(version, AppVersion.ToDisplayTag(tag), page, download);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// 下载链接只指向 setup 安装包：文件名以 .exe 结尾，并且带 setup 字样。
    /// 不带 setup 的程序 exe（旧版单文件）不会被当成下载链接。
    /// </summary>
    private static string? PickSetupUrl(JsonElement root)
    {
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return null;

        string? anySetup = null;
        string? x64 = null;
        foreach (var asset in assets.EnumerateArray())
        {
            if (asset.ValueKind != JsonValueKind.Object) continue;
            if (!asset.TryGetProperty("name", out var nameEl) || nameEl.ValueKind != JsonValueKind.String)
                continue;
            var name = nameEl.GetString() ?? "";
            if (!IsSetupName(name))
                continue;
            if (!asset.TryGetProperty("browser_download_url", out var urlEl) || urlEl.ValueKind != JsonValueKind.String)
                continue;
            var url = urlEl.GetString();
            if (!IsHttp(url)) continue;
            anySetup ??= url;
            if (name.Contains("x64", StringComparison.OrdinalIgnoreCase))
                x64 ??= url;
        }
        return x64 ?? anySetup;
    }

    internal static bool IsSetupName(string name) =>
        name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
        && name.Contains("setup", StringComparison.OrdinalIgnoreCase);

    private static string? ReadHttpUrl(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var el) || el.ValueKind != JsonValueKind.String)
            return null;
        var url = el.GetString();
        return IsHttp(url) ? url : null;
    }

    private static bool IsHttp(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
}

/// <summary>当前程序版本，来自程序集信息（csproj 的 Version）。</summary>
internal static class AppVersionInfo
{
    internal static string Current
    {
        get
        {
            var asm = typeof(AppVersionInfo).Assembly;
            var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (string.IsNullOrWhiteSpace(info))
                info = asm.GetName().Version?.ToString();
            return string.IsNullOrWhiteSpace(info) ? "0.0.0" : info;
        }
    }
}
