using HuaciLangdu.Capture;
using HuaciLangdu.Config;
using Point = System.Drawing.Point;
using HuaciLangdu.SystemHooks;
using HuaciLangdu.Tts;

namespace HuaciLangdu.Ui;

/// <summary>设置窗：「基本」+「音色库」两个分页。</summary>
internal sealed class SettingsForm : Form
{
    private const string PreviewSentence = "你好，这是当前音色的试听效果。划词朗读，随选随听。";

    private readonly AppConfig _config;
    private readonly SpeakerRouter _router;
    private readonly SelectionCapture _capture;
    private readonly Func<Task<List<EdgeVoice>>>? _voicesProvider;

    // 基本页
    private readonly RadioButton _radioAuto = new() { Text = "划完词自动读", AutoSize = true };
    private readonly RadioButton _radioHotkey = new() { Text = "按快捷键读（默认 Ctrl+Shift+空格，可改）", AutoSize = true };
    private readonly RadioButton _radioCopy = new() { Text = "复制（Ctrl+C）即读", AutoSize = true };
    private readonly TextBox _hotkeyBox = new() { Width = 160, ReadOnly = true, BackColor = SystemColors.Window };
    private readonly Label _hotkeyHint = new() { AutoSize = true, ForeColor = Color.Gray, Text = HotkeyInput.PromptHint };
    private readonly NumericUpDown _stopX = new() { Minimum = -32000, Maximum = 32000, Width = 72, Increment = 1 };
    private readonly NumericUpDown _stopY = new() { Minimum = -32000, Maximum = 32000, Width = 72, Increment = 1 };
    private readonly Button _resetStopBtn = new() { Text = "默认位置", AutoSize = true };
    private readonly Label _stopPosHint = new() { AutoSize = true, ForeColor = Color.Gray, Text = "朗读时显示在主屏；拖动圆点或改坐标都会记住。" };
    private readonly TrackBar _rateSlider = new() { Minimum = 1, Maximum = 30, TickFrequency = 1, Width = 230, AutoSize = true };
    private readonly NumericUpDown _rateNum = new() { Minimum = 0.1M, Maximum = 3.0M, Increment = 0.1M, DecimalPlaces = 1, Width = 70 };
    private readonly CheckBox _autostart = new() { Text = "开机自动启动", AutoSize = true };

    // 音色库页
    private readonly Label _currentVoiceLabel = new() { AutoSize = true, Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold), Padding = new Padding(4, 6, 0, 0) };
    private readonly ListBox _myList = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly ComboBox _langBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
    private readonly ComboBox _genderBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 92 };
    private readonly ComboBox _voicePickBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 296 };
    private readonly TextBox _searchBox = new() { Width = 190, PlaceholderText = "也可以直接输入：晓晓 / Yunxi / 日语" };
    private readonly Button _useBtn = new() { Text = "设为当前", AutoSize = true };
    private readonly Button _previewMyBtn = new() { Text = "试听", AutoSize = true };
    private readonly Button _removeBtn = new() { Text = "移除", AutoSize = true };
    private readonly Button _previewAllBtn = new() { Text = "试听", AutoSize = true, Enabled = false };
    private readonly Button _addBtn = new() { Text = "添加到我的音色", AutoSize = true, Enabled = false };

    /// <summary>语言/性别下拉的占位项。</summary>
    private sealed record FilterOption(string Code, string Display)
    {
        public override string ToString() => Display;
    }

    private readonly Button _helpBtn = new() { Text = "使用说明", AutoSize = true };
    private readonly Button _closeBtn = new() { Text = "关闭", AutoSize = true };
    private readonly Action<Point>? _onStopPositionChanged;

    private List<EdgeVoice> _allVoices = new(EdgeTtsClient.FallbackVoices);
    private bool _syncing;

    public SettingsForm(AppConfig config, SpeakerRouter router, SelectionCapture capture,
        Func<Task<List<EdgeVoice>>>? voicesProvider = null,
        Action<Point>? onStopPositionChanged = null)
    {
        _config = config;
        _router = router;
        _capture = capture;
        _voicesProvider = voicesProvider;
        _onStopPositionChanged = onStopPositionChanged;
        _capture.HotkeyConflict += OnHotkeyConflict;

        Text = "划词朗读 · 设置";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Microsoft YaHei UI", 9F);
        ClientSize = new Size(540, 470);

        BuildLayout();
        WireEvents();
        LoadFromConfig();
        _ = LoadVoicesAsync();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(8) };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildBasicTab());
        tabs.TabPages.Add(BuildVoiceTab());
        root.Controls.Add(tabs, 0, 0);

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        bottom.Controls.Add(_closeBtn);
        bottom.Controls.Add(_helpBtn);
        root.Controls.Add(bottom, 0, 1);

        Controls.Add(root);
    }

    private TabPage BuildBasicTab()
    {
        var page = new TabPage("基本");
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(10) };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        void AddRow(string label, Control control, int height = 34)
        {
            var row = panel.RowCount++;
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            panel.Controls.Add(new Label { Text = label, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, row);
            control.Dock = DockStyle.Fill;
            panel.Controls.Add(control, 1, row);
        }

        var triggerGroup = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Dock = DockStyle.Fill };
        triggerGroup.Controls.AddRange(new Control[] { _radioAuto, _radioHotkey, _radioCopy });
        AddRow("触发方式", triggerGroup, 78);
        AddRow("快捷键", Flow(_hotkeyBox, _hotkeyHint), 40);
        AddRow("停止按钮", BuildStopPositionEditor(), 58);
        AddRow("语速", Flow(_rateSlider, new Label { Text = "倍", AutoSize = true, Padding = new Padding(4, 6, 0, 0) }, _rateNum));
        AddRow("启动", _autostart);
        page.Controls.Add(panel);
        return page;
    }

    private TabPage BuildVoiceTab()
    {
        var page = new TabPage("音色库");
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(10) };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 150));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _currentVoiceLabel.Text = "当前音色：—";
        root.Controls.Add(_currentVoiceLabel, 0, 0);

        // 我的音色
        var myGroup = new GroupBox { Text = "我的音色（划词朗读时可选）", Dock = DockStyle.Fill };
        var myLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        myLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        myLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        myLayout.Controls.Add(_myList, 0, 0);
        var myBtns = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(6) };
        myBtns.Controls.AddRange(new Control[] { _useBtn, _previewMyBtn, _removeBtn });
        myLayout.Controls.Add(myBtns, 1, 0);
        myGroup.Controls.Add(myLayout);
        root.Controls.Add(myGroup, 0, 1);

        // 在线音色库：语言 → 性别 → 音色 三级下拉，或直接输入搜索
        var allGroup = new GroupBox { Text = "在线音色库（语言-性别-音色逐级筛选，或直接输入搜索）", Dock = DockStyle.Fill };
        var allLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        allLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        allLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        allLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        allLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var langRow = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 3, 0, 0) };
        langRow.Controls.Add(new Label { Text = "语言", AutoSize = true, Padding = new Padding(0, 6, 4, 0) });
        langRow.Controls.Add(_langBox);
        langRow.Controls.Add(new Label { Text = "性别", AutoSize = true, Padding = new Padding(12, 6, 4, 0) });
        langRow.Controls.Add(_genderBox);
        allLayout.Controls.Add(langRow, 0, 0);

        var pickRow = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 3, 0, 0) };
        pickRow.Controls.Add(new Label { Text = "音色", AutoSize = true, Padding = new Padding(0, 6, 4, 0) });
        pickRow.Controls.Add(_voicePickBox);
        pickRow.Controls.Add(_previewAllBtn);
        pickRow.Controls.Add(_addBtn);
        allLayout.Controls.Add(pickRow, 0, 1);

        var searchRow = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 3, 0, 0) };
        searchRow.Controls.Add(new Label { Text = "搜索", AutoSize = true, Padding = new Padding(0, 6, 4, 0) });
        searchRow.Controls.Add(_searchBox);
        searchRow.Controls.Add(new Label { AutoSize = true, Padding = new Padding(8, 6, 0, 0), ForeColor = Color.Gray, Name = "voiceCountLabel" });
        allLayout.Controls.Add(searchRow, 0, 2);

        allGroup.Controls.Add(allLayout);
        root.Controls.Add(allGroup, 0, 2);

        page.Controls.Add(root);
        return page;
    }

    private Control BuildStopPositionEditor()
    {
        var wrap = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        wrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        wrap.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var line = Flow(
            new Label { Text = "X", AutoSize = true, Padding = new Padding(0, 6, 2, 0) },
            _stopX,
            new Label { Text = "Y", AutoSize = true, Padding = new Padding(8, 6, 2, 0) },
            _stopY,
            _resetStopBtn);
        wrap.Controls.Add(line, 0, 0);
        wrap.Controls.Add(_stopPosHint, 0, 1);
        return wrap;
    }

    private static Control Flow(params Control[] controls)
    {
        var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(0, 3, 0, 0) };
        flow.Controls.AddRange(controls);
        return flow;
    }

    private void WireEvents()
    {
        _radioAuto.CheckedChanged += (_, _) => ApplyTriggerIfChecked(TriggerMode.Auto, _radioAuto);
        _radioHotkey.CheckedChanged += (_, _) => ApplyTriggerIfChecked(TriggerMode.Hotkey, _radioHotkey);
        _radioCopy.CheckedChanged += (_, _) => ApplyTriggerIfChecked(TriggerMode.Copy, _radioCopy);

        _hotkeyBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin) return;
            e.SuppressKeyPress = true;
            TryCommitHotkey(e.Control, e.Shift, e.Alt, e.KeyCode);
        };

        _stopX.ValueChanged += (_, _) => CommitStopPositionFromInputs();
        _stopY.ValueChanged += (_, _) => CommitStopPositionFromInputs();
        _resetStopBtn.Click += (_, _) => ResetStopPosition();

        _rateSlider.ValueChanged += (_, _) =>
        {
            if (_syncing) return;
            _syncing = true;
            _rateNum.Value = (decimal)_rateSlider.Value / 10M;
            _syncing = false;
            SaveRate();
        };
        _rateNum.ValueChanged += (_, _) =>
        {
            if (_syncing) return;
            _syncing = true;
            _rateSlider.Value = (int)Math.Round((double)_rateNum.Value * 10);
            _syncing = false;
            SaveRate();
        };

        _autostart.CheckedChanged += (_, _) =>
        {
            Autostart.SetEnabled(_autostart.Checked);
            _config.AutoStart = _autostart.Checked;
            _config.Save();
        };

        // 音色库
        _myList.SelectedIndexChanged += (_, _) => UpdateVoiceButtons();
        _voicePickBox.SelectedIndexChanged += (_, _) =>
        {
            var has = _voicePickBox.SelectedItem is EdgeVoice;
            _previewAllBtn.Enabled = has;
            _addBtn.Enabled = has;
        };
        _langBox.SelectedIndexChanged += (_, _) => FillVoicePick();
        _genderBox.SelectedIndexChanged += (_, _) => FillVoicePick();
        _searchBox.TextChanged += (_, _) => FillVoicePick();

        _useBtn.Click += (_, _) =>
        {
            if (_myList.SelectedItem is not EdgeVoice v) return;
            _config.Voice = v.Name;
            _config.Save();
            _router.Voice = v.Name;
            RefreshCurrentLabel();
        };
        _previewMyBtn.Click += (_, _) =>
        {
            if (_myList.SelectedItem is EdgeVoice v) _router.SpeakAsync(PreviewSentence, v.Name);
        };
        _previewAllBtn.Click += (_, _) =>
        {
            if (_voicePickBox.SelectedItem is EdgeVoice v) _router.SpeakAsync(PreviewSentence, v.Name);
        };
        _removeBtn.Click += (_, _) =>
        {
            if (_myList.SelectedItem is not EdgeVoice v) return;
            var mine = _config.GetMyVoices();
            if (mine.Count <= 1)
            {
                MessageBox.Show(this, "至少保留一个音色。", "划词朗读", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            mine.Remove(v.Name);
            _config.MyVoices = mine;
            if (_config.Voice == v.Name)
            {
                _config.Voice = mine[0];
                _router.Voice = mine[0];
            }
            _config.Save();
            RefreshMyList();
            RefreshCurrentLabel();
        };
        _addBtn.Click += (_, _) =>
        {
            if (_voicePickBox.SelectedItem is not EdgeVoice v) return;
            var mine = _config.GetMyVoices();
            if (!mine.Contains(v.Name))
            {
                mine.Add(v.Name);
                _config.MyVoices = mine;
                _config.Save();
            }
            RefreshMyList();
        };

        _helpBtn.Click += (_, _) => MessageBox.Show(this, TrayAppContext.HelpText, "使用说明", MessageBoxButtons.OK, MessageBoxIcon.Information);
        _closeBtn.Click += (_, _) => Hide();
        FormClosing += (_, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
            }
        };
    }

    private void ApplyTriggerIfChecked(TriggerMode mode, RadioButton radio)
    {
        if (!radio.Checked || _syncing) return;
        _config.TriggerMode = mode;
        _config.Save();
        _capture.Mode = mode;
        _capture.ApplyMode();
        ShowHotkeyBindFeedback(_capture.HotkeyStatus);
    }

    /// <summary>
    /// 录入快捷键。缺少修饰键时拒绝（防误触）。
    /// 其余先写入配置再注册：被占用或无法注册只把提示标红，不回退、不拦下。
    /// </summary>
    internal bool TryCommitHotkey(bool control, bool shift, bool alt, Keys keyCode)
    {
        if (!HotkeyInput.TryFromKey(control, shift, alt, keyCode.ToString(), out var text, out var reject))
        {
            if (reject.Length > 0)
            {
                _hotkeyHint.Text = reject;
                _hotkeyHint.ForeColor = Color.OrangeRed;
            }
            return false;
        }

        _hotkeyBox.Text = text;
        _config.Hotkey = text;
        _config.Save();
        _capture.SetHotkey(text);
        ShowHotkeyBindFeedback(_capture.HotkeyStatus, savedButNotActive: _capture.Mode != TriggerMode.Hotkey);
        return true;
    }

    internal void ShowHotkeyBindFeedback(HotkeyBindStatus status, bool savedButNotActive = false)
    {
        if (IsDisposed) return;
        var (hint, red) = HotkeyInput.Describe(status, savedButNotActive);
        _hotkeyHint.Text = hint;
        _hotkeyHint.ForeColor = red ? Color.Red : Color.Gray;
    }

    private void OnHotkeyConflict()
    {
        if (IsDisposed) return;
        if (InvokeRequired)
            BeginInvoke(() => ShowHotkeyBindFeedback(HotkeyBindStatus.Conflict));
        else
            ShowHotkeyBindFeedback(HotkeyBindStatus.Conflict);
    }

    internal void SetStopButtonPosition(Point p)
    {
        if (IsDisposed) return;
        void Work()
        {
            _syncing = true;
            _stopX.Value = Math.Clamp((decimal)p.X, _stopX.Minimum, _stopX.Maximum);
            _stopY.Value = Math.Clamp((decimal)p.Y, _stopY.Minimum, _stopY.Maximum);
            _syncing = false;
        }
        if (InvokeRequired) BeginInvoke(Work); else Work();
    }

    private void CommitStopPositionFromInputs()
    {
        if (_syncing) return;
        var clamped = StopButtonPlacement.Clamp(
            new Point((int)_stopX.Value, (int)_stopY.Value),
            StopButtonScreen.PrimaryWorkArea());
        if (clamped.X != (int)_stopX.Value || clamped.Y != (int)_stopY.Value)
            SetStopButtonPosition(clamped);
        _config.StopButtonX = clamped.X;
        _config.StopButtonY = clamped.Y;
        _config.Save();
        _onStopPositionChanged?.Invoke(clamped);
    }

    private void ResetStopPosition()
    {
        _config.StopButtonX = null;
        _config.StopButtonY = null;
        _config.Save();
        var p = StopButtonPlacement.Resolve(null, null, StopButtonScreen.PrimaryWorkArea());
        SetStopButtonPosition(p);
        _onStopPositionChanged?.Invoke(p);
    }

    private void SaveRate()
    {
        _config.Rate = Math.Round((double)_rateNum.Value, 1);
        _config.Save();
        _router.RateMultiplier = _config.Rate;
    }

    private void UpdateVoiceButtons()
    {
        var has = _myList.SelectedItem is EdgeVoice;
        _useBtn.Enabled = has;
        _previewMyBtn.Enabled = has;
        _removeBtn.Enabled = has;
    }

    private void RefreshCurrentLabel()
    {
        var current = _allVoices.FirstOrDefault(v => v.Name == _config.Voice);
        _currentVoiceLabel.Text = $"当前音色：{current?.ToString() ?? _config.Voice}";
    }

    private void RefreshMyList()
    {
        var selectedName = (_myList.SelectedItem as EdgeVoice)?.Name;
        _myList.Items.Clear();
        foreach (var name in _config.GetMyVoices())
        {
            var v = _allVoices.FirstOrDefault(x => x.Name == name);
            _myList.Items.Add(v ?? new EdgeVoice(name, "", name));
        }
        for (var i = 0; i < _myList.Items.Count; i++)
        {
            if (((EdgeVoice)_myList.Items[i]!).Name == selectedName)
            {
                _myList.SelectedIndex = i;
                break;
            }
        }
        if (_myList.SelectedIndex < 0 && _myList.Items.Count > 0) _myList.SelectedIndex = 0;
        UpdateVoiceButtons();
    }

    /// <summary>语言下拉：全部语言 + 按音色表聚合（中文语言排前）。</summary>
    private void FillLanguageCombo()
    {
        _langBox.Items.Clear();
        _langBox.Items.Add(new FilterOption("", "全部语言"));
        var locales = _allVoices
            .Select(v => v.LocaleCode)
            .Where(c => c.Length > 0)
            .Distinct()
            .OrderBy(c => c.StartsWith("zh") ? 0 : 1) // 中文优先
            .ThenBy(c => c)
            .ToList();
        foreach (var code in locales)
        {
            var display = _allVoices.First(v => v.LocaleCode == code).LocaleDisplay;
            _langBox.Items.Add(new FilterOption(code, display));
        }
        _langBox.SelectedIndex = 0;

        _genderBox.Items.Clear();
        _genderBox.Items.Add(new FilterOption("", "全部性别"));
        _genderBox.Items.Add(new FilterOption("Female", "女声"));
        _genderBox.Items.Add(new FilterOption("Male", "男声"));
        _genderBox.SelectedIndex = 0;
    }

    /// <summary>音色下拉：按 语言+性别+搜索词 三级过滤。</summary>
    private void FillVoicePick()
    {
        var lang = (_langBox.SelectedItem as FilterOption)?.Code ?? "";
        var gender = (_genderBox.SelectedItem as FilterOption)?.Code ?? "";
        var keyword = _searchBox.Text.Trim();

        var selectedName = (_voicePickBox.SelectedItem as EdgeVoice)?.Name;
        _voicePickBox.Items.Clear();

        var count = 0;
        foreach (var v in _allVoices)
        {
            if (lang.Length > 0 && v.LocaleCode != lang) continue;
            if (gender.Length > 0 && v.Gender != gender) continue;
            if (keyword.Length > 0
                && !v.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                && !v.FriendlyName.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                && !v.LocaleName.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                && !v.ToString().Contains(keyword, StringComparison.OrdinalIgnoreCase))
                continue;
            _voicePickBox.Items.Add(v);
            count++;
        }

        var countLabel = FindCountLabel();
        if (countLabel != null)
            countLabel.Text = count > 0 ? $"筛出 {count} 个" : "没有匹配的音色";

        for (var i = 0; i < _voicePickBox.Items.Count; i++)
        {
            if (((EdgeVoice)_voicePickBox.Items[i]!).Name == selectedName)
            {
                _voicePickBox.SelectedIndex = i;
                break;
            }
        }
    }

    private Label? FindCountLabel(Control? parent = null)
    {
        parent ??= this;
        foreach (Control c in parent.Controls)
        {
            if (c is Label { Name: "voiceCountLabel" } found) return found;
            var nested = FindCountLabel(c);
            if (nested != null) return nested;
        }
        return null;
    }

    private void LoadFromConfig()
    {
        _syncing = true;
        _radioAuto.Checked = _config.TriggerMode == TriggerMode.Auto;
        _radioHotkey.Checked = _config.TriggerMode == TriggerMode.Hotkey;
        _radioCopy.Checked = _config.TriggerMode == TriggerMode.Copy;
        _hotkeyBox.Text = _config.Hotkey;
        var stopAt = StopButtonPlacement.Resolve(_config.StopButtonX, _config.StopButtonY, StopButtonScreen.PrimaryWorkArea());
        _stopX.Value = Math.Clamp((decimal)stopAt.X, _stopX.Minimum, _stopX.Maximum);
        _stopY.Value = Math.Clamp((decimal)stopAt.Y, _stopY.Minimum, _stopY.Maximum);
        _rateSlider.Value = (int)Math.Round(_config.Rate * 10);
        _rateNum.Value = (decimal)_config.Rate;
        _autostart.Checked = Autostart.IsEnabled();
        _syncing = false;
        ShowHotkeyBindFeedback(_capture.HotkeyStatus);
        RefreshMyList();
        RefreshCurrentLabel();
        FillLanguageCombo();
        FillVoicePick();
    }

    private async Task LoadVoicesAsync()
    {
        try
        {
            if (_voicesProvider != null)
                _allVoices = await _voicesProvider();
        }
        catch
        {
            // 保持内置短名单
        }
        void Work()
        {
            RefreshMyList();
            FillLanguageCombo();
            FillVoicePick();
            RefreshCurrentLabel();
        }
        if (InvokeRequired) BeginInvoke(Work); else Work();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _capture.HotkeyConflict -= OnHotkeyConflict;
        base.Dispose(disposing);
    }
}
