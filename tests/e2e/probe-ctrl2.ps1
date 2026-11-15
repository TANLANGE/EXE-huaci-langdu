Add-Type @'
using System; using System.Runtime.InteropServices;
public class T2 {
  [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  [StructLayout(LayoutKind.Sequential)]
  public struct INPUT { public uint type; public KEYBD ki; public uint pad; }
  [StructLayout(LayoutKind.Sequential)]
  public struct KEYBD { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
  [DllImport("user32.dll", SetLastError = true)]
  public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
  public const uint INPUT_KEYBOARD = 1;
  public const uint KEYEVENTF_KEYUP = 0x0002;
}
'@
function Probe($label) {
  $s = [T2]::GetAsyncKeyState(0x11)
  "{0}: ctrl highbit={1} raw=0x{2:X4}" -f $label, (([int]$s -band 0x8000) -ne 0), ([uint16]$s)
}
# A 键探针
[T2]::keybd_event(0x41,0,0,[UIntPtr]::Zero)
Start-Sleep -Milliseconds 250
$a = [T2]::GetAsyncKeyState(0x41)
"A-key keybd_event highbit={0}" -f (([int]$a -band 0x8000) -ne 0)
[T2]::keybd_event(0x41,0,2,[UIntPtr]::Zero)
Start-Sleep -Milliseconds 150
# SendInput Ctrl 探针
$inp = New-Object T2+INPUT
$inp.type = [T2]::INPUT_KEYBOARD
$inp.ki.wVk = 0x11
$n = [T2]::SendInput(1, [ref]$inp, [System.Runtime.InteropServices.Marshal]::SizeOf($inp))
"SendInput down sent=$n"
Start-Sleep -Milliseconds 250
Probe "after-SendInput-down"
$inp.ki.dwFlags = [T2]::KEYEVENTF_KEYUP
$n2 = [T2]::SendInput(1, [ref]$inp, [System.Runtime.InteropServices.Marshal]::SizeOf($inp))
"SendInput up sent=$n2"
Start-Sleep -Milliseconds 150
Probe "final"
