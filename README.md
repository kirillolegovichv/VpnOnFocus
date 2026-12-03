# VpnOnFocus

## Установщик для Windows x64

Запустите `publish\VpnOnFocus-Setup-x64.msi` и откройте **VpnOnFocus** из меню «Пуск». Установщик включает .NET 8 Desktop Runtime и размещает приложение в `%LOCALAPPDATA%\Programs\VpnOnFocus` для текущего пользователя. Удаление доступно в параметрах Windows в списке установленных приложений. Настройки VPN сохраняются в `%LOCALAPPDATA%\VpnOnFocus`.

Для тихой установки используйте `msiexec /i VpnOnFocus-Setup-x64.msi /qn /norestart`.

Чтобы собрать MSI заново на Windows с .NET SDK и x64 .NET 8 Desktop Runtime, выполните `powershell -NoProfile -ExecutionPolicy RemoteSigned -File .\installer\Build-Setup.ps1 -Version 1.0.0` из папки проекта. Для выпуска обновления увеличьте номер версии.
