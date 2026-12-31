# Clicks through Play Tutorial with the REAL mouse, in a test player with its own save folder (SidSlideTourClickAudit
# with -sidneySlideTourRealClicks: the game says where its buttons are and what it hears; this script moves the pointer
# and clicks).  Round 1: Continue on every dialogue to Finish Tutorial.  Round 2: Continue, Previous, then coming back
# to the game from another window with a click on Continue (the window out of focus when it is clicked), and Skip
# Tutorial.  Each click must take the tutorial one step, the first time.  Writes real-clicks.txt (and the game's
# events.txt) to LocalToolData/SlideTourClicks/real-<time>.
#
# IT TAKES THE MOUSE for about three minutes: leave the mouse alone and the game's window uncovered while it runs.  It
# only ever clicks on the game's own window or on its own small helper window (it checks what is under the pointer
# before each press, and skips the click otherwise).  Your own save is never touched.
# Build the player first (Tools/global.ps1 -Action BuildLocal puts it in Builds/Windows).
# It does not start while someone is using the mouse or the keyboard (-Force starts it anyway).
# -FocusOnly: only the second round (a few clicks, then coming back from another window, then Skip Tutorial).
param([string]$Exe = '', [int]$Fps = 60, [int]$Width = 1280, [int]$Height = 720, [switch]$NoFocusTest, [switch]$FocusOnly, [switch]$Force)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class SidClicks {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO p);
    [DllImport("kernel32.dll")] static extern uint GetTickCount();
    /// <summary>Seconds since the keyboard or the mouse was last used.</summary>
    public static double Idle() { LASTINPUTINFO i = new LASTINPUTINFO(); i.cbSize = (uint)Marshal.SizeOf(i); GetLastInputInfo(ref i); return (GetTickCount() - i.dwTime) / 1000.0; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
    /// <summary>What kind of window this is (for the report: its class, never its title).</summary>
    public static string Kind(IntPtr h) { var c = new System.Text.StringBuilder(200); GetClassName(h, c, 200); return c.ToString(); }
    public static int[] Client(IntPtr h) { RECT r; GetClientRect(h, out r); return new[] { r.R - r.L, r.B - r.T }; }
    public static int[] Cursor() { POINT p; GetCursorPos(out p); return new[] { p.X, p.Y }; }
    public static void MoveTo(int x, int y) { SetCursorPos(x, y); }
    /// <summary>A point of a window's client area (from its left and its top) on the screen.</summary>
    public static int[] ToScreen(IntPtr h, int x, int y) { POINT p = new POINT { X = x, Y = y }; ClientToScreen(h, ref p); return new[] { p.X, p.Y }; }
    /// <summary>The window on top at a point of the screen.</summary>
    public static IntPtr TopAt(int x, int y) { return GetAncestor(WindowFromPoint(new POINT { X = x, Y = y }), 2); }
    /// <summary>Presses and releases the left button where the pointer is now, but only when the window under it is
    /// the one meant: nothing else is ever clicked.</summary>
    public static bool PressOver(IntPtr h, int holdMs) {
        POINT p; GetCursorPos(out p);
        if (GetAncestor(WindowFromPoint(p), 2) != h) return false;
        mouse_event(2, 0, 0, 0, UIntPtr.Zero); System.Threading.Thread.Sleep(holdMs); mouse_event(4, 0, 0, 0, UIntPtr.Zero);
        return true;
    }
}
'@
[SidClicks]::SetProcessDPIAware() | Out-Null
if (-not $Force -and [SidClicks]::Idle() -lt 20) { throw 'Someone is using the mouse or the keyboard: this test takes the mouse for about three minutes. Run it again when the computer is free, or with -Force.' }
$inv = [Globalization.CultureInfo]::InvariantCulture
$repo = Split-Path -Parent $PSScriptRoot
if (-not $Exe) { $Exe = Join-Path $repo 'Builds/Windows/SidneyHarbor.exe' }
if (-not (Test-Path -LiteralPath $Exe)) { throw ('No player at ' + $Exe + ': build it first (see the top of this script).') }
$run = Join-Path $repo ('LocalToolData/SlideTourClicks/real-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
$save = Join-Path $run 'save'
New-Item -ItemType Directory -Force -Path $save | Out-Null
Set-Content -LiteralPath (Join-Path $save 'sidney_settings.json') -Encoding ascii -Value ('{"quality":1,"fps":' + $Fps + ',"voiceOn":false,"music":0,"sfx":0,"ambience":0}')
$report = Join-Path $run 'real-clicks.txt'
$events = Join-Path $run 'events.txt'
$script:fails = 0; $script:passes = 0; $script:skips = 0
function Note([string]$line) { Add-Content -LiteralPath $report -Value $line; Write-Output $line }
function Pump([int]$ms) { $until = (Get-Date).AddMilliseconds($ms); do { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 10 } while ((Get-Date) -lt $until) }
function State {
    $file = Join-Path $run 'state.txt'
    for ($try = 0; $try -lt 25; $try++) {
        $text = $null
        try { $fs = [IO.File]::Open($file, 'Open', 'Read', 'ReadWrite'); try { $text = (New-Object IO.StreamReader $fs).ReadToEnd() } finally { $fs.Dispose() } } catch { }
        if ($text -and $text -match '(?m)^end=1') {
            $s = @{}
            foreach ($l in ($text -split "`r?`n")) { if ($l -match '^(\w+)=(.*)$') { $s[$Matches[1]] = $Matches[2] } }
            return $s
        }
        Start-Sleep -Milliseconds 12
    }
    return $null
}
function WaitFor([scriptblock]$test, [int]$ms) {
    $until = (Get-Date).AddMilliseconds($ms)
    do { $s = State; if ($s -and (& $test $s)) { return $s }; Pump 25 } while ((Get-Date) -lt $until)
    return $null
}
function EventLines { if (Test-Path -LiteralPath $events) { return @(Get-Content -LiteralPath $events) } else { return @() } }

$argsList = @('-force-d3d11','-screen-fullscreen','0','-screen-width',"$Width",'-screen-height',"$Height",
    '-sidneySaveDir',('"'+$save+'"'),'-sidneySlideTourClicks',('"'+$run+'"'),'-sidneySlideTourRealClicks','-sidneyClickMove','-logFile',('"'+(Join-Path $run 'player.log')+'"'))
$p = Start-Process -FilePath $Exe -ArgumentList $argsList -PassThru
$cursorWas = [SidClicks]::Cursor()
$form = $null
try {
    Note ('real click test ' + (Get-Date -Format s) + ', window ' + $Width + ' x ' + $Height + ', ' + $Fps + ' fps')
    $s = WaitFor { param($s) $s.locked -eq '1' } 300000
    if (-not $s) { Note 'FAIL the tutorial never opened'; $script:fails++; throw 'the tutorial never opened' }
    $p.Refresh(); $hwnd = $p.MainWindowHandle
    $client = [SidClicks]::Client($hwnd); $screen = $s.screen -split ' '
    # (the game counts its own pixels; this script may see the window scaled by the display's zoom)
    $kx = $client[0] / [double]$screen[0]; $ky = $client[1] / [double]$screen[1]
    Note ('the game window: ' + $s.screen + ' pixels, seen here as ' + $client[0] + ' x ' + $client[1])

    # this script's own little window, over the top middle of the game: a real click on it takes the focus from the game
    $form = New-Object System.Windows.Forms.Form
    $form.Text = 'Tutorial click test'; $form.FormBorderStyle = 'FixedToolWindow'; $form.TopMost = $true; $form.ShowInTaskbar = $false
    $form.StartPosition = 'Manual'; $form.Size = New-Object System.Drawing.Size 300, 90
    $text = New-Object System.Windows.Forms.Label; $text.Text = 'Helper window of the tutorial click test: please leave the mouse alone. It closes by itself.'; $text.Dock = 'Fill'
    $form.Controls.Add($text)
    $at = [SidClicks]::ToScreen($hwnd, [int]($client[0] / 2 - 150), 6)
    $form.Location = New-Object System.Drawing.Point $at[0], $at[1]
    $form.Show(); Pump 300

    # a point of the game (its own pixels, from the bottom left) on the screen; $null when another window is on top there
    function GamePoint([double]$x, [double]$y) {
        $c = [SidClicks]::Client($hwnd)
        $pt = [SidClicks]::ToScreen($hwnd, [int][Math]::Round($x * $kx), [int][Math]::Round($c[1] - $y * $ky))
        if ([SidClicks]::TopAt($pt[0], $pt[1]) -ne $hwnd) { return $null }
        return $pt
    }
    function ClickGame([double]$x, [double]$y) {
        $pt = GamePoint $x $y
        if (-not $pt) { return $false }
        [SidClicks]::MoveTo($pt[0], $pt[1]); Pump 160          # (the game sees the pointer come over the button first)
        return [SidClicks]::PressOver($hwnd, 70)
    }
    function Centre([string]$box) { $n = $box -split ' ' | ForEach-Object { [double]::Parse($_, $inv) }; return @(($n[0] + $n[2] / 2), ($n[1] + $n[3] / 2)) }
    # the game in front (a real click on a part of its window that has no button)
    function Front {
        if ([SidClicks]::GetForegroundWindow() -eq $hwnd) { return $true }
        $sc = (State).screen -split ' '
        if (-not (ClickGame ([double]$sc[0] * .82) ([double]$sc[1] - 30))) { return $false }
        return [bool](WaitFor { param($s) $s.focused -eq '1' } 2500)
    }
    # another window in front: a real click on the helper window
    function Away {
        $form.TopMost = $true; $form.BringToFront(); Pump 60
        $c = $form.PointToScreen((New-Object System.Drawing.Point ([int]($form.ClientSize.Width / 2)), ([int]($form.ClientSize.Height / 2))))
        $top = [SidClicks]::TopAt($c.X, $c.Y)
        if ($top -ne $form.Handle) { Note ('     (the helper window is not on top at ' + $c.X + ', ' + $c.Y + ': a ' + [SidClicks]::Kind($top) + ' window is; helper at ' + $form.Bounds + ', visible ' + $form.Visible + ')'); return $false }
        [SidClicks]::MoveTo($c.X, $c.Y); Pump 120
        if (-not [SidClicks]::PressOver($form.Handle, 60)) { Note '     (the pointer was not over the helper window when it came to pressing)'; return $false }
        Pump 250
        $lost = [bool](WaitFor { param($s) $s.focused -eq '0' } 2500)
        if (-not $lost) { Note ('     (the helper window was clicked but the game still says it has the focus; in front now: a ' + [SidClicks]::Kind([SidClicks]::GetForegroundWindow()) + ' window)') }
        return $lost
    }

    # one click on one of Summer's buttons; $away: the game's window is out of focus when it is clicked
    function Step([string]$button, [string]$round, [bool]$away) {
        $s = WaitFor { param($s) $s.locked -eq '1' -and $s.staged -eq '1' -and [double]::Parse($s.alpha, $inv) -ge 0.99 -and $s[$button] -ne 'none' } 45000
        if (-not $s) { Note ("FAIL ${round}: the slide or its $button button never came up"); $script:fails++; return }
        Pump 450
        $s = State
        $name = switch ($button) { 'next' { if ($s.last -eq '1') { 'Finish Tutorial' } else { 'Continue' } } 'previous' { 'Previous' } default { 'Skip Tutorial' } }
        $label = $round + ': slide ' + ([int]$s.index + 1) + ' dialogue ' + ([int]$s.line + 1) + ': ' + $name + $(if ($away) { ', coming back to the game from another window' } else { '' })
        $from = $s.index + '/' + $s.line
        $seen = (EventLines).Count
        if ($away) { if (-not (Away)) { Note ("SKIP ${label}: the focus could not be taken from the game"); $script:skips++; return } }
        elseif (-not (Front)) { Note ("SKIP ${label}: the game window could not be brought in front (is it covered?)"); $script:skips++; return }
        for ($attempt = 1; $attempt -le 3; $attempt++) {
            $s = State; $c = Centre $s[$button]
            if (-not (ClickGame $c[0] $c[1])) { Note ("SKIP ${label}: another window covers the button, or the pointer was moved"); $script:skips++; return }
            $after = WaitFor { param($t) ($t.index + '/' + $t.line) -ne $from -or $t.locked -ne '1' } 1500
            if ($after) {
                if ($attempt -eq 1) { Note ('PASS ' + $label); $script:passes++ }
                else {
                    Note ('FAIL ' + $label + ': took ' + $attempt + ' clicks'); $script:fails++
                    (EventLines) | Select-Object -Skip $seen | ForEach-Object { Note ('     ' + $_) }
                }
                return
            }
        }
        Note ('FAIL ' + $label + ': three clicks did nothing'); $script:fails++
        (EventLines) | Select-Object -Skip $seen | ForEach-Object { Note ('     ' + $_) }
    }
    function Locked { $s = State; return ($s -and $s.locked -eq '1') }

    # ---- round 1: Continue on every dialogue, to Finish Tutorial
    if (-not $FocusOnly) {
        for ($n = 0; $n -lt 60 -and (Locked); $n++) { Step 'next' 'round 1' $false }
        $s = WaitFor { param($s) $s.locked -ne '1' } 5000
        if (-not $s) { Note 'FAIL round 1: the tutorial did not finish'; $script:fails++ }
    }

    # ---- round 2: Previous, coming back from another window, Skip Tutorial
    $s = WaitFor { param($s) $s.locked -eq '1' -and $s.index -eq '0' } 300000
    if (-not $s) { Note 'FAIL round 2: the tutorial did not open again'; $script:fails++ }
    else {
        foreach ($b in 'next', 'next', 'previous', 'next', 'next', 'previous', 'next') { if (Locked) { Step $b 'round 2' $false } }
        if (-not $NoFocusTest) {
            foreach ($b in 'next', 'next', 'next', 'previous', 'next', 'next', 'next') { if (Locked) { Step $b 'round 2' $true } }
        }
        if (Locked) { Step 'next' 'round 2' $false }
        if (Locked) { Step 'skip' 'round 2' (-not $NoFocusTest) }
        $s = WaitFor { param($s) $s.locked -ne '1' } 5000
        if (-not $s) { Note 'FAIL round 2: Skip Tutorial did not close the tutorial'; $script:fails++ }
    }
}
catch { Note ('ERROR ' + $_.Exception.Message); $script:fails++ }
finally {
    Set-Content -LiteralPath (Join-Path $run 'stop') -Value 'stop' -Encoding ascii
    if ($form) { $form.Close(); $form.Dispose() }
    [SidClicks]::MoveTo($cursorWas[0], $cursorWas[1])
    if (-not $p.WaitForExit(30000)) { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue }
}
Note ('RESULT ' + $(if ($script:fails -eq 0 -and $script:skips -eq 0) { 'PASS' } elseif ($script:fails -eq 0) { 'INCOMPLETE' } else { 'FAIL' }) + ' first-time=' + $script:passes + ' failed=' + $script:fails + ' skipped=' + $script:skips)
Write-Output ('Run: ' + $run)
exit $(if ($script:fails -eq 0 -and $script:skips -eq 0) { 0 } else { 1 })
