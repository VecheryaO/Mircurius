# Переподписать собранный Unity AAB ключом загрузки (upload key) для Google Play.
# Unity без своего keystore подписывает сборку отладочным ключом: снимаем эту подпись
# и подписываем заново через jarsigner. Пароль jarsigner спрашивает сам — в скрипте его нет.
param(
    [string]$Aab = 'W:\Github\Mircurius\Builds\Android\Mircurius-1.0.0-1.aab',
    [string]$Keystore = 'W:\Games\Merkurio\keys\mircurius-upload.jks',
    [string]$Alias = 'upload',
    [string]$Out = '',
    [switch]$StripOnly,
    [string]$PassEnv = ''   # имя переменной окружения с паролем (пусто — jarsigner спросит сам)
)
$ErrorActionPreference = 'Stop'
$bin = 'C:\Program Files\Unity\Hub\Editor\6000.6.12f1\Editor\Data\PlaybackEngines\AndroidPlayer\OpenJDK\bin'
if (-not $Out) { $Out = $Aab -replace '\.aab$', '-upload.aab' }
if (-not (Test-Path $Aab)) { throw "AAB not found: $Aab" }
if (-not $StripOnly -and -not (Test-Path $Keystore)) { throw "Keystore not found: $Keystore" }

Copy-Item $Aab $Out -Force
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::Open($Out, 'Update')
try {
    $sig = @($zip.Entries | Where-Object { $_.FullName -match '^META-INF/(MANIFEST\.MF|[^/]+\.(SF|RSA|DSA|EC))$' })
    foreach ($e in $sig) { $e.Delete() }
}
finally { $zip.Dispose() }
Write-Host "Debug signature removed ($($sig.Count) files): $Out"
if ($StripOnly) { return }

$passArgs = @()
if ($PassEnv) { $passArgs = @('-storepass:env', $PassEnv) } else { Write-Host 'jarsigner will now ask for the keystore password.' }
& "$bin\jarsigner.exe" -keystore $Keystore @passArgs -sigalg SHA256withRSA -digestalg SHA-256 $Out $Alias
if ($LASTEXITCODE -ne 0) { throw 'jarsigner failed' }
& "$bin\jarsigner.exe" -verify $Out
& "$bin\keytool.exe" -printcert -jarfile $Out | Select-Object -First 8
Write-Host "Signed AAB ready: $Out"
