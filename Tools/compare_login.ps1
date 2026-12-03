# Compares a rendering of the login screen with the approved reference ("New", 1920 x 1080).
#   Tools/compare_login.ps1 -Reference <reference.png> -Candidate <panel-1920x1080.png> -Out <folder>
# Writes diff.png (red = different), sidebyside.png and prints the mean per-channel difference (0-255) overall and for
# the regions of the design.  The candidate comes from the login audit (SidLoginScreenAudit writes panel-1920x1080.png).
param(
    [Parameter(Mandatory)][string]$Reference,
    [Parameter(Mandatory)][string]$Candidate,
    [Parameter(Mandatory)][string]$Out
)
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
public static class LoginCompare
{
    public static byte[] Pixels(Bitmap b)
    {
        var r = new Rectangle(0, 0, b.Width, b.Height);
        var d = b.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var bytes = new byte[d.Stride * b.Height];
        System.Runtime.InteropServices.Marshal.Copy(d.Scan0, bytes, 0, bytes.Length);
        b.UnlockBits(d);
        return bytes;
    }
    // mean absolute difference over a rectangle (0-255, averaged over R, G, B)
    public static double Region(byte[] a, byte[] c, int width, int x0, int y0, int x1, int y1)
    {
        double sum = 0; long n = 0;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                int i = (y * width + x) * 4;
                sum += Math.Abs(a[i] - c[i]) + Math.Abs(a[i + 1] - c[i + 1]) + Math.Abs(a[i + 2] - c[i + 2]);
                n += 3;
            }
        return n == 0 ? 0 : sum / n;
    }
    // share of pixels whose channels differ by more than the threshold
    public static double Share(byte[] a, byte[] c, int width, int x0, int y0, int x1, int y1, int threshold)
    {
        long bad = 0, n = 0;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                int i = (y * width + x) * 4;
                int d = Math.Max(Math.Abs(a[i] - c[i]), Math.Max(Math.Abs(a[i + 1] - c[i + 1]), Math.Abs(a[i + 2] - c[i + 2])));
                if (d > threshold) bad++;
                n++;
            }
        return n == 0 ? 0 : (double)bad / n;
    }
    public static Bitmap Diff(byte[] a, byte[] c, int w, int h)
    {
        var o = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var d = o.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        var bytes = new byte[d.Stride * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                int diff = Math.Max(Math.Abs(a[i] - c[i]), Math.Max(Math.Abs(a[i + 1] - c[i + 1]), Math.Abs(a[i + 2] - c[i + 2])));
                int g = (a[i] + a[i + 1] + a[i + 2]) / 3 / 3 + 150;      // the reference, faded, underneath
                bytes[i] = (byte)(diff > 24 ? Math.Max(0, g - diff) : g); bytes[i + 1] = (byte)(diff > 24 ? Math.Max(0, g - diff) : g);
                bytes[i + 2] = (byte)(diff > 24 ? 255 : g); bytes[i + 3] = 255;
            }
        System.Runtime.InteropServices.Marshal.Copy(bytes, 0, d.Scan0, bytes.Length);
        o.UnlockBits(d);
        return o;
    }
}
'@ -ReferencedAssemblies System.Drawing

New-Item -ItemType Directory -Force $Out | Out-Null
$ref = [System.Drawing.Bitmap]::FromFile((Resolve-Path $Reference))
$cand = [System.Drawing.Bitmap]::FromFile((Resolve-Path $Candidate))
if ($ref.Width -ne $cand.Width -or $ref.Height -ne $cand.Height) { throw "Sizes differ: reference $($ref.Width)x$($ref.Height), candidate $($cand.Width)x$($cand.Height)" }
$w = $ref.Width; $h = $ref.Height
$a = [LoginCompare]::Pixels($ref); $c = [LoginCompare]::Pixels($cand)
$regions = [ordered]@{
    'whole screen'              = @(0, 0, 1920, 1080)
    'left panel (form)'         = @(0, 0, 960, 1080)
    'right half (picture)'      = @(960, 0, 1920, 1080)
    'Back'                      = @(240, 215, 340, 255)
    'heading'                   = @(225, 290, 530, 405)
    'email label + field'       = @(220, 418, 740, 515)
    'password label + field'    = @(220, 524, 740, 618)
    'Forgot your password?'     = @(540, 614, 740, 642)
    'Log In button'             = @(222, 664, 738, 735)
    'Don''t have an Account?'   = @(380, 770, 580, 800)
    'Sign Up button'            = @(385, 806, 575, 872)
    'grandma portrait'          = @(1200, 586, 1390, 775)
    'grandpa portrait'          = @(1600, 476, 1810, 686)
}
foreach ($k in $regions.Keys) {
    $r = $regions[$k]
    $mean = [LoginCompare]::Region($a, $c, $w, $r[0], $r[1], $r[2], $r[3])
    $share = [LoginCompare]::Share($a, $c, $w, $r[0], $r[1], $r[2], $r[3], 24)
    '{0,-26} mean diff {1,6:N2} / 255   pixels off by >24: {2,6:P2}' -f $k, $mean, $share
}
$diff = [LoginCompare]::Diff($a, $c, $w, $h)
$diff.Save((Join-Path $Out 'diff.png'))
# side by side (reference left, candidate right), half size
$sheet = New-Object System.Drawing.Bitmap ($w), ($h / 2)
$g = [System.Drawing.Graphics]::FromImage($sheet); $g.InterpolationMode = 'HighQualityBicubic'
$g.DrawImage($ref, 0, 0, $w / 2, $h / 2); $g.DrawImage($cand, $w / 2, 0, $w / 2, $h / 2)
$sheet.Save((Join-Path $Out 'sidebyside.png'))
$g.Dispose(); $sheet.Dispose(); $diff.Dispose(); $ref.Dispose(); $cand.Dispose()
