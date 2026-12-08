@echo off
rem Two games on this PC, both with the mod. The work is done by Launch2Instances.ps1 next to this file (read its header).
rem Leo's PC only: needs Z:\nro-instances\i1 and i2. Needs about 20 GB of free RAM. Keep this window open while you play.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Launch2Instances.ps1"
pause
