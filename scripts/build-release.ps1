param(
    [string]$Version = "1.2.0",
    [string]$SignThumbprint = $env:CONVERZION_SIGN_THUMBPRINT,
    [string]$TimestampUrl = "http://timestamp.digicert.com"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $root "artifacts"
$dist = Join-Path $root "dist"
$distApp = Join-Path $dist "Converzion-$Version"
$publishDir = Join-Path $artifacts "release-publish"
$packageDir = Join-Path $artifacts "package\Converzion-$Version"
$screenshots = Join-Path $artifacts "screenshots"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"

function Invoke-Checked {
    param([scriptblock]$Command, [string]$What)
    & $Command
    if ($LASTEXITCODE -ne 0) {
        throw "$What завершилась с кодом $LASTEXITCODE."
    }
}

function Copy-Docs {
    param([string]$Destination)
    foreach ($file in @("README.md", "ANTIVIRUS.md", "THIRD-PARTY-NOTICES.txt", "screenshot.png", "screenshot-dark.png")) {
        $source = Join-Path $root $file
        if (Test-Path -LiteralPath $source) {
            Copy-Item -LiteralPath $source -Destination $Destination -Force
        }
    }
    # Копируем только исходные примеры: пользовательские результаты в
    # samples\webp\JPEG не должны попадать в релизный архив.
    $webpDestination = Join-Path $Destination "samples\webp"
    $heicDestination = Join-Path $Destination "samples\heic"
    foreach ($directory in @($webpDestination, $heicDestination)) {
        New-Item -ItemType Directory -Force -Path $directory | Out-Null
    }
    Copy-Item -Path (Join-Path $root "samples\webp\*.webp") -Destination $webpDestination -Force
    Copy-Item -Path (Join-Path $root "samples\heic\*.heic") -Destination $heicDestination -Force
}

Push-Location $root
try {
    Write-Host "== Восстановление пакетов =="
    Invoke-Checked { dotnet restore "src\Converzion.Core\Converzion.Core.csproj" } "Восстановление пакетов (Core)"
    Invoke-Checked { dotnet restore "tests\Converzion.Core.Tests\Converzion.Core.Tests.csproj" } "Восстановление пакетов (тесты)"
    Invoke-Checked { dotnet restore "src\Converzion.App\Converzion.App.csproj" } "Восстановление пакетов (App)"

    Write-Host "== Тесты ядра =="
    Invoke-Checked {
        dotnet run --project "tests\Converzion.Core.Tests\Converzion.Core.Tests.csproj" -c Release --no-restore
    } "Тесты ядра"

    Write-Host "== Headless-проверка интерфейса (Debug) =="
    Invoke-Checked {
        dotnet build "src\Converzion.App\Converzion.App.csproj" -c Debug --no-restore --verbosity quiet
    } "Сборка Debug"
    $debugExe = Join-Path $root "src\Converzion.App\bin\Debug\net9.0-windows\Converzion.exe"
    & $debugExe "--ui-smoke-test" $screenshots (Join-Path $root "samples") 2>&1 | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "Проверка интерфейса завершилась с кодом $LASTEXITCODE."
    }
    $smokeShot = Join-Path $screenshots "04-separate-done.png"
    if (Test-Path -LiteralPath $smokeShot) {
        Copy-Item -LiteralPath $smokeShot -Destination (Join-Path $root "screenshot.png") -Force
    }
    $smokeDarkShot = Join-Path $screenshots "06-separate-done-dark.png"
    if (Test-Path -LiteralPath $smokeDarkShot) {
        Copy-Item -LiteralPath $smokeDarkShot -Destination (Join-Path $root "screenshot-dark.png") -Force
    }

    Write-Host "== Публикация портативной папки Release win-x64 =="
    if (Test-Path -LiteralPath $publishDir) {
        Remove-Item -LiteralPath $publishDir -Recurse -Force
    }
    New-Item -ItemType Directory -Force -Path $publishDir | Out-Null
    # Обычная портативная папка: без single-file, без сжатого self-extract и без
    # распаковки нативных библиотек во временную папку. Это заметно снижает
    # количество эвристических срабатываний антивирусов.
    dotnet publish "src\Converzion.App\Converzion.App.csproj" `
        -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=false `
        -p:DebugType=None -p:DebugSymbols=false `
        -p:Version=$Version -o $publishDir
    if ($LASTEXITCODE -ne 0) {
        throw "Публикация завершилась с кодом $LASTEXITCODE."
    }

    if (-not [string]::IsNullOrWhiteSpace($SignThumbprint)) {
        Write-Host "== Цифровая подпись (Authenticode) =="
        $certificate = Get-ChildItem Cert:\CurrentUser\My |
            Where-Object { $_.Thumbprint -eq $SignThumbprint } |
            Select-Object -First 1
        if ($null -eq $certificate) {
            throw "Сертификат $SignThumbprint не найден в Cert:\CurrentUser\My."
        }

        foreach ($fileName in @("Converzion.exe", "Converzion.dll", "Converzion.Core.dll")) {
            $fileToSign = Join-Path $publishDir $fileName
            if ([string]::IsNullOrWhiteSpace($TimestampUrl)) {
                $signature = Set-AuthenticodeSignature -FilePath $fileToSign -Certificate $certificate -HashAlgorithm SHA256
            }
            else {
                $signature = Set-AuthenticodeSignature -FilePath $fileToSign -Certificate $certificate -TimestampServer $TimestampUrl -HashAlgorithm SHA256
            }
            if ($signature.Status -ne "Valid") {
                throw "Не удалось подписать ${fileName}: $($signature.Status) — $($signature.StatusMessage)"
            }
            Write-Host ("Подписано: {0}" -f $fileName)
        }
    }
    else {
        Write-Host "Цифровая подпись не добавлена: сертификат не задан (см. ANTIVIRUS.md)."
    }

    Write-Host "== Упаковка =="
    New-Item -ItemType Directory -Force -Path $dist | Out-Null
    # Удаляем только папку собираемой версии. Другие версии в dist не трогаем:
    # запущенный старый exe может держать свои файлы открытыми.
    if (Test-Path -LiteralPath $distApp) {
        Remove-Item -LiteralPath $distApp -Recurse -Force
    }
    New-Item -ItemType Directory -Force -Path $distApp | Out-Null
    if (Test-Path -LiteralPath $packageDir) {
        Remove-Item -LiteralPath $packageDir -Recurse -Force
    }
    New-Item -ItemType Directory -Force -Path $packageDir | Out-Null

    Copy-Item -Path (Join-Path $publishDir "*") -Destination $distApp -Recurse
    Copy-Docs -Destination $distApp
    Copy-Item -Path (Join-Path $distApp "*") -Destination $packageDir -Recurse

    $zipName = "Converzion-$Version-win-x64.zip"
    $zipPath = Join-Path $dist $zipName
    Compress-Archive -Path (Join-Path $packageDir "*") -DestinationPath $zipPath -CompressionLevel Optimal -Force

    $hashEntries = @()
    foreach ($fileName in @("Converzion.exe", "Converzion.dll", "Converzion.Core.dll")) {
        $file = Join-Path $distApp $fileName
        $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
        $hashEntries += "$hash  Converzion-$Version\$fileName"
    }
    $zipHash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash
    $hashEntries += "$zipHash  $zipName"
    Set-Content -LiteralPath (Join-Path $dist "SHA256SUMS.txt") -Value $hashEntries -Encoding ASCII

    $exe = Get-Item (Join-Path $distApp "Converzion.exe")
    $zip = Get-Item $zipPath
    Write-Host ""
    Write-Host ("Портативная папка: {0}" -f $distApp)
    Write-Host ("Архив:             {0} ({1:N1} МБ)" -f $zip.FullName, ($zip.Length / 1MB))
    Write-Host ("Контрольные суммы: {0}" -f (Join-Path $dist "SHA256SUMS.txt"))
}
finally {
    Pop-Location
}
