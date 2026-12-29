# Visual Studio Build Tools (MSVC)

> These are the steps we used for **version 2026**, checked on 2026-12-22.
> If something here does not match what you see, follow the official page instead: https://visualstudio.microsoft.com/downloads/

The mod is compiled to a native dll (NativeAOT), and that needs the C++ linker. The other projects build without it.

## Install
1. Open the page above and download **Build Tools for Visual Studio**. The full Visual Studio also works.
2. In the installer, tick **Desktop development with C++** and install it. Keep the options that come ticked: they include the MSVC tools and the Windows SDK.

## Check
From the repository's root folder:
```powershell
dotnet publish Source/Nightclash.Mod -c Release
```
It must create `Source/Nightclash.Mod/bin/Release/net10.0/win-x64/publish/Nightclash.Mod.dll`.

## Problems
- **"Platform linker not found":** "Desktop development with C++" is not installed. Open the Visual Studio Installer, click **Modify** and tick it.
- **`link: extra operand`:** the build found the `link` program of Git Bash instead of the C++ one. Install the workload above and build from PowerShell.
