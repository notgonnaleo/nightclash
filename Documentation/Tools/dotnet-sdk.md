# .NET 10 SDK

> These are the steps we used for **version 10.0.403**, checked on 2026-12-22.
> If something here does not match what you see, follow the official page instead: https://dotnet.microsoft.com/download/dotnet/10.0

Builds every project in `Source/`.

## Install
1. Open the page above and download the **SDK** for Windows x64. The "Runtime" alone cannot build.
2. Run the installer and open a new terminal.

## Check
```powershell
dotnet --list-sdks
```
One of the lines must start with `10.0`.

## Use
From the repository's root folder:
```powershell
dotnet build Source/Nightclash.Launcher
```

## Problems
- **The SDK is not found:** you installed the Runtime, or the terminal was already open during the install.
- **"The file is being used by another process":** the program you are building is still open. Close it and build again.
