# Runs a program on a separate, never-shown Windows desktop so its window cannot appear on the user's screen.
param([string]$Exe, [string]$ArgLine, [int]$TimeoutSec = 300)
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices;
public static class HD {
  [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] public struct SI { public int cb; public string r; public string desk; public string title; public int x,y,w,h,cx,cy,fill,flags; public short show, r2; public IntPtr r3, i, o, e; }
  [StructLayout(LayoutKind.Sequential)] public struct PI { public IntPtr hP, hT; public int pid, tid; }
  [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)] public static extern IntPtr CreateDesktop(string n, IntPtr d, IntPtr m, int f, uint a, IntPtr s);
  [DllImport("user32.dll")] public static extern bool CloseDesktop(IntPtr h);
  [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] public static extern bool CreateProcess(string app, string cmd, IntPtr pa, IntPtr ta, bool inh, uint flags, IntPtr env, string dir, ref SI si, out PI pi);
  [DllImport("kernel32.dll")] public static extern uint WaitForSingleObject(IntPtr h, uint ms);
  [DllImport("kernel32.dll")] public static extern bool TerminateProcess(IntPtr h, uint c);
  [DllImport("kernel32.dll")] public static extern bool GetExitCodeProcess(IntPtr h, out uint c);
}
"@
$d = [HD]::CreateDesktop("claude-offscreen", [IntPtr]::Zero, [IntPtr]::Zero, 0, 0x10000000, [IntPtr]::Zero)
if ($d -eq [IntPtr]::Zero) { throw "CreateDesktop failed" }
$si = New-Object HD+SI; $si.cb = [Runtime.InteropServices.Marshal]::SizeOf($si); $si.desk = "claude-offscreen"
$pi = New-Object HD+PI
$ok = [HD]::CreateProcess($Exe, "`"$Exe`" $ArgLine", [IntPtr]::Zero, [IntPtr]::Zero, $false, 0, [IntPtr]::Zero, (Split-Path $Exe), [ref]$si, [ref]$pi)
if (-not $ok) { throw "CreateProcess failed" }
$r = [HD]::WaitForSingleObject($pi.hP, [uint32]($TimeoutSec * 1000))
if ($r -ne 0) { [HD]::TerminateProcess($pi.hP, 9) | Out-Null; Write-Output "timeout, killed" }
$c = 0; [HD]::GetExitCodeProcess($pi.hP, [ref]$c) | Out-Null; Write-Output "exit $c"
[HD]::CloseDesktop($d) | Out-Null
