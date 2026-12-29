@echo off
rem Nightclash Lab: several games with the mod on one PC (read .claude/LAB.md). "nclab help" lists the commands.
dotnet run --project "%~dp0." -v q -- %*
