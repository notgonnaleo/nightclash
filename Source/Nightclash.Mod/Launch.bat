@echo off
dotnet run --project "%~dp0..\Nightclash.Tools" -- gamedata || (pause & exit /b 1)
dotnet publish "%~dp0Nightclash.Mod.csproj" -c Release || (pause & exit /b 1)
me3 launch -g nightreign -p "%~dp0Profiles\me3-loader.leo.toml"
pause
