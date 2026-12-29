import { find, make } from "../shared/dom.js";
import { getParentKey, getTitle, screen, select, show, toggle } from "./document.js";
import { GAME, getChanges, getGame, getGamePieces, isGameKey } from "./game.js";
import { isInView, setInView } from "./game-view.js";
import { isLocked, toggleLock } from "./locks.js";
import { markChosenInList } from "./stage.js";

// The game's pieces at the left, under ours: a tree that opens where it is clicked, or what a search finds. The front one is first.

const ICONS = { clip: "▸", text: "T", texture: "▦", shape: "■", other: "?" };

const list = find("game-list");
const open = new Set([GAME]);
let openFor = null; // the screen the tree was opened in
let shownSelection = "";

find("game-search").oninput = drawGameList;

export function drawGameList() {
  const game = getGame();
  find("game-pieces").hidden = game === null;
  if (game === null) {
    return;
  }
  if (openFor !== game.file) {
    openFor = game.file;
    open.clear();
    open.add(GAME);
    find("game-search").value = "";
  }
  const isNewSelection = shownSelection !== String(screen.selection);
  shownSelection = String(screen.selection);
  if (isNewSelection) {
    openSelected();
  }

  const changed = new Set(getChanges().keys());
  const text = find("game-search").value.trim().toLowerCase();
  list.replaceChildren(...(text === "" ? getRows(GAME, 0, changed) : getFound(text, changed)));
  if (isNewSelection) {
    list.querySelector(".chosen")?.scrollIntoView({ block: "nearest" });
  }
}

/** Opens the tree down to what is selected. */
function openSelected() {
  for (const key of screen.selection.filter(isGameKey)) {
    for (let parentKey = getParentKey(key); parentKey !== ""; parentKey = getParentKey(parentKey)) {
      open.add(parentKey);
    }
  }
}

function getRows(parentKey, depth, changed) {
  return getGamePieces(parentKey).toReversed().flatMap(piece => [getRow(piece, depth, changed), ...(open.has(piece.key) ? getRows(piece.key, depth + 1, changed) : [])]);
}

/** The pieces with a text in their name, texture or words. The same one in several places counts once. */
function getFound(text, changed) {
  const MOST = 200;

  const seen = new Set();
  const rows = [];
  const look = parentKey => {
    for (const piece of getGamePieces(parentKey)) {
      if (seen.has(piece.id)) {
        continue;
      }
      seen.add(piece.id);
      if ([piece.part.piece, piece.part.texture, piece.part.text].some(word => word?.toLowerCase().includes(text))) {
        rows.push(getRow(piece, 0, changed, true));
      }
      if (piece.part.clip != null) {
        look(piece.key);
      }
    }
  };
  look(GAME);
  const note = rows.length === 0 ? "Nothing with this name." : rows.length > MOST ? `The first ${MOST} of ${rows.length}.` : null;
  return [...(note !== null ? [make("li", { class: "note" }, note)] : []), ...rows.slice(0, MOST)];
}

/** What is in a clip without a name: the first texture or text it shows. */
function getHint(piece) {
  if (piece.part.type === "text") {
    return piece.part.text;
  }
  if (piece.part.type !== "clip") {
    return piece.part.texture;
  }
  if (!piece.part.piece?.startsWith("[")) {
    return null;
  }
  for (const inside of getGamePieces(piece.key)) {
    const hint = inside.part.texture ?? inside.part.text ?? getHint(inside);
    if (hint != null) {
      return hint;
    }
  }
  return null;
}

function getRow(piece, depth, changed, isFound = false) {
  const { key, part } = piece;
  const isClip = part.type === "clip";
  const isOpen = open.has(key);
  const isShown = isInView(piece) && !piece.isRemoved;
  const isKeyLocked = isLocked(key);
  const title = getTitle(piece);
  const hint = isFound ? getParentKey(key).slice(2) : getHint(piece);
  return make("li", { class: isShown ? "" : "off", style: `padding-left:${depth * 12}px` },
    make("button", {
      class: "plain on fold", disabled: !isClip, title: isOpen ? "Close" : "Open", "aria-label": `${isOpen ? "Close" : "Open"} ${title}`,
      onclick: () => {
        if (!open.delete(key)) {
          open.add(key);
        }
        drawGameList();
      },
    }, isClip ? (isOpen && !isFound ? "▾" : "▸") : ICONS[part.type]),
    make("button", {
      class: screen.selection.includes(key) ? "name chosen" : "name", title: key.slice(2),
      onclick: event => {
        markChosenInList();
        if (event.shiftKey || event.ctrlKey) {
          toggle(key);
        } else {
          select([key]);
        }
      },
    }, title, changed.has(piece.id) ? make("small", { class: "mark" }, piece.isRemoved ? " hidden in the game" : " changed") : null, hint != null && hint !== title ? make("small", {}, ` ${hint}`) : null),
    make("button", {
      class: isShown ? "plain" : "plain on", title: isShown ? "Hide in the editor" : "Show in the editor", "aria-label": `Show ${title} in the editor`, disabled: piece.isRemoved,
      onclick: () => {
        setInView(piece, !isInView(piece));
        show();
      },
    }, isShown ? "◉" : "◌"),
    make("button", {
      class: isKeyLocked ? "plain on" : "plain", title: isKeyLocked ? "Unlock" : "Lock: the mouse goes through it", "aria-label": `Lock ${title}`,
      onclick: () => {
        toggleLock(key);
        show();
      },
    }, isKeyLocked ? "🔒" : "🔓"));
}
