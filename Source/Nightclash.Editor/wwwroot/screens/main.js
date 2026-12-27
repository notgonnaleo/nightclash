import { ask, askText } from "../shared/ask.js";
import { find, isWriting } from "../shared/dom.js";
import { createScreen, getScreen, getScreenNames, updateScreen } from "./api.js";
import {
  add, bring, canRedo, canUndo, change, copy, duplicate, getOrigin, getScope, group, isChanged, markSaved, move, onChange, open, paste, redo, remove, screen,
  select, show, undo, ungroup,
} from "./document.js";
import { drawPieceList } from "./piece-list.js";
import { drawProperties } from "./properties.js";
import { drawStage, fit, getMiddle, markChosenInList, zoomBy } from "./stage.js";
import { openTab, showTextures } from "./textures.js";

// Starts the editor: the buttons at the top, the keys, opening and saving.

let isAsking = false; // a question about the file is open

// ---- The bar at the top ----

function drawBar() {
  const changed = isChanged();
  document.title = `${changed ? "• " : ""}${screen.name} - Nightclash UI editor`;
  find("save").disabled = !changed;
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
  const { status, body } = await getScreenNames();
  if (status !== 200) {
    say(body.message, true);
    return [];
  }
  find("screen").replaceChildren(...body.map(name => new Option(name, name)));
  return body;
}

async function openScreen(name) {
  const { status, body } = await getScreen(name);
  if (status !== 200) {
    say(body.message, true);
    find("screen").value = screen.name;
    return;
  }
  open(body);
  find("screen").value = name;
  history.replaceState(null, "", `#${name}`);
  say("");
}

/** True when what was not saved can go: it was saved now, or the person does not want it. */
async function canLeave() {
  if (!isChanged()) {
    return true;
  }
  const answer = await ask("Save first?", `"${screen.name}" has changes that are not saved.`, ["Cancel", "Throw them away", "Save"]);
  return answer === "Throw them away" || (answer === "Save" && await save());
}

async function save() {
  const { name } = screen;
  const text = JSON.stringify(screen.content);
  let { status, body } = await updateScreen(name, screen.version, screen.content);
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
    const text = JSON.stringify(screen.content);
    const { status, body } = await updateScreen(screen.name, latest.body.version, screen.content);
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
    open(body);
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
find("backdrop").onchange = () => find("stage").className = find("backdrop").value;
find("tab-pieces").onclick = () => openTab("pieces");
find("tab-textures").onclick = () => openTab("textures");
find("screen").onchange = async () => {
  const name = find("screen").value;
  if (await canLeave()) {
    await openScreen(name);
  } else {
    find("screen").value = screen.name;
  }
};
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
    const origin = getOrigin(getScope());
    const middle = getMiddle();
    const x = Math.round(middle.x - rest.width / 2 - origin.x);
    const y = Math.round(middle.y - rest.height / 2 - origin.y);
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
    a: () => select(screen.content.pieces.map((_, index) => String(index))),
    0: fit, "]": () => bring(1, event.shiftKey), "[": () => bring(-1, event.shiftKey),
  };
  const step = event.shiftKey ? 10 : 1;
  const alone = {
    delete: remove, backspace: remove,
    escape: () => {
      const scope = getScope();
      markChosenInList();
      select(scope !== "" ? [scope] : []);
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
    change(() => move(x, y), `nudge${screen.selection}`);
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
onChange(drawProperties);
onChange(drawBar);
find("stage").className = find("backdrop").value;
showTextures();
document.fonts.ready.then(drawStage); // the letters came: which texts do not fit may change
const names = await listScreens();
if (names.length > 0) {
  const wanted = location.hash.slice(1);
  await openScreen(names.includes(wanted) ? wanted : names[0]);
}
fit();
setInterval(lookForOutsideChange, 3000);
addEventListener("focus", lookForOutsideChange);
