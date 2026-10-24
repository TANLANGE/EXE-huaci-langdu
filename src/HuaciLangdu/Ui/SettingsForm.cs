using HuaciLangdu.Capture;
using HuaciLangdu.Config;
using HuaciLangdu.SystemHooks;
using HuaciLangdu.Tts;

namespace HuaciLangdu.Ui;

/// <summary>一页式设置窗：触发方式 / 热键 / 音色 / 语速 / 自启 / 试听。</summary>
internal sealed class SettingsForm : Form
{
    private readonly AppConfig _config;
    private readonly SpeakerRouter _router;
    private readonly SelectionCapture _capture;

    private readonly RadioButton _radioAuto = new() { Text = "划完词自动读", AutoSize = true };
    private readonly RadioButton _radioHotkey = new() { Text = "按快捷键读（默认 Ctrl+Shift+空格，可改）", AutoSize = true };
    private readonly RadioButton _radioCopy = new() { Text = "复制（Ctrl+C）即读", AutoSize = true };
    private readonly TextBox _hotkeyBox = new() { Width = 160, ReadOnly = true, BackColor = SystemColors.Window };
    private readonly Label _hotkeyHint = new() { AutoSize = true, ForeColor = Color.Gray, Text = "点一下框，然后按新组合键" };
    private readonly ComboBox _voiceBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 330 };
    private readonly Button _previewBtn = new() { Text = "试听", AutoSize = true };
    private readonly TrackBar _rateSlider = new() { Minimum = 1, Maximum = 30, TickFrequency = 1, Width = 240, AutoSize = true };
    private readonly NumericUpDown _rateNum = new() { Minimum = 0.1M, Maximum = 3.0M, Increment = 0.1M, DecimalPlaces = 1, Width = 70 };
    private readonly CheckBox _autostart = new() { Text = "开机自动启动", AutoSize = true };
    private readonly Button _helpBtn = new() { Text = "使用说明", AutoSize = true };
    private readonly Button _closeBtn = new() { Text = "关闭", AutoSize = true };

    private List<EdgeVoice> _voices = new(EdgeTtsClient.FallbackVoices);
    private bool _syncing;

    public SettingsForm(AppConfig config, SpeakerRouter router, SelectionCapture capture)
    {
        _config = config;
        _router = router;
        _capture = capture;

        Text = "划词朗读 · 设置";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Microsoft YaHei UI", 9F);
        ClientSize = new Size(460, 360);

        BuildLayout();
        WireEvents();
        LoadFromConfig();
        _ = LoadVoicesAsync();
    }

    private void BuildLayout()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            Padding = new Padding(12),
        };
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

        // 触发方式（三选一占三行）
        var triggerGroup = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Dock = DockStyle.Fill };
        triggerGroup.Controls.AddRange(new Control[] { _radioAuto, _radioHotkey, _radioCopy });
        AddRow("触发方式", triggerGroup, 78);
        AddRow("快捷键", BuildFlow(_hotkeyBox, _hotkeyHint));
        AddRow("音色", BuildFlow(_voiceBox, _previewBtn));
        AddRow("语速", BuildFlow(_rateSlider, new Label { Text = "倍", AutoSize = true, Padding = new Padding(4, 6, 0, 0) }, _rateNum));
        AddRow("启动", _autostart);
        AddRow("", BuildFlow(_helpBtn, _closeBtn), 40);

        Controls.Add(panel);
    }

    private static Control BuildFlow(params Control[] controls)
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
            var mods = new List<string>();
            if (e.Control) mods.Add("Ctrl");
            if (e.Shift) mods.Add("Shift");
            if (e.Alt) mods.Add("Alt");
            if (mods.Count == 0)
            {
                _hotkeyHint.Text = "至少要带 Ctrl / Shift / Alt 之一";
                _hotkeyHint.ForeColor = Color.OrangeRed;
                e.SuppressKeyPress = true;
                return;
            }
            var text = string.Join("+", mods) + "+" + e.KeyCode;
            _config.Hotkey = text;
            _config.Save();
            _capture.SetHotkey(text);
            _hotkeyBox.Text = text;
            e.SuppressKeyPress = true;
        };

        _voiceBox.SelectedIndexChanged += (_, _) =>
        {
            if (_syncing || _voiceBox.SelectedItem is not EdgeVoice voice) return;
            _config.Voice = voice.Name;
            _config.Save();
            _router.Voice = voice.Name;
        };

        _previewBtn.Click += (_, _) =>
        {
            _router.Voice = _config.Voice;
            _router.RateMultiplier = _config.Rate;
            _ = _router.SpeakAsync("你好，这是当前音色和语速的试听效果。");
        };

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
    }

    private void SaveRate()
    {
        _config.Rate = Math.Round((double)_rateNum.Value, 1);
        _config.Save();
        _router.RateMultiplier = _config.Rate;
    }

    private void LoadFromConfig()
    {
        _syncing = true;
        _radioAuto.Checked = _config.TriggerMode == TriggerMode.Auto;
        _radioHotkey.Checked = _config.TriggerMode == TriggerMode.Hotkey;
        _radioCopy.Checked = _config.TriggerMode == TriggerMode.Copy;
        _hotkeyBox.Text = _config.Hotkey;
        _rateSlider.Value = (int)Math.Round(_config.Rate * 10);
        _rateNum.Value = (decimal)_config.Rate;
        _autostart.Checked = Autostart.IsEnabled();
        _syncing = false;
    }

    private async Task LoadVoicesAsync()
    {
        var voices = await Task.Run(() => EdgeTtsClient.FetchVoicesAsync());
        if (voices is { Count: > 0 })
            _voices = voices;
        FillVoiceBox();
    }

    private void FillVoiceBox()
    {
        void Work()
        {
            _syncing = true;
            _voiceBox.Items.Clear();
            EdgeVoice? current = null;
            foreach (var v in _voices)
            {
                _voiceBox.Items.Add(v);
                if (v.Name == _config.Voice) current = v;
            }
            current ??= _voices.Count > 0 ? _voices[0] : null;
            if (current != null)
            {
                _voiceBox.SelectedItem = current;
                _router.Voice = current.Name;
            }
            _syncing = false;
        }
        if (InvokeRequired) BeginInvoke(Work); else Work();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (_capture.Mode == TriggerMode.Hotkey)
        {
            _hotkeyHint.Text = "若显示红色说明热键被占用，请按新组合键";
            _hotkeyHint.ForeColor = Color.OrangeRed;
        }
    }
}
