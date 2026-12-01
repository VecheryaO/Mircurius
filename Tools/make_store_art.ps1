# Готовит графику для Google Play из сгенерированных FLUX 2 исходников.
#   icon.png 512x512 (квадрат без прозрачности), featureGraphic.png 1024x500 (с надписью MIRCURIUS).
param([Parameter(Mandatory = $true)][string]$IconSrc, [Parameter(Mandatory = $true)][string]$BannerSrc, [Parameter(Mandatory = $true)][string]$OutDir)
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force $OutDir | Out-Null

# ── Иконка: заливаем светлые углы фоном и растягиваем на весь квадрат ──
$src = [System.Drawing.Bitmap]::FromFile($IconSrc)
$bg = $src.GetPixel([int]($src.Width * 0.08), [int]($src.Height * 0.5))
$clean = New-Object System.Drawing.Bitmap($src.Width, $src.Height)
for ($y = 0; $y -lt $src.Height; $y++) {
    for ($x = 0; $x -lt $src.Width; $x++) {
        $c = $src.GetPixel($x, $y)
        $edge = [Math]::Min([Math]::Min($x, $src.Width - 1 - $x), [Math]::Min($y, $src.Height - 1 - $y))
        if ($edge -lt $src.Width * 0.12 -and ($c.R + $c.G + $c.B) -gt 560) { $clean.SetPixel($x, $y, $bg) } else { $clean.SetPixel($x, $y, $c) }
    }
}
$icon = New-Object System.Drawing.Bitmap(512, 512, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
$g = [System.Drawing.Graphics]::FromImage($icon)
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.Clear($bg)
$inset = [int]($src.Width * 0.025)   # срезаем внешний ободок исходника
$g.DrawImage($clean, (New-Object System.Drawing.Rectangle(0, 0, 512, 512)), $inset, $inset, $src.Width - 2 * $inset, $src.Height - 2 * $inset, [System.Drawing.GraphicsUnit]::Pixel)
$g.Dispose()
$icon.Save((Join-Path $OutDir 'icon.png'), [System.Drawing.Imaging.ImageFormat]::Png)
$big = New-Object System.Drawing.Bitmap(1024, 1024, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
$g = [System.Drawing.Graphics]::FromImage($big); $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic; $g.Clear($bg)
$g.DrawImage($clean, (New-Object System.Drawing.Rectangle(0, 0, 1024, 1024)), $inset, $inset, $src.Width - 2 * $inset, $src.Height - 2 * $inset, [System.Drawing.GraphicsUnit]::Pixel); $g.Dispose()
$big.Save((Join-Path $OutDir 'icon_1024.png'), [System.Drawing.Imaging.ImageFormat]::Png)
$src.Dispose(); $clean.Dispose(); $icon.Dispose(); $big.Dispose()

# ── Баннер 1024x500 с названием ──
$b = [System.Drawing.Bitmap]::FromFile($BannerSrc)
$fg = New-Object System.Drawing.Bitmap(1024, 500, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
$g = [System.Drawing.Graphics]::FromImage($fg)
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$srcH = [int]($b.Width * 500 / 1024)
$g.DrawImage($b, (New-Object System.Drawing.Rectangle(0, 0, 1024, 500)), 0, [int](($b.Height - $srcH) / 2), $b.Width, $srcH, [System.Drawing.GraphicsUnit]::Pixel)
$amber = [System.Drawing.Color]::FromArgb(255, 255, 181, 71)
$font = New-Object System.Drawing.Font('Segoe UI', 64, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
$glow = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(60, 255, 181, 71))
foreach ($d in @(-3, 3)) { $g.DrawString('MIRCURIUS', $font, $glow, 60 + $d, 190); $g.DrawString('MIRCURIUS', $font, $glow, 60, 190 + $d) }
$g.DrawString('MIRCURIUS', $font, (New-Object System.Drawing.SolidBrush($amber)), 60, 190)
$sub = New-Object System.Drawing.Font('Segoe UI', 24, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
$g.DrawString('2026', $sub, (New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 63, 167, 201))), 66, 278)
$g.Dispose()
$fg.Save((Join-Path $OutDir 'featureGraphic.png'), [System.Drawing.Imaging.ImageFormat]::Png)
$b.Dispose(); $fg.Dispose()
Get-ChildItem $OutDir | ForEach-Object { "$($_.Name) $($_.Length) bytes" }
