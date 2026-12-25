# van68fix

Windows Forms tool for troubleshooting Riot / Valorant VAN 68 connection issues with SHA-256 verified backups and restore.

Discord: https://discord.gg/6dAdB9UCun

## Features

- Flush DNS & ARP cache
- Clean Riot-related entries from `hosts`
- Add targeted Windows Firewall allow rules for detected Riot/Valorant binaries
- Optional full `hosts` delete, full firewall wipe, and Winsock reset
- `vgc` service status check
- Automatic SHA-256 verified backup & restore under `%LOCALAPPDATA%\NeptuneVAN68FIX\Backups`

## Build

Requires Windows with .NET Framework 4.5+:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

Outputs `NeptuneVAN68FIX.exe` (requires administrator privileges via `app.manifest`).

## Disclaimer / Sorumluluk Reddi

- This tool is provided "as is", without any warranty of any kind.
- Clearing firewall rules, modifying `hosts`, or resetting Winsock may affect other applications' network connectivity and system security settings. Use at your own risk.
- The author accepts no responsibility or liability for any damage, data loss, network disruption, account action, or other issues resulting from the use of this software.
- This project is not affiliated with, endorsed by, or an official tool of Riot Games.

Bu araç "olduğu gibi", herhangi bir garanti verilmeksizin sunulmaktadır. Güvenlik duvarı kurallarını silmek, `hosts` dosyasını düzenlemek veya Winsock sıfırlamak diğer uygulamaların ağ bağlantısını ve güvenlik ayarlarını etkileyebilir. Kullanım riski tamamen kullanıcıya aittir; oluşabilecek herhangi bir zarar, veri kaybı veya bağlantı sorunundan geliştirici sorumlu değildir. Riot Games ile herhangi bir bağlantısı yoktur.
