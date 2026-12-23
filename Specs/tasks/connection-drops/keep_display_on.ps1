param([int]$Seconds = 7200)
# Holds the display and system awake for this process's lifetime only; no power settings are changed.
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Awake { [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint flags); }
'@
$ES_CONTINUOUS = [uint32]2147483648; $ES_SYSTEM = [uint32]1; $ES_DISPLAY = [uint32]2
$end = (Get-Date).AddSeconds($Seconds)
while ((Get-Date) -lt $end) {
    [void][Awake]::SetThreadExecutionState($ES_CONTINUOUS -bor $ES_SYSTEM -bor $ES_DISPLAY)
    Start-Sleep -Seconds 20
}
[void][Awake]::SetThreadExecutionState($ES_CONTINUOUS)
