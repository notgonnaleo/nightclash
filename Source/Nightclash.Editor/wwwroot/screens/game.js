import { SAME, getArea, multiply } from "../shared/matrix.js";
import { screen } from "./document.js";

// The game's own screen under our changes (GameScreen in Nightclash.Gfx). Its pieces are a tree: a clip has pieces of its own, and the same clip can
// be in several places. A piece is known by its key, "g/ItemList/Item_0_0", which is the path our files write, after "g/". "#3" in a key is a
// piece no path tells from another one: it shows, but cannot be changed.

export const GAME = "g";
export const isGameKey = key => key === GAME || key.startsWith("g/");

let game = null;
let pieces = new Map(); // by key
let sizes = new Map(); // what each clip draws, by its number
let sizesFor = ""; // the changes they were measured with

export const getGame = () => game;

export function setGame(gameScreen) {
  game = gameScreen;
  pieces = new Map();
  sizes = new Map();
  sizesFor = "";
}

const getParts = clip => clip === 0 ? game.parts : game.clips[clip] ?? [];

/** The pieces of a clip, or of the screen for "g", the last one in front. */
export function getGamePieces(parentKey) {
  if (game === null) {
    return [];
  }
  const clip = parentKey === GAME ? 0 : getGamePiece(parentKey)?.part.clip;
  return clip == null ? [] : getParts(clip).map((part, index) => {
    const key = `${parentKey}/${part.piece ?? `#${index}`}`;
    if (!pieces.has(key)) {
      pieces.set(key, new GamePiece(key, part, clip));
    }
    return pieces.get(key);
  });
}

/** Null when there is no such piece. */
export function getGamePiece(key) {
  if (!pieces.has(key)) {
    const end = key.lastIndexOf("/");
    if (end <= 0) {
      return null;
    }
    const parentKey = key.slice(0, end);
    if (parentKey !== GAME && getGamePiece(parentKey) === null) {
      return null;
    }
    getGamePieces(parentKey);
  }
  return pieces.get(key) ?? null;
}

/** A piece by the path in a file, where "[18]" can also stand for a piece with a name. Null when the game has none. */
export function getPieceOfPath(path) {
  let key = GAME;
  for (const step of path.split("/")) {
    const inside = getGamePieces(key);
    const found = inside.find(piece => piece.part.piece === step) ?? inside.find(piece => `[${piece.part.depth}]` === step);
    if (found == null) {
      return null;
    }
    key = found.key;
  }
  return pieces.get(key);
}

/** What `piece.id` is for each change of the file. */
export function getChanges() {
  return new Map(screen.content.change.map(change => [getPieceOfPath(change.piece)?.id, change]));
}

/** Where the corner of a clip is on the stage, and how large it is there. */
export function getGameMatrix(key) {
  let matrix = SAME;
  for (let piece = getGamePiece(key); piece !== null; piece = getGamePiece(piece.parentKey)) {
    matrix = multiply(piece.matrix, matrix);
  }
  return matrix;
}

/** In how many places of the screen a clip is. */
export function getPlaceCount(clip) {
  const parents = new Map();
  for (const [id, parts] of [[0, game.parts], ...Object.entries(game.clips)]) {
    for (const part of parts) {
      if (part.clip != null) {
        parents.set(part.clip, [...(parents.get(part.clip) ?? []), Number(id)]);
      }
    }
  }
  const count = id => id === 0 ? 1 : (parents.get(id) ?? []).reduce((sum, parent) => sum + count(parent), 0);
  return count(clip);
}

const getUnion = areas => {
  const seen = areas.filter(area => area.width > 0 && area.height > 0);
  if (seen.length === 0) {
    return { x: 0, y: 0, width: 0, height: 0 };
  }
  const x = Math.min(...seen.map(area => area.x));
  const y = Math.min(...seen.map(area => area.y));
  return { x, y, width: Math.max(...seen.map(area => area.x + area.width)) - x, height: Math.max(...seen.map(area => area.y + area.height)) - y };
};

function cut(area, by) {
  const x = Math.max(area.x, by.x);
  const y = Math.max(area.y, by.y);
  return { x, y, width: Math.max(0, Math.min(area.x + area.width, by.x + by.width) - x), height: Math.max(0, Math.min(area.y + area.height, by.y + by.height) - y) };
}

/** The rectangle of what a clip draws while it rests, from its own corner. */
function getClipArea(clip, changes) {
  if (!sizes.has(clip)) {
    sizes.set(clip, { x: 0, y: 0, width: 0, height: 0 });
    const parts = getParts(clip);
    const getPartArea = part => {
      const change = changes.get(getId(clip, part));
      return getArea(getMatrix(part, change), part.clip != null ? getClipArea(part.clip, changes) : { x: part.left, y: part.top, width: part.width, height: part.height });
    };
    const masks = parts.filter(part => part.cutsTo != null && part.isShown);
    sizes.set(clip, getUnion(parts.filter(part => part.isShown && part.cutsTo == null).map(part => {
      const mask = masks.find(other => other.depth < part.depth && other.cutsTo >= part.depth);
      return mask != null ? cut(getPartArea(part), getPartArea(mask)) : getPartArea(part);
    })));
  }
  return sizes.get(clip);
}

const getId = (clip, part) => `${clip}:${part.depth}:${part.piece}`;

/** How wide or high a piece is: 1 = as it was drawn. Not turned, it can also be mirrored: less than 0. */
const getScale = (along, across) => across === 0 ? along : Math.hypot(along, across);

/** How a piece of the game is stretched, turned and moved, with our change to it if there is one. */
export function getMatrix(part, change) {
  if (change == null) {
    return part.matrix;
  }
  const [a, b, c, d, x, y] = part.matrix;
  const wide = change.scaleX != null ? change.scaleX / getScale(a, b) : 1;
  const high = change.scaleY != null ? change.scaleY / getScale(d, c) : 1;
  return [a * wide, b * wide, c * high, d * high, change.x ?? x, change.y ?? y];
}

/** A piece of the game in one of its places. Setting something writes it in our file, or takes it out when it is what the game has. */
class GamePiece {
  type = "game";

  constructor(key, part, clip) {
    this.key = key;
    this.part = part;
    /** The same for every place this piece is in: a change counts for all of them. */
    this.id = getId(clip, part);
    this.clip = clip;
  }

  get parentKey() {
    return this.key.slice(0, this.key.lastIndexOf("/"));
  }

  /** What our files call it. */
  get path() {
    return this.key.slice(2);
  }

  get canChange() {
    return !this.key.includes("#");
  }

  get isTurned() {
    return this.part.matrix[1] !== 0 || this.part.matrix[2] !== 0;
  }

  get change() {
    return screen.content.change.find(change => change.piece === this.path || getPieceOfPath(change.piece)?.id === this.id);
  }

  get matrix() {
    return getMatrix(this.part, this.change);
  }

  get x() {
    return this.matrix[4];
  }

  set x(value) {
    this.#set("x", value, this.part.matrix[4]);
  }

  get y() {
    return this.matrix[5];
  }

  set y(value) {
    this.#set("y", value, this.part.matrix[5]);
  }

  get scaleX() {
    const [a, b] = this.matrix;
    return round(getScale(a, b), 4);
  }

  set scaleX(value) {
    const [a, b] = this.part.matrix;
    this.#set("scaleX", value, getScale(a, b), 4);
  }

  get scaleY() {
    const [, , c, d] = this.matrix;
    return round(getScale(d, c), 4);
  }

  set scaleY(value) {
    const [, , c, d] = this.part.matrix;
    this.#set("scaleY", value, getScale(d, c), 4);
  }

  /** Not in the game any more. */
  get isRemoved() {
    return this.change?.hidden === true;
  }

  set isRemoved(value) {
    this.#set("hidden", value, false);
  }

  /** What it draws, from its own corner. */
  get content() {
    if (this.part.clip == null) {
      return { x: this.part.left, y: this.part.top, width: this.part.width, height: this.part.height };
    }
    const now = JSON.stringify(screen.content.change);
    if (now !== sizesFor) {
      sizesFor = now;
      sizes = new Map();
    }
    return getClipArea(this.part.clip, getChanges());
  }

  /** Its rectangle, from the corner of what it is in. */
  get bounds() {
    return getArea(this.matrix, this.content);
  }

  /** Stretches and moves it so that it fills a rectangle. */
  set bounds({ x, y, width, height }) {
    const { content, bounds } = this;
    if (width !== bounds.width) {
      this.scaleX *= width / bounds.width;
    }
    if (height !== bounds.height) {
      this.scaleY *= height / bounds.height;
    }
    const [a, , , d] = this.matrix;
    this.x = x - Math.min(a * content.x, a * (content.x + content.width));
    this.y = y - Math.min(d * content.y, d * (content.y + content.height));
  }

  /** Takes all our changes out. */
  reset() {
    screen.content.change = screen.content.change.filter(change => change !== this.change);
  }

  #set(name, value, original, digits = 2) {
    const { change } = this;
    const wanted = typeof value === "number" ? round(value, digits) : value;
    const isOriginal = typeof value === "number" ? Math.abs(wanted - original) < 0.6 * 10 ** -digits : value === original;
    if (!isOriginal) {
      if (change != null) {
        change[name] = wanted;
      } else {
        screen.content.change.push({ piece: this.path, [name]: wanted });
      }
    } else if (change != null) {
      delete change[name];
      if (Object.keys(change).length === 1) { // only which piece it is
        screen.content.change = screen.content.change.filter(other => other !== change);
      }
    }
  }
}

const round = (value, digits) => Number(value.toFixed(digits));
