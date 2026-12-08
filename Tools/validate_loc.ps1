# Проверка перевода: .\Tools\validate_loc.ps1 -Lang de -PlayLocale de-DE
# Сверяет таблицу <Lang>.txt с эталоном ru.txt (ключи, порядок, подстановки {n}, \n, пустые значения)
# и тексты карточки Google Play в fastlane/metadata/android/<PlayLocale> (лимиты символов).
param([Parameter(Mandatory = $true)][string]$Lang, [Parameter(Mandatory = $true)][string]$PlayLocale)

$repo = Split-Path $PSScriptRoot -Parent
$locDir = Join-Path $repo 'Assets\Mircurius\Resources\Localization'
$utf8 = New-Object System.Text.UTF8Encoding($false)
$errors = New-Object System.Collections.Generic.List[string]

function Read-Table([string]$path) {
    $map = [ordered]@{}
    $raw = [System.IO.File]::ReadAllText($path, $utf8)
    if ($raw.Length -gt 0 -and $raw[0] -eq [char]0xFEFF) { $errors.Add("$path starts with a BOM") }
    if ($raw.Contains("`r")) { $errors.Add("$path contains CR characters (use LF line endings)") }
    foreach ($line in $raw.Split("`n")) {
        if ($line.Length -eq 0 -or $line.StartsWith('#')) { continue }
        $tab = $line.IndexOf("`t")
        if ($tab -le 0) { $errors.Add("Line without TAB: $line"); continue }
        $key = $line.Substring(0, $tab)
        $val = $line.Substring($tab + 1)
        if ($val.Contains("`t")) { $errors.Add("Extra TAB in value of $key") }
        if ($map.Contains($key)) { $errors.Add("Duplicate key $key") }
        $map[$key] = $val
    }
    return $map
}

function Placeholders([string]$s) { ([regex]::Matches($s, '\{\d+\}') | ForEach-Object Value | Sort-Object -Unique) -join ',' }

$ru = Read-Table (Join-Path $locDir 'ru.txt')
$path = Join-Path $locDir "$Lang.txt"
if (-not (Test-Path $path)) { Write-Output "MISSING FILE $path"; exit 1 }
$tr = Read-Table $path

$ruKeys = @($ru.Keys); $trKeys = @($tr.Keys)
foreach ($k in $ruKeys) { if (-not $tr.Contains($k)) { $errors.Add("Missing key $k") } }
foreach ($k in $trKeys) { if (-not $ru.Contains($k) -and $k -ne 'money.wan') { $errors.Add("Unknown key $k") } }
$trKeys = @($trKeys | Where-Object { $_ -ne 'money.wan' })  # money.wan — только в ja/ko/zh (счёт в 万/만)
if ($errors.Count -eq 0 -and (($ruKeys -join '|') -ne ($trKeys -join '|'))) { $errors.Add('Key order differs from ru.txt') }

foreach ($k in $ruKeys) {
    if (-not $tr.Contains($k)) { continue }
    $a = $ru[$k]; $b = $tr[$k]
    if ([string]::IsNullOrWhiteSpace($b) -and -not [string]::IsNullOrWhiteSpace($a)) { $errors.Add("Empty value $k") }
    if ((Placeholders $a) -ne (Placeholders $b)) { $errors.Add("Placeholders differ in $k : ru=[$(Placeholders $a)] $Lang=[$(Placeholders $b)]") }
    if ($a.Contains('\n') -and -not $b.Contains('\n')) { $errors.Add("Lost \n escape in $k") }
    if ($a.StartsWith(' ') -and -not $b.StartsWith(' ') -and $Lang -notin @('ja','zh-Hans','zh-Hant')) { $errors.Add("Lost leading space in $k (it is appended to another string)") }
    if ($a.EndsWith(' ') -and -not $b.EndsWith(' ') -and $Lang -notin @('ja','zh-Hans','zh-Hant')) { $errors.Add("Lost trailing space in $k (another string is appended to it)") }
}
if ($tr.Contains('date.fmt')) {
    $cultures = @{ru='ru-RU';en='en-US';de='de-DE';fr='fr-FR';es='es-ES';pt='pt-BR';it='it-IT';pl='pl-PL';tr='tr-TR';ja='ja-JP';ko='ko-KR';'zh-Hans'='zh-CN';'zh-Hant'='zh-TW';ar='ar-EG';hi='hi-IN'
                  id='id-ID';ms='ms-MY';fil='fil-PH';vi='vi-VN';th='th-TH';nl='nl-NL';sv='sv-SE';da='da-DK';fi='fi-FI';cs='cs-CZ';hu='hu-HU';ro='ro-RO';el='el-GR';he='he-IL';bn='bn-BD'}
    try { $culture = [System.Globalization.CultureInfo]::GetCultureInfo($cultures[$Lang])
          $sample = (Get-Date -Year 2026 -Month 7 -Day 5).ToString($tr['date.fmt'], $culture)
          Write-Output "date.fmt sample: $sample" }
    catch { $errors.Add("date.fmt is not a valid .NET date format: $($tr['date.fmt'])") }
}

$play = Join-Path $repo "fastlane\metadata\android\$PlayLocale"
$limits = @{ 'title.txt' = 30; 'short_description.txt' = 80; 'full_description.txt' = 4000 }
# Заметки к выпуску: обязательны для последней версии (по en-US), лимит 500 — для всех.
$latest = Get-ChildItem (Join-Path $repo 'fastlane\metadata\android\en-US\changelogs') -Filter *.txt | Sort-Object { [int]$_.BaseName } | Select-Object -Last 1
$limits["changelogs\$($latest.Name)"] = 500
if (Test-Path (Join-Path $play 'changelogs')) { Get-ChildItem (Join-Path $play 'changelogs') -Filter *.txt | ForEach-Object { $limits["changelogs\$($_.Name)"] = 500 } }
foreach ($f in $limits.Keys) {
    $p = Join-Path $play $f
    if (-not (Test-Path $p)) { $errors.Add("Missing listing file $f"); continue }
    $t = [System.IO.File]::ReadAllText($p, $utf8).TrimEnd()
    $len = (New-Object System.Globalization.StringInfo($t)).LengthInTextElements
    Write-Output ("{0,-24} {1,5} / {2}" -f $f, $len, $limits[$f])
    if ($len -gt $limits[$f]) { $errors.Add("$f is $len characters, limit $($limits[$f])") }
    if ($len -eq 0) { $errors.Add("$f is empty") }
}
$title = Join-Path $play 'title.txt'
if ((Test-Path $title) -and -not ([System.IO.File]::ReadAllText($title, $utf8).StartsWith('Mircurius'))) { $errors.Add('title.txt must start with "Mircurius"') }

if ($errors.Count -eq 0) { Write-Output "OK: $Lang ($($trKeys.Count) keys) and $PlayLocale listing"; exit 0 }
$errors | ForEach-Object { Write-Output "ERROR: $_" }
exit 1
