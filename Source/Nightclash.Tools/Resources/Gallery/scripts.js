// `textures` comes from textures.js, which the uigallery command writes.

// The first group whose pattern fits the name.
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
const find = id => document.getElementById(id);
for (const texture of textures) {
  texture.group = groups.find(([, pattern]) => pattern.test(texture.name))[0];
}
let group = groups[0][0];

function getCode(texture) {
  const icon = /^MENU_MenuIcon_(\d+)$/.exec(texture.name);
  return icon ? `new Icon(${Number(icon[1])})`
    : `{ "type": "texture", "texture": "${texture.name}", "x": 0, "y": 0, "width": ${texture.width}, "height": ${texture.height} }`;
}

function showGrid() {
  const text = find("search").value.trim().toLowerCase();
  const screen = find("screen").value;
  // A search or a screen looks through every group.
  const everywhere = text !== "" || screen !== "";
  const shown = textures.filter(texture => (everywhere || texture.group === group)
    && texture.name.toLowerCase().includes(text)
    && (screen === "" || texture.screens.includes(screen)));

  for (const button of find("groups").children) {
    button.setAttribute("aria-pressed", String(!everywhere && button.textContent === group));
  }
  find("count").textContent = shown.length === 0 ? "No texture fits. Clear the search or pick another screen."
    : `${shown.length} of ${textures.length} textures`;
  find("grid").replaceChildren(...shown.map(getCard));
}

function getCard(texture) {
  const card = document.createElement("button");
  card.className = "card";
  const image = document.createElement("img");
  image.loading = "lazy";
  image.alt = "";
  image.src = `textures/${texture.name}.png`;
  image.className = `behind ${find("backdrop").value}`;
  const name = document.createElement("span");
  name.textContent = texture.name;
  const size = document.createElement("small");
  size.textContent = `${texture.width} x ${texture.height}`;
  card.append(image, name, size);
  card.onclick = () => showDetails(texture);
  return card;
}

function showDetails(texture) {
  find("name").textContent = `${texture.name}, ${texture.width} x ${texture.height}`;
  find("picture").src = `textures/${texture.name}.png`;
  find("code").textContent = getCode(texture);
  find("copy").textContent = "Copy";
  find("usage").textContent = texture.screens.length === 0
    ? "No layout file names it: the game picks it while it runs, or does not use it."
    : "Screens that show it. Click one to see everything it is made of.";
  find("screens").replaceChildren(...texture.screens.map(screen => {
    const button = document.createElement("button");
    button.textContent = screen;
    button.onclick = () => {
      find("search").value = "";
      find("screen").value = screen;
      find("details").close();
      showGrid();
      scrollTo(0, 0);
    };
    return button;
  }));
  find("details").showModal();
}

find("groups").append(...groups.map(([name]) => {
  const button = document.createElement("button");
  button.textContent = name;
  button.onclick = () => {
    group = name;
    find("search").value = "";
    find("screen").value = "";
    showGrid();
    scrollTo(0, 0);
  };
  return button;
}));
const screens = [...new Set(textures.flatMap(texture => texture.screens))].sort();
find("screen").append(new Option("Every screen", ""), ...screens.map(screen => new Option(screen, screen)));

find("search").oninput = showGrid;
find("screen").onchange = showGrid;
find("backdrop").onchange = () => {
  find("frame").className = `behind ${find("backdrop").value}`;
  showGrid();
};
find("close").onclick = () => find("details").close();
find("copy").onclick = async () => {
  try {
    await navigator.clipboard.writeText(find("code").textContent);
    find("copy").textContent = "Copied";
  } catch {
    getSelection().selectAllChildren(find("code"));
    find("copy").textContent = "Press Ctrl+C";
  }
};
showGrid();
