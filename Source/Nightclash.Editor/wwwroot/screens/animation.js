// The animations of our pieces: what a piece looks like at a frame, and changes to its marks. The build does the same for the game
// (AnimationFrames, PieceWriter): the two must agree.

export const FRAMES_PER_SECOND = 30;

/** What can have marks: how it is called, and what a piece without marks has. */
export const VALUES = {
  x: { label: "To the right", still: 0, step: 1 },
  y: { label: "Down", still: 0, step: 1 },
  scale: { label: "Size", still: 1, step: 0.05, min: 0 },
  rotation: { label: "Turned", still: 0, step: 1 },
  opacity: { label: "Opacity", still: 1, step: 0.05, min: 0, max: 1 },
  color: { label: "Color" },
};

export const EASES = [["steady", "at the same speed"], ["out", "slowing down"], ["in", "starting slowly"], ["hold", "with a jump"]];

export const time = {
  /** The frame the stage shows. Null while the timeline is closed: every piece stands in its own place. */
  frame: null,
  isPlaying: false,
  /** On a screen of the game nothing stops our animations: they all play over and over. */
  isEndless: false,
};

/** Whole while it plays, so it is always a frame the game has. */
export const getFrame = () => time.frame;

const EMPTY = [];
export const getMarks = (piece, name) => piece.animate?.[name] ?? EMPTY;
const getAllMarks = piece => Object.keys(VALUES).flatMap(name => getMarks(piece, name));

function getStill(piece, name) {
  if (name !== "color") {
    return VALUES[name].still;
  }
  return piece.type === "text" ? piece.color ?? "#C4C9CE" : piece.type === "fill" ? piece.color : "#FFFFFF";
}

const EASED = { out: part => 1 - (1 - part) ** 2, in: part => part * part, hold: () => 0 };

/** The value at a frame: before the first mark the first one's, after the last mark the last one's. */
export function getValue(piece, name, frame) {
  const marks = getMarks(piece, name);
  if (marks.length === 0) {
    return getStill(piece, name);
  }
  const next = marks.findIndex(mark => mark.frame > frame);
  if (next <= 0) {
    return marks.at(next).value;
  }
  const [before, after] = [marks[next - 1], marks[next]];
  const part = (frame - before.frame) / (after.frame - before.frame);
  const eased = EASED[after.ease]?.(part) ?? part;
  return name === "color" ? mixColors(before.value, after.value, eased) : before.value + (after.value - before.value) * eased;
}

const getParts = color => [1, 3, 5].map(at => parseInt(color.slice(at, at + 2), 16));

function mixColors(from, to, part) {
  const [first, last] = [getParts(from), getParts(to)];
  return `#${first.map((value, index) => Math.round(value + (last[index] - value) * part).toString(16).padStart(2, "0")).join("").toUpperCase()}`;
}

/** How many frames the animation of a piece has. */
export const getFrameCount = piece => Math.max(...getAllMarks(piece).map(mark => mark.frame)) + 1;

/** How a piece shows now, besides its place and size. `color` is null when it has no marks of its own. */
export function getShown(piece) {
  const rotation = piece.rotation ?? 0;
  if (time.frame === null || piece.animate == null) {
    return { x: 0, y: 0, scale: 1, rotation, opacity: 1, color: null };
  }
  const isRepeated = time.isPlaying && (piece.animate.repeats || time.isEndless);
  const frame = isRepeated ? time.frame % getFrameCount(piece) : time.frame;
  const [x, y, scale, turned, opacity] = ["x", "y", "scale", "rotation", "opacity"].map(name => getValue(piece, name, frame));
  return { x, y, scale, rotation: rotation + turned, opacity, color: getMarks(piece, "color").length > 0 ? getValue(piece, "color", frame) : null };
}

// ---- Changes ----

export const findMark = (piece, name, frame) => getMarks(piece, name).findIndex(mark => mark.frame === frame);

/** Whether a change on the stage makes a mark, and does not change the piece itself. */
export const isMarked = (piece, name) => time.frame !== null && getMarks(piece, name).length > 0;

/** Changes the mark at a frame, or makes one. */
export function setMark(piece, name, frame, value) {
  const index = findMark(piece, name, frame);
  if (index >= 0) {
    piece.animate[name][index].value = value;
    return;
  }
  piece.animate ??= {};
  const marks = piece.animate[name] ??= [];
  const next = marks.findIndex(mark => mark.frame > frame);
  marks.splice(next < 0 ? marks.length : next, 0, { frame, value });
}

/** Takes a mark out. A piece without any stands still. */
export function removeMark(piece, name, index) {
  piece.animate[name].splice(index, 1);
  if (piece.animate[name].length === 0) {
    delete piece.animate[name];
  }
  if (getAllMarks(piece).length === 0) {
    delete piece.animate;
  }
}

/** Moves a mark as far as it can go: marks stay in their order, from `first` on. */
export function moveMark(piece, name, index, frame, first) {
  const marks = piece.animate[name];
  const least = index > 0 ? marks[index - 1].frame + 1 : first;
  const most = index < marks.length - 1 ? marks[index + 1].frame - 1 : Infinity;
  marks[index].frame = Math.min(most, Math.max(least, frame));
}

/** Where the marks of a piece are, for moveAllMarks(). */
export const getMarkFrames = piece => getAllMarks(piece).map(mark => mark.frame);

/** Moves the whole animation of a piece some frames away from where it was. */
export function moveAllMarks(piece, frames, by, first) {
  const allowed = Math.max(by, first - Math.min(...frames));
  getAllMarks(piece).forEach((mark, index) => mark.frame = frames[index] + allowed);
}
