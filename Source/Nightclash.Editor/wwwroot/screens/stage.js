import { find, isWriting, make } from "../shared/dom.js";
import {
  ROWS, STAGE, fill, getBounds, getKeys, getList, getMainList, getMiddle as getPieceMiddle, getOwnMatrix, getParentKey, getPiece, getPieceMatrix, getPlaces, getScope, getStageBounds, getUnion,
  isBanner, isChange, isInside, keep, moveFrom, screen, select, show, takeBack, toggle,
} from "./document.js";
import { getValue, isMarked, setMark, time } from "./animation.js";
import { onFrame, pause } from "./playback.js";
import { SAME, getPlace } from "../shared/matrix.js";
import { GAME, getPieceOfPath, isGameKey } from "./game.js";
import { drawGame, getInside } from "./game-draw.js";
import { isDrawn } from "./game-view.js";
import { drawMenu, drawPieces, updateShown } from "./draw.js";
import { getLines, snap } from "./snap.js";
import { isLocked } from "./locks.js";

// The 1920x1080 stage: shows the screen, and selects, drags and resizes its pieces. #stage is made larger or smaller as a whole; #overlay, with
// the frames and handles, is not, so they are always as easy to grab. The game's own screen (#game) is behind our pieces (#ours).

const HANDLES = ["nw", "n", "ne", "e", "se", "s", "sw", "w"];

const view = find("view");
const stage = find("stage");
const ours = find("ours");
const overlay = find("overlay");
let zoom = 0.5;
let isFit = true;
let margin = { x: 0, y: 0 }; // around the stage, in pixels of the window
let guides = []; // the lines the dragged piece is on
let frame = null; // the rectangle being drawn to select what is in it
let lastClick = null;
let isMovingView = false; // the space bar is down
let wasChosenInList = false; // the selection may be under other pieces: it can be dragged from anywhere on it

export function markChosenInList() {
  wasChosenInList = true;
}

// ---- Showing ----

export function drawStage() {
  const { content, selection } = screen;
  drawGame(find("game"));
  const menu = !isChange() && !isBanner() && (find("menu").checked || content.rows) ? drawMenu(content.rows) : [];
  const pieces = drawPieces(getList(getMainList()), getMainList(), selection);
  ours.replaceChildren(...(content.rows ? [...pieces, ...menu] : [...menu, ...pieces])); // buttons with a place of their own are in front
  for (const [index, { parent, pieces: inside }] of (content.add ?? []).entries()) {
    for (const place of parent != null ? getInside(getPieceOfPath(parent)?.part.clip) : []) {
      place.replaceChildren(...drawPieces(inside, `a${index}`, selection));
    }
  }
  for (const text of stage.querySelectorAll(".piece.text")) {
    text.classList.toggle("cut", text.firstChild.scrollHeight > text.clientHeight + 1 || text.firstChild.scrollWidth > text.clientWidth + 1);
  }
  drawOverlay();
}

/** Only what moves, when nothing but the frame changed. */
function drawFrame() {
  for (const element of stage.querySelectorAll("[data-key]")) {
    const { key } = element.dataset;
    const piece = key === ROWS || isGameKey(key) ? null : getPiece(key);
    if (piece?.animate != null) {
      updateShown(element, piece);
    }
  }
  drawOverlay();
}
onFrame(drawFrame);

function drawOverlay() {
  const place = ({ x, y, width, height }) => `left:${x * zoom}px;top:${y * zoom}px;width:${width * zoom}px;height:${height * zoom}px`;
  const { selection } = screen;
  const parts = time.isPlaying ? [] : selection.map(key => make("div", { class: "chosen", style: isOurs(key) ? getTurnedPlace(key) : place(getStageBounds(key)) }));
  if (parts.length === 1 && canResize(selection[0])) {
    parts[0].append(...HANDLES.map(side => make("i", { class: side, data: { handle: side } })));
  }
  if (parts.length === 1 && canTurn(selection[0])) {
    parts[0].append(make("i", { class: "turn", title: "Turn it. Shift: 15 degrees at a time", data: { handle: "turn" } }));
  }
  if (isInside(getScope())) {
    parts.push(make("div", { class: "scope", style: place(getStageBounds(getScope())) }));
  }
  for (const { axis, line } of guides) {
    parts.push(make("div", { class: `guide ${axis}`, style: axis === "x" ? `left:${line * zoom}px` : `top:${line * zoom}px` }));
  }
  if (frame != null) {
    parts.push(make("div", { class: "marquee", style: place(frame) }));
  }
  overlay.replaceChildren(...parts);
}

const isOurs = key => key !== ROWS && !isGameKey(key);

/** The frame of a piece of ours, turned as the piece is. */
function getTurnedPlace(key) {
  const matrix = getPieceMatrix(key);
  const { x, y, width, height } = getBounds(getPiece(key));
  const corner = getPlace(matrix, { x, y });
  const [a, b, c, d] = matrix;
  return `left:${corner.x * zoom}px;top:${corner.y * zoom}px;width:${width * Math.hypot(a, b) * zoom}px;height:${height * Math.hypot(c, d) * zoom}px;`
    + `transform-origin:0 0;transform:rotate(${Math.atan2(b, a)}rad)`;
}

const canTurn = key => isOurs(key) && !isLocked(key) && getPiece(key).repeat == null;

/** A piece that is turned, or that its animation moves away from its own size and place, is resized with the numbers at the right. */
function canResize(key) {
  if (key === ROWS || isLocked(key) || (isOurs(key) && (getOwnMatrix(getPiece(key)) !== SAME || Math.abs(getPieceMatrix(key)[1]) > 0.001))) {
    return false;
  }
  const piece = getPiece(key);
  return piece.type === "game" ? piece.canChange && !piece.isTurned && piece.bounds.width > 0 && piece.bounds.height > 0 : piece.type !== "group";
}

/** Pieces no path leads to stay where the game has them. */
const canMove = key => !isLocked(key) && (!isGameKey(key) || getPiece(key).canChange);

// ---- Zoom ----

function setZoom(value, point = { x: view.clientWidth / 2, y: view.clientHeight / 2 }) {
  const LEAST = 120;

  view.classList.toggle("fit", isFit); // everything shows: no scroll bars
  const place = { x: (view.scrollLeft + point.x - margin.x) / zoom, y: (view.scrollTop + point.y - margin.y) / zoom };
  zoom = Math.min(4, Math.max(0.1, value));
  // A stage that is smaller than the window stays in its middle.
  margin = { x: Math.max(LEAST, (view.clientWidth - STAGE.width * zoom) / 2), y: Math.max(LEAST, (view.clientHeight - STAGE.height * zoom) / 2) };
  const canvas = find("canvas");
  canvas.style.width = `${STAGE.width * zoom + 2 * margin.x}px`;
  canvas.style.height = `${STAGE.height * zoom + 2 * margin.y}px`;
  stage.style.left = overlay.style.left = `${margin.x}px`;
  stage.style.top = overlay.style.top = `${margin.y}px`;
  stage.style.transform = `scale(${zoom})`;
  view.scrollLeft = place.x * zoom + margin.x - point.x;
  view.scrollTop = place.y * zoom + margin.y - point.y;
  find("zoom-fit").textContent = `${Math.round(zoom * 100)}%`;
  drawOverlay();
}

export function zoomBy(factor, point) {
  isFit = false;
  setZoom(zoom * factor, point);
}

export function fit() {
  const SPACE = 24;

  isFit = true;
  setZoom(Math.min((view.clientWidth - 2 * SPACE) / STAGE.width, (view.clientHeight - 2 * SPACE) / STAGE.height));
  view.scrollLeft = margin.x - (view.clientWidth - STAGE.width * zoom) / 2;
  view.scrollTop = margin.y - (view.clientHeight - STAGE.height * zoom) / 2;
}

// ---- The mouse ----

/** Where on the stage the mouse is. */
export function getPoint(event) {
  const corner = stage.getBoundingClientRect();
  return { x: (event.clientX - corner.left) / zoom, y: (event.clientY - corner.top) / zoom };
}

/** Where on the stage the middle of what is seen is. */
export function getMiddle() {
  const box = view.getBoundingClientRect();
  const { x, y } = getPoint({ clientX: box.left + box.width / 2, clientY: box.top + box.height / 2 });
  return { x: Math.min(STAGE.width, Math.max(0, x)), y: Math.min(STAGE.height, Math.max(0, y)) };
}

/** The piece that has `key` in it: of the group being worked on, or else of the screen. */
function getPieceIn(scope, key) {
  if (key === ROWS) {
    return key;
  }
  const mark = isGameKey(key) ? "/" : ".";
  const list = isGameKey(key) ? GAME : isChange() ? key.split(".")[0] : "";
  const from = scope !== "" && key.startsWith(scope + mark) ? scope : list;
  const start = from === "" ? 0 : from.length + 1;
  const end = key.indexOf(mark, start);
  return end < 0 ? key : key.slice(0, end);
}

/**
 * The piece under the mouse: of the group being worked on, or else of the screen. Null for none. With Ctrl, the smallest one. Ours come before the
 * game's, which have many parts that can hardly be seen.
 */
function getKeyAt(event, scope = getScope()) {
  const keys = document.elementsFromPoint(event.clientX, event.clientY).map(element => element.closest("#stage [data-key]")?.dataset.key).filter(key => key != null);
  for (const key of [...keys.filter(one => !isGameKey(one)), ...keys.filter(isGameKey)]) {
    const found = event.ctrlKey ? key : getPieceIn(scope, key);
    if (!isLocked(found)) {
      return found;
    }
  }
  return null;
}

view.addEventListener("pointerdown", event => {
  view.focus({ preventScroll: true });
  if (event.button === 1 || (event.button === 0 && isMovingView)) {
    event.preventDefault();
    moveView(event);
    return;
  }
  if (event.button !== 0 || (event.offsetX > view.clientWidth && event.target === view)) {
    return; // the scroll bar
  }
  event.preventDefault();

  pause();
  const handle = event.target.dataset.handle;
  if (handle === "turn") {
    turn(event);
    return;
  }
  if (handle != null) {
    resize(event, handle);
    return;
  }
  const key = getKeyAt(event);
  if (event.shiftKey) {
    if (key != null) {
      toggle(key);
    } else {
      selectInFrame(event);
    }
    return;
  }

  if (isSecondClick(event) && enterGroup(event, key)) {
    return;
  }

  const point = getPoint(event);
  const isOnSelection = screen.selection.some(other => !isLocked(other) && isOver(point, getStageBounds(other)));
  if (key != null && screen.selection.includes(key)) {
    drag(event, () => select([key]));
  } else if (wasChosenInList && isOnSelection) {
    drag(event, () => selectOnStage(key));
  } else if (key != null) {
    selectOnStage(key);
    drag(event);
  } else {
    selectOnStage(null);
    selectInFrame(event);
  }
});

/** Whether this click makes a double click with the last one. The browser cannot tell: the pieces are drawn again in between. */
function isSecondClick(event) {
  const LONGEST_MS = 400;

  const isSecond = lastClick != null && event.timeStamp - lastClick.timeStamp < LONGEST_MS && !isFar(event, lastClick);
  lastClick = isSecond ? null : event;
  return isSecond;
}

/** Selects the piece under the mouse inside a group, or inside a piece of the game. False when there is none. */
function enterGroup(event, key) {
  if (key === null || key === ROWS || event.ctrlKey) {
    return false;
  }
  const inside = getKeyAt(event, key);
  if (inside === null || getParentKey(inside) !== key) {
    return false;
  }
  selectOnStage(inside);
  return true;
}

view.addEventListener("wheel", event => {
  if (event.ctrlKey) {
    event.preventDefault();
    const box = view.getBoundingClientRect();
    zoomBy(event.deltaY < 0 ? 1.15 : 1 / 1.15, { x: event.clientX - box.left, y: event.clientY - box.top });
  }
}, { passive: false });

addEventListener("keydown", event => {
  if (event.code === "Space" && !isWriting() && !document.activeElement?.matches("button")) {
    event.preventDefault();
    isMovingView = true;
    view.classList.add("moving");
  }
});
const stopMovingView = () => {
  isMovingView = false;
  view.classList.remove("moving");
};
addEventListener("keyup", event => event.code === "Space" && stopMovingView());
addEventListener("blur", stopMovingView);
new ResizeObserver(() => isFit && fit()).observe(view);

const isOver = (point, box) => point.x >= box.x && point.x <= box.x + box.width && point.y >= box.y && point.y <= box.y + box.height;

function selectOnStage(key) {
  wasChosenInList = false;
  select(key != null ? [key] : []);
}

/** Runs `onMove` until the button goes up, then `onEnd(true)`; `onEnd(false)` when the mouse was taken away from us. */
function follow(onMove, onEnd) {
  const onPointerMove = event => {
    if (event.buttons === 0) {
      stop(true); // the button went up where we could not see it
    } else {
      onMove(event);
    }
  };
  const stop = isDone => {
    removeEventListener("pointermove", onPointerMove);
    removeEventListener("pointerup", onUp);
    removeEventListener("pointercancel", onCancel);
    onEnd(isDone);
  };
  const onUp = () => stop(true);
  const onCancel = () => stop(false);
  addEventListener("pointermove", onPointerMove);
  addEventListener("pointerup", onUp);
  addEventListener("pointercancel", onCancel);
}

function moveView(start) {
  const { scrollLeft, scrollTop } = view;
  isFit = false;
  follow(event => {
    view.scrollLeft = scrollLeft - (event.clientX - start.clientX);
    view.scrollTop = scrollTop - (event.clientY - start.clientY);
  }, () => {});
}

const isFar = (event, start) => Math.hypot(event.clientX - start.clientX, event.clientY - start.clientY) > 3;

/** Moves the selection with the mouse. `onClick` runs when the mouse did not move. */
function drag(start, onClick = () => {}) {
  const keys = screen.selection.filter(canMove);
  if (keys.length !== screen.selection.length || keys.length === 0) {
    return;
  }
  const from = getPoint(start);
  const box = getUnion(keys.map(getStageBounds));
  const lines = getSnapLines(keys);
  const places = getPlaces();
  let moved = { x: 0, y: 0 };
  let hasStarted = false;
  follow(event => {
    hasStarted ||= isFar(event, start);
    if (!hasStarted) {
      return;
    }
    const point = getPoint(event);
    const wanted = { x: Math.round(point.x - from.x), y: Math.round(point.y - from.y) };
    if (event.shiftKey) { // straight
      wanted[Math.abs(wanted.x) > Math.abs(wanted.y) ? "y" : "x"] = 0;
    }
    guides = [];
    if (isSnapping(event)) {
      for (const [axis, size] of [["x", "width"], ["y", "height"]]) {
        const place = box[axis] + wanted[axis];
        const { by, line } = snap([place, place + box[size] / 2, place + box[size]], lines[axis], getReach());
        wanted[axis] = Math.round(wanted[axis] + by);
        if (line !== null) {
          guides.push({ axis, line });
        }
      }
    }
    moveFrom(places, wanted.x, wanted.y);
    moved = wanted;
    show();
  }, isDone => endChange(hasStarted, moved.x !== 0 || moved.y !== 0, isDone, onClick));
}

/** Turns the selected piece with the mouse, around its middle. */
function turn(start) {
  const STEP = 15;

  const key = screen.selection[0];
  const piece = getPiece(key);
  const middle = getPieceMiddle(piece);
  const center = getPlace(getPieceMatrix(key), { x: piece.x + middle.x, y: piece.y + middle.y });
  const getAngle = event => {
    const point = getPoint(event);
    return Math.atan2(point.y - center.y, point.x - center.x) * 180 / Math.PI;
  };
  const inMarks = isMarked(piece, "rotation");
  const before = inMarks ? getValue(piece, "rotation", time.frame) : piece.rotation ?? 0;
  let last = getAngle(start);
  let turned = 0;
  let hasStarted = false;
  follow(event => {
    hasStarted ||= isFar(event, start);
    if (!hasStarted) {
      return;
    }
    const angle = getAngle(event);
    turned += ((angle - last + 540) % 360) - 180; // the short way, so it can go around more than once
    last = angle;
    const wanted = event.shiftKey ? Math.round((before + turned) / STEP) * STEP : Math.round(before + turned);
    if (inMarks) {
      setMark(getPiece(key), "rotation", time.frame, wanted);
    } else {
      getPiece(key).rotation = ((wanted + 180) % 360 + 360) % 360 - 180;
    }
    show();
  }, isDone => endChange(hasStarted, hasStarted, isDone, () => {}));
}

function resize(start, side) {
  const key = screen.selection[0];
  const before = getStageBounds(key);
  const lines = getSnapLines([key]);
  const from = getPoint(start);
  let hasStarted = false;
  follow(event => {
    hasStarted ||= isFar(event, start);
    if (!hasStarted) {
      return;
    }
    const point = getPoint(event);
    const edges = { left: before.x, right: before.x + before.width, top: before.y, bottom: before.y + before.height };
    guides = [];
    const pull = (edge, axis, by) => {
      edges[edge] += by;
      if (isSnapping(event)) {
        const found = snap([edges[edge]], lines[axis], getReach());
        edges[edge] += found.by;
        if (found.line !== null) {
          guides.push({ axis, line: found.line });
        }
      }
      edges[edge] = Math.round(edges[edge]);
    };
    if (side.includes("w")) pull("left", "x", point.x - from.x);
    if (side.includes("e")) pull("right", "x", point.x - from.x);
    if (side.includes("n")) pull("top", "y", point.y - from.y);
    if (side.includes("s")) pull("bottom", "y", point.y - from.y);
    let width = Math.max(1, edges.right - edges.left);
    let height = Math.max(1, edges.bottom - edges.top);
    if (event.shiftKey) { // the same shape
      const scale = side === "n" || side === "s" ? height / before.height : side === "e" || side === "w" ? width / before.width
        : Math.max(width / before.width, height / before.height);
      width = Math.max(1, Math.round(before.width * scale));
      height = Math.max(1, Math.round(before.height * scale));
      guides = [];
    }
    const isWide = side.includes("w") || side.includes("e") || event.shiftKey;
    const isHigh = side.includes("n") || side.includes("s") || event.shiftKey;
    fill(key, { // a side that is not pulled stays as it is, also when it is not a whole number
      x: side.includes("w") ? before.x + before.width - width : before.x, width: isWide ? width : before.width,
      y: side.includes("n") ? before.y + before.height - height : before.y, height: isHigh ? height : before.height,
    });
    show();
  }, isDone => endChange(hasStarted, hasStarted, isDone, () => {}));
}

function endChange(hasStarted, hasChanged, isDone, onClick) {
  guides = [];
  if (!hasStarted) {
    onClick();
  } else if (!isDone) {
    takeBack();
  } else if (hasChanged) {
    keep();
  } else {
    show();
  }
}

function selectInFrame(start) {
  const from = getPoint(start);
  const parentKey = getScope();
  follow(event => {
    const point = getPoint(event);
    frame = { x: Math.min(from.x, point.x), y: Math.min(from.y, point.y), width: Math.abs(point.x - from.x), height: Math.abs(point.y - from.y) };
    drawOverlay();
  }, () => {
    const area = frame;
    frame = null;
    if (area == null) {
      return;
    }
    const isIn = box => box.x >= area.x && box.y >= area.y && box.x + box.width <= area.x + area.width && box.y + box.height <= area.y + area.height;
    select(getOthers(parentKey, []).filter(key => !isLocked(key) && isIn(getStageBounds(key))));
  });
}

const isSnapping = event => find("snap").checked && !event.altKey;
const getReach = () => 6 / zoom;

/** The pieces of a list that show, but not `keys`. */
function getOthers(parentKey, keys) {
  return getKeys(parentKey === "" ? getMainList() : parentKey).filter(key => {
    const piece = getPiece(key);
    return !keys.includes(key) && (piece.type === "game" ? piece.part.cutsTo == null && isDrawn(piece) && piece.bounds.width > 0 : !piece.hidden);
  });
}

function getSnapLines(keys) {
  const parentKey = keys[0] === ROWS ? "" : getParentKey(keys[0]);
  const others = getOthers(parentKey, keys);
  if (isInside(parentKey)) {
    others.push(...getOthers("", [getPieceIn("", parentKey)])); // a piece in a group also goes with the rest of the screen
  }
  if (screen.content.rows != null && keys[0] !== ROWS) {
    others.push(ROWS);
  }
  return getLines(others.map(getStageBounds));
}

