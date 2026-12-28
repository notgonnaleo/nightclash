import { ask, askChoice, askText } from "../shared/ask.js";
import { find, isWriting, make } from "../shared/dom.js";
import { createScreen, getGameScreen, getGameScreenNames, getScreen, getScreens, updateScreen } from "./api.js";
import {
  add, bring, canRedo, canUndo, change, copy, duplicate, getFile, getInnerArea, getKeys, getMainList, getNewScope, getPiece, getPlaces, getScope, getScreenTitle, group, isBanner, isChange,
  isChanged, isInside, markSaved, moveFrom, onChange, open, paste, redo, remove, screen, select, show, undo, ungroup,
} from "./document.js";
import { getGame, getPieceOfPath } from "./game.js";
import { drawGameList } from "./game-list.js";
import { GAME_NAMES } from "./game-names.js";
import { drawPieceList } from "./piece-list.js";
import { drawProperties } from "./properties.js";
import { drawStage, fit, getMiddle, markChosenInList, zoomBy } from "./stage.js";
import { time } from "./animation.js";
import { drawTimeline, goTo, goToEnd, isTimelineOpen, removeChosenMark, startTimeline, togglePlay, toggleTimeline } from "./timeline.js";
import { openTab, showTextures } from "./textures.js";

// Starts the editor: the buttons at the top, the keys, opening and saving.

const UNSAVED = "game/"; // in the list and the address: a screen of the game without a file of ours yet

let isAsking = false; // a question about the file is open
let screens = []; // our files: { name, file, kind }

// ---- The bar at the top ----

function drawBar() {
  const changed = isChanged();
  document.title = `${changed ? "• " : ""}${getScreenTitle()} - Nightclash UI editor`;
  find("menu-choice").hidden = isChange() || isBanner();
  find("add").querySelector("[data-add=box]").hidden = isChange() || isBanner(); // its background is only in our screens
  find("save").disabled = !changed;
  find("toggle-timeline").setAttribute("aria-pressed", isTimelineOpen());
  find("undo").disabled = !canUndo();
  find("redo").disabled = !canRedo();
}

function say(text, isError = false) {
  const message = find("message");
  message.textContent = message.title = text;
  message.className = isError ? "error" : "";
}

// ---- Opening and saving ----

async function listScreens() {
  const { status, body } = await getScreens();
  if (status !== 200) {
    say(body.message, true);
    return;
  }
  screens = body;
  drawChoices();
}

/** The list at the top: our screens, our changes to the game's, and the one that is open without a file. */
function drawChoices() {
  const getGroup = (label, options) => {
    const group = make("optgroup", { label });
    group.append(...options);
    return group;
  };
  const isUnsaved = isChange() && screen.name === "";
  find("screen").replaceChildren(
    getGroup("Our screens", screens.filter(one => one.kind === "screen").map(({ name }) => new Option(name, name))),
    getGroup("Big animated texts", screens.filter(one => one.kind === "banner").map(({ name }) => new Option(name, name))),
    getGroup("Changes to the game's screens", screens.filter(one => one.kind === "change").map(({ name, file }) => new Option(`${name} (${file})`, name))),
    ...(isUnsaved ? [getGroup("Not changed yet", [new Option(screen.content.file, UNSAVED + screen.content.file)])] : []));
  find("screen").value = getAddress();
}

const getAddress = () => screen.name !== "" ? screen.name : UNSAVED + screen.content.file;

/** Opens one of our files, or "game/" and a screen of the game. False when it could not. */
async function openScreen(address) {
  const file = address.startsWith(UNSAVED) ? address.slice(UNSAVED.length) : null;
  const { status, body } = file === null ? await getScreen(address) : { status: 200, body: { name: "", version: "", content: { kind: "change", file, original: "" } } };
  let game = { status: 200, body: null };
  if (status === 200 && body.content.kind === "change") {
    game = await getGameScreen(body.content.file);
  }
  const failed = [{ status, body }, game].find(answer => answer.status !== 200);
  if (failed != null) {
    say(failed.body.message, true);
    find("screen").value = getAddress();
    return false;
  }

  if (file !== null) {
    body.content.original = game.body.original;
  }
  open(body, game.body);
  startTimeline();
  drawChoices();
  history.replaceState(null, "", `#${address}`);
  const lost = (body.content.change ?? []).map(change => change.piece).concat((body.content.add ?? []).map(added => added.parent ?? [])).flat().filter(path => getPieceOfPath(path) === null);
  if (game.body !== null && game.body.original !== body.content.original) {
    say("The game's file is not the one these changes were made for: check that everything is still in its place.", true);
  } else if (lost.length > 0) {
    say(`The game's screen has no "${lost[0]}".`, true);
  } else {
    say("");
  }
  return true;
}

/** Lets the person choose one of the game's screens. One we already change opens with our changes. */
async function openGameScreen() {
  const { status, body } = await getGameScreenNames();
  if (status !== 200 || body.length === 0) {
    say(status !== 200 ? body.message : "The game is not unpacked on this PC: start the editor with --unpacked and its folder.", true);
    return;
  }
  const file = await askChoice("The game's screens", "Search, such as status or map", body.map(name => {
    const ours = screens.filter(one => one.kind === "change" && one.file === name).map(one => one.name);
    return { value: name, text: GAME_NAMES[name] ?? name.replace(/^[\d_]+/, "").replaceAll("_", " "), note: ours.length > 0 ? `${name}, changed in ${ours.join(", ")}` : name };
  }));
  if (file !== null && await canLeave()) {
    await openScreen(screens.find(one => one.kind === "change" && one.file === file)?.name ?? UNSAVED + file);
  }
}

/** True when what was not saved can go: it was saved now, or the person does not want it. */
async function canLeave() {
  if (!isChanged()) {
    return true;
  }
  const answer = await ask("Save first?", `"${getScreenTitle()}" has changes that are not saved.`, ["Cancel", "Throw them away", "Save"]);
  return answer === "Throw them away" || (answer === "Save" && await save());
}

async function save() {
  if (screen.name === "") {
    return saveNew();
  }
  const { name } = screen;
  const text = JSON.stringify(getFile());
  let { status, body } = await updateScreen(name, screen.version, getFile());
  if (status === 409) {
    status = await askAboutOutsideChange();
    if (status !== 200) {
      return false;
    }
    return !isChanged();
  }
  if (status !== 200) {
    say(`Not saved: ${body.message}`, true);
    return false;
  }
  markSaved(body.version, text);
  say(`Saved at ${new Date().toLocaleTimeString()}. F5 in Visual Studio takes it to the game.`);
  return true;
}

/** Asks for a name and makes the file, the first time changes to a screen of the game are saved. */
async function saveNew() {
  isAsking = true;
  try {
    const name = await askText("Save the changes", `The first changes to ${screen.content.file}. A name for their file: small letters, digits and "-", such as match-clock.`, "Save");
    if (name === null) {
      return false;
    }
    const text = JSON.stringify(getFile());
    const { status, body } = await createScreen(name, getFile());
    if (status !== 200) {
      say(`Not saved: ${body.message}`, true);
      return false;
    }
    screen.name = name;
    markSaved(body.version, text);
    history.replaceState(null, "", `#${name}`);
    await listScreens();
    say(`Saved as ${name}. F5 in Visual Studio takes it to the game.`);
    return true;
  } finally {
    isAsking = false;
  }
}

/** The file is not the one that was opened. Gives 200 when one of the two was kept. */
async function askAboutOutsideChange() {
  isAsking = true;
  try {
    const answer = await ask("The file changed", `"${screen.name}" was changed outside the editor, and you have changes too. Which one stays?`, ["Cancel", "The file's", "Mine"]);
    if (answer === "The file's") {
      await openScreen(screen.name);
      return 200;
    }
    if (answer !== "Mine") {
      return 409;
    }
    const latest = await getScreen(screen.name);
    if (latest.status !== 200) {
      say(latest.body.message, true);
      return latest.status;
    }
    const text = JSON.stringify(getFile());
    const { status, body } = await updateScreen(screen.name, latest.body.version, getFile());
    if (status === 200) {
      markSaved(body.version, text);
      say("Saved over the other one.");
    } else {
      say(`Not saved: ${body.message}`, true);
    }
    return status;
  } finally {
    isAsking = false;
  }
}

/** Shows what somebody else wrote in the file (Claude, git), when nothing here would be lost. With changes here, saving asks. */
async function lookForOutsideChange() {
  if (document.hidden || isAsking || isChanged() || screen.name === "") {
    return;
  }
  const { name, version } = screen;
  const { status, body } = await getScreen(name);
  if (status === 200 && screen.name === name && screen.version === version && body.version !== version && !isChanged()) {
    open(body, getGame());
    say("The file changed outside the editor: this is the new one.");
  }
}

find("save").onclick = save;
find("undo").onclick = undo;
find("redo").onclick = redo;
find("zoom-in").onclick = () => zoomBy(1.25);
find("zoom-out").onclick = () => zoomBy(0.8);
find("zoom-fit").onclick = fit;
find("menu").onchange = show;
find("toggle-timeline").onclick = toggleTimeline;
find("backdrop").onchange = () => find("stage").className = find("backdrop").value;
find("tab-pieces").onclick = () => openTab("pieces");
find("tab-textures").onclick = () => openTab("textures");
find("screen").onchange = async () => {
  const name = find("screen").value;
  if (await canLeave()) {
    await openScreen(name);
  } else {
    find("screen").value = getAddress();
  }
};
find("game-screens").onclick = openGameScreen;
find("new-screen").onclick = async () => {
  if (!await canLeave()) {
    return;
  }
  const name = await askText("New screen", "Its name: small letters, digits and \"-\", such as match-found.", "Create");
  if (name === null) {
    return;
  }
  const { status, body } = await createScreen(name);
  if (status !== 200) {
    say(body.message, true);
    return;
  }
  await listScreens();
  await openScreen(name);
};

// ---- New pieces ----

const NEW_PIECES = {
  text: { type: "text", name: "Text1", width: 400, height: 50, size: 30, color: "#E8E2D0", sample: "Text" },
  picture: { type: "picture", name: "Picture1", width: 120, height: 120 },
  box: { type: "box", width: 500, height: 300 },
  fill: { type: "fill", width: 300, height: 200, color: "#1B2740" },
};

for (const button of find("add").children) {
  button.onclick = () => {
    const { type, name, ...rest } = NEW_PIECES[button.dataset.add];
    const middle = getInnerArea(getNewScope(), { ...getMiddle(), width: 0, height: 0 }) ?? { x: 0, y: 0 };
    const x = Math.round(middle.x - rest.width / 2);
    const y = Math.round(middle.y - rest.height / 2);
    add([{ type, ...(name != null ? { name } : {}), x, y, ...rest }]);
  };
}

// ---- Keys ----

addEventListener("keydown", event => {
  const hasControl = event.ctrlKey || event.metaKey;
  const key = event.key.toLowerCase();
  if (hasControl && key === "s") {
    event.preventDefault();
    if (isChanged() && !isAsking) {
      save();
    }
    return;
  }
  if (isWriting() || document.querySelector("dialog") != null) {
    return;
  }

  const withControl = {
    z: () => event.shiftKey ? redo() : undo(), y: redo, d: duplicate, c: copy, v: paste, g: () => event.shiftKey ? ungroup() : group(),
    x: () => {
      copy();
      remove();
    },
    a: () => select(getKeys(getMainList())),
    0: fit, "]": () => bring(1, event.shiftKey), "[": () => bring(-1, event.shiftKey),
  };
  const step = event.shiftKey ? 10 : 1;
  const alone = {
    delete: () => removeChosenMark() || remove(), backspace: () => removeChosenMark() || remove(),
    ...(isTimelineOpen() ? { p: togglePlay, ",": () => goTo(time.frame - 1), ".": () => goTo(time.frame + 1), home: () => goTo(0), end: goToEnd } : {}),
    escape: () => {
      const scope = getScope();
      markChosenInList();
      const { parent } = isInside(scope) ? getPiece(scope) : {};
      select(parent != null ? [getPieceOfPath(parent)?.key ?? []].flat() : isInside(scope) ? [scope] : []); // out of a list of ours: what it is in
    },
    arrowleft: () => nudge(-step, 0), arrowright: () => nudge(step, 0), arrowup: () => nudge(0, -step), arrowdown: () => nudge(0, step),
  };
  const action = (hasControl ? withControl : alone)[key];
  if (action != null && !event.altKey) {
    event.preventDefault();
    action();
  }
});

function nudge(x, y) {
  if (screen.selection.length > 0) {
    change(() => moveFrom(getPlaces(), x, y), `nudge${screen.selection}`);
  }
}

addEventListener("beforeunload", event => {
  if (isChanged()) {
    event.preventDefault();
  }
});

// ---- Start ----

onChange(drawStage);
onChange(drawPieceList);
onChange(drawGameList);
onChange(drawProperties);
onChange(drawTimeline);
onChange(drawBar);
find("stage").className = find("backdrop").value;
showTextures();
document.fonts.ready.then(drawStage); // the letters came: which texts do not fit may change
await listScreens();
if (screens.length > 0) {
  const wanted = location.hash.slice(1);
  const isKnown = wanted.startsWith(UNSAVED) || screens.some(({ name }) => name === wanted);
  if (!isKnown || !await openScreen(wanted)) {
    await openScreen(screens[0].name);
  }
}
fit();
setInterval(lookForOutsideChange, 3000);
addEventListener("focus", lookForOutsideChange);
