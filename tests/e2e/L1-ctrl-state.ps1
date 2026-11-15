# L1 红色环：按住 Ctrl 时划词，程序不应替用户松开 Ctrl
# 期望（修复后）：Ctrl 仍处于按下态；旧版会把它放掉 → 复现用户症状
$ErrorActionPreference = "Stop"
Add-Type @'
using System; using System.Runtime.InteropServices;
public class CK {
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    public const uint LD = 0x0002, LU = 0x0004, KDOWN = 0, KUP = 2;
    public static bool CtrlDown() { return (GetAsyncKeyState(0x11) & 0x8000) != 0; }
    public static void Click(int x, int y) { SetCursorPos(x, y); System.Threading.Thread.Sleep(60); mouse_event(LD,0,0,0,UIntPtr.Zero); System.Threading.Thread.Sleep(40); mouse_event(LU,0,0,0,UIntPtr.Zero); }
}
'@

# 1. 造置顶测试窗
$inner = @'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$form = New-Object Windows.Forms.Form
$form.TopMost = $true
$form.StartPosition = "Manual"
$form.Location = New-Object Drawing.Point(300, 300)
$form.Size = New-Object Drawing.Size(600, 130)
$form.Text = "L1测试窗"
$tb = New-Object Windows.Forms.TextBox
$tb.Multiline = $true; $tb.Dock = "Fill"
$tb.Text = "划词朗读复制粘贴干扰测试文本ABCDEFG。"
$form.Controls.Add($tb)
[Windows.Forms.Application]::Run($form)
'@
Set-Content "$env:TEMP\huaci-l1win.ps1" $inner -Encoding utf8
$tw = Start-Process pwsh -ArgumentList "-STA","-WindowStyle","Hidden","-File","$env:TEMP\huaci-l1win.ps1" -PassThru
Start-Sleep -Seconds 3

# 2. 起程序（自动读模式）
Stop-Process -Name "划词朗读" -Force -ErrorAction SilentlyContinue
$cfgDir = "$env:APPDATA\HuaciLangdu"
@'
{ "TriggerMode": "Auto", "Hotkey": "Ctrl+Shift+F9", "Voice": "zh-CN-XiaoxiaoNeural", "Rate": 1.0, "AutoStart": false }
'@ | Set-Content "$cfgDir\config.json" -Encoding utf8
$env:HUACI_DEBUG = "1"
Remove-Item "$env:TEMP\huaci-debug.log" -ErrorAction SilentlyContinue
$dist = (Resolve-Path "dist\划词朗读.exe").Path
$app = Start-Process $dist -PassThru
Start-Sleep -Seconds 3

$h = (Get-Process -Id $tw.Id).MainWindowHandle
[void][CK]::SetWindowPos($h, [IntPtr]::new(-1), 650, 120, 0, 0, 0x1 -bor 0x40)
Start-Sleep -Milliseconds 400
$p1 = New-Object CK+POINT; $p1.X = 0; $p1.Y = 0
$p1.X = 650 + 30; $p1.Y = 120 + 60   # 窗口客户区近似位置（测试窗无边框偏移较小）

# 3. 按住 Ctrl（模拟用户正捏着 Ctrl 准备复制）
[CK]::keybd_event(0x11, 0, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 200
$before = [CK]::CtrlDown()
"1) hold-ctrl-before=$before (expect True)"

# 4. 在测试窗上拖拽划词（触发程序捕获）
[void][CK]::SetForegroundWindow($h)
Start-Sleep -Milliseconds 300
[CK]::SetCursorPos($p1.X, $p1.Y); Start-Sleep -Milliseconds 120
[CK]::mouse_event([CK]::LD, 0,0,0,[UIntPtr]::Zero)
for ($x = $p1.X; $x -le $p1.X + 300; $x += 30) { [void][CK]::SetCursorPos($x, $p1.Y); Start-Sleep -Milliseconds 25 }
[CK]::mouse_event([CK]::LU, 0,0,0,[UIntPtr]::Zero)

# 5. 等捕获流程跑完（旧版约0.4秒内会发 Ctrl 抬起）
Start-Sleep -Seconds 2
$after = [CK]::CtrlDown()
"2) ctrl-after-drag=$after (fix keeps True; False = program released user Ctrl -> RED)"

# 6. 清理：无论如何把我们注入的 Ctrl 抬起
[CK]::keybd_event(0x11, 0, 2, [UIntPtr]::Zero)
"--- debug log ---"
Get-Content "$env:TEMP\huaci-debug.log" -ErrorAction SilentlyContinue | Select-Object -First 8
Stop-Process -Id $app.Id -ErrorAction SilentlyContinue
Stop-Process -Id $tw.Id -Force -ErrorAction SilentlyContinue
if ($before -and -not $after) { "RESULT=RED (reproduced: program released user Ctrl)"; exit 1 }
if ($before -and $after) { "RESULT=GREEN (Ctrl state untouched)"; exit 0 }
"RESULT=INCONCLUSIVE"; exit 2
