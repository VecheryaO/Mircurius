# Страница игры на сайте equilibra-ai.es: dist/mircurius/index.html (+ картинки в dist/mircurius/img/).
# Тексты — из карточки Google Play (fastlane/metadata/android/<locale>/), подписи страницы — из Site/labels/<код>.json.
#   .\Tools\make_site_page.ps1 -Site <путь к папке dist репозитория EQT_SITE>
param([Parameter(Mandatory = $true)][string]$Site)
Add-Type -AssemblyName System.Drawing
$repo = Split-Path $PSScriptRoot -Parent
$utf8 = New-Object System.Text.UTF8Encoding($false)
$out = Join-Path $Site 'mircurius'
New-Item -ItemType Directory -Force (Join-Path $out 'img') | Out-Null

# Код игры → (id раздела на сайте, локаль карточки Play, письмо справа налево). Порядок — как в меню языков.
$langs = @(
    @('en','en','en-US'), @('es','es','es-ES'), @('ru','ru','ru-RU'), @('pt','pt','pt-BR'), @('de','de','de-DE'), @('fr','fr','fr-FR'),
    @('it','it','it-IT'), @('pl','pl','pl-PL'), @('tr','tr','tr-TR'), @('ar','ar','ar'), @('hi','hi','hi-IN'), @('id','id','id'),
    @('ms','ms','ms'), @('fil','fil','fil'), @('vi','vi','vi'), @('th','th','th'), @('zh-Hans','zh','zh-CN'), @('zh-Hant','zh-Hant','zh-TW'),
    @('ja','ja','ja-JP'), @('ko','ko','ko-KR'), @('nl','nl','nl-NL'), @('sv','sv','sv-SE'), @('da','da','da-DK'), @('fi','fi','fi-FI'),
    @('cs','cs','cs-CZ'), @('hu','hu','hu-HU'), @('ro','ro','ro'), @('el','el','el-GR'), @('he','he','iw-IL'), @('bn','bn','bn-BD')
)
$rtlCodes = @('ar', 'he')
$play = 'https://play.google.com/store/apps/details?id=com.equilibriodev.mircurius'
$contact = 'https://github.com/VecheryaO/Mircurius/issues'

function Enc([string]$s) { [System.Net.WebUtility]::HtmlEncode($s) }
function Read-Text([string]$path) { [IO.File]::ReadAllText($path, $utf8).Replace("`r", '').Trim() }

# Картинки: значок 192 px и скриншоты 960 px по ширине (JPEG), общие для всех языков (английский интерфейс).
function Save-Resized([string]$src, [string]$dst, [int]$width, [string]$format) {
    $img = [System.Drawing.Image]::FromFile($src)
    $h = [int][Math]::Round($img.Height * $width / $img.Width)
    $bmp = New-Object System.Drawing.Bitmap($width, $h)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = 'HighQualityBicubic'; $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $g.DrawImage($img, 0, 0, $width, $h); $g.Dispose(); $img.Dispose()
    if ($format -eq 'jpg') {
        $codec = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
        $p = New-Object System.Drawing.Imaging.EncoderParameters(1)
        $p.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter([System.Drawing.Imaging.Encoder]::Quality, [long]82)
        $bmp.Save($dst, $codec, $p)
    } else { $bmp.Save($dst, [System.Drawing.Imaging.ImageFormat]::Png) }
    $bmp.Dispose()
    return $h
}
$en = Join-Path $repo 'fastlane\metadata\android\en-US\images'
[void](Save-Resized (Join-Path $en 'icon.png') (Join-Path $out 'img\icon.png') 192 'png')
$shots = @()
foreach ($i in 1..6) {
    $h = Save-Resized (Join-Path $en "phoneScreenshots\$i.png") (Join-Path $out "img\screen-$i.jpg") 960 'jpg'
    $shots += ,@("img/screen-$i.jpg", 960, $h)
}

# Полное описание карточки → HTML: строка перед списком «•» — подзаголовок, «•» — пункты, остальное — абзацы.
function Description-Html([string]$text) {
    $lines = $text.Split("`n")
    $sb = New-Object System.Text.StringBuilder
    $inList = $false
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i].Trim()
        $next = if ($i + 1 -lt $lines.Count) { $lines[$i + 1].Trim() } else { '' }
        if ($line -eq '') { if ($inList) { [void]$sb.Append('</ul>'); $inList = $false }; continue }
        if ($line.StartsWith('•')) {
            if (-not $inList) { [void]$sb.Append('<ul>'); $inList = $true }
            [void]$sb.Append('<li>' + (Enc $line.TrimStart('•', ' ')) + '</li>')
            continue
        }
        if ($inList) { [void]$sb.Append('</ul>'); $inList = $false }
        if ($next.StartsWith('•')) { [void]$sb.Append('<h3>' + (Enc $line) + '</h3>') }
        else { [void]$sb.Append('<p>' + (Enc $line) + '</p>') }
    }
    if ($inList) { [void]$sb.Append('</ul>') }
    return $sb.ToString()
}

$menu = New-Object System.Text.StringBuilder
$sections = New-Object System.Text.StringBuilder
$enLabels = $null
foreach ($l in $langs) {
    $code = $l[0]; $id = $l[1]; $locale = $l[2]
    $dir = if ($rtlCodes -contains $code) { 'rtl' } else { 'ltr' }
    $labels = Get-Content (Join-Path $repo "Site\labels\$code.json") -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($code -eq 'en') { $enLabels = $labels }
    $listing = Join-Path $repo "fastlane\metadata\android\$locale"
    $title = Read-Text (Join-Path $listing 'title.txt')
    $short = Read-Text (Join-Path $listing 'short_description.txt')
    $full = Read-Text (Join-Path $listing 'full_description.txt')

    [void]$menu.Append("<a href=`"#$id`" lang=`"$id`" dir=`"$dir`" hreflang=`"$id`" data-choose=`"$(Enc $labels.choose_language)`">$(Enc $labels.lang_name)</a>`n")
    $shotHtml = ($shots | ForEach-Object { "<img src=`"$($_[0])`" width=`"$($_[1])`" height=`"$($_[2])`" alt=`"`" loading=`"lazy`" decoding=`"async`">" }) -join ''
    [void]$sections.Append(@"
<section class="app-section" id="$id" lang="$id" dir="$dir" tabindex="-1">
<header class="app-head"><img class="app-icon" src="img/icon.png" width="96" height="96" alt=""><div><h1>$(Enc $title)</h1><p class="lead">$(Enc $short)</p><p class="meta">$(Enc $labels.platform)</p></div></header>
<p class="cta"><a class="play" href="$play">$(Enc $labels.play_button)</a></p>
<p class="note">$(Enc $labels.beta_note)</p>
<h2>$(Enc $labels.screenshots)</h2>
<div class="shots" dir="ltr">$shotHtml</div>
<h2>$(Enc $labels.about)</h2>
<div class="about">$(Description-Html $full)</div>
<p class="meta">$(Enc $labels.languages)</p>
<p class="links"><a href="privacy/#$id">$(Enc $labels.privacy)</a> <a href="$contact">$(Enc $labels.contact)</a></p>
</section>

"@)
}

$html = @"
<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>$(Enc $enLabels.page_title)</title>
<meta name="description" content="$(Enc $enLabels.meta_description)">
<link rel="canonical" href="https://equilibra-ai.es/mircurius/">
<link rel="icon" href="img/icon.png">
<meta property="og:type" content="website">
<meta property="og:title" content="Mircurius: Sea Freight">
<meta property="og:description" content="$(Enc $enLabels.meta_description)">
<meta property="og:url" content="https://equilibra-ai.es/mircurius/">
<meta property="og:image" content="https://equilibra-ai.es/mircurius/img/screen-1.jpg">
<script type="application/ld+json">{"@context":"https://schema.org","@type":"VideoGame","name":"Mircurius: Sea Freight","operatingSystem":"Android","applicationCategory":"GameApplication","genre":"Strategy","publisher":{"@type":"Organization","name":"EquilibrioDev"},"url":"https://equilibra-ai.es/mircurius/","image":"https://equilibra-ai.es/mircurius/img/icon.png","inLanguage":[$((($langs | ForEach-Object { '"' + $_[1] + '"' }) -join ','))]}</script>
<style>
:root { --bg:#fff; --fg:#1f2330; --muted:#5b6070; --accent:#6750a4; --line:#e3e5ec; color-scheme: light dark; }
@media (prefers-color-scheme: dark) { :root { --bg:#141218; --fg:#e8e9ef; --muted:#b3afbd; --accent:#cfbdfe; --line:#393641; } }
body { margin:0; background:var(--bg); color:var(--fg); font:16px/1.6 system-ui,sans-serif; }
main { max-width:860px; margin:auto; padding:24px 16px 64px; }
h1 { font-size:1.7rem; line-height:1.25; margin:0 0 4px; } h2 { font-size:1.3rem; margin-top:28px; } h3 { font-size:1.05rem; margin-block-end:.3em; } p { margin-block-start:.3em; }
a { color:var(--accent); } .meta { color:var(--muted); } .lead { font-size:1.1rem; margin:0 0 4px; }
.app-head { display:flex; gap:16px; align-items:flex-start; margin-top:8px; }
.app-icon { width:96px; height:96px; border-radius:22px; flex:none; box-shadow:0 2px 8px #0003; }
.cta { margin:20px 0 6px; }
.play { display:inline-block; min-height:44px; box-sizing:border-box; padding:10px 22px; border-radius:22px; background:var(--accent); color:var(--bg); font-weight:600; text-decoration:none; }
.play:focus-visible { outline:3px solid var(--accent); outline-offset:3px; }
.note { color:var(--muted); font-size:.95rem; margin-top:0; }
.shots { display:flex; gap:12px; overflow-x:auto; padding-bottom:8px; scroll-snap-type:x mandatory; }
.shots img { height:min(240px,40vw); width:auto; border-radius:10px; border:1px solid var(--line); scroll-snap-align:start; }
.about ul { padding-inline-start:1.3em; margin-top:.3em; } .about li { margin:.2em 0; }
.links { display:flex; flex-wrap:wrap; gap:8px 20px; margin-top:24px; }
.policy-picker{position:relative;display:inline-block;margin:0 0 8px;max-width:100%}
.policy-picker summary{display:flex;align-items:center;gap:10px;min-height:44px;padding:0 16px;cursor:pointer;list-style:none;color:var(--fg);background:var(--bg);border:1px solid var(--line);border-radius:10px;font-size:16px;user-select:none}
.policy-picker summary::-webkit-details-marker{display:none}
.policy-picker summary::after{content:'⌄';margin-inline-start:16px}
.policy-picker summary:focus-visible,.policy-language-menu a:focus-visible{outline:3px solid var(--accent);outline-offset:3px}
.policy-picker .policy-language-menu{position:absolute;inset-inline-start:0;top:100%;z-index:10;display:grid;grid-template-columns:1fr;gap:0;margin:6px 0 0;padding:6px;min-width:220px;max-width:calc(100vw - 44px);max-height:60vh;overflow:auto;border:1px solid var(--line);border-radius:10px;background:var(--bg);box-shadow:0 8px 24px #0002}
.policy-language-menu a{display:block;min-height:44px;box-sizing:border-box;padding:9px 12px;margin:0;text-decoration:none;border-radius:6px}
.policy-language-menu a:hover,.policy-language-menu a[aria-current=true]{background:color-mix(in srgb,var(--accent) 12%,var(--bg))}
.app-section{display:none;scroll-margin-top:100vh;overflow-wrap:anywhere}
.app-section:target{display:block}
.app-content:not(:has(>.app-section:target))>#en{display:block}
.app-section[dir=rtl]{text-align:start}
@media (max-width:520px){ .app-head{flex-direction:column} }
@media print{.policy-picker{display:none}}
</style>
</head>
<body><main>
<details class="policy-picker"><summary aria-label="$(Enc $enLabels.choose_language)"><span aria-hidden="true">◎</span> <span data-policy-language>English</span></summary>
<nav class="policy-language-menu" aria-label="Language">
$($menu.ToString())</nav></details>
<div class="app-content">
$($sections.ToString())</div></main>
<script>
(()=>{
 const picker=document.querySelector('.policy-picker');if(!picker)return;
 const links=[...picker.querySelectorAll('a[hreflang]')],label=picker.querySelector('[data-policy-language]'),summary=picker.querySelector('summary');
 if(!location.hash){const want=(navigator.languages||[navigator.language||'']).map(l=>l.toLowerCase());
  const pick=code=>{const c=code.split('-');if(c[0]==='zh')return /hant|tw|hk|mo/.test(code)?'zh-Hant':'zh';if(c[0]==='iw')return 'he';if(c[0]==='in')return 'id';if(c[0]==='tl')return 'fil';return c[0];};
  for(const w of want){const id=pick(w),hit=links.find(a=>a.hreflang===id);if(hit){if(id!=='en')location.replace('#'+id);break;}}}
 function update(){const requested=location.hash.slice(1),current=links.find(a=>a.hreflang===requested)||links[0];label.textContent=current.textContent;summary.setAttribute('aria-label',current.dataset.choose);document.documentElement.lang=current.hreflang;document.documentElement.dir=current.dir;links.forEach(a=>a.setAttribute('aria-current',String(a===current)));picker.open=false;}
 window.addEventListener('hashchange',update);document.addEventListener('click',e=>{if(!picker.contains(e.target))picker.open=false;});document.addEventListener('keydown',e=>{if(e.key==='Escape'&&picker.open){picker.open=false;summary.focus();}});update();
})();
</script>
</body></html>
"@
[IO.File]::WriteAllText((Join-Path $out 'index.html'), $html.Replace("`r", ''), $utf8)
"Wrote $(Join-Path $out 'index.html') ($($langs.Count) languages)"
Get-ChildItem (Join-Path $out 'img') | ForEach-Object { "  img/$($_.Name) $([int]($_.Length / 1024)) KB" }
