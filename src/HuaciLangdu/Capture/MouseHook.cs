using System.Diagnostics;
using System.Runtime.InteropServices;
using static HuaciLangdu.Capture.NativeMethods;

namespace HuaciLangdu.Capture;

/// <summary>
/// 底层鼠标钩子：只关心「拖拽划词结束」或「双击选词」这两个时机。
/// 普通点击一概不触发回调，钩子本身零开销直通，避免拖累全系统鼠标。
/// </summary>
internal sealed class MouseHook : IDisposable
{
    private readonly MouseGestureTracker _tracker = new();
    private LowLevelProc _proc = null!;
    private IntPtr _hook = IntPtr.Zero;
    private ScreenPoint _downPos;
    private ScreenPoint _lastClickPos;
    private long _lastClickMs = long.MinValue;

    /// <summary>划词结束（拖拽松手或双击选词）时触发；在钩子线程（UI 线程）触发，回调必须极快。</summary>
    public event Action? SelectionFinished;

    /// <summary>屏幕坐标是否落在停止圆点上。按下时调用；圆点消失后不再依赖它。</summary>
    public Func<int, int, bool>? HitTestStopButton { get; set; }

    /// <summary>圆点窗口收到按下时补记，防止钩子坐标没命中但仍是点在圆点上。</summary>
    public void ClaimStopButtonGesture() => _tracker.ClaimStopButton();

    public void Install()
    {
        if (_hook != IntPtr.Zero) return;
        _proc = HookCallback;
        using var curProcess = System.Diagnostics.Process.GetCurrentProcess();
        using var mainModule = curProcess.MainModule!;
        _hook = SetWindowsHookEx(WhMouseLl, _proc, GetModuleHandle(mainModule.ModuleName), 0);
        if (_hook == IntPtr.Zero)
            throw new InvalidOperationException("鼠标监听启动失败（SetWindowsHookEx 返回 0）");
    }

    public void Uninstall()
    {
        if (_hook == IntPtr.Zero) return;
        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
        GC.KeepAlive(_proc);
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var msg = (int)wParam;
            if (msg is WmLButtonDown or WmLButtonUp)
            {
                var info = Marshal.PtrToStructure<MsllHookStruct>(lParam);
                var sw = DebugLog.Enabled ? Stopwatch.StartNew() : null;

                if (msg == WmLButtonDown)
                {
                    var onStop = false;
                    try
                    {
                        onStop = HitTestStopButton?.Invoke(info.PtX, info.PtY) == true;
                    }
                    catch
                    {
                        onStop = false; // 钩子不能因为命中测试失败拖垮系统鼠标
                    }
                    _tracker.PointerDown(onStop);
                    _downPos = new ScreenPoint(info.PtX, info.PtY);
                }
                else
                {
                    var up = new ScreenPoint(info.PtX, info.PtY);
                    var nowMs = Environment.TickCount64;
                    var result = _tracker.PointerUp(
                        _downPos, up, ref _lastClickPos, ref _lastClickMs, nowMs, (int)GetDoubleClickTime());
                    if (result == GestureResult.IgnoreStopButton)
                    {
                        // 松开时圆点可能已经藏起来，不能再拿坐标判断。锚点不动，避免下一击被当成双击。
                        _downPos = up;
                        DebugLog.Write($"钩子忽略停止圆点 ({up.X},{up.Y})");
                    }
                    else if (result == GestureResult.Selection)
                    {
                        var dragged = Math.Abs(up.X - _downPos.X) > MouseGestureTracker.DragThresholdPx
                                      || Math.Abs(up.Y - _downPos.Y) > MouseGestureTracker.DragThresholdPx;
                        DebugLog.Write($"钩子信号: {(dragged ? "拖拽" : "双击")} ({downStr()} → {up.X},{up.Y})");
                        SelectionFinished?.Invoke();
                    }
                }

                if (sw != null)
                {
                    sw.Stop();
                    if (sw.ElapsedMilliseconds > 3)
                        DebugLog.Write($"鼠标钩子回调耗时 {sw.ElapsedMilliseconds}ms");
                }
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose() => Uninstall();

    private string downStr() => $"{_downPos.X},{_downPos.Y}";
}
