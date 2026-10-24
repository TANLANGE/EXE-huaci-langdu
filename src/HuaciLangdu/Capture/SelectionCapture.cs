using System.Runtime.InteropServices;
using HuaciLangdu.Config;
using static HuaciLangdu.Capture.NativeMethods;

namespace HuaciLangdu.Capture;

/// <summary>
/// 借取选区文字：备份剪贴板 → 模拟 Ctrl+C → 读取 → 还原剪贴板。
/// 以及真 Ctrl+C 监听（复制即读模式）。
/// </summary>
internal sealed class SelectionCapture : IDisposable
{
    private readonly MouseHook _mouseHook = new();
    private readonly HotkeyManager _hotkey = new();
    private ClipboardWatcher? _clipboardWatcher;
    private System.Windows.Forms.Timer? _debounceTimer;
    private bool _simulating;

    public TriggerMode Mode { get; set; } = TriggerMode.Auto;
    public string Hotkey { get; set; } = "Ctrl+Shift+Space";
    public bool Paused { get; set; }

    /// <summary>捕获到新选区文本（已由调用方去重；在 UI 线程触发）。</summary>
    public event Action<string>? TextCaptured;

    /// <summary>热键注册失败（被占用），UI 提示用。</summary>
    public event Action? HotkeyConflict;

    public void Start()
    {
        _debounceTimer = new System.Windows.Forms.Timer { Interval = 400 };
        _debounceTimer.Tick += (_, _) =>
        {
            _debounceTimer!.Stop();
            CaptureSelection();
        };
        _mouseHook.LeftButtonUp += OnLeftButtonUp;
        _mouseHook.Install();
        _hotkey.Pressed += OnHotkeyPressed;
        ApplyMode();
    }

    public void ApplyMode()
    {
        _hotkey.Unregister();
        _clipboardWatcher?.Dispose();
        _clipboardWatcher = null;

        switch (Mode)
        {
            case TriggerMode.Hotkey:
                if (!_hotkey.Register(Hotkey))
                    HotkeyConflict?.Invoke();
                break;
            case TriggerMode.Copy:
                _clipboardWatcher = new ClipboardWatcher();
                _clipboardWatcher.ClipboardChanged += OnRealClipboardChange;
                _clipboardWatcher.Start();
                break;
        }
    }

    public void SetHotkey(string hotkeyText)
    {
        Hotkey = hotkeyText;
        if (Mode == TriggerMode.Hotkey)
        {
            if (!_hotkey.Register(hotkeyText))
                HotkeyConflict?.Invoke();
        }
    }

    private void OnLeftButtonUp()
    {
        if (Paused || Mode != TriggerMode.Auto) return;
        _debounceTimer?.Stop();
        _debounceTimer?.Start(); // 防抖：停止划词 400ms 后才动手
    }

    private void OnHotkeyPressed()
    {
        if (Paused) return;
        CaptureSelection();
    }

    private void OnRealClipboardChange(string? text)
    {
        if (Paused || _simulating) return; // 我们自己模拟的复制不算
        if (string.IsNullOrEmpty(text)) return;
        TextCaptured?.Invoke(text);
    }

    /// <summary>模拟 Ctrl+C 抓取当前选区（必须在 UI/STA 线程调用）。</summary>
    private async void CaptureSelection()
    {
        if (_simulating) return;
        _simulating = true;
        try
        {
            // 备份剪贴板（含文件等非文本格式，读完尽量原样还原）
            var backup = Clipboard.GetDataObject();

            keybd_event(VkControl, 0, 0, UIntPtr.Zero);
            keybd_event((byte)'C', 0, 0, UIntPtr.Zero);
            keybd_event((byte)'C', 0, KeyeventfKeyup, UIntPtr.Zero);
            keybd_event(VkControl, 0, KeyeventfKeyup, UIntPtr.Zero);

            await Task.Delay(150);
            var text = SafeGetClipboardText();
            if (string.IsNullOrEmpty(text))
            {
                await Task.Delay(250);
                text = SafeGetClipboardText();
            }

            RestoreClipboard(backup);

            if (!string.IsNullOrEmpty(text))
                TextCaptured?.Invoke(text);
        }
        catch (Exception ex)
        {
            DebugLog.Write($"捕获失败: {ex.Message}");
        }
        finally
        {
            _simulating = false;
        }
    }

    private static string? SafeGetClipboardText()
    {
        try
        {
            return Clipboard.ContainsText() ? Clipboard.GetText() : null;
        }
        catch
        {
            return null; // 剪贴板被占用等
        }
    }

    private static void RestoreClipboard(IDataObject? backup)
    {
        try
        {
            if (backup != null)
                Clipboard.SetDataObject(backup, true);
        }
        catch
        {
            // 还原失败不致命
        }
    }

    public void Dispose()
    {
        _debounceTimer?.Dispose();
        _mouseHook.Dispose();
        _hotkey.Dispose();
        _clipboardWatcher?.Dispose();
    }
}

/// <summary>监听剪贴板变化（复制即读模式用；隐藏窗口 + AddClipboardFormatListener）。</summary>
internal sealed class ClipboardWatcher : NativeWindow, IDisposable
{
    private const int WmClipboardUpdate = 0x031D;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AddClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    public event Action<string?>? ClipboardChanged;

    public void Start()
    {
        if (Handle != IntPtr.Zero) return;
        CreateHandle(new CreateParams());
        if (!AddClipboardFormatListener(Handle))
            throw new InvalidOperationException("剪贴板监听启动失败");
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmClipboardUpdate)
        {
            string? text = null;
            try
            {
                if (Clipboard.ContainsText()) text = Clipboard.GetText();
            }
            catch
            {
                // 忙时忽略
            }
            ClipboardChanged?.Invoke(text);
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (Handle != IntPtr.Zero)
        {
            RemoveClipboardFormatListener(Handle);
            DestroyHandle();
        }
    }
}
