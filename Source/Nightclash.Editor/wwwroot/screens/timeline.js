import { find, make } from "../shared/dom.js";
import { colorField, numberField } from "../shared/fields.js";
import {
  EASES, FRAMES_PER_SECOND, VALUES, findMark, getMarkFrames, getMarks, getValue, moveAllMarks, moveMark, removeMark, setMark, time,
} from "./animation.js";
import { ROWS, change, getPiece, getTitle, isBanner, keep, screen, select, show, takeBack } from "./document.js";
import { isGameKey } from "./game.js";
import { getFirstFrame, getLength, getMoving, isLoopOn, onFrame, pause, play, setFrame, setLoop, setTimeShown } from "./playback.js";
import { markChosenInList } from "./stage.js";

// The timeline under the stage: a row for each piece that moves, and for the selected one a row for each value, with its marks. The rows are
// built again only when they are other rows, so a field that is being written in stays.

const NAMES = Object.keys(VALUES);
const NAMES_WIDTH = 250; // of the names at the left, as in screens.css

const panel = find("timeline");
let shape = ""; // what the rows were built for
let refreshers = []; // what changes with every frame and every mark
let lanes = []; // { element, draw }
let chosen = null; // the mark that was clicked: { key, name, index }
let chosenBox = null; // in the bar: what can be said about that mark
let head = null; // the line at the frame that shows
let isDragging = false; // a mark is being dragged: the lanes keep their width
let frames = { first: 0, count: 1 }; // what the lanes show

export const isTimelineOpen = () => time.frame !== null;

/** Opens it for a file that has something that moves, closes it for the others. */
export function startTimeline() {
  chosen = null;
  setTimeShown(isBanner() || getMoving().length > 0);
}

export function toggleTimeline() {
  setTimeShown(!isTimelineOpen());
}

/** The pieces with a row: what moves, and what is selected. */
function getRowKeys() {
  const [selected] = screen.selection;
  const keys = getMoving();
  return selected != null && screen.selection.length === 1 && selected !== ROWS && !isGameKey(selected) && !keys.includes(selected) ? [selected, ...keys.reverse()] : keys.reverse();
}

export function drawTimeline() {
  panel.hidden = !isTimelineOpen();
  if (panel.hidden) {
    shape = "";
    return;
  }
  if (chosen !== null && (screen.selection[0] !== chosen.key || getMarks(getPiece(chosen.key), chosen.name)[chosen.index] == null)) {
    chosen = null;
  }
  const keys = getRowKeys();
  const now = JSON.stringify([screen.name, screen.content.file, keys.map(key => [key, getTitle(getPiece(key))]), screen.selection]);
  if (now !== shape) {
    shape = now;
    build(keys);
  }
  const first = getFirstFrame();
  if (!isDragging) {
    frames = { first, count: Math.max(30, Math.ceil(getLength() * 1.1), time.frame + 1) - first };
  }
  chosenBox.replaceChildren(...getChosenFields());
  for (const { element, draw } of lanes) {
    element.replaceChildren(...draw());
  }
  drawFrame();
}

/** Only what changes with the frame. */
function drawFrame() {
  if (head === null || !isTimelineOpen()) {
    return;
  }
  head.style.left = `calc(${NAMES_WIDTH}px + (100% - ${NAMES_WIDTH}px) * ${getPart(time.frame)})`;
  for (const refresh of refreshers) {
    refresh();
  }
}
onFrame(drawFrame);

/** Where a frame is in a lane, from 0 to 1: its middle. */
const getPart = frame => (frame - frames.first + 0.5) / frames.count;
const getLeft = frame => `left:${getPart(frame) * 100}%`;

function getFrameAt(event, lane) {
  const box = lane.getBoundingClientRect();
  return Math.min(frames.first + frames.count - 1, Math.max(frames.first, Math.floor(frames.first + (event.clientX - box.left) / box.width * frames.count)));
}

// ---- Building ----

function build(keys) {
  const top = panel.querySelector(".rows")?.scrollTop ?? 0;
  refreshers = [];
  lanes = [];
  head = make("div", { class: "head" });
  const selected = screen.selection.length === 1 ? screen.selection[0] : null;
  const rows = make("div", { class: "rows" }, make("div", { class: "all" },
    getRuler(), ...keys.flatMap(key => [getPieceRow(key), ...(key === selected ? NAMES.map(name => getValueRow(key, name)) : [])]), head));
  panel.replaceChildren(getBar(), rows, ...(keys.length === 0 ? [make("p", { class: "note" }, "Nothing moves yet. Select a piece of ours, and its values show here.")] : []));
  rows.scrollTop = top;
  showSelected(rows);
}

/** Scrolls to the values of the selected piece, when they are out of sight. */
function showSelected(rows) {
  const chosenRow = rows.querySelector(".what.chosen")?.parentElement;
  if (chosenRow == null) {
    return;
  }
  const height = chosenRow.offsetHeight;
  const bottom = chosenRow.offsetTop + height * (NAMES.length + 1);
  if (chosenRow.offsetTop < rows.scrollTop + height || bottom > rows.scrollTop + rows.clientHeight) {
    rows.scrollTop = chosenRow.offsetTop - height; // under the numbers of the frames
  }
}

function addField(field) {
  refreshers.push(field.refresh);
  return field.element;
}

function getBar() {
  const button = (text, title, onclick) => make("button", { title, "aria-label": title, onclick }, text);
  const playButton = button("", "Play or pause (P)", togglePlay);
  refreshers.push(() => playButton.textContent = time.isPlaying ? "❚❚ Pause" : "▶ Play");
  const seconds = make("span", { class: "note" });
  refreshers.push(() => seconds.textContent = `of ${getLength()} · ${(time.frame / FRAMES_PER_SECOND).toFixed(2)} s`);
  chosenBox = make("div", { class: "chosen-mark" });
  const loop = make("input", { type: "checkbox", checked: isLoopOn(), onchange: () => setLoop(loop.checked) });
  return make("div", { class: "bar" },
    button("⏮", "To the start (Home)", () => goTo(0)), playButton, button("‹", "One frame back (,)", () => goTo(time.frame - 1)), button("›", "One frame on (.)", () => goTo(time.frame + 1)),
    addField(numberField("Frame", () => time.frame, goTo, { min: getFirstFrame(), max: 2000 })), seconds,
    make("label", { class: "check" }, loop, "Again and again"),
    make("span", { class: "space" }), chosenBox,
    button("✕", "Close the timeline: every piece shows in its own place", toggleTimeline));
}

/** What can be said about the mark that was clicked. */
function getChosenFields() {
  if (chosen === null) {
    return [];
  }
  const { key, name, index } = chosen;
  const mark = getMarks(getPiece(key), name)[index];
  const ease = make("select", { title: "How it gets here from the mark before", "aria-label": "How it gets here", disabled: index === 0 }, ...EASES.map(([value, text]) => new Option(text, value)));
  ease.value = mark.ease ?? "steady";
  ease.onchange = () => change(() => {
    if (ease.value === "steady") {
      delete mark.ease;
    } else {
      mark.ease = ease.value;
    }
  });
  return [make("span", {}, `${VALUES[name].label}, frame ${mark.frame}: gets here`), ease, make("button", { title: "Delete", onclick: removeChosenMark }, "Remove the mark")];
}

function getRuler() {
  const lane = make("div", { class: "lane ruler", title: "Drag to see another frame" });
  lane.onpointerdown = event => {
    pause();
    goTo(getFrameAt(event, lane));
    follow(moved => goTo(getFrameAt(moved, lane)));
  };
  lanes.push({ element: lane, draw: () => {
    const LEAST = 45; // pixels between two numbers

    const perFrame = lane.clientWidth / frames.count;
    const step = [1, 2, 5, 10, 15, 30, 60, 150, 300].find(many => many * perFrame >= LEAST) ?? 600;
    const ticks = [];
    for (let frame = 0; frame < frames.first + frames.count; frame += step) {
      ticks.push(make("span", { style: getLeft(frame) }, String(frame)));
    }
    return [make("div", { class: "played", style: `left:${-frames.first / frames.count * 100}%;width:${getLength() / frames.count * 100}%` }), ...ticks];
  } });
  return make("div", { class: "line" }, make("div", { class: "what" }), lane);
}

/** A piece, with a bar from its first mark to the last one. Dragging the bar moves the whole animation. */
function getPieceRow(key) {
  const piece = () => getPiece(key);
  const lane = make("div", { class: "lane" });
  lanes.push({ element: lane, draw: () => {
    const marks = getMarkFrames(piece());
    if (marks.length === 0) {
      return [];
    }
    const [first, last] = [Math.min(...marks), Math.max(...marks)];
    const bar = make("div", { class: "span", style: `${getLeft(first)};width:${(last - first) / frames.count * 100}%`, title: "Drag to move the whole animation" });
    return [bar, ...[...new Set(marks)].map(frame => make("i", { style: getLeft(frame) }))];
  } });
  lane.onpointerdown = event => {
    pause();
    if (!event.target.matches(".span, i")) {
      goTo(getFrameAt(event, lane));
      return;
    }
    const from = getFrameAt(event, lane);
    const marks = getMarkFrames(piece());
    dragMarks(event, lane, frame => moveAllMarks(piece(), marks, frame - from, getEarliest()), from);
  };
  const isSelected = screen.selection.includes(key);
  return make("div", { class: "line piece-row" }, make("button", {
    class: isSelected ? "what chosen" : "what",
    onclick: () => {
      markChosenInList();
      select([key]);
    },
  }, getTitle(piece())), lane);
}

/** One value of the selected piece: its marks, and what it is at the frame that shows. */
function getValueRow(key, name) {
  const { label, step, min = -20000, max = 20000 } = VALUES[name];
  const piece = () => getPiece(key);
  const get = () => getValue(piece(), name, time.frame);
  const set = value => {
    pause();
    change(() => setMark(piece(), name, time.frame, value), `mark${key}${name}${time.frame}`);
  };
  const field = name === "color" ? colorField(label, get, set)
    : numberField(label, () => Number(get().toFixed(3)), set, { min, max, step, isWhole: false });
  const markButton = make("button", { class: "plain mark-button", onclick: () => {
    pause();
    const index = findMark(piece(), name, time.frame);
    change(() => index >= 0 ? removeMark(piece(), name, index) : setMark(piece(), name, time.frame, name === "color" ? get() : Number(get().toFixed(3))));
  } });
  refreshers.push(() => {
    const isMark = findMark(piece(), name, time.frame) >= 0;
    markButton.textContent = isMark ? "◆" : "◇";
    markButton.title = isMark ? "Take out the mark at this frame" : "Put a mark at this frame";
    markButton.setAttribute("aria-label", `${label}: ${markButton.title}`);
  });

  const lane = make("div", { class: "lane", title: "Double click: a mark here" });
  lanes.push({ element: lane, draw: () => getMarks(piece(), name).map((mark, index) => make("i", {
    class: chosen?.name === name && chosen.index === index ? "chosen" : "", style: getLeft(mark.frame), data: { index }, title: `Frame ${mark.frame}: ${mark.value}`,
  })) });
  lane.onpointerdown = event => {
    pause();
    const index = event.target.dataset.index;
    if (index == null) {
      goTo(getFrameAt(event, lane));
      return;
    }
    chosen = { key, name, index: Number(index) };
    goTo(getMarks(piece(), name)[index].frame);
    show();
    dragMarks(event, lane, frame => {
      moveMark(piece(), name, Number(index), frame, getEarliest());
      time.frame = getMarks(piece(), name)[index].frame; // the stage shows where the mark is
    }, time.frame);
  };
  lane.ondblclick = event => {
    const frame = getFrameAt(event, lane);
    if (event.target.dataset.index == null && findMark(piece(), name, frame) < 0) {
      change(() => setMark(piece(), name, frame, name === "color" ? getValue(piece(), name, frame) : Number(getValue(piece(), name, frame).toFixed(3))));
    }
  };
  return make("div", { class: "line" }, make("div", { class: "what value" }, addField(field), markButton), lane);
}

// ---- What the mouse and the keys do ----

const getEarliest = () => isBanner() ? -1 : 0;

export function goTo(frame) {
  pause();
  setFrame(frame);
  if (time.frame >= frames.first + frames.count) {
    show(); // the lanes have to grow
  }
}

export const togglePlay = () => time.isPlaying ? pause() : play();
export const goToEnd = () => goTo(getLength() - 1);

/** False when no mark was clicked: then the key is for the piece. */
export function removeChosenMark() {
  if (chosen === null) {
    return false;
  }
  const { key, name, index } = chosen;
  chosen = null;
  change(() => removeMark(getPiece(key), name, index));
  return true;
}

/** Runs `move` with the frame under the mouse until the button goes up. `from`: where it started. */
function dragMarks(start, lane, move, from) {
  let last = from;
  isDragging = true;
  follow(event => {
    const frame = getFrameAt(event, lane);
    if (frame !== last) {
      last = frame;
      move(frame);
      show();
    }
  }, isDone => {
    isDragging = false;
    if (!isDone) {
      takeBack();
    } else if (last !== from) {
      keep();
    } else {
      show();
    }
  });
}

/** Listens to the window: the lane's marks are drawn again while they move. */
function follow(onMove, onEnd = () => {}) {
  const stop = isDone => {
    removeEventListener("pointermove", onMove);
    removeEventListener("pointerup", onUp);
    removeEventListener("pointercancel", onCancel);
    onEnd(isDone);
  };
  const onUp = () => stop(true);
  const onCancel = () => stop(false);
  addEventListener("pointermove", onMove);
  addEventListener("pointerup", onUp);
  addEventListener("pointercancel", onCancel);
}

// A click on the stage or in the list is about a piece: Delete is for it again.
for (const id of ["view", "left"]) {
  find(id).addEventListener("pointerdown", () => {
    if (chosen !== null) {
      chosen = null;
      show();
    }
  }, true);
}
new ResizeObserver(() => isTimelineOpen() && drawTimeline()).observe(panel);
