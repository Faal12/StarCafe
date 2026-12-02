# Schneidet die Ebenen des Cafe-Designs (5760x3240, Assets/Ship) auf 1920x1080 zu.
# Aufruf: powershell -File Tools/cafe_slice.ps1 -Src <Ordner mit den Ebenen> -Dst Assets/Ship/Cafe
# Gibt die Rechtecke [x, y, w, h] der Einzelteile aus; damit die Positionen in Furniture.tscn setzen (Mitte = x + w/2, y + h/2).
param([string]$Src, [string]$Dst)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class Slicer
{
    public static Bitmap Scale(string path, int w, int h)
    {
        using (var src = Image.FromFile(path))
        {
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                g.DrawImage(src, new Rectangle(0, 0, w, h));
            }
            return bmp;
        }
    }

    static byte[] Alpha(Bitmap bmp)
    {
        var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] raw = new byte[data.Stride * bmp.Height];
        Marshal.Copy(data.Scan0, raw, 0, raw.Length);
        bmp.UnlockBits(data);
        byte[] a = new byte[bmp.Width * bmp.Height];
        for (int y = 0; y < bmp.Height; y++)
            for (int x = 0; x < bmp.Width; x++)
                a[y * bmp.Width + x] = raw[y * data.Stride + x * 4 + 3];
        return a;
    }

    /// <summary>Bounding box of pixels with alpha > threshold inside [x0,x1).</summary>
    public static Rectangle Box(Bitmap bmp, int x0, int x1, int threshold)
    {
        x1 = Math.Min(x1, bmp.Width);
        byte[] a = Alpha(bmp);
        int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
        for (int y = 0; y < bmp.Height; y++)
            for (int x = x0; x < x1; x++)
                if (a[y * bmp.Width + x] > threshold)
                {
                    if (x < minX) minX = x; if (x > maxX) maxX = x;
                    if (y < minY) minY = y; if (y > maxY) maxY = y;
                }
        return maxX < 0 ? Rectangle.Empty : Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
    }

    /// <summary>Column ranges [start,end) where some pixel is opaque, separated by gaps of at least minGap.</summary>
    public static List<int[]> Columns(Bitmap bmp, int threshold, int minGap)
    {
        byte[] a = Alpha(bmp);
        var used = new bool[bmp.Width];
        for (int x = 0; x < bmp.Width; x++)
            for (int y = 0; y < bmp.Height; y++)
                if (a[y * bmp.Width + x] > threshold) { used[x] = true; break; }
        var ranges = new List<int[]>();
        int start = -1, gap = 0;
        for (int x = 0; x < bmp.Width; x++)
        {
            if (used[x]) { if (start < 0) start = x; gap = 0; }
            else if (start >= 0) { gap++; if (gap >= minGap) { ranges.Add(new[] { start, x - gap + 1 }); start = -1; gap = 0; } }
        }
        if (start >= 0) ranges.Add(new[] { start, bmp.Width });
        return ranges;
    }

    public static void Crop(Bitmap bmp, Rectangle r, string path)
    {
        using (var part = bmp.Clone(r, PixelFormat.Format32bppArgb)) part.Save(path, ImageFormat.Png);
    }

    /// <summary>
    /// Splits the region r (one column: upper table group above the lower one, the chairs touch) along the
    /// horizontal seam with the least alpha inside the band [r.Y + from*h, r.Y + to*h]. The seam may step up to
    /// maxStep rows per pixel, so it slips through the gaps between the chairs. Returns the seam (world y per x).
    /// </summary>
    public static int[] Seam(Bitmap bmp, Rectangle r, double from, double to, int maxStep)
    {
        byte[] a = Alpha(bmp);
        int y0 = r.Y + (int)(r.Height * from), y1 = r.Y + (int)(r.Height * to);
        int rows = y1 - y0 + 1;
        var cost = new long[r.Width, rows];
        var prev = new int[r.Width, rows];
        for (int x = 0; x < r.Width; x++)
            for (int j = 0; j < rows; j++)
            {
                long here = a[(y0 + j) * bmp.Width + r.X + x];
                if (x == 0) { cost[x, j] = here; continue; }
                long best = long.MaxValue; int bestJ = j;
                for (int d = -maxStep; d <= maxStep; d++)
                {
                    int k = j + d;
                    if (k < 0 || k >= rows) continue;
                    long c = cost[x - 1, k] + Math.Abs(d);
                    if (c < best) { best = c; bestJ = k; }
                }
                cost[x, j] = best + here;
                prev[x, j] = bestJ;
            }
        int end = 0;
        for (int j = 1; j < rows; j++) if (cost[r.Width - 1, j] < cost[r.Width - 1, end]) end = j;
        var seam = new int[r.Width];
        for (int x = r.Width - 1; x >= 0; x--) { seam[x] = y0 + end; end = prev[x, end]; }
        return seam;
    }

    /// <summary>Copy of r where only the pixels above (upper = true) or below the seam stay visible.</summary>
    public static Bitmap Part(Bitmap bmp, Rectangle r, int[] seam, bool upper)
    {
        var part = bmp.Clone(r, PixelFormat.Format32bppArgb);
        var data = part.LockBits(new Rectangle(0, 0, part.Width, part.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        byte[] raw = new byte[data.Stride * part.Height];
        Marshal.Copy(data.Scan0, raw, 0, raw.Length);
        for (int y = 0; y < part.Height; y++)
            for (int x = 0; x < part.Width; x++)
            {
                bool above = r.Y + y < seam[x];
                if (above != upper) raw[y * data.Stride + x * 4 + 3] = 0;
            }
        Marshal.Copy(raw, 0, data.Scan0, raw.Length);
        part.UnlockBits(data);
        return part;
    }
}
'@

New-Item -ItemType Directory -Force $Dst | Out-Null
$W = 1920; $H = 1080
$out = [ordered]@{}

# Full-size layers
foreach ($n in 'background-mit-schatten', 'vordergrund') {
    $b = [Slicer]::Scale("$Src\$n.png", $W, $H)
    $name = if ($n -eq 'background-mit-schatten') { 'cafe_boden' } else { 'cafe_vordergrund' }
    $b.Save("$Dst\$name.png", [System.Drawing.Imaging.ImageFormat]::Png)
    $b.Dispose()
}

# Single objects: crop to their bounding box
foreach ($pair in @(@('theke', 'cafe_theke'), @('schrank', 'cafe_schrank'), @('sofa', 'cafe_sofa'), @('sofatisch', 'cafe_sofatisch'))) {
    $b = [Slicer]::Scale("$Src\$($pair[0]).png", $W, $H)
    $r = [Slicer]::Box($b, 0, $W, 24)
    [Slicer]::Crop($b, $r, "$Dst\$($pair[1]).png")
    $out[$pair[1]] = @($r.X, $r.Y, $r.Width, $r.Height)
    $b.Dispose()
}

# Tables: four columns with two table groups each. The chairs of the upper and lower group touch, so every
# column is cut along a seam into "oben" and "unten" (own sprite = own depth, the Wirt can walk between them).
$b = [Slicer]::Scale("$Src\tische-mit-stuhlen.png", $W, $H)
$cols = [Slicer]::Columns($b, 24, 12)
$i = 1
foreach ($c in $cols) {
    $r = [Slicer]::Box($b, $c[0], $c[1], 24)
    if ($r.Width -lt 40) { continue }
    $seam = [Slicer]::Seam($b, $r, 0.42, 0.62, 4)
    foreach ($half in @(@('oben', $true), @('unten', $false))) {
        $part = [Slicer]::Part($b, $r, $seam, $half[1])
        $box = [Slicer]::Box($part, 0, $part.Width, 24)
        $name = "cafe_tisch_$($i)_$($half[0])"
        [Slicer]::Crop($part, $box, "$Dst\$name.png")
        $out[$name] = @(($r.X + $box.X), ($r.Y + $box.Y), $box.Width, $box.Height)
        $part.Dispose()
    }
    $i++
}
$b.Dispose()
$out | ConvertTo-Json -Compress
