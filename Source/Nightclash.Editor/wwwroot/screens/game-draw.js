import { make } from "../shared/dom.js";
import { SAME, multiply, movePath } from "../shared/matrix.js";
import { screen } from "./document.js";
import { GAME, getChanges, getGame, getGamePiece, getGamePieces, getMatrix, isGameKey } from "./game.js";
import { getViewState, isDrawn, isInView } from "./game-view.js";
import { getTextureSize } from "./textures.js";

// Draws the game's screen behind our pieces. There can be thousands of pieces, so they are drawn once and then only moved.

const PLAIN = [1, 1, 1, 1, 0, 0, 0, 0]; // colors as they are: times red, green, blue and opacity, then what is added to each

let drawnFor = "";
let elements = new Map(); // the elements of each piece, by its id: one for each place it is in
let clips = new Map(); // the elements of each clip, by its number
let moved = new Map(); // the changes that are on the stage now, by the piece's id

/** Brings `layer` up to date. */
export function drawGame(layer) {
  const changes = getGame() === null ? new Map() : getChanges();
  const removed = [...changes].filter(([, change]) => change.hidden).map(([id]) => id);
  const wanted = JSON.stringify([getViewState(), removed, getOnlySelected()]);
  if (wanted !== drawnFor) {
    drawnFor = wanted;
    elements = new Map();
    clips = new Map();
    layer.replaceChildren(...(getGame() === null ? [] : drawPieces(GAME, PLAIN, changes)));
  } else {
    for (const id of new Set([...moved.keys(), ...changes.keys()])) {
      for (const { element, piece } of elements.get(id) ?? []) {
        element.style.transform = getTransform(getMatrix(piece.part, changes.get(id)));
      }
    }
  }
  moved = changes;
}

/** What is drawn only because it, or something in it, is selected. */
function getOnlySelected() {
  const found = [];
  for (const key of screen.selection.filter(isGameKey)) {
    for (let piece = getGamePiece(key); piece !== null; piece = getGamePiece(piece.parentKey)) {
      if (!isInView(piece) || piece.isRemoved) {
        found.push(piece.key);
      }
    }
  }
  return found;
}

/** Where pieces of ours inside a clip of the game go: one element for each place the clip is in. */
export const getInside = clip => clips.get(clip) ?? [];

const getTransform = matrix => `matrix(${matrix.join(",")})`;

function drawPieces(parentKey, color, changes) {
  const pieces = getGamePieces(parentKey);
  const masks = pieces.filter(piece => piece.part.cutsTo != null && piece.part.isShown).map(piece => ({ piece, element: null }));
  const drawn = [];
  for (const piece of pieces) {
    if (piece.part.cutsTo != null || !isDrawn(piece)) {
      continue;
    }
    const element = drawPiece(piece, color, changes);
    if (element === null) {
      continue;
    }
    const mask = masks.find(({ piece: { part } }) => part.depth < piece.part.depth && part.cutsTo >= piece.part.depth);
    if (mask == null) {
      drawn.push(element);
      continue;
    }
    if (mask.element === null) {
      mask.element = make("div", { class: "game-clip", style: `clip-path:path("${getOutline(mask.piece, SAME, changes)}")` });
      drawn.push(mask.element);
    }
    mask.element.append(element);
  }
  return drawn;
}

/** The outline of everything in a mask, as one path. */
function getOutline(piece, outer, changes) {
  const { part } = piece;
  const matrix = multiply(outer, getMatrix(part, changes.get(piece.id)));
  if (part.clip != null) {
    return getGamePieces(piece.key).filter(inside => inside.part.isShown).map(inside => getOutline(inside, matrix, changes)).join("");
  }
  const right = part.left + part.width;
  const bottom = part.top + part.height;
  const paths = part.outlines?.filter(outline => outline.line == null).map(outline => outline.path)
    ?? [`M${part.left} ${part.top}L${right} ${part.top}L${right} ${bottom}L${part.left} ${bottom}Z`];
  return movePath(matrix, paths.join(""));
}

/** Null when nothing of it can be seen. */
function drawPiece(piece, outerColor, changes) {
  const { part } = piece;
  const color = mix(outerColor, part.color);
  if (color[3] + color[7] <= 0) {
    return null;
  }
  const element = part.type === "clip" ? make("div", { class: "game-clip" }, ...drawPieces(piece.key, color, changes)) : LEAVES[part.type]?.(part, color);
  if (element == null) {
    return null;
  }
  element.dataset.key = piece.key;
  element.style.transform = getTransform(getMatrix(part, changes.get(piece.id)));
  add(elements, piece.id, { element, piece });
  if (part.clip != null) {
    const inside = make("div", { class: "game-clip" });
    element.append(inside);
    add(clips, part.clip, inside);
  }
  return element;
}

function add(map, key, value) {
  if (!map.has(key)) {
    map.set(key, []);
  }
  map.get(key).push(value);
}

const getPlace = part => `left:${part.left}px;top:${part.top}px;width:${part.width}px;height:${part.height}px;transform-origin:${-part.left}px ${-part.top}px;`;

const LEAVES = {
  texture(part, color) {
    if (getTextureSize(part.texture) == null) { // the game puts another one there, or it is not among the common ones
      return make("div", { class: "game-leaf unknown", style: `${getPlace(part)}opacity:${color[3]}`, title: part.texture });
    }
    const image = make("img", { class: "game-leaf", src: `gallery/textures/${part.texture}.png`, alt: "", draggable: false, style: getPlace(part) });
    if (isTinted(color)) {
      image.style.filter = `url(#${getFilter(color)})`;
    } else {
      image.style.opacity = color[3];
    }
    return image;
  },

  text(part, color) {
    return make("div", {
      class: part.textWraps ? "game-leaf letters" : "game-leaf letters one-line",
      style: `${getPlace(part)}font-size:${part.textSize}px;color:${paint(part.textColor, color)};text-align:${part.textAlign}`,
    }, part.text);
  },

  shape(part, color) {
    const picture = document.createElementNS(SVG, "svg");
    picture.setAttribute("class", "game-leaf");
    picture.style.cssText = "left:0;top:0;width:1px;height:1px;transform-origin:0 0";
    for (const outline of part.outlines) {
      const path = document.createElementNS(SVG, "path");
      const ink = paint(outline.color, color);
      path.setAttribute("d", outline.path);
      path.setAttribute("fill", outline.line == null ? ink : "none");
      if (outline.line != null) {
        path.setAttribute("stroke", ink);
        path.setAttribute("stroke-width", outline.line);
      }
      picture.append(path);
    }
    return picture;
  },
};

// ---- Colors ----

const SVG = "http://www.w3.org/2000/svg";

/** One color change on top of another. */
function mix(outer, inner) {
  return inner == null ? outer : outer.map((value, index) => index < 4 ? value * inner[index] : value + outer[index - 4] * inner[index]);
}

const isTinted = color => color.some((value, index) => index !== 3 && value !== PLAIN[index]);

/** The color "#RRGGBBAA" after a change. */
function paint(color, change) {
  const parts = [1, 3, 5, 7].map(at => parseInt(color.slice(at, at + 2), 16) / 255);
  const [red, green, blue, opacity] = parts.map((value, index) => Math.min(1, Math.max(0, value * change[index] + change[index + 4])));
  return `rgb(${red * 255} ${green * 255} ${blue * 255} / ${opacity})`;
}

const filters = make("div", { style: "position:absolute;width:0;height:0;overflow:hidden" });
document.body.append(filters);

/**
 * The browser has no simple way to tint a picture: this makes a filter for each tint that is used. Gives its id. `isWide`: for something that is
 * larger than its own element, such as a group.
 */
export function getFilter(color, isWide = false) {
  const id = `tint${isWide ? "wide" : ""}${color.map(value => Math.round(value * 1000)).join("_")}`;
  if (document.getElementById(id) === null) {
    const [red, green, blue, opacity, moreRed, moreGreen, moreBlue, moreOpacity] = color;
    const picture = document.createElementNS(SVG, "svg");
    picture.innerHTML = `<filter id="${id}" ${isWide ? 'filterUnits="userSpaceOnUse" x="-2000" y="-2000" width="6000" height="6000"' : 'x="0" y="0" width="1" height="1"'} color-interpolation-filters="sRGB"><feColorMatrix values="
      ${red} 0 0 0 ${moreRed}  0 ${green} 0 0 ${moreGreen}  0 0 ${blue} 0 ${moreBlue}  0 0 0 ${opacity} ${moreOpacity}"/></filter>`;
    filters.append(picture);
  }
  return id;
}
