# External Dependencies
- ME3
- MSVC (Visual Studio SDK) - Make sure your PATHs are working $env:Path += ";C:\Program Files (x86)\Microsoft Visual Studio\Installer"
- Nightreign Seamless Coop

# Resources
## Build, Launch and Debug
- .vscode\launch.json: Launch options to start Client, Server or the Mod solutions. (Needs developer to manually set the game file path)
- .vscode\tasks.json: Tasks to assign on launch options (e.g Mod needs task to build and trigger me3-loader.toml file so it can starts the mod)
