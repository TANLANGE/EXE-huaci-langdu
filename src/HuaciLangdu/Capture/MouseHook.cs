using System.Runtime.InteropServices;
using static HuaciLangdu.Capture.NativeMethods;

namespace HuaciLangdu.Capture;

/// <summary>底层鼠标钩子：只关心「左键松开」这个时机（划词结束的信号）。</summary>
internal sealed class MouseHook : IDisposable
{
    private LowLevelProc _proc = null!;
    private IntPtr _hook = IntPtr.Zero;

    /// <summary>左键松开时触发（在钩子线程，即 UI 线程）。</summary>
    public event Action? LeftButtonUp;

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

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && (int)wParam == WmLButtonUp)
        {
            LeftButtonUp?.Invoke();
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
        GC.KeepAlive(_proc);
    }
}
