import { find, make } from "../shared/dom.js";
import { checkField, colorField, numberField, selectField, textField } from "../shared/fields.js";
import {
  ROWS, STAGE, bring, change, duplicate, getBounds, getOrigin, getParentKey, getPiece, getTitle, getUnion, group, remove, rename, screen, ungroup,
} from "./document.js";
import { askTexture, getTextureSize } from "./textures.js";

// The panel at the right: the numbers, colors and texts of what is selected. It is built again only when something else is selected, so a field
// that is being written in stays.

const HALOS = { hud: { blur: 6, strength: 4 }, big: { blur: 10, strength: 2 } };
const TYPES = { texture: "Texture", picture: "Picture", text: "Text", box: "Box", fill: "Color", group: "Group" };

const panel = find("right");
let shape = ""; // what the panel was built for
let fields = [];

export function drawProperties() {
  const { selection, content } = screen;
  const pieces = selection.map(getPiece);
  const now = JSON.stringify([screen.name, selection, content.rows != null, pieces.map(piece => [
    piece.type, piece.repeat != null, piece.exceptions?.length, piece.halo != null, piece.texture, piece.animate != null, piece.pieces?.map(child => child.name)])]);
  if (now !== shape) {
    shape = now;
    fields = [];
    panel.replaceChildren(...(selection.length === 0 ? getScreenPanel() : selection.length > 1 ? getManyPanel() : selection[0] === ROWS ? getRowsPanel() : getPiecePanel(selection[0])));
  }
  for (const field of fields) {
    field.refresh();
  }
}

/** Puts fields in a block of two columns. */
function block(...entries) {
  fields.push(...entries);
  return make("div", { class: "fields" }, ...entries.map(entry => entry.element));
}

const button = (text, onclick, title = "") => make("button", { onclick, title }, text);
const note = text => make("p", { class: "note" }, text);

/** A number of `target()`, which can be another object after an undo. */
const number = (label, target, name, options) => numberField(label, () => target()[name] ?? 0, value => change(() => target()[name] = value, `${label}${screen.selection}`), options);

function getScreenPanel() {
  const { content } = screen;
  return [
    make("h2", {}, screen.name),
    note(`${content.file}.gfx in the game.`),
    block(checkField("The buttons have a place of their own", () => screen.content.rows != null, isOn => change(() => {
      if (isOn) {
        screen.content.rows = { x: 715, y: 884 };
        screen.selection = [ROWS];
      } else {
        delete screen.content.rows;
      }
    }))),
    note("Without it they stay in the game's menu at the left, with its title and background."),
    make("h3", {}, "Keys"),
    make("dl", { class: "keys" }, ...[
      ["Arrows", "1 pixel, with Shift 10"], ["Shift + click", "select several"], ["Double click", "into a group, Esc out"], ["Alt while dragging", "no snap"],
      ["Shift while resizing", "the same shape"], ["Ctrl + wheel", "zoom"], ["Space + drag", "move the view"], ["Ctrl + D", "duplicate"], ["Ctrl + C, X, V", "also between screens"],
      ["Ctrl + G", "group, with Shift ungroup"], ["Ctrl + ] and [", "to the front, to the back"], ["Delete", "remove"],
    ].flatMap(([keys, what]) => [make("dt", {}, keys), make("dd", {}, what)])),
  ];
}

function getRowsPanel() {
  const rows = () => screen.content.rows;
  return [make("h2", {}, "The game's buttons"), block(number("X", rows, "x"), number("Y", rows, "y")), note("The first one. The others go under it, 54 pixels apart; which ones there are is up to the mod.")];
}

function getManyPanel() {
  const pieces = () => screen.selection.map(getPiece);
  return [
    make("h2", {}, `${screen.selection.length} pieces`),
    make("h3", {}, "Line up"),
    getAlignButtons(pieces, () => getUnion(pieces().map(getBounds))),
    make("h3", {}, "Same space between"),
    make("div", { class: "buttons" }, button("Across", () => spread(pieces(), "x", "width")), button("Down", () => spread(pieces(), "y", "height"))),
    make("h3", {}, "Pieces"),
    make("div", { class: "buttons" }, button("Group", group, "Ctrl+G"), button("Duplicate", duplicate, "Ctrl+D"), button("Remove", remove, "Delete")),
  ];
}

/** Buttons that put pieces at the edges or the middle of `getArea()`. */
function getAlignButtons(getPieces, getArea) {
  const align = (axis, size, part) => change(() => {
    const area = getArea();
    for (const piece of getPieces()) {
      const bounds = getBounds(piece);
      piece[axis] += Math.round(area[axis] + (area[size] - bounds[size]) * part - bounds[axis]);
    }
  });
  return make("div", { class: "buttons" },
    button("Left", () => align("x", "width", 0)), button("Center", () => align("x", "width", 0.5)), button("Right", () => align("x", "width", 1)),
    button("Top", () => align("y", "height", 0)), button("Middle", () => align("y", "height", 0.5)), button("Bottom", () => align("y", "height", 1)));
}

/** Moves the pieces between the first and the last one so that the space between them is the same. */
function spread(pieces, axis, size) {
  const sorted = pieces.toSorted((a, b) => getBounds(a)[axis] - getBounds(b)[axis]);
  const area = getUnion(sorted.map(getBounds));
  const space = (area[size] - sorted.reduce((sum, piece) => sum + getBounds(piece)[size], 0)) / (sorted.length - 1);
  change(() => {
    let place = area[axis];
    for (const piece of sorted) {
      const bounds = getBounds(piece);
      piece[axis] += Math.round(place - bounds[axis]);
      place += bounds[size] + space;
    }
  });
}

function getPiecePanel(key) {
  const piece = () => getPiece(key);
  const { type, animate } = piece();
  const inGroup = getParentKey(key) !== "";
  const cleanName = name => name.replace(/[^A-Za-z0-9_]/g, "").replace(/^[^A-Za-z]+/, "").replace(/^[a-z]/, letter => letter.toUpperCase());
  const place = [number("X", piece, "x"), number("Y", piece, "y")];
  if (type !== "group") {
    place.push(number("Width", piece, "width", { min: 1 }), number("Height", piece, "height", { min: 1 }));
  }
  return [
    make("h2", {}, TYPES[type]),
    block(textField("Name", () => piece().name ?? "", name => change(() => rename(key, cleanName(name)), `name${key}`), { placeholder: "none: the mod does not touch it" })),
    make("h3", {}, inGroup ? `Place in ${getTitle(getPiece(getParentKey(key)))}` : "Place"),
    block(...place),
    make("h3", {}, "On the stage"),
    getAlignButtons(() => [piece()], () => {
      const origin = getOrigin(getParentKey(key));
      return { x: -origin.x, y: -origin.y, ...STAGE };
    }),
    ...{ texture: getTextureFields, text: getTextFields, fill: getFillFields, group: getGroupFields, picture: getPictureFields, box: () => [] }[type](piece, key),
    ...(animate != null ? [make("h3", {}, "Animation"), note("It moves in the game. The editor keeps its marks, but cannot show or change them yet.")] : []),
    make("h3", {}, "Piece"),
    make("div", { class: "buttons" }, button("Forward", () => bring(1), "Ctrl+]"), button("Back", () => bring(-1), "Ctrl+["), button("Duplicate", duplicate, "Ctrl+D"),
      type === "group" ? button("Ungroup", ungroup, "Ctrl+Shift+G") : button("Group", group, "Ctrl+G"), button("Remove", remove, "Delete")),
  ];
}

const getOpacity = piece => numberField("Opacity", () => piece().opacity ?? 1, value => change(() => {
  if (value === 1) {
    delete piece().opacity;
  } else {
    piece().opacity = value;
  }
}, `opacity${screen.selection}`), { min: 0, max: 1, step: 0.05 });

function getTextureFields(piece, key) {
  const size = getTextureSize(piece().texture);
  return [
    make("h3", {}, "Texture"),
    make("img", { class: "preview", src: `gallery/textures/${piece().texture}.png`, alt: "" }),
    note(size != null ? `${piece().texture}, ${size.width} x ${size.height}` : `${piece().texture}: the game has no such texture`),
    make("div", { class: "buttons" }, button("Change...", () => askTexture(key)),
      size != null ? button("Its own size", () => change(() => Object.assign(piece(), { width: size.width, height: size.height }))) : null),
    block(getOpacity(piece)),
  ];
}

const getPictureFields = () => [note("A place for an icon. Which one is up to the mod; the portrait here is only an example.")];

const getFillFields = piece => [make("h3", {}, "Color"), block(colorField("Color", () => piece().color, color => change(() => piece().color = color, `color${screen.selection}`)), getOpacity(piece))];

function getTextFields(piece, key) {
  const tag = name => `${name}${key}`;
  const setText = (name, text) => change(() => {
    if (text === "") {
      delete piece()[name];
    } else {
      piece()[name] = text;
    }
  }, tag(name));
  const halo = () => piece().halo;
  return [
    make("h3", {}, "Letters"),
    block(
      number("Size", piece, "size", { min: 1, max: 1000 }),
      selectField("Side", [["left", "Left"], ["center", "Center"], ["right", "Right"]], () => piece().align ?? "left", align => change(() => piece().align = align)),
      colorField("Color", () => piece().color ?? "#C4C9CE", color => change(() => piece().color = color, tag("color"))),
      selectField("Black halo", [["none", "None"], ["hud", "As on the combat screen"], ["big", "As in the big texts"], ["own", "Other"]], () => {
        const { blur, strength } = halo() ?? {};
        return halo() == null ? "none" : Object.keys(HALOS).find(name => HALOS[name].blur === blur && HALOS[name].strength === strength) ?? "own";
      }, choice => change(() => {
        if (choice === "none") {
          delete piece().halo;
        } else {
          piece().halo = { ...(HALOS[choice] ?? halo() ?? HALOS.hud) };
        }
      }), { wide: true }),
      ...(halo() != null ? [number("Halo's reach", halo, "blur", { min: 1, max: 100 }), number("Halo's strength", halo, "strength", { min: 1, max: 20 })] : [])),
    make("h3", {}, "What it says"),
    block(
      textField("Always (goes into the game)", () => piece().text ?? "", text => setText("text", text), { lines: 2, placeholder: "empty: the mod writes it" }),
      textField("Example (only here)", () => piece().sample ?? "", text => setText("sample", text), { lines: 3, placeholder: "what the mod will write" })),
    note("An orange frame means it does not fit: the game cuts what is outside."),
  ];
}

function getGroupFields(piece, key) {
  const repeat = () => piece().repeat;
  const texts = piece().pieces.filter(child => child.type === "text" && child.name != null && child.animate == null).map(child => [child.name, child.name]);
  const parts = [
    make("h3", {}, "Copies"),
    block(checkField("Repeat it", () => repeat() != null, isOn => change(() => {
      if (isOn) {
        const { height } = getBounds(piece());
        piece().repeat = { count: 2, y: Math.round(height) + 10 };
      } else {
        delete piece().repeat;
        delete piece().exceptions;
      }
    }))),
  ];
  if (repeat() != null) {
    parts.push(
      block(number("How many", repeat, "count", { min: 1, max: 50 }), number("To the right", repeat, "x"), number("Down", repeat, "y")),
      make("h3", {}, "Different in one copy"),
      ...(piece().exceptions ?? []).map((_, index) => {
        const exception = () => piece().exceptions[index];
        return make("div", { class: "exception" }, block(
          number("Copy (the first is 0)", exception, "copy", { min: 0, max: 49 }),
          selectField("Text", texts, () => exception().piece, name => change(() => exception().piece = name)),
          colorField("Color", () => exception().color, color => change(() => exception().color = color, `exception${index}${key}`))),
        button("Remove", () => change(() => piece().exceptions.splice(index, 1))));
      }),
      texts.length > 0
        ? button("Add", () => change(() => (piece().exceptions ??= []).push({ copy: 0, piece: texts[0][0], color: "#E6C874" })))
        : note("A text with a name in the group can have another color in one copy."));
  }
  parts.push(note("Double click it on the stage to work on what is inside."));
  return parts;
}
