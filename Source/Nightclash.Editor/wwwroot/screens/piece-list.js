import { find, make } from "../shared/dom.js";
import { ROWS, change, getChildKey, getIndex, getMainList, getParentKey, getPiece, getTitle, isChange, reorder, screen, select, show, toggle } from "./document.js";
import { isLocked, toggleLock } from "./locks.js";
import { markChosenInList } from "./stage.js";

// The list of our pieces at the left: the front one first. A click selects, the eye hides in the editor, the lock lets the mouse through.

const ICONS = { texture: "▦", picture: "☻", text: "T", box: "▭", fill: "■", group: "▸" };

const list = find("piece-list");
let dragged = null; // the key of the row being dragged

export function drawPieceList() {
  const rows = screen.content.rows != null ? [make("li", {}, make("button", { class: getClass(ROWS), onclick: () => choose(ROWS) }, "☰ The game's buttons"))] : [];
  const lists = isChange() ? screen.content.add.map(({ parent, pieces }, index) => ({ key: `a${index}`, pieces, parent })) : [{ key: getMainList(), pieces: screen.content.pieces }];
  list.replaceChildren(...rows, ...lists.flatMap(({ key, pieces, parent }) => [
    ...(parent != null && pieces.length > 0 ? [make("li", { class: "note", title: parent }, `Inside ${parent.split("/").at(-1)}`)] : []), ...getRows(pieces, key, 0)]));
}

const getClass = key => screen.selection.includes(key) ? "name chosen" : "name";

function choose(key, isAdding = false) {
  markChosenInList();
  if (isAdding) {
    toggle(key);
  } else {
    select([key]);
  }
}

function getRows(pieces, parentKey, depth) {
  return pieces.flatMap((piece, index) => {
    const key = getChildKey(parentKey, index);
    return [[getRow(piece, key, depth), ...(piece.type === "group" ? getRows(piece.pieces, key, depth + 1) : [])]];
  }).reverse().flat();
}

function getRow(piece, key, depth) {
  const locked = isLocked(key);
  const title = getTitle(piece);
  const copies = piece.repeat != null ? ` × ${piece.repeat.count}` : "";
  const row = make("li", { draggable: true, class: piece.hidden ? "off" : "", style: `padding-left:${depth * 14}px` },
    make("button", { class: getClass(key), title, onclick: event => choose(key, event.shiftKey || event.ctrlKey) },
      make("span", { class: "icon", "aria-hidden": "true" }, ICONS[piece.type]), title + copies, piece.animate != null ? make("small", {}, " moves") : null),
    make("button", {
      class: piece.hidden ? "plain on" : "plain", title: piece.hidden ? "Show in the editor" : "Hide in the editor", "aria-label": `Hide ${title} in the editor`,
      onclick: () => change(() => {
        if (piece.hidden) {
          delete piece.hidden;
        } else {
          piece.hidden = true;
        }
      }),
    }, piece.hidden ? "◌" : "◉"),
    make("button", {
      class: locked ? "plain on" : "plain", title: locked ? "Unlock" : "Lock: the mouse goes through it", "aria-label": `Lock ${title}`,
      onclick: () => {
        toggleLock(key);
        show();
      },
    }, locked ? "🔒" : "🔓"));

  row.ondragstart = event => {
    dragged = key;
    event.dataTransfer.effectAllowed = "move";
    event.dataTransfer.setData("text/plain", title);
  };
  row.ondragend = () => {
    dragged = null;
    clearMarks();
  };
  row.ondragover = event => {
    if (dragged === null || dragged === key || getParentKey(dragged) !== getParentKey(key)) {
      return;
    }
    event.preventDefault();
    clearMarks();
    row.classList.add(isUpperHalf(event, row) ? "drop-above" : "drop-below");
  };
  row.ondrop = event => {
    if (dragged === null || getPiece(dragged) == null || getParentKey(dragged) !== getParentKey(key)) {
      return;
    }
    event.preventDefault();
    const from = dragged;
    dragged = null;
    markChosenInList();
    reorder(from, getIndex(key) + (isUpperHalf(event, row) ? 1 : 0)); // above in the list = in front
    clearMarks();
  };
  return row;
}

function isUpperHalf(event, row) {
  const box = row.getBoundingClientRect();
  return event.clientY < box.top + box.height / 2;
}

function clearMarks() {
  for (const row of list.querySelectorAll(".drop-above, .drop-below")) {
    row.classList.remove("drop-above", "drop-below");
  }
}
