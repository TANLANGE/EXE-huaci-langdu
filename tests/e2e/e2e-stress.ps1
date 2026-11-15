# 压力测试：20 次划词，随机时机按 Ctrl+C，统计用户内容保留率
$ErrorActionPreference = "Stop"
$dist = (Resolve-Path "dist\划词朗读.exe").Path

# 测试窗
$inner = @'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$form = New-Object Windows.Forms.Form
$form.TopMost = $true
$form.StartPosition = "Manual"
$form.Location = New-Object Drawing.Point(300, 300)
$form.Size = New-Object Drawing.Size(620, 120)
$form.Text = "StressWin"
$tb = New-Object Windows.Forms.TextBox
$tb.Multiline = $true; $tb.Dock = "Fill"
$tb.Text = "压力测试文本ABCDEFGHIJK。"
$form.Controls.Add($tb)
[Windows.Forms.Application]::Run($form)
'@
Set-Content "$env:TEMP\stresswin.ps1" $inner -Encoding utf8
$tw = Start-Process pwsh -ArgumentList "-STA","-WindowStyle","Hidden","-File","$env:TEMP\stresswin.ps1" -PassThru
Start-Sleep -Seconds 2

Stop-Process -Name "划词朗读" -Force -ErrorAction SilentlyContinue
$cfgDir = "$env:APPDATA\HuaciLangdu"
@'
{ "TriggerMode": "Auto", "Hotkey": "Ctrl+Shift+F9", "Voice": "zh-CN-XiaoxiaoNeural", "Rate": 1.0, "AutoStart": false }
'@ | Set-Content "$cfgDir\config.json" -Encoding utf8
$env:HUACI_DEBUG = "1"
Remove-Item "$env:TEMP\huaci-debug.log" -ErrorAction SilentlyContinue
$app = Start-Process $dist -PassThru
Start-Sleep -Seconds 3

# Win32 helpers
Add-Type @'
using System; using System.Text; using System.Runtime.InteropServices;
public class SP {
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet=CharSet.Auto)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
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
    [StructLayout(LayoutKind.Sequential)] public struct MI { public int dx; public int dy; public uint md; public uint df; public uint t; public IntPtr ei; }
    [StructLayout(LayoutKind.Sequential)] public struct KI { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
    [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, INPUT[] p, int sz);
    public static IntPtr Find(uint target) {
        IntPtr f = IntPtr.Zero;
        EnumWindows((h,l) => { GetWindowThreadProcessId(h, out var pid);
            if (pid == target) { var sb = new StringBuilder(256); GetWindowText(h, sb, 256);
                if (sb.ToString() == "StressWin") { f = h; return false; } }
            return true; }, IntPtr.Zero);
        return f;
    }
    public static void ForceFront(IntPtr hWnd) {
        var cur = GetCurrentThreadId();
        GetWindowThreadProcessId(GetForegroundWindow(), out _);
        GetWindowThreadProcessId(hWnd, out var target);
        AttachThreadInput(cur, target, true);
        ShowWindow(hWnd, 9); BringWindowToTop(hWnd); SetForegroundWindow(hWnd);
        AttachThreadInput(cur, target, false);
    }
    public static void Drag(IntPtr h, int x1, int y1, int x2, int y2) {
        ForceFront(h);
        System.Threading.Thread.Sleep(100);
        SetCursorPos(x1, y1); System.Threading.Thread.Sleep(80);
        var d = new INPUT[1]; d[0].type = 0; d[0].u.mi.df = 2;
        SendInput(1, d, Marshal.SizeOf(d[0]));
        for (var x = x1; x <= x2; x += 30) { SetCursorPos(x, y1); System.Threading.Thread.Sleep(20); }
        var u = new INPUT[1]; u[0].type = 0; u[0].u.mi.df = 4;
        SendInput(1, u, Marshal.SizeOf(u[0]));
    }
    public static void KeyDown(byte vk) {
        var i = new INPUT[1]; i[0].type = 1; i[0].u.ki.wVk = vk; i[0].u.ki.dwFlags = 0;
        SendInput(1, i, Marshal.SizeOf(i[0]));
    }
    public static void KeyUp(byte vk) {
        var i = new INPUT[1]; i[0].type = 1; i[0].u.ki.wVk = vk; i[0].u.ki.dwFlags = 2;
        SendInput(1, i, Marshal.SizeOf(i[0]));
    }
}
'@

$h = [SP]::Find([uint32]$tw.Id)
if (-not $h) { "FATAL: no window"; Stop-Process -Id $app.Id -Force; exit 2 }
$r = New-Object SP+RECT
[void][SP]::GetWindowRect($h, [ref]$r)
$tx = $r.L + 40; $ty = $r.T + 60

$pass = 0; $fail = 0; $results = @()
for ($i = 1; $i -le 20; $i++) {
    $delay = Get-Random -Min 100 -Max 800
    $userClip = "USER_COPY_$i"

    Set-Clipboard "OLD_BEFORE_$i"
    Start-Sleep -Milliseconds 200

    # 划词
    [SP]::Drag($h, $tx, $ty, $tx + 250, $ty)

    # 随机延迟后用户按 Ctrl+C
    Start-Sleep -Milliseconds $delay
    Set-Clipboard $userClip

    # 等捕获流程完成
    Start-Sleep -Seconds 1

    $clip = Get-Clipboard
    $ok = ($clip -eq $userClip)
    if ($ok) { $pass++ } else { $fail++ }
    $results += "$i`: delay=${delay}ms clip=[$clip] pass=$ok"

    Start-Sleep -Milliseconds 600
}

"=== 结果: $pass/20 通过, $fail/20 失败 ==="
$results | Where-Object { $_ -match "False" } | Select-Object -First 5
"--- debug log (最后30行) ---"
Get-Content "$env:TEMP\huaci-debug.log" -ErrorAction SilentlyContinue | Select-Object -Last 30

Stop-Process -Id $app.Id -ErrorAction SilentlyContinue
Stop-Process -Id $tw.Id -Force -ErrorAction SilentlyContinue
if ($fail -eq 0) { "STRESS=PASS" } else { "STRESS=FAIL($fail)" }
