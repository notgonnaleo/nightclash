import { FRAMES_PER_SECOND, getFrameCount, getMarkFrames, getShown, time } from "./animation.js";
import { getChildKey, getMainList, getPiece, isBanner, isChange, screen, show } from "./document.js";

// The time of the open file: which frame shows, play and pause. The timeline (timeline.js) is what the person sees of it.

const listeners = [];
let isLooping = true;

/** Runs when only the frame changed. Everything else goes through show(). */
export function onFrame(listener) {
  listeners.push(listener);
}

/** Every piece of ours that moves, with its key. */
export function getMoving() {
  const lists = isChange() ? screen.content.add.map(({ pieces }, index) => [pieces, `a${index}`]) : [[screen.content.pieces, getMainList()]];
  const walk = (pieces, parentKey) => pieces.flatMap((piece, index) => {
    const key = getChildKey(parentKey, index);
    return [...(piece.animate != null ? [key] : []), ...(piece.pieces != null ? walk(piece.pieces, key) : [])];
  });
  return lists.flatMap(([pieces, key]) => walk(pieces, key));
}

/** The first frame: a banner has one more, which the game shows before it plays it. */
export const getFirstFrame = () => Math.min(isBanner() ? -1 : 0, ...getMoving().flatMap(key => getMarkFrames(getPiece(key))));

/** How many frames there are to play, from 0. */
export const getLength = () => isBanner() ? screen.content.frames : Math.max(1, ...getMoving().map(key => getFrameCount(getPiece(key))));

export function setFrame(frame) {
  time.frame = Math.max(getFirstFrame(), Math.round(frame));
  for (const listener of listeners) {
    listener();
  }
}

export const isLoopOn = () => isLooping;
export const setLoop = isOn => isLooping = isOn;

export function play() {
  if (time.isPlaying || time.frame === null) {
    return;
  }
  const last = getLength() - 1;
  const from = time.frame < 0 || time.frame >= last ? 0 : time.frame;
  const started = performance.now();
  time.isPlaying = true;
  setFrame(from);
  const step = now => {
    if (!time.isPlaying) {
      return;
    }
    const length = getLength();
    const frame = from + Math.max(0, Math.floor((now - started) * FRAMES_PER_SECOND / 1000));
    if (frame >= length && !isLooping) {
      setFrame(length - 1);
      pause();
      return;
    }
    if (frame % length !== time.frame) {
      setFrame(frame % length);
    }
    requestAnimationFrame(step);
  };
  requestAnimationFrame(step);
}

export function pause() {
  if (time.isPlaying) {
    time.isPlaying = false;
    show();
  }
}

/** The timeline opens (on the frame where the most can be seen) or closes. */
export function setTimeShown(isShown) {
  time.isPlaying = false;
  time.isEndless = isChange();
  time.frame = isShown ? getFullestFrame() : null;
  show();
}

function getFullestFrame() {
  const pieces = getMoving().map(getPiece);
  let best = { frame: 0, seen: -1 };
  for (let frame = 0; frame < getLength(); frame++) {
    time.frame = frame;
    const seen = pieces.reduce((sum, piece) => sum + getShown(piece).opacity, 0);
    if (seen > best.seen + 0.001) {
      best = { frame, seen };
    }
  }
  return best.frame;
}
