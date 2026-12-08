# Скриншоты для Google Play: 6 разных кадров на язык (настройка, биржа с маршрутом, выбор хода, событие, новости, итоги)
# в мобильном интерфейсе 2160x1080 (как на телефоне 2:1). Google Play принимает только 16:9, поэтому
# готовые кадры потом дополняются полями сверху и снизу до 2160x1215 (цвет края, без обрезки).
# Запуск при открытом редакторе: .\Tools\capture_store_shots.ps1 -Langs ru,en
param([string[]]$Langs = @('ru','en','de','fr','es','pt','it','pl','tr','ja','ko','zh-Hans','zh-Hant','ar','hi'), [int]$Width = 2160, [int]$Height = 1080)
$repo = Split-Path $PSScriptRoot -Parent; Set-Location $repo
if ($Langs.Count -eq 1 -and $Langs[0].Contains(',')) { $Langs = $Langs[0].Split(',') }
$play = @{ru='ru-RU';en='en-US';de='de-DE';fr='fr-FR';es='es-ES';pt='pt-BR';it='it-IT';pl='pl-PL';tr='tr-TR';ja='ja-JP';ko='ko-KR';'zh-Hans'='zh-CN';'zh-Hant'='zh-TW';ar='ar';hi='hi-IN'
          id='id';ms='ms';fil='fil';vi='vi';th='th';nl='nl-NL';sv='sv-SE';da='da-DK';fi='fi-FI';cs='cs-CZ';hu='hu-HU';ro='ro';el='el-GR';he='iw-IL';bn='bn-BD'}
function Invoke-U { & unity command @args 2>$null }
function Step([string]$lang, [string]$s) { [IO.File]::WriteAllText("$repo\AgentScripts\shot_arg.txt", "$lang|$s"); Invoke-U script eval --file AgentScripts/shot_step.cs }
function Shot([string]$path) { Invoke-U capture game_view --width $Width --height $Height --output-path $path | Out-Null }
foreach ($lang in $Langs) {
    $dir = "fastlane/metadata/android/$($play[$lang])/images/phoneScreenshots"
    New-Item -ItemType Directory -Force $dir | Out-Null
    Get-ChildItem $dir -Filter *.png | Remove-Item
    Step $lang 'setup' | Out-Null; Start-Sleep 2; Shot "$dir/6.png"
    Step $lang 'port' | Out-Null; Start-Sleep 3
    Step $lang 'preview' | Out-Null; Start-Sleep 2; Shot "$dir/1.png"
    Step $lang 'roll' | Out-Null; Start-Sleep 3
    Step $lang 'choose' | Out-Null; Start-Sleep 2; Shot "$dir/2.png"
    Step $lang 'event' | Out-Null; Start-Sleep 1; Shot "$dir/3.png"
    Step $lang 'news' | Out-Null; Start-Sleep 1; Shot "$dir/4.png"
    Step $lang 'over' | Out-Null; Start-Sleep 2; Shot "$dir/5.png"
    "$lang -> $((Get-ChildItem $dir -Filter *.png).Count) shots"
}
