$inner = @'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$form = New-Object Windows.Forms.Form
$form.TopMost = $true
$form.StartPosition = "Manual"
$form.Location = New-Object Drawing.Point(400, 400)
$form.Size = New-Object Drawing.Size(500, 120)
$form.Text = "ProbeWin"
$tb = New-Object Windows.Forms.TextBox
$tb.Multiline = $true; $tb.Dock = "Fill"
$form.Controls.Add($tb)
[Windows.Forms.Application]::Run($form)
'@
Set-Content "$env:TEMP\probe3win.ps1" $inner -Encoding utf8
$tw = Start-Process pwsh -ArgumentList "-STA","-WindowStyle","Hidden","-File","$env:TEMP\probe3win.ps1" -PassThru
Start-Sleep -Seconds 3

Add-Type @'
using System; using System.Text; using System.Runtime.InteropServices;
public class P3 {
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet=CharSet.Auto)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    public static IntPtr Find(uint target) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { GetWindowThreadProcessId(h, out var pid);
            if (pid == target) { var sb = new StringBuilder(256); GetWindowText(h, sb, 256);
                if (sb.ToString() == "ProbeWin") { found = h; return false; } }
            return true; }, IntPtr.Zero);
        return found;
    }
}
'@
$h = [P3]::Find([uint32]$tw.Id)
"win=" + ($h -ne $null)
[void][P3]::SetForegroundWindow($h)
Start-Sleep -Milliseconds 500
# 注入字母 X
[P3]::keybd_event(0x58, 0, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 80
$s = [P3]::GetAsyncKeyState(0x58)
"async-state-after-inject-down: highbit={0} raw=0x{1:X4}" -f (([int]$s -band 0x8000) -ne 0), ([uint16]$s)
[P3]::keybd_event(0x58, 0, 2, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 300
# 读取窗口文字（通过 UIA）
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$root = [System.Windows.Automation.AutomationElement]::RootElement
$cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, "ProbeWin")
$el = $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $cond)
if ($el) {
    $editCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)
    $edit = $el.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $editCond)
    if ($edit) {
        $vp = $edit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
        "textbox-value=[$($vp.Current.Value)] (X landed = injection works)"
    } else { "edit not found" }
} else { "window not found via UIA" }
Stop-Process -Id $tw.Id -Force -ErrorAction SilentlyContinue
