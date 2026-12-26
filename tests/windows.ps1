param([string]$Installer)
$ErrorActionPreference = "Stop"

# --== VARIABLES ==--
$shots = Join-Path (Split-Path $PSScriptRoot) "shots"
$app = "$env:ProgramFiles\Snipping-Tool\Snipping-Tool.exe"
$worker = "$env:ProgramFiles\Snipping-Tool\Snipping-Tool-Window.exe"
$run = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
$packages = "HKCU:\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"
$setup = (Resolve-Path $Installer).Path
$quiet = "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART"
$bad = @()
New-Item -ItemType Directory -Force $shots | Out-Null
function Check($ok, $what) { Write-Host $(if ($ok) { "PASS" } else { "FAIL" }) $what; if (-not $ok) { $script:bad += $what } }

# --== INPUT AND WINDOWS ==--
Add-Type -ReferencedAssemblies System.Windows.Forms, System.Drawing -TypeDefinition @"
using System; using System.Drawing; using System.Text; using System.Threading; using System.Windows.Forms; using System.Runtime.InteropServices;
public static class T {
  [StructLayout(LayoutKind.Sequential)] public struct R { public int L, Tp, Rt, B; }
  delegate bool P(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] static extern void keybd_event(byte v, byte s, uint f, UIntPtr x);
  [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e);
  [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] static extern bool EnumWindows(P p, IntPtr l);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string n);
  [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  public static void TrayMenu() { PostMessage(FindWindow("Snipping-Tool.Listener", null), 0x8001, IntPtr.Zero, (IntPtr)0x205); }
  public static int Time() { var c = System.Diagnostics.Stopwatch.StartNew(); keybd_event(0x5B, 0, 0, UIntPtr.Zero); keybd_event(0x10, 0, 0, UIntPtr.Zero); keybd_event(0x53, 0, 0, UIntPtr.Zero); while (FindWindow(null, "SNIP") == IntPtr.Zero || !IsWindowVisible(FindWindow(null, "SNIP"))) { if (c.ElapsedMilliseconds > 8000) break; Thread.Sleep(2); } var ms = (int)c.ElapsedMilliseconds; keybd_event(0x53, 0, 2, UIntPtr.Zero); keybd_event(0x10, 0, 2, UIntPtr.Zero); keybd_event(0x5B, 0, 2, UIntPtr.Zero); return ms; }
  static T() { SetProcessDPIAware(); }
  public static void Keys(params int[] k) { foreach (var v in k) { keybd_event((byte)v, 0, 0, UIntPtr.Zero); Thread.Sleep(30); } for (int i = k.Length - 1; i >= 0; i--) { keybd_event((byte)k[i], 0, 2, UIntPtr.Zero); Thread.Sleep(30); } }
  public static void Move(int x, int y) { SetCursorPos(x, y); mouse_event(1, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(25); }
  public static void Down() { mouse_event(2, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(40); }
  public static void Up() { mouse_event(4, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(40); }
  public static void Click(int x, int y) { Move(x, y); Thread.Sleep(80); Down(); Up(); }
  public static void Drag(int[] p, bool drop) { Move(p[0], p[1]); Down(); for (int i = 2; i < p.Length; i += 2) for (int s = 1; s <= 8; s++) Move(p[i - 2] + (p[i] - p[i - 2]) * s / 8, p[i - 1] + (p[i + 1] - p[i - 1]) * s / 8); if (drop) Up(); }
  public static string Find(string end) { string found = null; EnumWindows((h, l) => { var s = new StringBuilder(300); GetWindowText(h, s, 300); R r; if (found == null && IsWindowVisible(h) && s.ToString().EndsWith(end) && GetWindowRect(h, out r)) found = r.L + "," + r.Tp + "," + (r.Rt - r.L) + "," + (r.B - r.Tp); return true; }, IntPtr.Zero); return found; }
  public static string Front() { var s = new StringBuilder(200); var c = new StringBuilder(200); var h = GetForegroundWindow(); GetWindowText(h, s, 200); GetClassName(h, c, 200); return s + " [" + c + "]"; }
  public static void Shot(string png) { var b = Screen.PrimaryScreen.Bounds; using (var m = new Bitmap(b.Width, b.Height)) { using (var g = Graphics.FromImage(m)) g.CopyFromScreen(0, 0, 0, 0, b.Size); m.Save(png); } }
}
"@
function Run($exe, $list) { $p = Start-Process $exe -ArgumentList $list -PassThru; $null = $p.Handle; if (-not $p.WaitForExit(90000)) { Write-Host "TIMEOUT $exe"; $p.Kill() }; $p }
function Wait($title, $gone) { foreach ($i in 1..50) { $r = [T]::Find($title); if ([bool]$r -ne [bool]$gone) { return $r }; Start-Sleep -Milliseconds 100 }; $r }
function Shot($name) { Start-Sleep -Milliseconds 400; [T]::Shot("$shots\$name.png") }
function Hotkey { [T]::Keys(0x5B, 0x10, 0x53); $r = Wait "SNIP"; Start-Sleep -Milliseconds 300; $r }
function Newest { Get-ChildItem $folder -Filter "Snip *.png" -ErrorAction SilentlyContinue | Sort-Object LastWriteTime, Name | Select-Object -Last 1 }
function Count { @(Get-ChildItem $folder -Filter "Snip *.png" -ErrorAction SilentlyContinue).Count }
function Clip { foreach ($i in 1..20) { $c = try { [Windows.Forms.Clipboard]::GetImage() } catch { $null }; if ($c) { return $c }; Start-Sleep -Milliseconds 150 } }
function Text { foreach ($i in 1..40) { $c = try { [Windows.Forms.Clipboard]::GetText() } catch { "" }; if ($c) { return $c }; Start-Sleep -Milliseconds 150 } }
function Workers { @(Get-Process Snipping-Tool-Window -ErrorAction SilentlyContinue).Count }
function Ours { @(Get-Process Snipping-Tool -ErrorAction SilentlyContinue) }
$real = [bool](Get-AppxPackage Microsoft.ScreenSketch)
Write-Host "WINDOWS SNIPPING TOOL ON THIS RUNNER: $real, $([Environment]::OSVersion.Version)"

# --== INSTALLER PAGE ==--
if (-not $real) { New-Item "$packages\Microsoft.ScreenSketch_test" -Force | Out-Null }
$p = Start-Process $setup -PassThru
Start-Sleep 5
Shot "installer"
Get-Process | Where-Object { $_.ProcessName -like "Snipping-Tool Installer*" } | Stop-Process -Force
Start-Sleep 1

# --== INSTALL ==--
$p = Run $setup (($quiet + "/LOG=$shots\install.log", "/TASKS=`"autostart,windowsone`""))
Check ($p.ExitCode -eq 0 -and (Test-Path $app)) "installs"
Check ((Get-Content "$shots\install.log" -Raw) -match "ScreenSketch") "the installer runs the Windows Snipping Tool removal"
if ($real) { Check (-not (Get-AppxPackage Microsoft.ScreenSketch)) "the Windows Snipping Tool is gone" } else { Remove-Item "$packages\Microsoft.ScreenSketch_test" -Recurse }
Start-Sleep 3
Check ((Ours).Count -eq 1) "runs after install"
Check ("$((Get-ItemProperty $run).'Snipping-Tool')" -eq "`"$app`" --quiet") "starts with Windows"
$folder = Join-Path ([Environment]::GetFolderPath("MyPictures")) "Screenshots"

Check ("$((Get-ScheduledTask 'MerrickBro Snipping-Tool Update').Actions.Arguments)" -eq "--update") "update task is made"

# --== SOMETHING TO SNIP ==--
$null = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$env:ProgramFiles\Snipping-Tool\zxing.dll"))
$qr = New-Object ZXing.BarcodeWriter
$qr.Format = "QR_CODE"
$qr.Options = New-Object ZXing.Common.EncodingOptions -Property @{ Width = 180; Height = 180; Margin = 2 }
$qr.Write("https://github.com/MerrickBro").Save("$env:TEMP\qr.png")
$font = Join-Path (Split-Path $PSScriptRoot) "assets\3270.ttf"
$job = Start-Process powershell -NoNewWindow -PassThru -ArgumentList "-NoProfile", "-Command", "Add-Type -A System.Windows.Forms,System.Drawing; `$f = New-Object Windows.Forms.Form; `$f.Text = 'TARGET'; `$f.StartPosition = 'Manual'; `$f.Bounds = '120,120,640,420'; `$f.BackColor = '#2060A0'; `$l = New-Object Windows.Forms.Label; `$l.Text = 'SECRET 1234 5678'; `$l.ForeColor = 'White'; `$l.AutoSize = `$true; `$l.Font = New-Object Drawing.Font('Arial', 24); `$l.Location = '40,60'; `$f.Controls.Add(`$l); `$q = New-Object Windows.Forms.PictureBox; `$q.Image = [Drawing.Image]::FromFile('$env:TEMP\qr.png'); `$q.SizeMode = 'AutoSize'; `$q.Location = '440,170'; `$f.Controls.Add(`$q); `$c = New-Object Drawing.Text.PrivateFontCollection; `$c.AddFontFile('$font'); `$j = New-Object Windows.Forms.Label; `$j.Font = New-Object Drawing.Font('MS Gothic', 14); `$j.Text = -join [char[]](0x6EDE, 0x5728, 0x3092, 0x697D, 0x3057, 0x3080); `$j.ForeColor = 'White'; `$j.AutoSize = `$true; `$j.Location = '40,330'; `$f.Controls.Add(`$j); foreach (`$i in 0, 1) { `$s = New-Object Windows.Forms.Label; `$s.UseCompatibleTextRendering = `$true; `$s.Font = New-Object Drawing.Font(`$c.Families[0], 17, [Drawing.FontStyle]::Regular, [Drawing.GraphicsUnit]::Pixel); `$s.Text = ('ReservedFlashlightSlot', 'FlipMods')[`$i]; `$s.ForeColor = ('#E8E8E8', '#646464')[`$i]; `$s.BackColor = '#080808'; `$s.AutoSize = `$true; `$s.Location = ('40,290', '255,290')[`$i]; `$f.Controls.Add(`$s) }; `$f.TopMost = `$true; `$f.Add_Shown({ `$f.TopMost = `$false }); [Windows.Forms.Application]::Run(`$f)"
Check ([bool](Wait "TARGET")) "test window is up"
Start-Sleep 1
[T]::Click(400, 480)

# --== IDLE MEMORY AND OPENING SPEED ==--
Start-Sleep 14
$m = (Ours)[0]
$mb = [Math]::Round($m.PrivateMemorySize64 / 1MB, 1)
Check ($mb -lt 5 -and (Workers) -eq 0) "idle memory is $mb MB private, $([Math]::Round($m.WorkingSet64 / 1MB, 1)) MB working set, $(Workers) windows program running"
$ms = foreach ($i in 1..5) { [T]::Time(); Start-Sleep -Milliseconds 500; [T]::Keys(0x1B); $null = Wait "SNIP" $true; Start-Sleep -Milliseconds 700 }
Check (($ms | Sort-Object)[2] -lt 1500) "snip screen opens in $($ms -join ', ') ms"

# --== RECTANGLE ==--
Check ([bool](Hotkey)) "Win+Shift+S opens the snip screen"
Shot "snip-start"
[T]::Drag(@(150, 180, 550, 430), $false)
Shot "snip-rectangle"
[T]::Up()
Check (-not (Wait "SNIP" $true)) "snip screen closes"
$thumb = Wait "SNIP COPIED"
Shot "thumbnail"
$c = Clip
Check ($c -and $c.Width -eq 400 -and $c.Height -eq 250) "clipboard has the 400 x 250 snip, got $($c.Width) x $($c.Height)"
$px = if ($c) { ([Drawing.Bitmap]$c).GetPixel(300, 200) }
Check ($px.R -eq 0x20 -and $px.G -eq 0x60 -and $px.B -eq 0xA0) "colors match, got $px"
$file = Newest
Check ([bool]$file) "saved $($file.Name)"
Check ([bool]$thumb) "thumbnail shows"
Check ([T]::Front() -match "TARGET") "focus goes back and Start stays shut, front is $([T]::Front())"
Check (-not (Get-Process SnippingTool, ScreenClippingHost -ErrorAction SilentlyContinue)) "the Windows Snipping Tool did not open"

# --== EDITOR ==--
$t = $thumb -split "," | ForEach-Object { [int]$_ }
[T]::Click($t[0] + $t[2] / 2, $t[1] + $t[3] / 2 - 10)
$e = Wait " - Snipping-Tool"
Check ([bool]$e) "clicking the thumbnail opens the editor"
Start-Sleep 1
Shot "editor-start"
$e = $e -split "," | ForEach-Object { [int]$_ }
$x = $e[0] + $e[2] / 2; $y = $e[1] + $e[3] / 2 + 40
[T]::Keys(0x50); [T]::Drag(@(($x - 180), ($y - 60), ($x - 150), ($y - 30), ($x - 120), ($y - 60), ($x - 90), ($y - 30)), $true)
[T]::Keys(0x48); [T]::Drag(@(($x - 60), ($y - 40), ($x + 60), ($y - 40)), $true)
[T]::Keys(0x41); [T]::Drag(@(($x - 180), ($y + 60), ($x - 80), ($y + 20)), $true)
[T]::Keys(0x42); [T]::Drag(@(($x - 50), ($y), ($x + 40), ($y + 60)), $true)
[T]::Keys(0x54); [T]::Click($x + 70, $y + 20); [T]::Keys(0x48); [T]::Keys(0x49); [T]::Keys(0x1B)
[T]::Keys(0x55); [T]::Drag(@(($x + 80), ($y - 100), ($x + 190), ($y - 10)), $true)
Shot "editor"
$old = (Get-FileHash $file.FullName).Hash
[T]::Keys(0x11, 0x53)
Start-Sleep 1
Check ((Get-FileHash $file.FullName).Hash -ne $old) "Ctrl+S saves the edits"
[T]::Keys(0x43); [T]::Drag(@(($x - 100), ($y - 50), ($x + 100), ($y + 50)), $true)
[T]::Keys(0x11, 0x43)
Shot "editor-crop"
$c = Clip
Check ($c -and [Math]::Abs($c.Width - 200) -le 2 -and [Math]::Abs($c.Height - 100) -le 2) "crop and copy, got $($c.Width) x $($c.Height)"
[T]::Keys(0x11, 0x5A); [T]::Keys(0x11, 0x43); Start-Sleep -Milliseconds 500
$c = Clip
Check ($c.Width -eq 400) "undo brings the crop back"
[T]::Keys(0x11, 0x53); Start-Sleep -Milliseconds 700
[T]::Keys(0x1B)
Check (-not (Wait " - Snipping-Tool" $true)) "Esc closes the editor"

# --== TEXT ==--
[Windows.Forms.Clipboard]::Clear()
[T]::Keys(0x5B, 0x10, 0x54)
Check ([bool](Wait "SNIP")) "Win+Shift+T opens the snip screen"
Start-Sleep -Milliseconds 300
[T]::Drag(@(135, 180, 650, 300), $false)
Shot "text-mode"
[T]::Up()
$c = Text
Shot "text-copied"
Check ("$c".Trim() -ceq "SECRET 1234 5678") "text goes to the clipboard, got '$c'"
[Windows.Forms.Clipboard]::Clear()
[T]::Keys(0x5B, 0x10, 0x54); $null = Wait "SNIP"; Start-Sleep -Milliseconds 300
[T]::Drag(@(155, 432, 520, 472), $false)
Shot "small-text"
[T]::Up()
$c = Text
Check ("$c" -ceq "ReservedFlashlightSlot FlipMods") "small terminal text is read right, got '$c'"
[Windows.Forms.Clipboard]::Clear()
[T]::Keys(0x5B, 0x10, 0x54); $null = Wait "SNIP"; Start-Sleep -Milliseconds 300
[T]::Drag(@(155, 474, 420, 512), $true)
$c = Text
Check ("$c" -ceq (-join [char[]](0x6EDE, 0x5728, 0x3092, 0x697D, 0x3057, 0x3080))) "Japanese is read, got $("$c".ToCharArray() | ForEach-Object { '{0:X4}' -f [int]$_ })"
[Windows.Forms.Clipboard]::Clear()
[T]::Keys(0x5B, 0x10, 0x54); $null = Wait "SNIP"; Start-Sleep -Milliseconds 300
[T]::Drag(@(2, 100, 1020, 710), $true)
$peak = 0; $c = ""; $clock = [Diagnostics.Stopwatch]::StartNew()
while (-not $c -and $clock.Elapsed.TotalSeconds -lt 30) { Get-Process Snipping-Tool-Window -ErrorAction SilentlyContinue | ForEach-Object { $peak = [Math]::Max($peak, $_.PeakWorkingSet64) }; $c = try { [Windows.Forms.Clipboard]::GetText() } catch { "" }; Start-Sleep -Milliseconds 50 }
Check ("$c" -match "SECRET 1234 5678" -and $peak -lt 500MB) "a big area is read in $([Math]::Round($clock.Elapsed.TotalSeconds, 1)) s with $([Math]::Round($peak / 1MB)) MB at most"
$null = Hotkey
[T]::Keys(0x31); [T]::Drag(@(135, 180, 650, 300), $true)
$t = (Wait "SNIP COPIED") -split "," | ForEach-Object { [int]$_ }
Start-Sleep 1
[Windows.Forms.Clipboard]::Clear()
[T]::Click($t[0] + 97, $t[1] + $t[3] - 25)
$c = Text
Check ("$c".Trim() -ceq "SECRET 1234 5678") "the thumbnail's TEXT button works, got '$c'"
[Windows.Forms.Cursor]::Position = New-Object Drawing.Point 20, 400
Start-Sleep 9
Check ((Workers) -eq 0) "nothing but the listener is left running"

# --== PIN ==--
function Box($title) { (Wait $title) -split "," | ForEach-Object { [int]$_ } }
$null = Hotkey
[T]::Keys(0x31); [T]::Drag(@(150, 180, 550, 430), $true)
$t = Box "SNIP COPIED"
[T]::Click($t[0] + 153, $t[1] + $t[3] - 25)
$p = Box "SNIP PINNED"
Check ("$p" -eq "150 180 400 250") "PIN keeps the snip where it was, got $p"
[T]::Drag(@(300, 300, 340, 240), $true)
[T]::Move(345, 245)
$p = Box "SNIP PINNED"
Shot "pin"
Check ("$p" -eq "190 120 400 250") "a pin can be moved, got $p"
Check ([bool](Hotkey)) "a snip opens with a pin up"
[T]::Keys(0x1B); $null = Wait "SNIP" $true

# --== REPEAT ==--
$n = Count
[Windows.Forms.Clipboard]::Clear()
[T]::Keys(0x5B, 0x10, 0x41)
$c = Clip
Check ($c -and $c.Width -eq 400 -and $c.Height -eq 250 -and (Count) -eq $n + 1) "Win+Shift+A takes the last area again, got $($c.Width) x $($c.Height)"
[T]::Click(576, 134)
Check (-not (Wait "SNIP PINNED" $true)) "X closes the pin"

# --== COLOR ==--
[Windows.Forms.Clipboard]::Clear()
[T]::Keys(0x5B, 0x10, 0x43)
Check ([bool](Wait "SNIP")) "Win+Shift+C opens the color picker"
Start-Sleep -Milliseconds 300
[T]::Move(250, 226)
Shot "color"
[T]::Move(400, 400); [T]::Click(400, 400)
$c = Text
Shot "color-copied"
Check ("$c" -eq "#2060A0") "the color is copied, got '$c'"

# --== QR CODE ==--
$null = Hotkey
[T]::Keys(0x31); [T]::Drag(@(550, 305, 755, 520), $true)
$t = Box "SNIP COPIED"
Start-Sleep 1
Shot "qr"
[Windows.Forms.Clipboard]::Clear()
[T]::Click($t[0] + 313, $t[1] + $t[3] - 25)
$c = Text
Shot "qr-copied"
Check ("$c" -eq "https://github.com/MerrickBro") "the QR button copies the link, got '$c'"
[Windows.Forms.Clipboard]::Clear()
[T]::Keys(0x5B, 0x10, 0x54); $null = Wait "SNIP"; Start-Sleep -Milliseconds 300
[T]::Drag(@(550, 305, 755, 520), $true)
$c = Text
Check ("$c" -eq "https://github.com/MerrickBro") "text mode reads a QR code, got '$c'"
[Windows.Forms.Cursor]::Position = New-Object Drawing.Point 20, 400
Start-Sleep 9
Check ((Workers) -eq 0) "nothing is left running after the new features"

# --== WINDOW ==--
$null = Hotkey
[T]::Keys(0x33); [T]::Move(400, 400)
Shot "snip-window"
[T]::Click(400, 400)
$null = Wait "SNIP COPIED"
$c = Clip
Check ($c -and $c.Width -le 640 -and $c.Width -ge 615 -and $c.Height -le 420 -and $c.Height -ge 405) "window mode takes the window, got $($c.Width) x $($c.Height)"

# --== FREEFORM ==--
$null = Hotkey
[T]::Keys(0x32)
[T]::Drag(@(300, 200, 450, 350, 300, 450, 180, 350, 290, 205), $false)
Shot "snip-freeform"
[T]::Up()
$null = Wait "SNIP COPIED"
Start-Sleep 1
$b = [Drawing.Bitmap]::FromFile((Newest).FullName)
Check ($b.GetPixel(1, 1).A -eq 0 -and $b.GetPixel($b.Width / 2, $b.Height / 2).A -eq 255) "freeform is see-through outside the shape"
$b.Dispose()

# --== SCREEN AND CANCEL ==--
$n = Count
$null = Hotkey
[T]::Keys(0x1B)
Check (-not (Wait "SNIP" $true) -and (Count) -eq $n) "Esc cancels"
$null = Hotkey
[T]::Keys(0x34); [T]::Click(600, 600)
$null = Wait "SNIP COPIED"
$c = Clip; $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds
Check ($c.Width -eq $b.Width -and $c.Height -eq $b.Height) "screen mode takes the screen, got $($c.Width) x $($c.Height)"

# --== SECOND START AND SETTINGS ==--
Start-Process $app
Check ([bool](Wait "SNIP")) "starting it again opens a snip"
[T]::Keys(0x1B)
Start-Sleep 1
Start-Process $app -ArgumentList "--settings"
Check ([bool](Wait "Snipping-Tool")) "settings open"
Shot "settings"
$t = [T]::Find("Snipping-Tool") -split "," | ForEach-Object { [int]$_ }
$x = $t[0] + $t[2] - 50; $y = $t[1] + 62
[T]::Click($x, $y + 42); Start-Sleep 1
[T]::Keys(0x2C)
Check ([bool](Wait "SNIP")) "Print Screen opens a snip once it is on"
[T]::Keys(0x1B); $null = Wait "SNIP" $true; Start-Sleep 1
$old = (Ours)[0].Id
[T]::Click($x, $y + 84); Start-Sleep 7
Shot "settings-on"
Check ((Ours).Count -eq 1 -and (Ours)[0].Id -ne $old -and (Get-ScheduledTask "MerrickBro Snipping-Tool" -ErrorAction SilentlyContinue)) "WORK OVER ADMIN PROGRAMS restarts the listener with its task"
Check ([bool](Hotkey)) "the shortcut works after that"
[T]::Keys(0x1B); $null = Wait "SNIP" $true; Start-Sleep 1
[T]::Click($x, $y + 84); Start-Sleep 7
Check ((Ours).Count -eq 1 -and -not (Get-ScheduledTask "MerrickBro Snipping-Tool" -ErrorAction SilentlyContinue)) "and off again"
[T]::Click($x, $y + 126); Start-Sleep 1; [T]::Click($x, $y + 126); [T]::Keys(0x1B)

# --== TRAY MENU ==--
[T]::Move(500, 300)
[T]::TrayMenu()
Start-Sleep 1
[T]::Move(530, 345)
Shot "menu"
[T]::Keys(0x1B)

# --== ADMIN TASK ==--
$p = Run $worker ("--task on")
$xml = (schtasks /Query /TN "MerrickBro Snipping-Tool" /XML) -join "`n"
Check ($p.ExitCode -eq 0 -and $xml -match "HighestAvailable" -and $xml -match "PT0S") "admin task is made"
Ours | Stop-Process -Force; Start-Sleep 1
schtasks /Run /TN "MerrickBro Snipping-Tool" | Out-Null
Start-Sleep 4
Check ((Ours).Count -eq 1) "admin task starts the app"
Check ([bool](Hotkey)) "the shortcut works from the admin copy"
[T]::Keys(0x1B)
$p = Run $worker ("--task off")
Check ($p.ExitCode -eq 0 -and -not (Get-ScheduledTask "MerrickBro Snipping-Tool" -ErrorAction SilentlyContinue)) "admin task is removed"

# --== UPDATE ==--
Check ([Diagnostics.FileVersionInfo]::GetVersionInfo($app).FileVersion -eq $env:VERSION) "app version is $env:VERSION"
$first = try { [bool](Invoke-RestMethod "https://api.github.com/repos/MerrickBro/Snipping-Tool/releases/latest" -Headers @{ "User-Agent" = "Snipping-Tool" }) } catch { if ($_.Exception.Response.StatusCode.value__ -ne 404) { throw }; $false }
if ($first) {
  $p = Run $worker ("--update-test", "`"$shots\update.txt`"")
  $t = Get-Content "$shots\update.txt" -Raw
  Check ($p.ExitCode -eq 0 -and $t -match "got=\d+\.\d+\.\d+ .+Installer\.exe") "downloads and verifies the latest release: $t"
  $want = ($t -split "[= ]")[3]
  Ours | Stop-Process -Force; Start-Sleep 1
  foreach ($f in $app, $worker) { Copy-Item (Join-Path (Split-Path $PSScriptRoot) "old\$(Split-Path $f -Leaf)") $f -Force }
  Start-Process $app -ArgumentList "--quiet"
  foreach ($i in 1..90) { Start-Sleep 1; $v = try { [Diagnostics.FileVersionInfo]::GetVersionInfo($app).FileVersion } catch { "" }; if ($v -eq $want -and (Ours)) { break } }
  Check ($v -eq $want -and (Ours).Count -eq 1) "version 0.0.1 updates itself to $want, got $v"
  $null = Run $setup $quiet
  Start-Sleep 3
  Check ([Diagnostics.FileVersionInfo]::GetVersionInfo($app).FileVersion -eq $env:VERSION -and (Ours).Count -eq 1) "installs over the released version"
} else { Write-Host "SKIP update download, there is no release yet" }
Remove-ItemProperty $run "Snipping-Tool"
$old = (Ours)[0].Id
$p = Run $setup ("/SILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/UPDATED=1")
Start-Sleep 3
Check ((Ours).Count -eq 1 -and (Ours)[0].Id -ne $old) "update restarts the app"
Check (-not (Get-ItemProperty $run).'Snipping-Tool') "update leaves the start setting alone"

# --== UNINSTALL ==--
$p = Run "$env:ProgramFiles\Snipping-Tool\unins000.exe" ($quiet)
Start-Sleep 3
Check (-not (Test-Path $app) -and -not (Ours)) "uninstalls"
Check (-not (Get-ScheduledTask "MerrickBro Snipping-Tool*" -ErrorAction SilentlyContinue)) "tasks are removed"
Check (-not (Test-Path "$env:LOCALAPPDATA\MerrickBro\Snipping-Tool")) "settings are removed"
Check ([bool](Newest)) "snips are kept"
Stop-Process -Id $job.Id -Force -ErrorAction SilentlyContinue

if ($bad) { Write-Host "`n$($bad.Count) FAILED"; $bad | ForEach-Object { Write-Host "  $_" }; exit 1 }
Write-Host "`nALL PASSED"
