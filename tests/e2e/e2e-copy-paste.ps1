# E2E: 复制粘贴干扰全面验证（自动读模式）
# 测试1: 划词后用户按 Ctrl+C → 用户内容保留
# 测试2: 按住 Ctrl 划词 → Ctrl 不被松开
# 测试3: 无选区划词 → 不读旧剪贴板
$ErrorActionPreference = "Stop"
$marker = "$env:TEMP\e2e-marker.txt"
Remove-Item $marker -ErrorAction SilentlyContinue

# 1. 建置顶测试窗（带可选中文本框）
$inner = @'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$form = New-Object Windows.Forms.Form
$form.TopMost = $true
$form.StartPosition = "Manual"
$form.Location = New-Object Drawing.Point(200, 200)
$form.Size = New-Object Drawing.Size(620, 140)
$form.Text = "E2E窗"
$tb = New-Object Windows.Forms.TextBox
$tb.Multiline = $true; $tb.Dock = "Fill"
$tb.Text = "E2E测试文本，用来验证划词朗读是否干扰复制粘贴。"
$form.Controls.Add($tb)
[Windows.Forms.Application]::Run($form)
'@
Set-Content "$env:TEMP\e2ewin.ps1" $inner -Encoding utf8
$tw = Start-Process pwsh -ArgumentList "-STA","-WindowStyle","Hidden","-File","$env:TEMP\e2ewin.ps1" -PassThru
Start-Sleep -Seconds 3

# 2. 起程序（自动读模式）
Stop-Process -Name "划词朗读" -Force -ErrorAction SilentlyContinue
$cfgDir = "$env:APPDATA\HuaciLangdu"
@'
{ "TriggerMode": "Auto", "Hotkey": "Ctrl+Shift+F9", "Voice": "zh-CN-XiaoxiaoNeural", "Rate": 1.0, "AutoStart": false }
'@ | Set-Content "$cfgDir\config.json" -Encoding utf8
$env:HUACI_DEBUG = "1"
Remove-Item "$env:TEMP\huaci-debug.log" -ErrorAction SilentlyContinue
Set-Clipboard "OLD_CLIPBOARD_CONTENT"
$dist = (Resolve-Path "dist\划词朗读.exe").Path
$app = Start-Process $dist -PassThru
Start-Sleep -Seconds 3

# 3. Win32 辅助
Add-Type @'
using System; using System.Text; using System.Runtime.InteropServices;
public class E2E {
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet=CharSet.Auto)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int n);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool f);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public U u; }
    [StructLayout(LayoutKind.Explicit)] public struct U {
        [FieldOffset(0)] public MI mi;
        [FieldOffset(0)] public KI ki;
    }
    [StructLayout(LayoutKind.Sequential)] public struct MI { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] public struct KI { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
    [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, INPUT[] p, int sz);
    public const uint INPUT_MOUSE = 0, MOUSE_LEFTDOWN = 0x2, MOUSE_LEFTUP = 0x4;
    public const uint INPUT_KEYBOARD = 1, KEYDOWN = 0, KEYUP = 2;
    public static IntPtr Find(uint target, string title) {
        IntPtr f = IntPtr.Zero;
        EnumWindows((h,l) => { GetWindowThreadProcessId(h, out var pid);
            if (pid == target) { var sb = new StringBuilder(256); GetWindowText(h, sb, 256);
                if (sb.ToString() == title) { f = h; return false; } }
            return true; }, IntPtr.Zero);
        return f;
    }
    public static bool ForceFront(IntPtr hWnd) {
        var cur = GetCurrentThreadId();
        GetWindowThreadProcessId(GetForegroundWindow(), out _);
        GetWindowThreadProcessId(hWnd, out var target);
        AttachThreadInput(cur, target, true);
        ShowWindow(hWnd, 9); BringWindowToTop(hWnd); SetForegroundWindow(hWnd);
        AttachThreadInput(cur, target, false);
        return GetForegroundWindow() == hWnd;
    }
    public static void Drag(IntPtr h, int x1, int y1, int x2, int y2) {
        ForceFront(h);
        System.Threading.Thread.Sleep(200);
        SetCursorPos(x1, y1); System.Threading.Thread.Sleep(100);
        var d = new INPUT[1]; d[0].type = INPUT_MOUSE; d[0].u.mi.dwFlags = MOUSE_LEFTDOWN;
        SendInput(1, d, System.Runtime.InteropServices.Marshal.SizeOf(d[0]));
        for (var x = x1; x <= x2; x += 25) { SetCursorPos(x, y1); System.Threading.Thread.Sleep(25); }
        var u = new INPUT[1]; u[0].type = INPUT_MOUSE; u[0].u.mi.dwFlags = MOUSE_LEFTUP;
        SendInput(1, u, System.Runtime.InteropServices.Marshal.SizeOf(u[0]));
    }
    public static void Click(int x, int y) {
        SetCursorPos(x, y); System.Threading.Thread.Sleep(80);
        var i = new INPUT[2];
        i[0].type = INPUT_MOUSE; i[0].u.mi.dwFlags = MOUSE_LEFTDOWN;
        i[1].type = INPUT_MOUSE; i[1].u.mi.dwFlags = MOUSE_LEFTUP;
        SendInput(2, i, System.Runtime.InteropServices.Marshal.SizeOf(i[0]));
    }
    public static bool CtrlDown() => (GetAsyncKeyState(0x11) & 0x8000) != 0;
    public static void InjectCtrl(bool down) {
        var i = new INPUT[1];
        i[0].type = INPUT_KEYBOARD;
        i[0].u.ki.wVk = 0x11;
        i[0].u.ki.dwFlags = down ? 0u : 2u;
        SendInput(1, i, System.Runtime.InteropServices.Marshal.SizeOf(i[0]));
    }
}
'@

$h = [E2E]::Find([uint32]$tw.Id, "E2E窗")
if (-not $h) { "FATAL: test window not found"; Stop-Process -Id $app.Id -Force; exit 2 }
$r = New-Object E2E+RECT
[void][E2E]::GetWindowRect($h, [ref]$r)
$tx = $r.L + 40; $ty = $r.T + 65

"=== 测试1: 划词后用户按Ctrl+C → 用户内容保留 ==="
[E2E]::Drag($h, $tx, $ty, $tx + 300, $ty)
Start-Sleep -Milliseconds 500
# 划词后 0.4 秒内模拟用户按 Ctrl+C
Set-Clipboard "USER_COPY_WINS"
Start-Sleep -Seconds 3
$clip1 = Get-Clipboard
"clipboard=[$clip1]"
"test1_pass=$($clip1 -eq 'USER_COPY_WINS')"

"=== 测试2: 按住Ctrl划词 → Ctrl不被松开 ==="
[E2E]::InjectCtrl($true)   # 按住 Ctrl（SendInput 注入）
Start-Sleep -Milliseconds 300
"ctrlBeforeDrag=$([E2E]::CtrlDown())"
[E2E]::Drag($h, $tx, $ty, $tx + 300, $ty)
Start-Sleep -Seconds 2
$ctrlAfter = [E2E]::CtrlDown()
"ctrlAfterDrag=$ctrlAfter"
"test2_pass=$ctrlAfter"
# 释放注入的 Ctrl
[E2E]::InjectCtrl($false)

"=== 测试3: 无选区划词（点空白处）→ 不读旧剪贴板 ==="
Set-Clipboard "OLD_SHOULD_NOT_BE_READ"
# 点击窗口空白区域（无选区）
[E2E]::Click($r.L + 30, $r.T + 8)
Start-Sleep -Seconds 2
$log = Get-Content "$env:TEMP\huaci-debug.log" -ErrorAction SilentlyContinue
$readOld = $log | Select-String "OLD_SHOULD_NOT_BE_READ"
"readOldClipboard=$($readOld -ne $null)"
"test3_pass=$($readOld -eq $null)"

"--- debug log ---"
$log | Select-Object -Last 20

Stop-Process -Id $app.Id -ErrorAction SilentlyContinue
Stop-Process -Id $tw.Id -Force -ErrorAction SilentlyContinue
