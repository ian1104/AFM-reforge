$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force ui-shots | Out-Null
$log = 'ui-shots/result.txt'
function Say($text) { $text | Tee-Object -FilePath $log -Append }

Add-Type -ReferencedAssemblies System.Drawing.Common, System.Drawing.Primitives -TypeDefinition @'
using System;
using System.Drawing;
using System.Runtime.InteropServices;
public static class Win {
  [StructLayout(LayoutKind.Sequential)] public struct Rect { public int L, T, R, B; }
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(string cls, string title);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr w, out Rect r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr w, IntPtr dc, uint flags);
  [DllImport("user32.dll")] public static extern bool PostMessageW(IntPtr w, uint m, IntPtr wp, IntPtr lp);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  public static void Shot(IntPtr w, string path) {
    Rect r; GetWindowRect(w, out r);
    using (var b = new Bitmap(r.R - r.L, r.B - r.T))
    using (var g = Graphics.FromImage(b)) {
      var dc = g.GetHdc(); PrintWindow(w, dc, 2); g.ReleaseHdc(dc);
      b.Save(path);
    }
  }
}
'@
[Win]::SetProcessDPIAware() | Out-Null

$setup = Start-Process installer/AFM-Reforge-Setup.exe -ArgumentList '/S' -PassThru -Wait
$dir = "$env:LOCALAPPDATA\Programs\AFM Reforge"
Say "install exit=$($setup.ExitCode) exe=$(Test-Path "$dir\AFMReforge.App.exe") shortcut=$(Test-Path "$([Environment]::GetFolderPath('Desktop'))\AFM Reforge.lnk")"

$env:ASPNETCORE_URLS = 'http://127.0.0.1:5199'
# Started from another folder, as Windows does at sign-in.
$app = Start-Process "$dir\AFMReforge.App.exe" -WorkingDirectory $env:SystemRoot -PassThru
$window = [IntPtr]::Zero
foreach ($i in 1..30) { Start-Sleep 1; $window = [Win]::FindWindowW($null, 'AFM Reforge'); if ($window -ne [IntPtr]::Zero) { break } }
Say "window=$($window -ne [IntPtr]::Zero) alive=$(-not $app.HasExited)"
if ($window -eq [IntPtr]::Zero) { throw 'no window' }
Start-Sleep 3
[Win]::Shot($window, "$PWD/ui-shots/1-start.png")
Say "web=$((Invoke-WebRequest http://127.0.0.1:5199/index.html -UseBasicParsing).StatusCode) script=$((Invoke-WebRequest http://127.0.0.1:5199/app.js -UseBasicParsing).StatusCode)"

function Click($x, $y) { [Win]::PostMessageW($window, 0x0202, [IntPtr]::Zero, [IntPtr]($y * 65536 + $x)) | Out-Null; Start-Sleep 2 }
Click 396 187   # AODP switch on
[Win]::Shot($window, "$PWD/ui-shots/2-aodp-on.png")
Click 396 117   # capture switch
[Win]::PostMessageW($window, 0x0100, [IntPtr]9, [IntPtr]::Zero) | Out-Null
Start-Sleep 2
[Win]::Shot($window, "$PWD/ui-shots/3-capture-toggled-focus.png")

Click 386 402   # quit button
$dialog = [Win]::FindWindowW('#32770', 'AFM Reforge')
Say "confirm=$($dialog -ne [IntPtr]::Zero)"
[Win]::PostMessageW($dialog, 0x0111, [IntPtr]6, [IntPtr]::Zero) | Out-Null
Say "closed=$($app.WaitForExit(20000))"

$remove = Start-Process "$dir\uninstall.exe" -ArgumentList '/S' -PassThru -Wait
Start-Sleep 8
Say "uninstall exe-left=$(Test-Path "$dir\AFMReforge.App.exe") data-kept=$(Test-Path "$env:LOCALAPPDATA\AFM Reforge\afm-reforge.db")"
