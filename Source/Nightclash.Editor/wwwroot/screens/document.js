import { History } from "../shared/history.js";

// The screen that is open: its pieces, what is selected, undo and redo. A piece is known by its key, the numbers of its place in the lists:
// "3" is the fourth piece, "11.0" the first one inside the twelfth. "rows" is the place of the game's buttons.

export const ROWS = "rows";
export const ROW = { width: 490, height: 52, step: 54 };
export const STAGE = { width: 1920, height: 1080 };

export const screen = {
  name: "",
  version: "",
  /** The file, as in UI_EDITOR.md §4. */
  content: { pieces: [] },
  /** The keys of what is selected, all in the same list. */
  selection: [],
};

let history = new History(null);
let savedText = "";
const listeners = [];

/** Runs after every change, also one of the selection. */
export function onChange(listener) {
  listeners.push(listener);
}

export function show() {
  for (const listener of listeners) {
    listener();
  }
}

export function open({ name, version, content }) {
  const isSame = name === screen.name;
  Object.assign(screen, { name, version, content });
  screen.selection = isSame ? screen.selection.filter(exists) : [];
  savedText = JSON.stringify(content);
  history = new History(getMoment());
  show();
}

/** The server has this text now. */
export function markSaved(version, text) {
  screen.version = version;
  savedText = text;
  show();
}

export const isChanged = () => JSON.stringify(screen.content) !== savedText;

// ---- Changes ----

/** Changes the screen with `action`, as one step of undo. Steps with the same tag, one right after the other, count as one. */
export function change(action, tag = null) {
  action();
  keep(tag);
}

/** Makes a step of undo of what already changed (a drag that ended). */
export function keep(tag = null) {
  history.add(getMoment(), tag);
  show();
}

export const canUndo = () => history.canUndo;
export const canRedo = () => history.canRedo;
export const undo = () => goTo(history.undo());
export const redo = () => goTo(history.redo());

const getMoment = () => ({ content: JSON.stringify(screen.content), selection: screen.selection });

function goTo(moment) {
  if (moment != null) {
    screen.content = JSON.parse(moment.content);
    screen.selection = moment.selection.filter(exists);
    show();
  }
}

// ---- Finding pieces ----

export const getParentKey = key => key.includes(".") ? key.slice(0, key.lastIndexOf(".")) : "";
export const getIndex = key => Number(key.slice(key.lastIndexOf(".") + 1));
export const getChildKey = (parentKey, index) => parentKey === "" ? String(index) : `${parentKey}.${index}`;

/** The pieces of a group, or of the screen for "". */
export const getList = parentKey => parentKey === "" ? screen.content.pieces : getPiece(parentKey).pieces;

export function getPiece(key) {
  if (key === ROWS) {
    return screen.content.rows;
  }
  return key.split(".").reduce((piece, index) => piece?.pieces?.[index], screen.content);
}

export const exists = key => getPiece(key) != null;

/** The list new pieces go in: the one of what is selected. */
export const getScope = () => screen.selection.length > 0 && screen.selection[0] !== ROWS ? getParentKey(screen.selection[0]) : "";

/** What the lists show for a piece. */
export function getTitle(piece) {
  return piece.name ?? piece.texture ?? { text: piece.text ?? "Text", box: "Box", fill: "Color", picture: "Picture" }[piece.type];
}

// ---- Places ----

/** The rectangle of a piece, from the corner of what it is in. A group's is the one of all its pieces and copies. */
export function getBounds(piece) {
  if (piece === screen.content.rows) {
    return { x: piece.x, y: piece.y, width: ROW.width, height: ROW.height };
  }
  if (piece.type !== "group") {
    return { x: piece.x, y: piece.y, width: piece.width, height: piece.height };
  }
  const inside = getUnion(piece.pieces.map(getBounds));
  const copies = (piece.repeat?.count ?? 1) - 1;
  const right = copies * (piece.repeat?.x ?? 0);
  const down = copies * (piece.repeat?.y ?? 0);
  return {
    x: piece.x + inside.x + Math.min(0, right), y: piece.y + inside.y + Math.min(0, down),
    width: inside.width + Math.abs(right), height: inside.height + Math.abs(down),
  };
}

export function getUnion(rectangles) {
  if (rectangles.length === 0) {
    return { x: 0, y: 0, width: 0, height: 0 };
  }
  const x = Math.min(...rectangles.map(one => one.x));
  const y = Math.min(...rectangles.map(one => one.y));
  return { x, y, width: Math.max(...rectangles.map(one => one.x + one.width)) - x, height: Math.max(...rectangles.map(one => one.y + one.height)) - y };
}

/** Where on the stage the corner of a list's group is. */
export function getOrigin(parentKey) {
  let x = 0;
  let y = 0;
  for (let key = parentKey; key !== ""; key = getParentKey(key)) {
    x += getPiece(key).x;
    y += getPiece(key).y;
  }
  return { x, y };
}

/** The rectangle of a piece on the stage. */
export function getStageBounds(key) {
  const origin = key === ROWS ? { x: 0, y: 0 } : getOrigin(getParentKey(key));
  const bounds = getBounds(getPiece(key));
  return { ...bounds, x: bounds.x + origin.x, y: bounds.y + origin.y };
}

// ---- Selecting ----

export function select(keys) {
  screen.selection = keys;
  history.update(getMoment()); // undoing the next change comes back to this selection
  show();
}

/** Adds a piece to the selection or takes it out. Only pieces of one list go together. */
export function toggle(key) {
  const selection = screen.selection;
  if (selection.includes(key)) {
    select(selection.filter(other => other !== key));
  } else if (key === ROWS || selection.length === 0 || selection[0] === ROWS || getParentKey(selection[0]) !== getParentKey(key)) {
    select([key]);
  } else {
    select([...selection, key]);
  }
}

// ---- What the buttons and keys do ----

/** The first of Text1, Text2... that the list does not have. */
function getFreeName(list, name) {
  if (!list.some(piece => piece.name === name)) {
    return name;
  }
  const base = name.replace(/\d+$/, "");
  let number = 2;
  while (list.some(piece => piece.name === base + number)) {
    number++;
  }
  return base + number;
}

/** Puts pieces in front of the list that is being worked on. Their places are the ones of that list. */
export function add(pieces, tag = null) {
  change(() => {
    const parentKey = getScope();
    const list = getList(parentKey);
    const first = list.length;
    for (const piece of pieces) {
      if (piece.name != null) {
        piece.name = getFreeName(list, piece.name);
      }
      list.push(piece);
    }
    screen.selection = pieces.map((_, index) => getChildKey(parentKey, first + index));
  }, tag);
}

const getSelected = () => screen.selection.filter(key => key !== ROWS).toSorted((a, b) => getIndex(a) - getIndex(b));

export function copy() {
  const pieces = getSelected().map(getPiece);
  if (pieces.length > 0) {
    localStorage.setItem("copied-pieces", JSON.stringify(pieces));
  }
}

export function paste() {
  const pieces = JSON.parse(localStorage.getItem("copied-pieces") ?? "[]");
  if (pieces.length > 0) {
    add(pieces);
  }
}

export function duplicate() {
  const AWAY = 20; // so the copy is not hidden behind the first one

  const pieces = structuredClone(getSelected().map(getPiece));
  if (pieces.length > 0) {
    add(pieces.map(piece => ({ ...piece, x: piece.x + AWAY, y: piece.y + AWAY })));
  }
}

export function remove() {
  const keys = getSelected();
  if (keys.length > 0) {
    change(() => {
      const list = getList(getScope());
      for (const key of keys.reverse()) {
        const [removed] = list.splice(getIndex(key), 1);
        removeExceptionsOf(removed.name);
      }
      screen.selection = [];
    });
  }
}

/** A group cannot say what is different in a piece it does not have. */
function removeExceptionsOf(name) {
  const group = getScope() === "" ? null : getPiece(getScope());
  if (group?.exceptions != null) {
    group.exceptions = group.exceptions.filter(exception => exception.piece !== name);
  }
}

/** Gives a piece another name, also where its group says what is different in a copy. */
export function rename(key, name) {
  const piece = getPiece(key);
  const group = getParentKey(key) === "" ? null : getPiece(getParentKey(key));
  for (const exception of group?.exceptions ?? []) {
    if (exception.piece === piece.name && name !== "") {
      exception.piece = name;
    }
  }
  if (name === "") {
    removeExceptionsOf(piece.name);
    delete piece.name;
  } else {
    piece.name = name;
  }
}

/** Moves the selected pieces by some pixels. */
export function move(x, y) {
  for (const key of screen.selection) {
    const piece = getPiece(key);
    piece.x += x;
    piece.y += y;
  }
}

/** Puts a piece somewhere else in its list; `index` counts with the piece still in its old place. */
export function reorder(key, index) {
  const parentKey = getParentKey(key);
  const from = getIndex(key);
  const to = index > from ? index - 1 : index;
  if (to !== from) {
    change(() => {
      const list = getList(parentKey);
      list.splice(to, 0, ...list.splice(from, 1));
      screen.selection = [getChildKey(parentKey, to)];
    });
  }
}

/** One step to the front (1) or to the back (-1), or all the way. */
export function bring(step, isAllTheWay = false) {
  if (screen.selection.length !== 1 || screen.selection[0] === ROWS) {
    return;
  }
  const key = screen.selection[0];
  const last = getList(getParentKey(key)).length;
  const index = getIndex(key);
  if (step > 0) {
    reorder(key, isAllTheWay ? last : Math.min(last, index + 2));
  } else {
    reorder(key, isAllTheWay ? 0 : Math.max(0, index - 1));
  }
}

export function group() {
  const keys = getSelected();
  if (keys.length === 0) {
    return;
  }
  change(() => {
    const parentKey = getScope();
    const list = getList(parentKey);
    const pieces = keys.map(getPiece);
    const { x, y } = getUnion(pieces.map(getBounds));
    const front = getIndex(keys.at(-1)) - keys.length + 1;
    for (const key of keys.toReversed()) {
      const [removed] = list.splice(getIndex(key), 1);
      removeExceptionsOf(removed.name);
    }
    for (const piece of pieces) {
      piece.x -= x;
      piece.y -= y;
    }
    list.splice(front, 0, { type: "group", name: getFreeName(list, "Group"), x, y, pieces });
    screen.selection = [getChildKey(parentKey, front)];
  });
}

/** Takes the pieces out of a group. The copies of a repeated one go away. */
export function ungroup() {
  const key = screen.selection[0];
  if (screen.selection.length !== 1 || key === ROWS || getPiece(key).type !== "group") {
    return;
  }
  change(() => {
    const parentKey = getParentKey(key);
    const list = getList(parentKey);
    const index = getIndex(key);
    const [{ x, y, pieces }] = list.splice(index, 1);
    for (const piece of pieces) {
      piece.x += x;
      piece.y += y;
      if (piece.name != null) {
        piece.name = getFreeName(list, piece.name);
      }
    }
    list.splice(index, 0, ...pieces);
    screen.selection = pieces.map((_, place) => getChildKey(parentKey, index + place));
  });
}
