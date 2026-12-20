# van68fix

Simple Windows Forms tool to back up, clear and restore Windows Firewall rules and the `hosts` file for troubleshooting VAN 68 connection issues.

Discord: https://discord.gg/U5MewbqvsR

## Build

Requires Windows with .NET Framework 4.5+:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

Outputs `NeptuneVAN68FIX.exe` (requires administrator privileges via `app.manifest`).

## Notes

- Always creates a SHA-256 verified backup under `%LOCALAPPDATA%\NeptuneVAN68FIX\Backups` before modifying anything.
- Run with `--self-test <report-path>` to verify backup/restore logic in a temp folder without touching system settings.

## Disclaimer / Sorumluluk Reddi

- This tool is provided "as is", without any warranty of any kind.
- Clearing all Windows Firewall rules and deleting the `hosts` file may affect other applications' network connectivity and system security settings. Use at your own risk.
- The author accepts no responsibility or liability for any damage, data loss, network disruption, account action, or other issues resulting from the use of this software.
- This project is not affiliated with, endorsed by, or an official tool of Riot Games.

Bu araç "olduğu gibi", herhangi bir garanti verilmeksizin sunulmaktadır. Tüm Windows Güvenlik Duvarı kurallarının ve `hosts` dosyasının silinmesi diğer uygulamaların ağ bağlantısını ve güvenlik ayarlarını etkileyebilir. Kullanım riski tamamen kullanıcıya aittir; oluşabilecek herhangi bir zarar, veri kaybı veya bağlantı sorunundan geliştirici sorumlu değildir. Riot Games ile herhangi bir bağlantısı yoktur.
