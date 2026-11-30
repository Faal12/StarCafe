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

# Tables: one sprite per column of tables (upper + lower table touch each other)
$b = [Slicer]::Scale("$Src\tische-mit-stuhlen.png", $W, $H)
$cols = [Slicer]::Columns($b, 24, 12)
$i = 1
foreach ($c in $cols) {
    $r = [Slicer]::Box($b, $c[0], $c[1], 24)
    if ($r.Width -lt 40) { continue }
    $name = "cafe_tische_$i"
    [Slicer]::Crop($b, $r, "$Dst\$name.png")
    $out[$name] = @($r.X, $r.Y, $r.Width, $r.Height)
    $i++
}
$b.Dispose()
$out | ConvertTo-Json -Compress
