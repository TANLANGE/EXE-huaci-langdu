using System.Runtime.InteropServices;
using HuaciLangdu.Config;
using static HuaciLangdu.Capture.NativeMethods;

namespace HuaciLangdu.Capture;

/// <summary>
/// 借取选区文字：备份剪贴板 → 模拟 Ctrl+C → 读取 → 还原剪贴板。
/// 全部重活在后台 STA 线程做，界面线程零负担（这是不卡鼠标的关键）。
/// 以及真 Ctrl+C 监听（复制即读模式）。
/// </summary>
internal sealed class SelectionCapture : IDisposable
{
    private const long CaptureThrottleMs = 700;

    private readonly MouseHook _mouseHook = new();
    private readonly HotkeyManager _hotkey = new();
    private ClipboardWatcher? _clipboardWatcher;
    private long _lastCaptureMs; // 0 = 尚未抓取过
    private volatile bool _disposed;

    public TriggerMode Mode { get; set; } = TriggerMode.Auto;
    public string Hotkey { get; set; } = "Ctrl+Shift+Space";
    public bool Paused { get; set; }

    /// <summary>捕获到新选区文本（订阅方自行处理线程切换）。</summary>
    public event Action<string>? TextCaptured;

    /// <summary>热键注册失败（被占用），UI 提示用。</summary>
    public event Action? HotkeyConflict;

    public void Start()
    {
        _mouseHook.SelectionFinished += OnSelectionFinished;
        _hotkey.Pressed += OnHotkeyPressed;
        ApplyMode();
    }

    /// <summary>按当前模式装卸钩子：自动读才需要鼠标钩子，快捷键/复制模式完全不装。</summary>
    public void ApplyMode()
    {
        _hotkey.Unregister();
        _clipboardWatcher?.Dispose();
        _clipboardWatcher = null;

        switch (Mode)
        {
            case TriggerMode.Auto:
                _mouseHook.Install();
                break;
            case TriggerMode.Hotkey:
                _mouseHook.Uninstall();
                if (!_hotkey.Register(Hotkey))
                    HotkeyConflict?.Invoke();
                break;
            case TriggerMode.Copy:
                _mouseHook.Uninstall();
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

    private void OnSelectionFinished()
    {
        if (Paused || Mode != TriggerMode.Auto) return;
        ScheduleCapture();
    }

    private void OnHotkeyPressed()
    {
        if (Paused) return;
        ScheduleCapture();
    }

    private void OnRealClipboardChange(string? text)
    {
        if (Paused) return;
        if (string.IsNullOrEmpty(text)) return;
        TextCaptured?.Invoke(text);
    }

    /// <summary>节流后把抓取工作丢给后台 STA 线程（界面线程立刻返回，不拖累鼠标）。</summary>
    private void ScheduleCapture()
    {
        if (_disposed) return;
        var now = Environment.TickCount64;
        var last = Interlocked.Read(ref _lastCaptureMs);
        if (last != 0 && now - last < CaptureThrottleMs)
        {
            DebugLog.Write($"节流拦截（距上次 {(now - last)}ms）");
            return;
        }
        Interlocked.Exchange(ref _lastCaptureMs, now);
        DebugLog.Write("安排后台抓取");

        var thread = new Thread(CaptureWorker)
        {
            IsBackground = true,
            Name = "HuaciLangdu.Capture",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    /// <summary>后台 STA 线程：完整执行借取流程，失败静默放弃本次。</summary>
    private void CaptureWorker()
    {
        try
        {
            DebugLog.Write("worker: 启动");
            PumpSleep(120); // 等应用把选区落实（带消息泵，剪贴板 OLE 不会挂死）

            var backup = Safe(() => Clipboard.GetDataObject());
            DebugLog.Write($"worker: 已备份剪贴板(空={backup == null})");

            SendCtrlC();
            DebugLog.Write("worker: 已发送 Ctrl+C");

            PumpSleep(180);
            var text = Safe(() => Clipboard.ContainsText() ? Clipboard.GetText() : null);
            if (string.IsNullOrEmpty(text))
            {
                PumpSleep(250);
                text = Safe(() => Clipboard.ContainsText() ? Clipboard.GetText() : null);
            }
            DebugLog.Write($"worker: 读到文本(空={string.IsNullOrEmpty(text)})");

            if (backup != null)
                SafeRun(() => Clipboard.SetDataObject(backup, true));
            DebugLog.Write("worker: 已还原剪贴板");

            if (!string.IsNullOrEmpty(text) && !_disposed)
                TextCaptured?.Invoke(text);
        }
        catch (Exception ex)
        {
            DebugLog.Write($"捕获失败: {ex.Message}");
        }
    }

    /// <summary>可中断的等待，同时泵消息（STA 线程做剪贴板 OLE 必须泵，否则偶发死锁）。</summary>
    private static void PumpSleep(int milliseconds)
    {
        var until = Environment.TickCount64 + milliseconds;
        while (Environment.TickCount64 < until && !Environment.HasShutdownStarted)
        {
            Application.DoEvents();
            Thread.Sleep(15);
        }
    }

    private static void SendCtrlC()
    {
        keybd_event(VkControl, 0, 0, UIntPtr.Zero);
        keybd_event((byte)'C', 0, 0, UIntPtr.Zero);
        keybd_event((byte)'C', 0, KeyeventfKeyup, UIntPtr.Zero);
        keybd_event(VkControl, 0, KeyeventfKeyup, UIntPtr.Zero);
    }

    private static T? Safe<T>(Func<T?> action) where T : class
    {
        try
        {
            return action();
        }
        catch
        {
            return null; // 剪贴板被占用等 → 放弃
        }
    }

    private static void SafeRun(Action action)
    {
        try
        {
            action();
        }
        catch
        {
            // 还原失败不致命
        }
    }

    public void Dispose()
    {
        _disposed = true;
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
