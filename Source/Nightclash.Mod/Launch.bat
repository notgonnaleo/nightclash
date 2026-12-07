@echo off
dotnet publish "%~dp0Nightclash.Mod.csproj" -c Release || (pause & exit /b 1)
me3 launch -g nightreign -p "%~dp0me3-loader.toml"
pause