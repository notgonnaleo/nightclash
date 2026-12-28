import { screen } from "./document.js";
import { GAME, getGame, getGamePiece, getGamePieces } from "./game.js";
import { MARK_COLORS, RARE_PIECES } from "./game-names.js";

// Which of the game's pieces the editor shows. A screen has more pieces than the game ever shows together, so each one can be put away here. Only
// the editor knows it, on this browser.

const getStorage = () => `view:${getGame().file}`;
let shownFor = "";
let choices = {}; // key: true or false, for what is not as usual

function read() {
  if (shownFor !== getStorage()) {
    shownFor = getStorage();
    choices = JSON.parse(localStorage.getItem(shownFor) ?? "{}");
  }
  return choices;
}

function write() {
  localStorage.setItem(getStorage(), JSON.stringify(choices));
}

/** Whether a piece shows when nobody chose: when the game has it there while nothing happens. */
function isUsual({ part, parentKey }) {
  const isRare = parentKey === GAME && RARE_PIECES[getGame().file]?.test(part.piece);
  const isMark = part.outlines?.every(outline => MARK_COLORS.test(outline.color));
  return part.isShown && !isRare && !isMark;
}

export const isInView = piece => read()[piece.key] ?? isUsual(piece);

/** Whether it is on the stage: what is selected always is. */
export const isDrawn = piece => (isInView(piece) && !piece.isRemoved) || isSelected(piece);

const isSelected = piece => screen.selection.some(key => key === piece.key || key.startsWith(`${piece.key}/`));

export function setInView(piece, isOn) {
  read();
  if (isOn === isUsual(piece)) {
    delete choices[piece.key];
  } else {
    choices[piece.key] = isOn;
  }
  write();
}

/** Puts away all that is not the piece, what it is in or what is in it. */
export function showOnly(piece) {
  for (let one = piece; one !== null; one = getGamePiece(one.parentKey)) {
    for (const other of getGamePieces(one.parentKey)) {
      setInView(other, other === one);
    }
  }
}

/** Forgets every choice. */
export function showUsual() {
  read();
  choices = {};
  write();
}

export const isUsualView = () => Object.keys(read()).length === 0;

/** Changes when something else has to be drawn. */
export const getViewState = () => JSON.stringify([getGame()?.file, getGame() === null ? null : read()]);
