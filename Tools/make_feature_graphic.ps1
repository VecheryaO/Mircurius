# Баннер Google Play 1024x500 для каждого языка: кадр карты из самой игры + «MIRCURIUS» + слоган (setup.subtitle).
#   .\Tools\make_feature_graphic.ps1 -Frame AgentScripts\banner_frame.png
param([Parameter(Mandatory = $true)][string]$Frame)
Add-Type -AssemblyName System.Drawing
$repo = Split-Path $PSScriptRoot -Parent
$utf8 = New-Object System.Text.UTF8Encoding($false)
$langs = [ordered]@{ ru='ru-RU'; en='en-US'; de='de-DE'; fr='fr-FR'; es='es-ES'; pt='pt-BR'; it='it-IT'; pl='pl-PL'; tr='tr-TR'; ja='ja-JP'; ko='ko-KR'; 'zh-Hans'='zh-CN'; 'zh-Hant'='zh-TW'; ar='ar'; hi='hi-IN' }
$fonts = @{ ja='Yu Gothic UI'; ko='Malgun Gothic'; 'zh-Hans'='Microsoft YaHei UI'; 'zh-Hant'='Microsoft JhengHei UI'; hi='Nirmala UI' }
$src = [System.Drawing.Bitmap]::FromFile((Resolve-Path $Frame))
# Для арабского текст справа — зеркалим кадр, чтобы главный объект ушёл влево и не прятался под надписью.
$srcRtl = $src.Clone(); $srcRtl.RotateFlip([System.Drawing.RotateFlipType]::RotateNoneFlipX)

foreach ($code in $langs.Keys) {
    $table = [IO.File]::ReadAllText("$repo\Assets\Mircurius\Resources\Localization\$code.txt", $utf8)
    $sub = ([regex]::Match($table, "(?m)^setup\.subtitle\t(.+)$")).Groups[1].Value.Trim()
    $rtl = $code -eq 'ar'
    $bmp = New-Object System.Drawing.Bitmap(1024, 500, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = 'HighQualityBicubic'; $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'
    # Кадр карты — по ширине, по центру.
    $frameImg = if ($rtl) { $srcRtl } else { $src }
    $h = [int]($src.Width * 500 / 1024)
    $g.DrawImage($frameImg, (New-Object System.Drawing.Rectangle(0, 0, 1024, 500)), 0, [int](($src.Height - $h) / 2), $src.Width, $h, [System.Drawing.GraphicsUnit]::Pixel)
    # Затемнение под текстом (слева, а для арабского — справа).
    $x0 = if ($rtl) { 1024 } else { 0 }; $x1 = if ($rtl) { 380 } else { 644 }
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.PointF($x0, 0)), (New-Object System.Drawing.PointF($x1, 0)),
        [System.Drawing.Color]::FromArgb(235, 8, 26, 38), [System.Drawing.Color]::FromArgb(0, 8, 26, 38))
    $grad.WrapMode = [System.Drawing.Drawing2D.WrapMode]::TileFlipX
    $g.FillRectangle($grad, [Math]::Min($x0, $x1), 0, 644, 500)

    $amber = [System.Drawing.Color]::FromArgb(255, 255, 181, 71)
    $title = New-Object System.Drawing.Font('Segoe UI', 78, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $fmt = New-Object System.Drawing.StringFormat
    if ($rtl) { $fmt.Alignment = 'Far' }
    $rectTitle = New-Object System.Drawing.RectangleF(56, 150, 912, 110)
    $glow = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(70, 255, 181, 71))
    foreach ($d in @(-3, 3)) {
        $g.DrawString('MIRCURIUS', $title, $glow, (New-Object System.Drawing.RectangleF((56 + $d), 150, 912, 110)), $fmt)
        $g.DrawString('MIRCURIUS', $title, $glow, (New-Object System.Drawing.RectangleF(56, (150 + $d), 912, 110)), $fmt)
    }
    $g.DrawString('MIRCURIUS', $title, (New-Object System.Drawing.SolidBrush($amber)), $rectTitle, $fmt)

    $fontName = if ($fonts.ContainsKey($code)) { $fonts[$code] } else { 'Segoe UI' }
    $subFont = New-Object System.Drawing.Font($fontName, 28, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
    $fmt2 = New-Object System.Drawing.StringFormat
    if ($rtl) { $fmt2.Alignment = 'Far'; $fmt2.FormatFlags = [System.Drawing.StringFormatFlags]::DirectionRightToLeft }
    $g.DrawString($sub, $subFont, (New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 230, 238, 242))),
        (New-Object System.Drawing.RectangleF($(if ($rtl) { 402 } else { 62 }), 262, 560, 90)), $fmt2)
    $g.Dispose()
    $out = "$repo\fastlane\metadata\android\$($langs[$code])\images\featureGraphic.png"
    $bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    if ($code -eq 'en') { Copy-Item $out "$repo\StoreArt\featureGraphic.png" -Force }
    "$code -> $out"
}
$src.Dispose(); $srcRtl.Dispose()
