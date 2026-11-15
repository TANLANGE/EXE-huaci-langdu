Add-Type @'
using System; using System.Runtime.InteropServices;
public class T1 {
  [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
}
'@
[T1]::keybd_event(0x11,0,0,[UIntPtr]::Zero)
Start-Sleep -Milliseconds 300
$s = [T1]::GetAsyncKeyState(0x11)
"down raw=0x{0:X4} highbit={1}" -f ([uint16]$s), (([int]$s -band 0x8000) -ne 0)
[T1]::keybd_event(0x11,0,2,[UIntPtr]::Zero)
Start-Sleep -Milliseconds 200
$s2 = [T1]::GetAsyncKeyState(0x11)
"up raw=0x{0:X4}" -f ([uint16]$s2)
