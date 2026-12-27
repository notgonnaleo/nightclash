// What the player calls the game's screens whose file names say little. The others are called by their file.

export const GAME_NAMES = {
  "01_000_fe": "Combat screen (HUD)",
  "01_001_fe_soul": "Runes on the combat screen",
  "01_002_fe_notice": "Notices, items picked up, big texts",
  "01_002_fe_saveicon": "Save icon",
  "01_010_messagebox": "Question box",
  "01_011_messagebox_small": "Small question box",
  "01_060_caption": "Subtitles",
  "01_070_commandlist": "Small menu of an item",
  "01_900_black": "Black screen",
  "01_910_fade": "Fade to black",
  "02_000_ingametop": "Pause menu",
  "02_070_status": "Status page",
  "02_120_worldmap": "Map",
  "02_200_matching": "Matchmaking",
  "02_600_heroselect": "Choosing a Nightfarer",
  "02_904_nowloading3": "Loading screen",
  "03_000_shoptop": "Side menu of a talk",
  "05_000_title": "Title screen",
  "05_001_title_logo": "Title logo",
  "05_100_result": "Result of a match",
};

/** The plain colors that mark a place in the game's files, such as where the mouse can click. The game never shows them. */
export const MARK_COLORS = /^#(00FF00|66FF00|009900|006600|003333|FF00FF)/;

/** Pieces of the screen itself that the game shows only at times, though its file does not say so. The editor starts without them. */
export const RARE_PIECES = {
  "01_000_fe": new RegExp(`^(${[
    "RemotePCTag\\d_Overhead", "RemotePCTag[2-5]", "EnemyTag[1-7]", "Necromancer", "LockOn", "TargetFixedCursor", "AbsorbElementCursor", "ScratchedParts", "BossList",
    "ConditionGaugeList", "MixcraftMagic", "TargetCursor", "OperationGuide", "ActionGuide", "ItemPin", "AnalyzeCamera", "AvoidanceArea", "GetItemList",
  ].join("|")})$`),
};
