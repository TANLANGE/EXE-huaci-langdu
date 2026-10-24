namespace HuaciLangdu.SystemHooks;

/// <summary>单开保护：第二次启动时通知已运行的实例把设置窗唤到前台。</summary>
internal sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\HuaciLangdu_SingleInstance";
    private const string ShowEventName = @"Local\HuaciLangdu_ShowSettings";

    private readonly Mutex _mutex;
    private EventWaitHandle? _showEvent;
    private Thread? _listener;

    public SingleInstance()
    {
        _mutex = new Mutex(true, MutexName, out var createdNew);
        IsFirstInstance = createdNew;
        if (IsFirstInstance)
        {
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        }
    }

    public bool IsFirstInstance { get; }

    /// <summary>已有实例：发「打开设置窗」信号后返回 false。</summary>
    public bool TryBecomeFirstOrNotify()
    {
        if (IsFirstInstance) return true;
        try
        {
            using var ev = EventWaitHandle.OpenExisting(ShowEventName);
            ev.Set();
        }
        catch
        {
            // 信号失败就当普通退出
        }
        return false;
    }

    /// <summary>首实例：后台线程等待「打开设置」信号。</summary>
    public void StartListening(Action onShowSettings)
    {
        if (_showEvent == null) return;
        _listener = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    _showEvent.WaitOne();
                    onShowSettings();
                }
                catch (Exception ex)
                {
                    DebugLog.Write($"设置窗唤起失败: {ex.Message}");
                    break; // 句柄失效等 → 退出监听
                }
            }
        })
        { IsBackground = true, Name = "HuaciLangdu.ShowListener" };
        _listener.Start();
    }

    public void Dispose()
    {
        if (IsFirstInstance)
        {
            try { _mutex.ReleaseMutex(); } catch { /* 忽略 */ }
        }
        _mutex.Dispose();
        _showEvent?.Dispose();
    }
}
