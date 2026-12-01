# Снимает скриншоты для карточки Google Play в открытом редакторе Unity (Play Mode, мобильный интерфейс).
#   .\Tools\capture_store_shots.ps1 -Langs ru,en
param([string[]]$Langs = @('ru'), [int]$Width = 1920, [int]$Height = 1080)
$pp = Split-Path $PSScriptRoot -Parent
$Langs = @($Langs | ForEach-Object { $_ -split ',' } | Where-Object { $_ })   # powershell -File передаёт список одной строкой
$map = @{ru='ru-RU';en='en-US';de='de-DE';fr='fr-FR';es='es-ES';pt='pt-BR';it='it-IT';pl='pl-PL';tr='tr-TR';ja='ja-JP';ko='ko-KR';'zh-Hans'='zh-CN';'zh-Hant'='zh-TW';ar='ar';hi='hi-IN'}
function Invoke-U { param([Parameter(ValueFromRemainingArguments = $true)][string[]]$a) unity command @a --caller plugin --skill unity-cli --project-path $pp --result-only --no-banner 2>$null }
function Set-Arg([string]$file, [string]$v) { [IO.File]::WriteAllText((Join-Path $pp "AgentScripts\$file"), $v) }
function Press([string]$c) { Set-Arg 'press_target.txt' $c; Invoke-U script eval --file AgentScripts/press.cs | Out-Null }
function Shot([string]$name) { Invoke-U capture game_view --width $Width --height $Height --output-path "AgentScripts/$name" | Out-Null; return (Join-Path $pp "AgentScripts\$name") }

Set-Arg 'touch_target.txt' '1'; Invoke-U script eval --file AgentScripts/touch_ui.cs | Out-Null
foreach ($l in $Langs) {
    $dir = Join-Path $pp "fastlane\metadata\android\$($map[$l])\images\phoneScreenshots"
    New-Item -ItemType Directory -Force $dir | Out-Null
    Invoke-U editor.playmode start --run-in-background true | Out-Null; Start-Sleep 7
    Set-Arg 'lang_target.txt' $l; Invoke-U script eval --file AgentScripts/set_lang.cs --auto-import true | Out-Null; Start-Sleep 2
    Press 'btn-primary'; Start-Sleep 3
    Press 'take-btn'; Start-Sleep 1
    Copy-Item (Shot "s1_$l.png") (Join-Path $dir '1.png') -Force
    Press 'btn-primary'; Start-Sleep 2          # бросить кубик → подсветка вариантов хода
    Invoke-U script eval --file AgentScripts/select_first.cs | Out-Null; Start-Sleep 1
    Copy-Item (Shot "s2_$l.png") (Join-Path $dir '2.png') -Force
    Invoke-U editor.playmode stop | Out-Null; Start-Sleep 3
    "$l done"
}
Set-Arg 'touch_target.txt' '0'; Invoke-U script eval --file AgentScripts/touch_ui.cs | Out-Null
