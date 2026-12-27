# HDDHealth

**A quiet Windows disk-health monitor that lives in the system tray.**

HDDHealth watches every attached drive — NVMe, SATA and USB — and tells you when a disk starts to fail. It reads SMART attributes every 15 minutes, follows disk and file-system errors in the Windows event log every minute, and raises a Windows toast plus a colored tray icon when something looks wrong. It only ever sends *read* commands to your disks; it never writes to them.

![Disk health status window](docs/img/status-window.png)

*Status window with sample data.*

## Features

- **Every drive at a glance** — NVMe, SATA, HDD and USB drives are listed with letter, model, serial, bus, size, rotation state, power-on hours, temperature and the key SMART attributes.
- **The attributes that matter** — reallocated (5), reported uncorrectable (187), current pending (197), offline uncorrectable (198), command timeout (188) and UDMA CRC (199) errors, plus temperature.
- **NVMe health** — critical-warning flags, media errors, percentage used, available spare and temperature.
- **Rising-value warnings** — the first reading sets the baseline; when a bad-attribute count goes *up*, you get a warning. A critical attribute found on the first scan is reported once as “first reading”.
- **Event-log watch** — disk (7/11/51/153/157/158), NTFS (55/98/137/140/141), USB storage, storahci/stornvme/UASPStor warnings, unexpected shutdowns (Kernel-Power 41) and blue screens (WER 1001) from the last 45 days, each mapped to the disk that was connected at the time.
- **Colored tray icon** — green (good), yellow (caution), red (critical), gray (no data yet).
- **Smart notifications** — a toast when a problem appears; clicking it or choosing “Acknowledge warnings” silences a group until the next change.
- **History and reports** — every measurement is appended to `history.tsv` (one row per drive), with a plain-text report (`--report`) and a PNG capture mode (`--screenshot`).
- **Sleep-safe** — spinning disks are queried with `-n standby`, so a sleeping HDD is never woken; it simply shows as “asleep” until it spins up.
- **English and Turkish** — the program starts in English; Turkish can be selected in the tray menu (*Language*) or with the button in the status window, and the choice is saved. Logs and data files are always in English.
- **Read-only and offline** — no disk is ever written to; the program makes no network connections.

![The same window in Turkish](docs/img/status-window-tr.png)

*The same window in Turkish, with the same sample data.*

## How it works

| Part | How | Privilege | Role |
|---|---|---|---|
| Tray | `HDDHealth.exe`, started at sign-in via the `Run` registry key | normal user | shows status, watches the event log, raises notifications |
| Measurement | `HDDHealth.exe --measure`, a Task Scheduler task | elevated (SYSTEM) | reads SMART via smartctl, updates `status.json`, exits |

SMART for USB/SATA drives needs administrator rights, so the reading runs as a scheduled task (every 15 minutes, first 2 minutes after the computer starts). The tray’s “Check now” triggers the same task. If the task is missing, a portable copy still measures the disks it can open without elevation (usually NVMe) and reports the others as “no permission”; an installed copy asks to be reinstalled.

## Install

1. Download `HDDHealth_Setup_1.1.0.exe` from the [releases](../../releases) page.
2. Run it — it asks for administrator (UAC) permission.
3. The installer copies the program to `C:\Program Files\HDDHealth`, registers the measurement task, adds the tray entry and starts the monitor.

The program is not code-signed, so Windows SmartScreen may warn on first run: **More info → Run anyway**.

Requirements: Windows 10 1809 or later (x64). The release bundles smartmontools 7.5 (`smartctl.exe`), so nothing else needs to be installed.

Version 1.0.1 was called DiskSaglik and was Turkish only. The new installer removes it and keeps a copy of its measurement history (`history-1.0.1.tsv`).

## Build from source

Needs the .NET 9 SDK, Inno Setup 7 and an extracted smartmontools 7.5 (folders `bin` and `doc`).

```powershell
installer/build.ps1 -Smartmontools C:\path\to\smartmontools
```

The script publishes the program, adds `smartctl`, checks that no local path or user name is in the package, and writes `dist/HDDHealth_Setup_<version>.exe`.

## Command line

| Option | Does |
|---|---|
| `--window` | starts the tray with the status window open |
| `--measure` | one SMART measurement, then exits |
| `--report` | writes `report.txt`, then exits |
| `--screenshot file.png [--tab 0\|1\|2] [--no-events]` | draws the status window to a PNG |
| `--lang en\|tr` | language for `--report` and `--screenshot` |

## Data and limits

- Data lives in `C:\ProgramData\HDDHealth` (measurements) and `%LOCALAPPDATA%\HDDHealth` (language, acknowledgements, event records); see `installer/README.txt`.
- USB flash drives mostly report no SMART; they are watched through the event log only.
- “Good” SMART never means a disk can’t fail — keep backups.

## License

Proprietary — © HopeTech. All rights reserved. See [LICENSE](LICENSE): you may read the source and install and use the official release builds; copying, modification and redistribution require written permission. It uses [smartmontools](https://www.smartmontools.org) 7.5 (`smartctl`), which is GPL-2.0-or-later — the installer ships smartmontools’ own license documents (`COPYING.txt`, `AUTHORS.txt`, `README.txt`).

Third-party components and their licenses are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).