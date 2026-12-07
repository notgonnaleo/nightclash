# Prepare the loadout dialogue package from the previously built game data.
# Extracts data we need from the game to make loadout system work
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$source = Join-Path $repo 'dist/gamedata'
$destination = Join-Path $repo 'dist/loadout-gamedata'
$dialogue = Join-Path $source 'script/talk/m10_00_00_00.talkesdbnd.dcx'
if (-not (Test-Path -LiteralPath $dialogue)) { throw 'Build dist/gamedata before launching the C# mod. See BUILDING.md.' }
$languages = @(Get-ChildItem -LiteralPath (Join-Path $source 'msg') -Directory)
if ($languages.Count -eq 0) { throw 'The game-data package has no translated message bundles.' }
$talkDir = Join-Path $destination 'script/talk'
New-Item -ItemType Directory -Force -Path $talkDir | Out-Null
Copy-Item -LiteralPath $dialogue -Destination $talkDir -Force
foreach ($language in $languages) {
    $bundle = Join-Path $language.FullName 'menu_dlc01.msgbnd.dcx'
    if (-not (Test-Path -LiteralPath $bundle)) { throw "Missing message bundle: $bundle" }
    $messageDir = Join-Path $destination ('msg/' + $language.Name)
    New-Item -ItemType Directory -Force -Path $messageDir | Out-Null
    Copy-Item -LiteralPath $bundle -Destination $messageDir -Force
}
