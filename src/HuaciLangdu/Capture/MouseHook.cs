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
    private const int DragThresholdPx = 4;

    private LowLevelProc _proc = null!;
    private IntPtr _hook = IntPtr.Zero;
    private Point _downPos;
    private Point _lastClickPos;
    private long _lastClickMs = long.MinValue;

    /// <summary>划词结束（拖拽松手或双击选词）时触发；在钩子线程（UI 线程）触发，回调必须极快。</summary>
    public event Action? SelectionFinished;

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
                    _downPos = new Point(info.PtX, info.PtY);
                }
                else
                {
                    var up = new Point(info.PtX, info.PtY);
                    var dragged = Math.Abs(up.X - _downPos.X) > DragThresholdPx
                                  || Math.Abs(up.Y - _downPos.Y) > DragThresholdPx;
                    var nowMs = Environment.TickCount64;
                    var isDouble = nowMs - _lastClickMs <= GetDoubleClickTime()
                                   && Math.Abs(up.X - _lastClickPos.X) <= DragThresholdPx
                                   && Math.Abs(up.Y - _lastClickPos.Y) <= DragThresholdPx;
                    _lastClickMs = nowMs;
                    _lastClickPos = up;
                    if (dragged || isDouble)
                    {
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

internal readonly record struct Point(int X, int Y);
