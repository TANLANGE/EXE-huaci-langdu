# 鼠标注入探针：点击按钮 → 按钮写标记文件
$marker = "$env:TEMP\mouse-probe-marker.txt"
Remove-Item $marker -ErrorAction SilentlyContinue
$inner = @'
param($MarkerPath)
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$form = New-Object Windows.Forms.Form
$form.TopMost = $true
$form.StartPosition = "Manual"
$form.Location = New-Object Drawing.Point(500, 500)
$form.Size = New-Object Drawing.Size(400, 100)
$form.Text = "MouseProbe"
$btn = New-Object Windows.Forms.Button
$btn.Text = "CLICKME"; $btn.Dock = "Fill"
$btn.Add_Click({ Set-Content -Path $MarkerPath -Value "clicked" })
$form.Controls.Add($btn)
[Windows.Forms.Application]::Run($form)
'@
Set-Content "$env:TEMP\mprobe.ps1" $inner -Encoding utf8
$tw = Start-Process pwsh -ArgumentList "-STA","-WindowStyle","Hidden","-File","$env:TEMP\mprobe.ps1","-MarkerPath","$marker" -PassThru
Start-Sleep -Seconds 3

Add-Type @'
using System; using System.Text; using System.Runtime.InteropServices;
public class MP {
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet=CharSet.Auto)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    public static IntPtr Find(uint target) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { GetWindowThreadProcessId(h, out var pid);
            if (pid == target) { var sb = new StringBuilder(256); GetWindowText(h, sb, 256);
                if (sb.ToString() == "MouseProbe") { found = h; return false; } }
            return true; }, IntPtr.Zero);
        return found;
    }
}
'@
$h = [MP]::Find([uint32]$tw.Id)
"win=" + ($h -ne $null)
if ($h -eq $null) { Stop-Process -Id $tw.Id -Force; exit 2 }
$r = New-Object MP+RECT
[void][MP]::GetWindowRect($h, [ref]$r)
$x = [int](($r.L + $r.R) / 2); $y = [int](($r.T + $r.B) / 2)
[void][MP]::SetCursorPos($x, $y)
Start-Sleep -Milliseconds 200
"fg=" + ([MP]::GetForegroundWindow() -eq $h)
[MP]::mouse_event(0x0002, 0,0,0,[UIntPtr]::Zero)
Start-Sleep -Milliseconds 60
[MP]::mouse_event(0x0004, 0,0,0,[UIntPtr]::Zero)
Start-Sleep -Milliseconds 600
$ok = Test-Path $marker
"mouse-click-works=$ok"
Stop-Process -Id $tw.Id -Force -ErrorAction SilentlyContinue
if ($ok) { exit 0 } else { exit 1 }
