param([string]$Exe = (Join-Path $PSScriptRoot '..\publish\Overspot.exe'))
$ErrorActionPreference = 'Stop'
if (Get-Process -Name Overspot -ErrorAction SilentlyContinue) {
    throw 'Exit Overspot from the tray first. This test only closes its own instance.'
}
if (-not ('OverspotCheck' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class OverspotCheck {
    delegate bool Callback(IntPtr window, IntPtr param);
    [DllImport("user32.dll")] static extern bool EnumWindows(Callback callback, IntPtr extra);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr w, StringBuilder s, int max);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll", EntryPoint="GetWindowLongW")] public static extern int Style(IntPtr w, int index);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr w, uint msg, IntPtr a, IntPtr b);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr w, uint command);
    public static int TaskbarWindows(int pid) {
        int count = 0;
        EnumWindows(delegate(IntPtr w, IntPtr arg) {
            int id;
            GetWindowThreadProcessId(w, out id);
            int ex = Style(w, -20);
            if (pid == id && IsWindowVisible(w) && (ex & 0x80) == 0 &&
                (GetWindow(w, 4) == IntPtr.Zero || (ex & 0x40000) != 0)) count++;
            return true;
        }, IntPtr.Zero);
        return count;
    }
    public static IntPtr Find(int pid) {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr w, IntPtr arg) {
            int id;
            GetWindowThreadProcessId(w, out id);
            if (id != pid) return true;
            StringBuilder title = new StringBuilder(128);
            GetWindowText(w, title, 128);
            if (title.ToString() != "Overspot") return true;
            if ((Style(w,-20) & 0x80000) == 0) return true;
            found = w;
            return false;
        }, IntPtr.Zero);
        return found;
    }
}
'@
}
$path = (Resolve-Path -LiteralPath $Exe).Path
$timer = [Diagnostics.Stopwatch]::StartNew()
$process = Start-Process -FilePath $path -ArgumentList '--keep-spotify' -PassThru
$window = [IntPtr]::Zero
try {
    do {
        if ($process.HasExited) { throw "Early exit ($($process.ExitCode)). See %LOCALAPPDATA%\Overspot\overspot.log" }
        $window = [OverspotCheck]::Find($process.Id)
        if ($window -ne [IntPtr]::Zero -and [OverspotCheck]::IsWindowVisible($window)) { break }
        Start-Sleep -Milliseconds 40
    } while ($timer.ElapsedMilliseconds -lt 15000)
    if ($window -eq [IntPtr]::Zero -or -not [OverspotCheck]::IsWindowVisible($window)) {
        throw 'No visible layered island found. Check the startup mode (Compact or Expanded required).'
    }
    Write-Output "Visible layered window detected after $($timer.ElapsedMilliseconds) ms (not a rendering benchmark)."
    $style = [OverspotCheck]::Style($window,-16)
    $extended = [OverspotCheck]::Style($window,-20)
    if (($style -band 0x00C40000) -ne 0) { throw 'Caption or resizable frame present.' }
    foreach ($flag in @(0x8, 0x40000, 0x80000)) {
        if (($extended -band $flag) -eq 0) { throw "Missing extended style $flag" }
    }
    if (($extended -band 0x08000080) -ne 0 -or ($style -band 0x20000) -eq 0) { throw 'Not a minimizable taskbar window.' }
    if ([OverspotCheck]::TaskbarWindows($process.Id) -ne 1) { throw 'Expected one taskbar window.' }
    $second = Start-Process -FilePath $path -ArgumentList '--keep-spotify' -PassThru
    if (-not $second.WaitForExit(6000) -or $second.ExitCode -ne 0) { throw 'Duplicate process did not exit cleanly.' }
    foreach ($cmd in @(0xF020,0xF120,0xF020,0xF120)) {
        [void][OverspotCheck]::PostMessage($window,0x112,[IntPtr]$cmd,[IntPtr]::Zero)
        $minimized = $cmd -eq 0xF020
        for ($i = 0; $i -lt 80; $i++) {
            Start-Sleep -Milliseconds 50
            if ([OverspotCheck]::IsIconic($window) -eq $minimized) { break }
        }
        if ([OverspotCheck]::IsIconic($window) -ne $minimized -or -not [OverspotCheck]::IsWindowVisible($window)) {
            throw 'Minimize/restore failed.'
        }
        if ([OverspotCheck]::TaskbarWindows($process.Id) -ne 1) { throw 'Unexpected taskbar window count.' }
        if (([OverspotCheck]::Style($window,-20) -band 8) -eq 0) { throw 'Lost topmost style.' }
    }
    Start-Sleep -Seconds 2
    if ($process.HasExited -or -not $process.Responding) { throw 'Process not responding.' }
    Write-Output 'PASS: borderless, topmost, taskbar style, layered, minimized and restored, alive.'
}
finally {
    if ($window -ne [IntPtr]::Zero -and -not $process.HasExited) {
        [void][OverspotCheck]::PostMessage($window,0x10,[IntPtr]::Zero,[IntPtr]::Zero)
        if (-not $process.WaitForExit(5000)) { Write-Warning 'Close Overspot using the tray menu.' }
    }
}
