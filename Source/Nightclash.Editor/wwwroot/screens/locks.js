import { ROWS, getParentKey, getPiece, getScreenTitle, getTitle } from "./document.js";
import { isGameKey } from "./game.js";

// Locked pieces: the mouse goes through them. Only the editor knows it, on this browser. They are kept by name, so they stay locked when the
// order changes.

const getStorage = () => `locked:${getScreenTitle()}`;
const getPath = key => isGameKey(key) || !/[.]|^\d/.test(key) ? key : `${getPath(getParentKey(key))}/${getTitle(getPiece(key))}`;
const read = () => JSON.parse(localStorage.getItem(getStorage()) ?? "[]");

export function isLocked(key) {
  return key !== ROWS && read().includes(getPath(key));
}

export function toggleLock(key) {
  const path = getPath(key);
  const locked = read();
  localStorage.setItem(getStorage(), JSON.stringify(locked.includes(path) ? locked.filter(other => other !== path) : [...locked, path]));
}
