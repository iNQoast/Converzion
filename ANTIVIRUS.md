# Антивирусы, SmartScreen и цифровая подпись

## Коротко о проблеме

Версия 1.0.x поставлялась одним самораспаковывающимся файлом
`Converzion.exe`: внутри были упакованы .NET Runtime, WPF и нативная
библиотека ImageMagick. При запуске такой файл распаковывает части во
временную папку. Самораспаковывающиеся и сжатые упаковки, особенно без
цифровой подписи, часто попадают под эвристику антивирусов и SmartScreen —
это не обязательно означает, что в файле есть вредоносный код.

Начиная с версии **1.1.0** формат поставки изменён (в 1.2.0 он сохранён):

- вместо одного файла поставляется обычная портативная папка `Converzion\`;
- `Converzion.exe` — штатный apphost .NET, рядом лежат отдельные DLL
  (включая `Converzion.Core.dll`, `Converzion.dll` и
  `Magick.Native-Q8-x64.dll`), отдельный .NET Runtime и конфигурация;
- ничего не распаковывает себя во временную папку;
- в метаданные EXE и DLL добавлены производитель **vibecoded by iNQoast**,
  описание, версия и copyright;
- в сборочный скрипт добавлена необязательная подпись Authenticode.

Это уменьшает число поводов для эвристических срабатываний, но **не является
гарантией**: антивирус может ругаться на неподписанное приложение, на
малоизвестный бинарник или на нативную библиотеку Magick.NET. Полностью
снять проблему можно только доверенной цифровой подписью и накоплением
репутации у вендоров.

**Текущий статус:** сборка по умолчанию не подписана — у автора проекта нет
доверенного сертификата подписи кода. Проверить это можно командой:

```powershell
Get-AuthenticodeSignature .\Converzion.exe |
    Format-List Status, StatusMessage, SignerCertificate
```

Для неподписанной сборки `Status` будет `NotSigned`.

## Если антивирус сработал

1. **Не отключайте защиту и не добавляйте папку в исключения вслепую.**
   Сначала проверьте, что файл получен из доверенного источника.
2. Сверьте SHA-256 с файлом `SHA256SUMS.txt` из релиза:

   ```powershell
   Get-FileHash .\Converzion.exe -Algorithm SHA256
   Get-FileHash .\Converzion-1.2.0-win-x64.zip -Algorithm SHA256
   ```

   Строки в `SHA256SUMS.txt` можно проверить командой
   `Get-FileHash` по очереди; хэш архива меняется при каждой пересборке,
   поэтому сверяйте его с файлом из того же релиза. `SHA256SUMS.txt` лежит
   в папке `dist` рядом с архивом и портативной папкой `Converzion-1.2.0`
   (при скачивании релиза — рядом с архивом); внутри самого архива его нет,
   поскольку файл содержит в том числе хэш этого архива.
3. Проверьте подпись командой `Get-AuthenticodeSignature` выше. Если сборка
   подписана доверенным сертификатом, `Status` будет `Valid`.
4. Отправьте файл в лабораторию вендора как **ложное срабатывание (false
   positive)**. Для Microsoft это делается через
   [руководство по отправке файлов](https://learn.microsoft.com/en-us/defender-xdr/submission-guide)
   и [портал отправки](https://www.microsoft.com/en-us/wdsi/filesubmission).
   У большинства других вендоров есть аналогичная форма «Report a false
   positive» на сайте.

Шаблон обращения (русский):

```text
Тема: False positive — Converzion 1.2.0 (vibecoded by iNQoast)

Файл: Converzion.exe (или архив Converzion-1.2.0-win-x64.zip)
Продукт: Converzion 1.2.0 — портативный конвертер изображений WEBP и HEIC в JPEG.
Производитель: vibecoded by iNQoast.
SHA-256: <вставьте значение из SHA256SUMS.txt>
Сборка: .NET 9 WPF, self-contained portable folder, без single-file упаковки.

Прошу проверить файл: это ложное срабатывание. Приложение только читает
выбранные пользователем изображения и сохраняет JPEG в выбранную папку.
Исходный код и описание: <ссылка на репозиторий или архив с исходниками>.
```

English version:

```text
Subject: False positive — Converzion 1.2.0 (vibecoded by iNQoast)

File: Converzion.exe (or Converzion-1.2.0-win-x64.zip)
Product: Converzion 1.2.0 — portable batch converter of WEBP and HEIC images to JPEG.
Manufacturer: vibecoded by iNQoast.
SHA-256: <value from SHA256SUMS.txt>
Build: .NET 9 WPF, self-contained portable folder (not single-file packed).

This is a false-positive report. The application only reads user-selected
image files and writes JPEG output to a user-selected folder. Source code
and build instructions: <link to repository or source archive>.
```

Если Microsoft запрашивает образец, приложите `Converzion.exe` и, если
размер позволяет, архив целиком. Не отправляйте файл в публичные
песочницы как «безопасный» — это не заменяет обращение вендору.

## Как добиться устойчивого результата

Самое действенное решение — **подписать сборку сертификатом подписи кода
(Code Signing)** с доверенной цепочкой и меткой времени. Самостоятельно
выпущенный самоподписанный сертификат для чужих компьютеров не подходит:
он не входит в доверенные корневые центры и не снимает предупреждения.

Варианты получения сертификата и требования к репутации описаны в
[документации Microsoft о вариантах подписи кода](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options).
Учтите, что даже с сертификатом SmartScreen может предупреждать, пока
репутация новой сборки не накопится; сертификат не «взламывает» репутацию
мгновенно. [FAQ для разработчиков Microsoft Defender](https://learn.microsoft.com/en-us/defender-xdr/developer-faq)
также подчёркивает важность последовательной подписи файлов.

### Как подписать этой сборкой

Скрипт `scripts\build-release.ps1` умеет подписать три собственных файла:
`Converzion.exe`, `Converzion.dll` и `Converzion.Core.dll`. Сертификат
должен находиться в хранилище `Cert:\CurrentUser\My` и иметь закрытый ключ.

```powershell
# Минимум: отпечаток сертификата (40 hex-символов без пробелов)
$env:CONVERZION_SIGN_THUMBPRINT = "ВАШ_ОТПЕЧАТОК_СЕРТИФИКАТА"
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-release.ps1

# После сборки
Get-AuthenticodeSignature .\dist\Converzion-1.2.0\Converzion.exe |
    Format-List Status, SignerCertificate, TimeStamperCertificate
```

Можно передать параметры напрямую:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-release.ps1 `
    -SignThumbprint "ВАШ_ОТПЕЧАТОК" `
    -TimestampUrl "http://timestamp.digicert.com"
```

Приватный ключ и пароль не хранятся в репозитории и не попадают в архив:
скрипт использует только сертификат из хранилища Windows. После подписи
хэши меняются, поэтому `SHA256SUMS.txt` создаётся скриптом заново уже
после подписи. Скрипт не подписывает сторонние DLL .NET и Magick.NET —
они остаются штатными компонентами своих пакетов.

Если сертификат появится позже, достаточно пересобрать и заново отправить
уже подписанный файл в лаборатории вендоров как false positive.

## Что именно изменилось в упаковке 1.1.0 и новее

| Было в 1.0.x | Стало в 1.1.0 и новее |
|---|---|
| `PublishSingleFile=true` | обычная папка с зависимостями |
| `EnableCompressionInSingleFile=true` | без сжатого single-file |
| `IncludeNativeLibrariesForSelfExtract=true` | нативные DLL лежат рядом и не распаковываются при запуске |
| `CompanyName = Converzion` | `CompanyName = vibecoded by iNQoast`, заполнены Author/Copyright/FileDescription |
| подпись отсутствовала | поддерживается Authenticode-подпись через параметр сборки, по умолчанию всё ещё отсутствует |

Файлы `Converzion.dll` и `Converzion.Core.dll` — управляемые сборки
приложения. `Magick.Native-Q8-x64.dll` — нативная часть открытой библиотеки
[Magick.NET](https://github.com/dlemstra/Magick.NET); её лицензии и уведомления
находятся в `THIRD-PARTY-NOTICES.txt`.

## Важное замечание

Ни эта инструкция, ни изменение упаковки не могут гарантировать отсутствие
ложных срабатываний у всех антивирусов. Если конкретный антивирус всё ещё
ругается, пришлите его название, версию и точное имя угрозы — тогда можно
проверить конкретный детект и при необходимости отправить образец вендору.
Не стоит публиковать призывы отключать антивирус: безопаснее проверить
хэши и подпись, а затем добиваться переклассификации файла вендором.
