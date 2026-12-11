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
    private readonly ClipboardEchoFilter _clipboardEcho = new();
    private readonly HotkeyManager _hotkey = new();
    private ClipboardWatcher? _clipboardWatcher;
    private long _lastCaptureMs; // 0 = 尚未抓取过
    private volatile bool _disposed;

    public TriggerMode Mode { get; set; } = TriggerMode.Auto;
    public string Hotkey { get; set; } = "Ctrl+Shift+Space";
    public bool Paused { get; set; }

    /// <summary>捕获到新选区文本（文本, 抓取代号）。代号在安排抓取时分配，用来丢掉停止之后才回来的结果。</summary>
    public event Action<string, int>? TextCaptured;

    /// <summary>安排一次抓取时分配代号。不设置则代号为 0。</summary>
    public Func<int>? AllocateCaptureId { get; set; }

    /// <summary>热键注册失败（被占用），设置窗把提示标红。不表示要回退快捷键。</summary>
    public event Action? HotkeyConflict;

    /// <summary>最近一次注册结果。设置窗据此决定提示是否标红。</summary>
    public HotkeyBindStatus HotkeyStatus { get; private set; } = HotkeyBindStatus.NotAttempted;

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
                HotkeyStatus = HotkeyBindStatus.NotAttempted;
                break;
            case TriggerMode.Hotkey:
                _mouseHook.Uninstall();
                BindCurrentHotkey();
                break;
            case TriggerMode.Copy:
                _mouseHook.Uninstall();
                _clipboardWatcher = new ClipboardWatcher();
                _clipboardWatcher.ClipboardChanged += OnRealClipboardChange;
                _clipboardWatcher.Start();
                HotkeyStatus = HotkeyBindStatus.NotAttempted;
                break;
        }
    }

    public void SetStopButtonHitTest(Func<int, int, bool>? hitTest) => _mouseHook.HitTestStopButton = hitTest;

    public void ClaimStopButtonGesture() => _mouseHook.ClaimStopButtonGesture();

    public void SetHotkey(string hotkeyText)
    {
        Hotkey = hotkeyText;
        if (Mode == TriggerMode.Hotkey)
            BindCurrentHotkey();
        else
            HotkeyStatus = HotkeyBindStatus.NotAttempted;
    }

    private void BindCurrentHotkey()
    {
        HotkeyStatus = _hotkey.Register(Hotkey);
        if (HotkeyStatus == HotkeyBindStatus.Conflict)
            HotkeyConflict?.Invoke();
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

    private void OnRealClipboardChange(string? text, uint sequence)
    {
        if (Paused) return;
        if (string.IsNullOrEmpty(text)) return;
        // 程序自己模拟复制或还原剪贴板引起的变化，不算用户又复制了一次
        if (_clipboardEcho.IsSelfWrite(sequence))
        {
            DebugLog.Write($"复制即读：忽略程序自己写剪贴板 seq={sequence}");
            return;
        }
        // 用户真的复制了：算一次新操作，同一段也可以再读
        var captureId = AllocateCaptureId?.Invoke() ?? 0;
        TextCaptured?.Invoke(text, captureId);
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
        var captureId = AllocateCaptureId?.Invoke() ?? 0;
        var seqTrigger = GetClipboardSequenceNumber(); // 触发瞬间的剪贴板指纹
        DebugLog.Write($"安排后台抓取 seq={seqTrigger} id={captureId}");

        var thread = new Thread(() => CaptureWorker(seqTrigger, captureId))
        {
            IsBackground = true,
            Name = "HuaciLangdu.Capture",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    /// <summary>后台 STA 线程：走 CaptureFlow 决策流程，失败静默放弃本次。</summary>
    private void CaptureWorker(uint seqTrigger, int captureId)
    {
        try
        {
            DebugLog.Write("worker: 启动");
            _clipboardEcho.BeginSelfCapture();
            var port = new SelfWriteTrackingPort(new RealClipboardPort(), _clipboardEcho);
            try
            {
            CaptureFlow.Run(
                port,
                seqTrigger,
                PumpSleep,
                msg => DebugLog.Write($"worker: {msg}"),
                text =>
                {
                    if (!_disposed) TextCaptured?.Invoke(text, captureId);
                });
            }
            finally
            {
                _clipboardEcho.EndSelfCapture();
            }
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

    /// <summary>剪贴板变了（当前文本, 当前剪贴板序列号）。</summary>
    public event Action<string?, uint>? ClipboardChanged;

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
            ClipboardChanged?.Invoke(text, GetClipboardSequenceNumber());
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
