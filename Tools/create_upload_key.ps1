# Создать ключ загрузки Google Play и сразу подписать им AAB.
# Пароль вводит человек в этом окне один раз (с подтверждением); он живёт только
# в переменной окружения этого процесса и нигде не сохраняется.
param(
    [string]$Keystore = 'W:\Games\Merkurio\keys\mircurius-upload.jks',
    [string]$Aab = 'W:\Github\Mircurius\Builds\Android\Mircurius-1.0.0-1.aab'
)
$ErrorActionPreference = 'Stop'
$host.UI.RawUI.WindowTitle = 'Mircurius: upload key'
$bin = 'C:\Program Files\Unity\Hub\Editor\6000.6.12f1\Editor\Data\PlaybackEngines\AndroidPlayer\OpenJDK\bin'

function Get-Plain([Security.SecureString]$s) {
    $p = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($s)
    try { [Runtime.InteropServices.Marshal]::PtrToStringBSTR($p) } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($p) }
}

if (Test-Path $Keystore) { Write-Host "Ключ уже есть: $Keystore — создаю только подпись." -ForegroundColor Yellow }
Write-Host 'Придумайте пароль ключа (не короче 6 символов). При вводе символы не видны — это нормально.' -ForegroundColor Yellow
while ($true) {
    $a = Get-Plain (Read-Host 'Пароль' -AsSecureString)
    if ($a.Length -lt 6) { Write-Host 'Слишком короткий, нужно минимум 6 символов.' -ForegroundColor Red; continue }
    if (Test-Path $Keystore) { break }
    $b = Get-Plain (Read-Host 'Повторите пароль' -AsSecureString)
    if ($a -ceq $b) { break }
    Write-Host 'Пароли не совпали, попробуйте ещё раз.' -ForegroundColor Red
}
$env:MIRC_UPLOAD_PASS = $a
$a = $null; $b = $null
try {
    if (-not (Test-Path $Keystore)) {
        New-Item -ItemType Directory -Force (Split-Path $Keystore) | Out-Null
        & "$bin\keytool.exe" -genkeypair -keystore $Keystore -storetype PKCS12 -alias upload -keyalg RSA -keysize 4096 `
            -validity 10000 -dname 'CN=Mircurius, O=Mircurius' -storepass:env MIRC_UPLOAD_PASS
        if ($LASTEXITCODE -ne 0) { throw 'keytool failed' }
        Write-Host "Ключ создан: $Keystore" -ForegroundColor Green
    }
    & (Join-Path $PSScriptRoot 'sign_aab.ps1') -Aab $Aab -Keystore $Keystore -PassEnv MIRC_UPLOAD_PASS
    Write-Host ''
    Write-Host 'Готово. Сохраните пароль и файл ключа в надёжном месте. Окно можно закрыть.' -ForegroundColor Green
}
catch { Write-Host "Ошибка: $_" -ForegroundColor Red }
finally { Remove-Item Env:\MIRC_UPLOAD_PASS -ErrorAction SilentlyContinue }
