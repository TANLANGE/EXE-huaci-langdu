# 用 SendInput + AttachThreadInput 验证注入是否可用
$marker = "$env:TEMP\mouse-probe-marker2.txt"
Remove-Item $marker -ErrorAction SilentlyContinue
$inner = @'
param($MarkerPath)
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$form = New-Object Windows.Forms.Form
$form.TopMost = $true
$form.StartPosition = "Manual"
$form.Location = New-Object Drawing.Point(100, 100)
$form.Size = New-Object Drawing.Size(400, 120)
$form.Text = "MouseProbe2"
$btn = New-Object Windows.Forms.Button
$btn.Text = "CLICKME"; $btn.Dock = "Fill"
$btn.Add_Click({ Set-Content -Path $MarkerPath -Value "clicked"; $form.Text = "CLICKED" })
$form.Controls.Add($btn)
[Windows.Forms.Application]::Run($form)
'@
Set-Content "$env:TEMP\mprobe2.ps1" $inner -Encoding utf8
$tw = Start-Process pwsh -ArgumentList "-STA","-WindowStyle","Hidden","-File","$env:TEMP\mprobe2.ps1","-MarkerPath","$marker" -PassThru
Start-Sleep -Seconds 3

Add-Type @'
using System; using System.Text; using System.Runtime.InteropServices;
public class MP2 {
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet=CharSet.Auto)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int n);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }

    public static IntPtr Find(uint target) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { GetWindowThreadProcessId(h, out var pid);
            if (pid == target) { var sb = new StringBuilder(256); GetWindowText(h, sb, 256);
                if (sb.ToString() == "MouseProbe2") { found = h; return false; } }
            return true; }, IntPtr.Zero);
        return found;
    }
    public static bool ForceFront(IntPtr hWnd) {
        var cur = GetCurrentThreadId();
        GetWindowThreadProcessId(GetForegroundWindow(), out _);
        var target = GetWindowThreadProcessId(hWnd, out _);
        AttachThreadInput(cur, target, true);
        ShowWindow(hWnd, 9);
        BringWindowToTop(hWnd);
        var ok = SetForegroundWindow(hWnd);
        AttachThreadInput(cur, target, false);
        return ok;
    }
    // SendInput 鼠标
    [StructLayout(LayoutKind.Sequential)]
    public struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit)]
    public struct INPUTUNION {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT { public uint type; public INPUTUNION u; }
    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
    public const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1;
    public const uint MOUSEEVENTF_LEFTDOWN = 0x0002, MOUSEEVENTF_LEFTUP = 0x0004, MOUSEEVENTF_ABSOLUTE = 0x8000;
    public static void ClickAt(int x, int y) {
        SetCursorPos(x, y);
        System.Threading.Thread.Sleep(80);
        var inputs = new INPUT[2];
        inputs[0].type = INPUT_MOUSE;
        inputs[0].u.mi.dwFlags = MOUSEEVENTF_LEFTDOWN;
        inputs[1].type = INPUT_MOUSE;
        inputs[1].u.mi.dwFlags = MOUSEEVENTF_LEFTUP;
        SendInput(2, inputs, Marshal.SizeOf(inputs[0]));
    }
}
'@

$h = [MP2]::Find([uint32]$tw.Id)
"win=" + ($h -ne $null)
if (-not $h) { Stop-Process -Id $tw.Id -Force; exit 2 }
$r = New-Object MP2+RECT
[void][MP2]::GetWindowRect($h, [ref]$r)
$x = [int](($r.L + $r.R) / 2); $y = [int](($r.T + $r.B) / 2)
"rect=[$($r.L),$($r.T),$($r.R),$($r.B)] clickAt=$x,$y"

# 检查窗口是否可见
$vp = New-Object MP2+POINT; $vp.X = $x; $vp.Y = $y
$wp = [MP2]::WindowFromPoint($vp)
"windowAtClick=" + ($wp -eq $h)

# 强制前台
$forced = [MP2]::ForceFront($h)
Start-Sleep -Milliseconds 500
$fgNow = [MP2]::GetForegroundWindow()
"forced=$forced fgOk=" + ($fgNow -eq $h)

# SendInput 点击
[MP2]::ClickAt($x, $y)
Start-Sleep -Milliseconds 800

# 验证
$ok = Test-Path $marker
"titleChanged=" + ($h -ne $null)
"mouse-click-works=$ok"
if ($ok) { Get-Content $marker }
Stop-Process -Id $tw.Id -Force -ErrorAction SilentlyContinue
