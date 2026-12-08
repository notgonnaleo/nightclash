@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0PrepareLoadoutData.ps1" || (pause & exit /b 1)
dotnet publish "%~dp0Nightclash.Mod.csproj" -c Release || (pause & exit /b 1)
me3 launch -g nightreign -p "%~dp0me3-loader.leo.toml"
pause
