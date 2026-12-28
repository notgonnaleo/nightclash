import { make } from "../shared/dom.js";
import { getShown } from "./animation.js";
import { ROW, ROWS, getChildKey, getMiddle } from "./document.js";
import { getFilter } from "./game-draw.js";

// Draws pieces as the game would, as close as a browser gets. Each piece is an element with its key in data-key.

const PORTRAIT = "MENU_MenuIcon_41000"; // stands for whatever icon the mod puts in a picture
const PANEL = "MENU_In_bg_05"; // what a box is made of

/** The pieces of a list, the last one in front. Hidden ones show only while they, or something in them, are selected. */
export function drawPieces(pieces, parentKey, selection, exceptions = []) {
  return pieces.flatMap((piece, index) => {
    const key = getChildKey(parentKey, index);
    const isChosen = selection.some(other => other === key || other.startsWith(`${key}.`));
    return piece.hidden && !isChosen ? [] : drawPiece(piece, key, selection, exceptions);
  });
}

function drawPiece(piece, key, selection, exceptions) {
  const elements = drawStill(piece, key, selection, exceptions);
  if (piece.animate != null || piece.rotation) {
    elements.forEach(element => updateShown(element, piece));
  }
  return elements;
}

/** Turns, moves, fades and colors the element of a piece as its animation has it at this frame. */
export function updateShown(element, piece) {
  const { x, y, scale, rotation, opacity, color } = getShown(piece);
  const middle = getMiddle(piece);
  element.style.transformOrigin = `${middle.x}px ${middle.y}px`;
  element.style.transform = `translate(${x}px, ${y}px) rotate(${rotation}deg) scale(${scale})`;
  element.style.opacity = (piece.type === "group" ? 1 : piece.opacity ?? 1) * opacity;
  element.style.pointerEvents = opacity === 0 ? "none" : ""; // the mouse takes what can be seen
  if (color === null) {
    return;
  }
  if (piece.type === "text") {
    element.firstChild.style.color = color;
  } else if (piece.type === "fill") {
    element.style.background = color;
  } else {
    const [red, green, blue] = [1, 3, 5].map(at => parseInt(color.slice(at, at + 2), 16) / 255);
    element.style.filter = `url(#${getFilter([red, green, blue, 1, 0, 0, 0, 0], true)})`;
  }
}

function drawStill(piece, key, selection, exceptions) {
  if (piece.type === "group") {
    return Array.from({ length: piece.repeat?.count ?? 1 }, (_, copy) => {
      const x = piece.x + copy * (piece.repeat?.x ?? 0);
      const y = piece.y + copy * (piece.repeat?.y ?? 0);
      const different = (piece.exceptions ?? []).filter(exception => exception.copy === copy);
      return make("div", { class: "group", style: `left:${x}px;top:${y}px`, data: { key } }, ...drawPieces(piece.pieces, key, selection, different));
    });
  }
  const place = `left:${piece.x}px;top:${piece.y}px;width:${piece.width}px;height:${piece.height}px;`;
  const properties = { class: `piece ${piece.type}`, data: { key } };
  switch (piece.type) {
    case "texture":
      return [make("div", { ...properties, style: `${place}opacity:${piece.opacity ?? 1}` }, getPicture(piece.texture))];
    case "picture":
      return [make("div", { ...properties, style: place }, getPicture(PORTRAIT))];
    case "fill":
      return [make("div", { ...properties, style: `${place}background:${piece.color};opacity:${piece.opacity ?? 1}` })];
    case "box":
      // The lower half of the panel twice, one of them upside down.
      return [make("div", { ...properties, style: place }, make("div", { class: "half up" }, getPicture(PANEL)), make("div", { class: "half" }, getPicture(PANEL)))];
    default:
      return [drawText(piece, properties, place, exceptions)];
  }
}

function drawText(piece, properties, place, exceptions) {
  const BLUR = 0.58; // the game's blur in the browser's

  const color = exceptions.find(exception => exception.piece === piece.name)?.color ?? piece.color ?? "#C4C9CE";
  const halo = piece.halo ? Array(piece.halo.strength).fill(`0 0 ${piece.halo.blur * BLUR}px #000`).join(",") : "none";
  const written = piece.text ?? piece.sample;
  const letters = make("div", {
    class: written ? "letters" : "letters empty",
    style: `font-size:${piece.size}px;color:${color};text-align:${piece.align ?? "left"};text-shadow:${halo};clip-path:inset(-${piece.halo?.blur ?? 0}px)`,
  }, written || piece.name || "Text");
  return make("div", { ...properties, style: place }, letters);
}

function getPicture(texture) {
  return make("img", { src: `gallery/textures/${texture}.png`, alt: "", draggable: false });
}

/** The part of the game's side menu a screen shows: its buttons, and the title when they stay in their usual place. */
export function drawMenu(rows) {
  const USUAL = { x: 54, y: 242 };
  const BUTTONS = 2; // as an example: how many there are is up to the mod

  const { x, y } = rows ?? USUAL;
  const buttons = Array.from({ length: BUTTONS }, (_, index) => make("div", {
    class: rows ? "menu-row own" : "menu-row",
    style: `left:${x}px;top:${y + index * ROW.step}px;width:${ROW.width}px;height:${ROW.height}px`,
    data: rows ? { key: ROWS } : {},
  }, `Button ${index + 1}`));
  return rows ? buttons : [make("div", { class: "menu-title" }, "TITLE"), ...buttons];
}
