using System.Runtime.InteropServices;
using static HuaciLangdu.Capture.NativeMethods;

namespace HuaciLangdu.Capture;

/// <summary>
/// 全局 Esc 监听：只在朗读期间挂上，听到 Esc 就通知（不吞按键，Esc 照常生效）。
/// </summary>
internal sealed class EscHook : IDisposable
{
    private LowLevelProc _proc = null!;
    private IntPtr _hook = IntPtr.Zero;

    public event Action? EscPressed;

    public void Install()
    {
        if (_hook != IntPtr.Zero) return;
        _proc = HookCallback;
        using var curProcess = System.Diagnostics.Process.GetCurrentProcess();
        using var mainModule = curProcess.MainModule!;
        _hook = SetWindowsHookEx(WhKeyboardLl, _proc, GetModuleHandle(mainModule.ModuleName), 0);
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
        if (nCode >= 0 && (int)wParam == WmKeyDown)
        {
            var info = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
            if (info.VkCode == VkEscape)
            {
                EscPressed?.Invoke();
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose() => Uninstall();
}
