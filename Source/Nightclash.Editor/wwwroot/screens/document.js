import { History } from "../shared/history.js";
import { SAME, getArea, invert, multiply } from "../shared/matrix.js";
import { getShown, getValue, isMarked, setMark, time } from "./animation.js";
import { GAME, getGameMatrix, getGamePiece, getGamePieces, getPieceOfPath, isGameKey, setGame } from "./game.js";

// The file that is open: its pieces, what is selected, undo and redo. A piece is known by its key, the numbers of its place in the lists:
// "3" is the fourth piece, "11.0" the first one inside the twelfth. "rows" is the place of the game's buttons.
// Changes to a screen of the game have several lists, one for each place where ours go: "a0.3" is the fourth piece of the first one. The game's own
// pieces are in game.js, and their keys start with "g/".

export const ROWS = "rows";
export const ROW = { width: 490, height: 52, step: 54 };
export const STAGE = { width: 1920, height: 1080 };

export const screen = {
  /** Empty for changes that were never saved. */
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

/** `gameScreen`: the game's own, for a file with changes to one. */
export function open({ name, version, content }, gameScreen = null) {
  const isSame = name === screen.name && content.file === screen.content.file;
  if (content.kind === "change") {
    content.change ??= [];
    content.add ??= [];
    if (!content.add.some(added => added.parent == null)) {
      content.add.push({ pieces: [] }); // where new pieces go
    }
  }
  Object.assign(screen, { name, version, content });
  setGame(gameScreen);
  screen.selection = isSame ? screen.selection.filter(exists) : [];
  savedText = JSON.stringify(getFile());
  history = new History(getMoment());
  show();
}

/** The server has this text now. */
export function markSaved(version, text) {
  screen.version = version;
  savedText = text;
  show();
}

export const isChanged = () => JSON.stringify(getFile()) !== savedText;

/** What is saved: the lists with nothing in them stay here. */
export function getFile() {
  const { content } = screen;
  return isChange() ? { ...content, add: content.add.filter(added => added.pieces.length > 0) } : content;
}

/** Whether this is a file with changes to a screen of the game, and not a screen of ours. */
export const isChange = () => screen.content.kind === "change";

/** Whether this is a big animated text. */
export const isBanner = () => screen.content.kind === "banner";

/** What the file is called here, also before it has a name. */
export const getScreenTitle = () => screen.name !== "" ? screen.name : screen.content.file;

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

/** Takes back what changed since the last step (a drag that did not end). */
export const takeBack = () => goTo(history.now);

const getMoment = () => ({ content: JSON.stringify(screen.content), selection: screen.selection });

function goTo(moment) {
  if (moment != null) {
    screen.content = JSON.parse(moment.content);
    screen.selection = moment.selection.filter(exists);
    show();
  }
}

// ---- Finding pieces ----

export const getParentKey = key => isGameKey(key) ? key.slice(0, Math.max(0, key.lastIndexOf("/"))) : key.includes(".") ? key.slice(0, key.lastIndexOf(".")) : "";
export const getIndex = key => Number(key.slice(key.lastIndexOf(".") + 1));
export const getChildKey = (parentKey, index) => parentKey === "" ? String(index) : `${parentKey}.${index}`;

/** The pieces of a group, or of the screen for "". */
export const getList = parentKey => parentKey === "" ? screen.content.pieces : getPiece(parentKey).pieces;

/** The list that belongs to the screen itself: "", or for changes to the game's, the one that is not inside a piece of it. */
export const getMainList = () => isChange() ? `a${screen.content.add.findIndex(added => added.parent == null)}` : "";

/** The keys of the pieces in a list, a group or a clip of the game. */
export const getKeys = parentKey => isGameKey(parentKey) ? getGamePieces(parentKey).map(piece => piece.key) : getList(parentKey).map((_, index) => getChildKey(parentKey, index));

/** Whether a list is a thing one can go into, and not the screen itself. */
export const isInside = parentKey => parentKey !== "" && parentKey !== GAME && parentKey !== getMainList();

export function getPiece(key) {
  if (key === ROWS) {
    return screen.content.rows;
  }
  if (isGameKey(key)) {
    return getGamePiece(key);
  }
  const [first, ...rest] = key.split(".");
  const start = first.startsWith("a") ? screen.content.add?.[first.slice(1)] : screen.content.pieces?.[first];
  return rest.reduce((piece, index) => piece?.pieces?.[index], start);
}

export const exists = key => getPiece(key) != null;

/** The list of what is selected. */
export const getScope = () => screen.selection.length > 0 && screen.selection[0] !== ROWS ? getParentKey(screen.selection[0]) : "";

/** The list new pieces go in: the one of what is selected, when it is ours. */
export const getNewScope = () => getScope() === "" || isGameKey(getScope()) ? getMainList() : getScope();

/** What the lists show for a piece. */
export function getTitle(piece) {
  if (piece.type === "game") {
    const { piece: name, texture, depth } = piece.part;
    return name != null && !name.startsWith("[") ? name : texture ?? `[${depth}]`;
  }
  return piece.name ?? piece.texture ?? { text: piece.text ?? "Text", box: "Box", fill: "Color", picture: "Picture" }[piece.type];
}

// ---- Places ----

/** The rectangle of a piece, from the corner of what it is in. A group's is the one of all its pieces and copies. */
export function getBounds(piece) {
  if (piece.type === "game") {
    return piece.bounds;
  }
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

/** The point a piece of ours grows from and turns around, from its place (PieceShape in Nightclash.Shared). */
export function getMiddle(piece) {
  const MIDDLE_OF_LETTERS = 0.55; // from the top of the text, in text sizes

  if (piece.type === "text") {
    return { x: piece.width / 2, y: Math.round(piece.size * MIDDLE_OF_LETTERS) };
  }
  const { x, y, width, height } = getBounds(piece);
  return { x: x + width / 2 - piece.x, y: y + height / 2 - piece.y };
}

/** How a piece of ours is turned, and made larger or moved by its animation, in the list it is in. SAME when it is as it stands. */
export function getOwnMatrix(piece) {
  const { x, y, scale, rotation } = getShown(piece);
  if (x === 0 && y === 0 && scale === 1 && rotation === 0) {
    return SAME;
  }
  const middle = getMiddle(piece);
  const angle = rotation * Math.PI / 180;
  const [a, b] = [scale * Math.cos(angle), scale * Math.sin(angle)];
  const [left, top] = [piece.x + middle.x, piece.y + middle.y];
  return [a, b, -b, a, left + x - a * left + b * top, top + y - b * left - a * top];
}

export function getUnion(rectangles) {
  if (rectangles.length === 0) {
    return { x: 0, y: 0, width: 0, height: 0 };
  }
  const x = Math.min(...rectangles.map(one => one.x));
  const y = Math.min(...rectangles.map(one => one.y));
  return { x, y, width: Math.max(...rectangles.map(one => one.x + one.width)) - x, height: Math.max(...rectangles.map(one => one.y + one.height)) - y };
}

/** How what is in a list is stretched, turned and moved on the stage. */
function getMatrix(parentKey) {
  if (parentKey === "" || parentKey === GAME) {
    return SAME;
  }
  if (isGameKey(parentKey)) {
    return getGameMatrix(parentKey);
  }
  const group = getPiece(parentKey);
  const { parent, x, y } = group;
  if (!parentKey.includes(".") && isChange()) {
    return parent == null ? SAME : getGameMatrix(getPieceOfPath(parent)?.key ?? GAME);
  }
  return multiply(getMatrix(getParentKey(parentKey)), multiply(getOwnMatrix(group), [1, 0, 0, 1, x, y]));
}

/** The same for a piece of ours itself: from the list it is in, where getBounds() counts from. */
export const getPieceMatrix = key => multiply(getMatrix(getParentKey(key)), getOwnMatrix(getPiece(key)));

/** A rectangle of the stage, from the corner of a list's group. Null inside something that has no size. */
export function getInnerArea(parentKey, area) {
  const matrix = invert(getMatrix(parentKey));
  return matrix === null ? null : getArea(matrix, area);
}

/** The rectangle of a piece on the stage. */
export function getStageBounds(key) {
  if (!key.includes(".") && getPiece(key).pieces != null && isChange()) { // a list of ours: what it is in
    const { parent } = getPiece(key);
    const inside = parent != null ? getPieceOfPath(parent) : null;
    return inside != null ? getStageBounds(inside.key) : { x: 0, y: 0, ...STAGE };
  }
  return getArea(key === ROWS ? SAME : isGameKey(key) ? getMatrix(getParentKey(key)) : getPieceMatrix(key), getBounds(getPiece(key)));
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
export function add(pieces, getListKey = getNewScope) {
  change(() => {
    const parentKey = getListKey();
    const list = getList(parentKey);
    const first = list.length;
    for (const piece of pieces) {
      if (piece.name != null) {
        piece.name = getFreeName(list, piece.name);
      }
      list.push(piece);
    }
    screen.selection = pieces.map((_, index) => getChildKey(parentKey, first + index));
  });
}

/** What is selected and ours, the front one last. */
const getSelected = () => screen.selection.filter(key => key !== ROWS && !isGameKey(key)).toSorted((a, b) => getIndex(a) - getIndex(b));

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

/** Takes ours out. A piece of the game stays in the file, and is not seen in the game any more. */
export function remove() {
  const hidden = screen.selection.filter(isGameKey).map(getGamePiece).filter(piece => piece.canChange && piece.part.cutsTo == null);
  if (hidden.length > 0) {
    change(() => hidden.forEach(piece => piece.isRemoved = true));
  }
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
  const group = isInside(getScope()) ? getPiece(getScope()) : null;
  if (group?.exceptions != null) {
    group.exceptions = group.exceptions.filter(exception => exception.piece !== name);
  }
}

/** Gives a piece another name, also where its group says what is different in a copy. */
export function rename(key, name) {
  const piece = getPiece(key);
  const group = isInside(getParentKey(key)) ? getPiece(getParentKey(key)) : null;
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

/** Where the selected pieces are now, for moveFrom(). `marked`: how far away their animation has them, where it says so. */
export const getPlaces = () => screen.selection.filter(key => getPiece(key).canChange !== false).map(key => {
  const piece = getPiece(key);
  const marked = Object.fromEntries(["x", "y"].filter(axis => isMarked(piece, axis)).map(axis => [axis, getValue(piece, axis, time.frame)]));
  return { key, x: piece.x, y: piece.y, marked };
});

/** Moves pieces some pixels of the stage away from where they were. What has marks moves only at the frame that shows. */
export function moveFrom(places, x, y) {
  for (const place of places) {
    const piece = getPiece(place.key);
    const [a, b, c, d] = (place.key === ROWS ? null : invert(getMatrix(getParentKey(place.key)))) ?? SAME;
    const right = a * x + c * y;
    const down = b * x + d * y;
    for (const [axis, by] of [["x", right], ["y", down]]) {
      if (place.marked[axis] != null) {
        setMark(piece, axis, time.frame, Math.round(place.marked[axis] + by));
      } else {
        piece[axis] = piece.type === "game" ? place[axis] + by : Math.round(place[axis] + by);
      }
    }
  }
}

/** Makes a piece fill a rectangle of the stage. */
export function fill(key, area) {
  const piece = getPiece(key);
  const inner = getInnerArea(getParentKey(key), area);
  if (inner === null) {
    return;
  }
  if (piece.type === "game") {
    piece.bounds = inner;
  } else {
    Object.assign(piece, { x: Math.round(inner.x), y: Math.round(inner.y), width: Math.max(1, Math.round(inner.width)), height: Math.max(1, Math.round(inner.height)) });
  }
}

/** The list of ours inside a piece of the game: a new one when there is none yet. */
export function getListInside(piece) {
  const { add } = screen.content;
  const index = add.findIndex(added => added.parent != null && getPieceOfPath(added.parent)?.part.clip === piece.part.clip);
  return `a${index >= 0 ? index : add.push({ parent: piece.path, pieces: [] }) - 1}`;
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
  if (screen.selection.length !== 1 || getSelected().length === 0) {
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
