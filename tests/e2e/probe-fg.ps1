Add-Type @'
using System; using System.Text; using System.Runtime.InteropServices;
public class FG {
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet=CharSet.Auto)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll", CharSet=CharSet.Auto)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
}
'@
$h = [FG]::GetForegroundWindow()
$t = New-Object System.Text.StringBuilder(256)
[void][FG]::GetWindowText($h, $t, 256)
$c = New-Object System.Text.StringBuilder(256)
[void][FG]::GetClassName($h, $c, 256)
"fg-hwnd=$h"
"fg-title=[$($t.ToString())]"
"fg-class=[$($c.ToString())]"
"fg-visible=$([FG]::IsWindowVisible($h))"
"session-locked-check:"
Add-Type -AssemblyName System.Windows.Forms
"screen-bounds=" + [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
