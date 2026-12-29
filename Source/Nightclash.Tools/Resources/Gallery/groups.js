// The kinds of texture, for the gallery and the UI editor. A texture is in the first group whose pattern fits its name.
const groups = [
  ["Backgrounds and panels", /^MENU_(Cmn_b|In_bg|base|FE_bg|FE_Panel)/],
  ["Frames and highlights", /^MENU_In_(Cursor|RaritySlot)/],
  ["Lines and ornaments", /^MENU_(In_(Line|Title|Motif|Circle)|FE_(LevelMotif|Motif|PlayerCollar)|Circle)/],
  ["Icons", /^MENU_(MenuIcon|4)/],
  ["Combat screen", /^MENU_(FE|FL|Fl|Lockon)_/],
  ["Map", /^(MENU|KG_MENU)_MAP/],
  ["Status effects", /^MENU_(StatusIcon|PropertyIcon)/],
  ["Items", /^MENU_ItemIcon/],
  ["Keys and buttons", /^(KG_|MENU_(KC|PS|X|Cross|Mouse|Key))/],
  ["Other", /./],
];
