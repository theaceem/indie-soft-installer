<div align="center">

# Indie Soft Installer

**Установка и активация Indie Soft на Android TV с компьютера**

[![Сборка Windows](https://github.com/theaceem/indie-soft-installer/actions/workflows/windows.yml/badge.svg)](https://github.com/theaceem/indie-soft-installer/actions/workflows/windows.yml)
[![Лицензия MIT](https://img.shields.io/badge/license-MIT-ffbd83)](LICENSE)

[Скачать для Windows](https://github.com/theaceem/indie-soft-installer/releases) · [История версий](CHANGELOG.md) · [Сообщить о проблеме](https://github.com/theaceem/indie-soft-installer/issues)

</div>

## Быстрый старт

1. В разделе **Releases → Assets** скачайте **IndieSoftSetup.exe** и **SHA256SUMS.txt**. Файл пока без подписи издателя. Сравните результат команды ниже с опубликованной суммой.
2. Установите [Android Platform Tools](https://developer.android.com/tools/releases/platform-tools) для Windows. Подключите свою приставку к ADB, подтвердите подключение на телевизоре.
3. Откройте установщик, укажите официальный adb.exe и выберите нужную приставку.
4. Выберите полученный от мастера APK. Вставьте контрольную сумму **APK**, нажмите «Установить».
5. Передайте мастеру код привязки и номер заказа. Вставьте ответ и нажмите «Активировать Indie Soft».

~~~powershell
Get-FileHash .\IndieSoftSetup.exe -Algorithm SHA256
~~~

> Предварительная версия для Windows 10/11 с .NET Framework 4.8. Проверены сборка и логика разбора данных. Испытания на физической приставке ещё предстоят. Оболочка, плеер, подписки и ключи в поставку не входят.

## Сборка из исходников

На Windows x64 с .NET Framework выполните в PowerShell команду ` .\build.ps1 `. Результат и контрольная сумма появятся в dist. Сценарий запускает тест без подключения к приставке. GitHub Actions повторяет сборку при изменениях main и pull request, а при публикации тега v* создаёт предварительный релиз.

## Вариант для PowerShell
### Подготовка

Установите [Android SDK Platform Tools](https://developer.android.com/tools/releases/platform-tools). В PowerShell укажите путь к adb.exe через параметр -Adb либо добавьте его в PATH. Подключите свою приставку через [ADB](https://developer.android.com/tools/adb), подтвердите доступ на экране и выберите её идентификатор из adb devices. Не открывайте порт ADB в интернет.

### Установка

Получите APK и его контрольную сумму от мастера по доверенному каналу. Сверьте нужную модель до установки. Скрипт проверяет версию ОС, интерфейс TV и SHA-256, но сам не устанавливает подлинность полученной контрольной суммы.

~~~powershell
$device = Read-Host "Device from adb devices"
$hash = Read-Host "Expected SHA-256"
.\Install.ps1 -Serial $device -Apk .\IndieSoft.apk -Sha256 $hash
~~~

Скрипт выводит код привязки. Передайте его мастеру вместе с номером заказа. Не публикуйте коды в Issues. Если приложение уже стоит, получите код командой без переустановки.

~~~powershell
.\Install.ps1 -Serial $device -Request
~~~

После получения ответа мастера активируйте приложение.

~~~powershell
$code = Read-Host "Activation response"
.\Install.ps1 -Serial $device -License $code
~~~

Откройте Indie Soft из приложений. Проверьте управление пультом и отключите отладку по окончании работы. Скрипт не отключает штатную оболочку, не меняет домашний экран, не удаляет приложения и не скачивает APK. Очистка данных или удаление Indie Soft может потребовать перевыпуска лицензии. Обновляйте поверх установленной версии с тем же ключом подписи.

## Лицензия

MIT распространяется на этот установщик. Лицензия коммерческой оболочки выдаётся отдельно.

