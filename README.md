# HDDHealth

**A quiet Windows disk-health monitor that lives in the system tray.**

HDDHealth watches every attached drive — NVMe, SATA and USB — and tells you when a disk starts to fail. It reads SMART attributes every 15 minutes, follows disk and file-system errors in the Windows event log every minute, and raises a Windows toast plus a colored tray icon when something looks wrong. It only ever sends *read* commands to your disks; it never writes to them.

![Disk health status window](docs/img/status-window.png)

## Features

- **Every drive at a glance** — NVMe, SATA, HDD and USB drives are listed with letter, model, serial, bus, size, rotation state, power-on hours, temperature and the key SMART attributes.
- **The attributes that matter** — reallocated (5), reported uncorrectable (187), current pending (197), offline uncorrectable (198), command timeout (188) and UDMA CRC (199) errors, plus temperature.
- **NVMe health** — critical-warning flags, media errors, percentage used, available spare and temperature.
- **Rising-value warnings** — the first reading sets the baseline; when a bad-attribute count goes *up*, you get a warning. A critical attribute found on the first scan is reported once as “first reading”.
- **Event-log watch** — disk (7/11/51/153/157/158), NTFS (55/98/137/140/141), USB storage, storahci/stornvme/UASPStor warnings, unexpected shutdowns (Kernel-Power 41) and blue screens (WER 1001) from the last 45 days, each mapped to the disk that was connected at the time.
- **Colored tray icon** — green (good), yellow (caution), red (critical), gray (no data yet).
- **Smart notifications** — a toast when a problem appears; clicking it or choosing “Acknowledge warnings” silences a group until the next change.
- **History and reports** — every measurement is appended to `gecmis.tsv` (one row per drive), with a plain-text report (`--rapor`) and a PNG capture mode (`--goruntu`).
- **Sleep-safe** — spinning disks are queried with `-n standby`, so a sleeping HDD is never woken; it simply shows as “asleep” until it spins up.
- **Read-only and offline** — no disk is ever written to; the program makes no network connections.

![Status window with tabs](docs/img/status-window-tabs.png)

## How it works

| Part | How | Privilege | Role |
|---|---|---|---|
| Tray | `DiskSaglik.exe`, started at sign-in via HKCU `Run` | normal user | shows status, watches the event log, raises notifications |
| Measurement | `DiskSaglik.exe --olc`, a Task Scheduler task | elevated (SYSTEM) | reads SMART via smartctl, updates `durum.json`, exits |

SMART for USB/SATA drives needs administrator rights, so the reading runs as a scheduled task (every 15 minutes, 2 minutes after sign-in). The tray’s “Check now” triggers the same task. If the task is missing, the tray still measures NVMe disks and reports USB drives as “no permission”.

## Install

1. Download `DiskSaglik_Kurulum_1.0.1.exe` from the [releases](../../releases) page.
2. Run it — it asks for administrator (UAC) permission.
3. The installer copies the program to `C:\Program Files\DiskSaglik`, registers the measurement task, adds the tray entry and starts the monitor.

The program is not code-signed, so Windows SmartScreen may warn on first run: **More info → Run anyway**.

Requirements: Windows 10 1809 or later (x64). The release bundles smartmontools 7.5 (`smartctl.exe`), so nothing else needs to be installed.

## Build from source

```powershell
# publish (needs the .NET 9 SDK)
dotnet publish DiskSaglik/DiskSaglik.csproj -c Release -r win-x64 --self-contained true -o kurulum/paket/app

# installer (needs Inno Setup 7 and smartmontools 7.5 on PATH)
kurulum/derle.ps1
```

`derle.ps1` also runs a personal-data check on the package so no local paths or user names leak into the build.

## Data and limits

- Data lives in `C:\ProgramData\DiskSaglik` (measurements) and `%LOCALAPPDATA%\DiskSaglik` (acknowledgements, event log); see `BENIOKU.md` for the full layout.
- USB flash drives mostly report no SMART; they are watched through the event log only.
- “Good” SMART never means a disk can’t fail — keep backups.

## License

Proprietary — © HopeTech. All rights reserved. See [LICENSE](LICENSE): you may read the source and install and use the official release builds; copying, modification and redistribution require written permission. It uses [smartmontools](https://www.smartmontools.org) 7.5 (`smartctl`), which is GPL-2.0-or-later — the installer ships smartmontools’ own license documents (`COPYING.txt`, `AUTHORS.txt`, `README.txt`).