HDDHealth - disk health monitor
===============================

INSTALLATION
------------
Run the setup file. It asks for administrator permission (UAC).

The program is not code-signed, so Windows SmartScreen may show "Windows
protected your PC": choose "More info" > "Run anyway".

After the setup a round icon appears next to the clock (it may be among the
hidden icons). The first SMART reading starts right away; the disks are listed
within a minute or two.


LANGUAGE
--------
The program starts in English. To switch to Turkish, right-click the tray icon
and choose Language / Dil > Türkçe, or press the "Türkçe" button in the status
window. The choice is saved.


USE
---
Double-click the icon: every disk is shown on a card.
Right-click the icon: disk list, "Check now", history, language, exit.

Icon color:
  Green  (✓)  all disks are good
  Yellow (!)  caution: a bad value is above zero or the temperature is high
  Red    (✕)  critical: the number of bad sectors went UP, the SMART health
              test failed, or the event log has a disk read error (bad block)
  Gray   (–)  no measurement yet

If you see yellow or red, first back up the important files on that disk.
A rising number of pending or reallocated sectors is a strong sign that the
disk is starting to fail.

"Acknowledge warnings" marks the warnings you have seen; you are notified again
when something gets worse.


WHAT IS WATCHED
---------------
SATA/USB hard disks and SSDs (SMART):
  5   Reallocated sectors         197 Pending sectors
  187 Reported uncorrectable      198 Offline uncorrectable
  188 Command timeouts            199 Cable/connection (CRC) errors
  Temperature
NVMe SSDs: critical warning flags, media errors, wear percentage, temperature.
Hard disk cards also show the motor state at the last check and the head
parking counter (193) with its rise in the last 24 hours.
Event log: disk, NTFS and USB storage errors, unexpected shutdowns and blue
screens.


LIMITS
------
- USB flash drives and some USB enclosures give no SMART data. They are shown
  as "NO SMART" and watched only through the event log.
- A sleeping hard disk is not woken; it is read when it is awake again.
- "Good" SMART values do not mean that a disk cannot fail. Keep backups.


FILES
-----
Program:     C:\Program Files\HDDHealth
Measurement: C:\ProgramData\HDDHealth     (status.json, history.tsv, logs)
Tray data:   %LOCALAPPDATA%\HDDHealth     (tray.json, events.tsv, logs)
Task:        Task Scheduler > HDDHealth > Measure (SYSTEM, every 15 minutes)
Settings:    C:\Program Files\HDDHealth\settings.json (edit as administrator:
             interval, temperature limits)

The program makes no network connections and only reads from the disks.


UNINSTALL
---------
Settings > Apps > Installed apps > HDDHealth > Uninstall.
The task, the startup entry and the measurement data are deleted.


LICENSE
-------
Copyright (c) 2026 Umut Can ÖZCAN (HopeTech). All rights reserved.
The measurement uses smartmontools 7.5 (smartctl.exe), a separate program under
GPL-2.0-or-later; its license text is in smartmontools\doc\COPYING.txt.
Source: https://github.com/smartmontools/smartmontools/releases/tag/RELEASE_7_5
