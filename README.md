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
