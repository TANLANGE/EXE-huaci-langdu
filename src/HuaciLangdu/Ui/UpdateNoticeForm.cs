using System.Diagnostics;

namespace HuaciLangdu.Ui;

/// <summary>
/// 发现新版本时的非模态提示。不抢焦点，避免打断正在进行的朗读。
/// 只打开链接，不下载、不替换程序。
/// </summary>
internal sealed class UpdateNoticeForm : Form
{
    private const int WsExNoActivate = 0x08000000;

    private readonly Label _headline;
    private readonly LinkLabel _page;
    private readonly LinkLabel _download;
    private string? _pageUrl;
    private string? _downloadUrl;

    public UpdateNoticeForm()
    {
        Text = "划词朗读";
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        MaximizeBox = false;
        MinimizeBox = false;
        TopMost = false;
        ClientSize = new Size(460, 148);
        Font = new Font("Microsoft YaHei UI", 9F);

        _headline = new Label
        {
            AutoSize = false,
            Location = new Point(16, 16),
            Size = new Size(428, 24),
        };
        _page = new LinkLabel
        {
            AutoSize = false,
            Location = new Point(16, 48),
            Size = new Size(428, 22),
            Text = "打开发行页",
        };
        _download = new LinkLabel
        {
            AutoSize = false,
            Location = new Point(16, 76),
            Size = new Size(428, 22),
            Text = "下载安装包（需自己运行，不会自动替换）",
        };
        var close = new Button
        {
            Text = "关闭",
            Location = new Point(360, 108),
            Size = new Size(80, 28),
        };
        close.Click += (_, _) => Hide();
        _page.LinkClicked += (_, _) => Open(_pageUrl);
        _download.LinkClicked += (_, _) => Open(_downloadUrl);

        Controls.Add(_headline);
        Controls.Add(_page);
        Controls.Add(_download);
        Controls.Add(close);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WsExNoActivate;
            return cp;
        }
    }

    public void Present(string headline, string? pageUrl, string? downloadUrl)
    {
        _headline.Text = headline;
        _pageUrl = pageUrl;
        _downloadUrl = downloadUrl;
        _page.Visible = !string.IsNullOrWhiteSpace(pageUrl);
        _download.Visible = !string.IsNullOrWhiteSpace(downloadUrl);

        if (!Visible)
        {
            var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
            Location = new Point(area.Left + 16, Math.Max(area.Top, area.Bottom - Height - 16));
        }
        Show();
    }

    private static void Open(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return;
        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            DebugLog.Write($"打开更新链接失败: {ex.Message}");
        }
    }
}
