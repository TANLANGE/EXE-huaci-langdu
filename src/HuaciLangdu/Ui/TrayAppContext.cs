using HuaciLangdu.Capture;
using HuaciLangdu.Config;
using Point = System.Drawing.Point;
using HuaciLangdu.SystemHooks;
using HuaciLangdu.Text;
using HuaciLangdu.Tts;
using HuaciLangdu.Update;

namespace HuaciLangdu.Ui;

/// <summary>托盘常驻上下文：没有主窗口，程序只在托盘活动。</summary>
internal sealed class TrayAppContext : ApplicationContext
{
    internal const string HelpText =
        "【划词朗读 使用说明】\n\n" +
        "· 划词朗读：在任何软件里选中一段文字，停顿半秒自动念出来（当前触发方式：划完自动读）。\n" +
        "· 停止朗读：按一下 Esc，或点击主屏幕上的红色圆点（只在朗读时出现，并且始终在最前面）。\n" +
        "  圆点可以拖动改位置，设置里也能改坐标；改完会记住，下次朗读还在同一个位置。拖动不会误停。\n" +
        "· 划一段新的词会自动换读新的。\n" +
        "· 快捷键若被其他软件占用，设置里用红字提示，修改仍会保存，不会强迫换一个。\n" +
        "· 网址和邮箱会念成「链接」两个字；逗号句号保留当停顿，其他符号全部过滤。\n" +
        "· 语速可在 0.1 ~ 3.0 倍之间调节；音色在设置窗「音色库」分页里挑选，每个都能试听，\n" +
        "  默认收藏了晓晓和云希，听中意的点「添加到我的音色」。\n" +
        "· 同一段读完或停掉后，没有新的操作就不会再自动读。重新划一次这段、按朗读快捷键，或在复制即读模式下再复制一次，同一段可以再读。\n" +
        "· 断网时自动切换成系统声音顶上。\n" +
        "· 双击托盘图标打开设置窗；右键托盘图标可快速切换选项。\n" +
        "· 右键托盘 → 检查更新。启动时也会在后台看一眼：有新版本才提示，已是最新或查询失败都不打扰。\n" +
        "· 退出程序：托盘图标右键 → 退出。";

    private static readonly double[] RatePresets = { 0.1, 0.5, 1.0, 1.5, 2.0, 3.0 };

    private readonly AppConfig _config;
    private readonly SpeakerRouter _router = new();
    private readonly SelectionCapture _capture;
    private readonly EscHook _escHook = new();
    private readonly SingleInstance _singleInstance;
    private readonly NotifyIcon _tray;
    private readonly Icon _iconIdle = TrayIcons.Create(speaking: false);
    private readonly Icon _iconSpeaking = TrayIcons.Create(speaking: true);
    private readonly ToolStripMenuItem _pauseItem = new("暂停朗读");
    private readonly ToolStripMenuItem _voiceMenu = new("音色");
    private readonly ToolStripMenuItem _rateMenu = new("语速");
    private readonly ToolStripMenuItem _autostartItem = new("开机自启") { CheckOnClick = true };

    private SettingsForm? _settingsForm;
    private UpdateNoticeForm? _updateNotice;
    private readonly CancellationTokenSource _updateCts = new();
    private readonly StopButtonForm _stopButton = new();
    private readonly ReadOnceGate _readOnce = new();
    private bool _fallbackNoticed;
    private bool _isSpeaking;

    /// <summary>界面线程锚点：保证任何后台线程都能可靠地切回 UI 线程。</summary>
    private readonly Control _uiAnchor = new();

    public TrayAppContext(SingleInstance singleInstance)
    {
        _singleInstance = singleInstance;
        _config = AppConfig.Load();
        _uiAnchor.CreateControl(); // 建句柄，锚定 UI 线程（必须最先做）

        _stopButton.StopRequested += () =>
        {
            _stopButton.Dismiss();
            StopFromUser();
        };
        _stopButton.PositionCommitted += SaveStopButtonPosition;

        // 朗读引擎
        _router.Voice = _config.Voice;
        _router.RateMultiplier = _config.Rate;
        _router.SpeakingChanged += speaking =>
        {
            DebugLog.Write(speaking ? "▶ 进入朗读状态" : "■ 朗读结束");
            BeginInvokeOnUi(() => SetSpeakingState(speaking));
        };
        _router.SpeechFinished += (text, completed) =>
        {
            DebugLog.Write($"朗读收尾: 完整读完={completed}");
            // 朗读结束本身不改变判断：同一段只有之后真的又划词、按快捷键或复制，才会再读。
            _readOnce.SpeechFinished(text, completed);
        };
        _router.FallbackNotified += message =>
        {
            DebugLog.Write($"⚠ {message}");
            BeginInvokeOnUi(() =>
            {
                if (_fallbackNoticed) return;
                _fallbackNoticed = true;
                _tray!.ShowBalloonTip(4000, "划词朗读", message, ToolTipIcon.Warning);
            });
        };

        // 托盘（必须先于选区捕获创建：捕获启动时可能立刻弹气泡）
        _tray = new NotifyIcon
        {
            Icon = _iconIdle,
            Text = "划词朗读",
            Visible = true,
            ContextMenuStrip = BuildMenu(),
        };
        _tray.DoubleClick += (_, _) => OpenSettings();

        // 选区捕获
        _capture = new SelectionCapture
        {
            Mode = _config.TriggerMode,
            Hotkey = _config.Hotkey,
        };
        _capture.AllocateCaptureId = () => _readOnce.BeginGesture();
        _capture.SetStopButtonHitTest((x, y) => _stopButton.ContainsScreenPoint(x, y));
        _stopButton.GestureClaimed += () => _capture.ClaimStopButtonGesture();
        _capture.TextCaptured += OnTextCaptured;
        // 快捷键被占用时不回退、不弹窗强迫更换。设置窗根据 HotkeyStatus 把提示标红。
        _capture.Start();

        // Esc 停止朗读：只在朗读期间挂键盘监听，平时不打扰（见 SetSpeakingState）
        _escHook.EscPressed += StopFromUser;

        // 二次启动 → 唤起设置窗（必须切回界面线程：WinForms 不允许在后台线程建窗）
        _singleInstance.StartListening(() => BeginInvokeOnUi(() =>
        {
            DebugLog.Write("收到二次启动信号，打开设置窗");
            OpenSettings();
        }));

        // 开机自启状态以注册表实际状态为准
        _config.AutoStart = _autostartItem.Checked;

        // 后台看一眼最新 Release。失败或已是最新都不提示，也不挡住启动和朗读。
        _ = CheckForUpdateAsync(interactive: false);
    }

    private void StopFromUser()
    {
        // 先作废已经排上的抓取，再停播放。抓取在后台要等一百多毫秒，停止圆点那时已经没了。
        _readOnce.UserStop();
        _router.Stop();
    }

    private void OnTextCaptured(string rawText, int captureId)
    {
        DebugLog.Write($"捕获原文: {rawText.Replace('\n', ' ').Replace('\r', ' ')[..Math.Min(80, rawText.Length)]}");
        var cleaned = TextCleaner.Clean(rawText);
        if (cleaned == null)
        {
            DebugLog.Write("过滤后为空，跳过");
            return;
        }
        if (!_readOnce.ShouldSpeak(cleaned, captureId))
        {
            DebugLog.Write("同一段没有新的划词、快捷键或复制，或是停止后的迟到结果，跳过");
            return;
        }
        _readOnce.MarkSpoken(cleaned, captureId);
        DebugLog.Write($"开始朗读: {cleaned}");
        _ = _router.SpeakAsync(cleaned); // 新文本自动打断旧朗读
    }

    private void SetSpeakingState(bool speaking)
    {
        _isSpeaking = speaking;
        // 只在朗读期间挂 Esc 键盘钩子和停止圆点，其余时间不占屏幕、不打扰键盘
        if (speaking)
        {
            _escHook.Install();
            var spot = StopButtonPlacement.Resolve(
                _config.StopButtonX, _config.StopButtonY, StopButtonScreen.PrimaryWorkArea());
            _stopButton.Present(spot);
        }
        else
        {
            _escHook.Uninstall();
            _stopButton.Dismiss();
        }
        _tray.Icon = speaking ? _iconSpeaking : _iconIdle;
    }

    private void BeginInvokeOnUi(Action action)
    {
        // 后台线程事件 → UI 线程；用句柄已建好的锚点控件中转
        if (_uiAnchor.InvokeRequired)
        {
            _uiAnchor.BeginInvoke(action);
        }
        else
        {
            action();
        }
    }

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();

        _pauseItem.Click += (_, _) =>
        {
            _capture.Paused = !_capture.Paused;
            if (_capture.Paused) _router.Stop();
            _pauseItem.Text = _capture.Paused ? "恢复朗读" : "暂停朗读";
        };
        menu.Items.Add(_pauseItem);
        menu.Items.Add(new ToolStripSeparator());

        var settingsItem = new ToolStripMenuItem("设置(&S)");
        settingsItem.Click += (_, _) => OpenSettings();
        menu.Items.Add(settingsItem);

        // 触发方式（单选）
        var triggerMenu = new ToolStripMenuItem("触发方式");
        foreach (var (mode, text) in new[]
        {
            (TriggerMode.Auto, "划完自动读"),
            (TriggerMode.Hotkey, "快捷键读"),
            (TriggerMode.Copy, "复制即读"),
        })
        {
            var item = new ToolStripMenuItem(text) { Tag = mode, CheckOnClick = false };
            item.Click += (_, _) =>
            {
                _config.TriggerMode = mode;
                _config.Save();
                _capture.Mode = mode;
                _capture.ApplyMode();
                RefreshMenuChecks(menu);
            };
            triggerMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(triggerMenu);

        // 音色（打开时填充）
        _voiceMenu.DropDownOpening += (_, _) => FillVoiceMenu();
        menu.Items.Add(_voiceMenu);

        // 语速预设
        foreach (var preset in RatePresets)
        {
            var value = preset;
            var item = new ToolStripMenuItem($"{value:0.#} 倍") { Tag = value, CheckOnClick = false };
            item.Click += (_, _) =>
            {
                _config.Rate = value;
                _config.Save();
                _router.RateMultiplier = value;
                RefreshMenuChecks(menu);
            };
            _rateMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(_rateMenu);

        _autostartItem.Checked = Autostart.IsEnabled();
        _autostartItem.CheckedChanged += (_, _) =>
        {
            Autostart.SetEnabled(_autostartItem.Checked);
            _config.AutoStart = _autostartItem.Checked;
            _config.Save();
        };
        menu.Items.Add(_autostartItem);

        menu.Items.Add(new ToolStripSeparator());
        var updateItem = new ToolStripMenuItem("检查更新");
        updateItem.Click += (_, _) => _ = CheckForUpdateAsync(interactive: true);
        menu.Items.Add(updateItem);

        var helpItem = new ToolStripMenuItem("使用说明");
        helpItem.Click += (_, _) => MessageBox.Show(HelpText, "划词朗读 · 使用说明",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
        menu.Items.Add(helpItem);

        var exitItem = new ToolStripMenuItem("退出");
        exitItem.Click += (_, _) => ExitApplication();
        menu.Items.Add(exitItem);

        menu.Opening += (_, _) =>
        {
            try
            {
                RefreshMenuChecks(menu);
            }
            catch (Exception ex)
            {
                DebugLog.Write($"菜单刷新失败: {ex.Message}"); // 托盘菜单绝不能崩
            }
        };
        return menu;
    }

    private void RefreshMenuChecks(ContextMenuStrip menu)
    {
        ApplyMenuChecks(menu, _config, _autostartItem);
    }

    /// <summary>按配置刷新菜单勾选（分隔线等非菜单项跳过——右键菜单崩溃的教训）。</summary>
    internal static void ApplyMenuChecks(ContextMenuStrip menu, AppConfig config, ToolStripMenuItem? skipItem = null)
    {
        foreach (ToolStripItem top in menu.Items)
        {
            if (top is not ToolStripMenuItem menuTop) continue; // 跳过分隔线等
            if (skipItem != null && ReferenceEquals(menuTop, skipItem)) continue;
            if (menuTop.Tag is TriggerMode mode)
                menuTop.Checked = config.TriggerMode == mode;
            foreach (ToolStripItem subItem in menuTop.DropDownItems)
            {
                if (subItem is not ToolStripMenuItem sub) continue;
                if (sub.Tag is TriggerMode m2)
                    sub.Checked = config.TriggerMode == m2;
                else if (sub.Tag is string voice)
                    sub.Checked = config.Voice == voice;
                else if (sub.Tag is double rate)
                    sub.Checked = Math.Abs(config.Rate - rate) < 0.001;
            }
        }
    }

    private void FillVoiceMenu()
    {
        _voiceMenu.DropDownItems.Clear();
        var placeholder = new ToolStripMenuItem("正在获取音色列表…") { Enabled = false };
        _voiceMenu.DropDownItems.Add(placeholder);
        _ = FillVoiceMenuAsync(placeholder);
    }

    private async Task FillVoiceMenuAsync(ToolStripMenuItem placeholder)
    {
        var all = await GetVoicesAsync();
        void Work()
        {
            _voiceMenu.DropDownItems.Clear();
            // 只显示「我的音色」（默认晓晓/云希），其他在设置的音色库分页里添加
            foreach (var name in _config.GetMyVoices())
            {
                var v = all.FirstOrDefault(x => x.Name == name);
                var item = new ToolStripMenuItem(v?.ToString() ?? name) { Tag = name };
                var captured = name;
                item.Click += (_, _) =>
                {
                    _config.Voice = captured;
                    _config.Save();
                    _router.Voice = captured;
                    var owner = _tray.ContextMenuStrip;
                    if (owner != null) RefreshMenuChecks(owner);
                };
                _voiceMenu.DropDownItems.Add(item);
            }
            _voiceMenu.DropDownItems.Add(new ToolStripSeparator());
            var more = new ToolStripMenuItem("打开设置，添加更多音色…");
            more.Click += (_, _) => OpenSettings();
            _voiceMenu.DropDownItems.Add(more);

            var owner2 = _tray.ContextMenuStrip;
            if (owner2 != null) RefreshMenuChecks(owner2);
        }
        if (_voiceMenu.DropDown.InvokeRequired) _voiceMenu.DropDown.BeginInvoke(Work); else Work();
    }

    private Task<List<EdgeVoice>?>? _voicesCache;

    /// <summary>在线音色全表（缓存；失败退回内置短名单）。</summary>
    internal async Task<List<EdgeVoice>> GetVoicesAsync()
    {
        _voicesCache ??= Task.Run(() => EdgeTtsClient.FetchVoicesAsync());
        var list = await _voicesCache.ConfigureAwait(false);
        return list is { Count: > 0 }
            ? list
            : new List<EdgeVoice>(EdgeTtsClient.FallbackVoices);
    }

    private void SaveStopButtonPosition(Point p)
    {
        _config.StopButtonX = p.X;
        _config.StopButtonY = p.Y;
        _config.Save();
        DebugLog.Write($"停止按钮位置已保存 ({p.X}, {p.Y})");
        if (_settingsForm is { IsDisposed: false })
            _settingsForm.SetStopButtonPosition(p);
    }

    private void OpenSettings()
    {
        _settingsForm ??= new SettingsForm(_config, _router, _capture, GetVoicesAsync, _stopButton.MoveTo);
        if (_settingsForm.IsDisposed)
            _settingsForm = new SettingsForm(_config, _router, _capture, GetVoicesAsync, _stopButton.MoveTo);
        _settingsForm.Show();
        _settingsForm.BringToFront();
        _settingsForm.WindowState = FormWindowState.Normal;
    }

    private async Task CheckForUpdateAsync(bool interactive)
    {
        try
        {
            var offer = await UpdateChecker.CheckAsync(
                AppVersionInfo.Current,
                UpdateChecker.DefaultTimeout,
                cancellationToken: _updateCts.Token).ConfigureAwait(false);
            if (!offer.ShouldNotify(interactive))
            {
                if (offer.Availability == UpdateAvailability.Unavailable)
                    DebugLog.Write("检查更新：没有结果（网络、超时或返回无法识别），已跳过");
                return;
            }

            try
            {
                BeginInvokeOnUi(() => ShowUpdateOffer(offer));
            }
            catch (Exception ex)
            {
                DebugLog.Write($"检查更新提示失败: {ex.GetType().Name}");
            }
        }
        catch (Exception ex)
        {
            DebugLog.Write($"检查更新失败: {ex.GetType().Name}");
        }
    }

    private void ShowUpdateOffer(UpdateOffer offer)
    {
        if (_uiAnchor.IsDisposed) return;
        var headline = offer.Headline;
        if (headline == null) return;

        if (offer.Availability == UpdateAvailability.UpToDate)
        {
            _tray.ShowBalloonTip(4000, "划词朗读", headline, ToolTipIcon.Info);
            return;
        }

        var balloon = offer.BalloonText() ?? headline;
        _tray.ShowBalloonTip(8000, "划词朗读", balloon, ToolTipIcon.Info);

        if (_updateNotice == null || _updateNotice.IsDisposed)
            _updateNotice = new UpdateNoticeForm();
        _updateNotice.Present(headline, offer.ReleasePageUrl, offer.DownloadUrl);
    }

    private void ExitApplication()
    {
        _tray.Visible = false;
        _settingsForm?.Close();
        ExitThread();
    }

    protected override void ExitThreadCore()
    {
        _updateCts.Cancel();
        _capture.Dispose();
        _escHook.Dispose();
        _stopButton.Dispose();
        if (_updateNotice is { IsDisposed: false })
            _updateNotice.Dispose();
        _router.Dispose();
        _tray.Dispose();
        _iconIdle.Dispose();
        _iconSpeaking.Dispose();
        _uiAnchor.Dispose();
        _singleInstance.Dispose();
        base.ExitThreadCore();
    }
}
