@echo off
rem Two games on this PC, both with the mod; "Launch2Instances.bat 4" starts four (or 3). The work is done by Launch2Instances.ps1 next to this file (read its header).
rem Leo's PC only: needs Z:\nro-instances\i1 to i4. Needs about 20 GB of free RAM. Keep this window open while you play.
set COUNT=%~1
if "%COUNT%"=="" set COUNT=3
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Launch2Instances.ps1" -Count %COUNT%
pause
