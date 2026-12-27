import { find, make } from "../shared/dom.js";
import { STAGE, add, change, getInnerArea, getNewScope, getPiece } from "./document.js";
import { getMiddle, getPoint } from "./stage.js";

// The game's textures at the left (Nightclash.Tools uigallery makes the files). A click or a drag puts one on the screen.
/* global textures, groups */

const TYPE = "application/x-nightclash-texture";
const isHere = typeof textures !== "undefined" && typeof groups !== "undefined";
const byName = new Map((isHere ? textures : []).map(texture => [texture.name, texture]));
let replaced = null; // the key of the texture piece that waits for another picture

export const getTextureSize = name => byName.get(name);

export function showTextures() {
  if (!isHere) {
    find("texture-note").textContent = "The game's textures are not on this PC yet. Run this once, then start the editor again: dotnet run --project Source/Nightclash.Tools -- uigallery";
    return;
  }
  for (const texture of textures) {
    texture.group = groups.find(([, pattern]) => pattern.test(texture.name))[0];
  }
  find("texture-group").append(...groups.map(([name]) => new Option(name, name)));
  find("texture-group").onchange = () => {
    find("texture-search").value = "";
    drawGrid();
  };
  find("texture-search").oninput = drawGrid;
  drawGrid();
}

/** The next texture clicked takes the place of the one of this piece. */
export function askTexture(key) {
  replaced = key;
  openTab("textures");
  drawGrid();
}

export function openTab(name) {
  for (const tab of ["pieces", "textures"]) {
    find(tab).hidden = tab !== name;
    find(`tab-${tab}`).setAttribute("aria-selected", String(tab === name));
  }
  if (name !== "textures" && replaced !== null) {
    replaced = null;
    drawGrid();
  }
}

function drawGrid() {
  const text = find("texture-search").value.trim().toLowerCase();
  const group = find("texture-group").value;
  const shown = textures.filter(texture => text !== "" ? texture.name.toLowerCase().includes(text) : texture.group === group); // a search looks everywhere
  find("texture-note").textContent = replaced !== null ? "Click the one to put there instead." : `${shown.length} textures${text !== "" ? " of all kinds" : ""}. Click one or drag it to the screen.`;
  find("texture-grid").replaceChildren(...shown.map(getCard));
}

function getCard(texture) {
  return make("button", {
    class: "card", draggable: true, title: `${texture.name}, ${texture.width} x ${texture.height}`,
    onclick: () => use(texture),
    ondragstart: event => event.dataTransfer.setData(TYPE, texture.name),
  }, make("img", { src: `gallery/textures/${texture.name}.png`, alt: "", loading: "lazy", draggable: false }), make("span", {}, texture.name.replace(/^MENU_/, "")));
}

function use(texture) {
  if (replaced !== null && getPiece(replaced)?.type === "texture") {
    const key = replaced;
    openTab("pieces");
    change(() => getPiece(key).texture = texture.name);
    return;
  }
  put(texture, getMiddle());
}

/** Puts a texture on the screen with its middle at a point, at its own size or as large as fits. */
function put(texture, point) {
  const scale = Math.min(1, STAGE.width / texture.width, STAGE.height / texture.height);
  const width = Math.round(texture.width * scale);
  const height = Math.round(texture.height * scale);
  const { x, y } = getInnerArea(getNewScope(), { ...point, width: 0, height: 0 }) ?? point;
  add([{ type: "texture", texture: texture.name, x: Math.round(x - width / 2), y: Math.round(y - height / 2), width, height }]);
}

find("view").addEventListener("dragover", event => {
  if (event.dataTransfer.types.includes(TYPE)) {
    event.preventDefault();
  }
});
find("view").addEventListener("drop", event => {
  const texture = byName.get(event.dataTransfer.getData(TYPE));
  if (texture != null) {
    event.preventDefault();
    put(texture, getPoint(event));
  }
});
