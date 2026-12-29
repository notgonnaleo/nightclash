import { find, make } from "../shared/dom.js";
import { checkField, colorField, numberField, selectField, textField } from "../shared/fields.js";
import {
  ROWS, STAGE, add, bring, change, duplicate, getBounds, getInnerArea, getListInside, getParentKey, getPiece, getStageBounds, getTitle, getUnion, group, isBanner, isChange, isInside, remove,
  rename, screen, select, show, ungroup,
} from "./document.js";
import { isTimelineOpen, toggleTimeline } from "./timeline.js";
import { getPieceOfPath, getPlaceCount, isGameKey } from "./game.js";
import { isUsualView, showUsual, showOnly } from "./game-view.js";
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
  const now = JSON.stringify([screen.name, content.file, selection, content.rows != null, isChange() && selection.length === 0 ? [content.change, isUsualView()] : null, pieces.map(piece => [
    piece.type, piece.isRemoved, piece.change != null, piece.repeat != null, piece.exceptions?.length, piece.halo != null, piece.texture, piece.animate != null, piece.animate?.repeats, piece.name == null, isTimelineOpen(), piece.pieces?.map(child => child.name)])]);
  if (now !== shape) {
    shape = now;
    fields = [];
    panel.replaceChildren(...(selection.length === 0 ? (isChange() ? getChangePanel() : isBanner() ? getBannerPanel() : getScreenPanel()) : selection.length > 1 ? getManyPanel() : selection[0] === ROWS ? getRowsPanel() : isGameKey(selection[0]) ? getGamePanel(selection[0]) : getPiecePanel(selection[0])));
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
    ...getKeysHelp(),
  ];
}

/** With nothing selected, for a big animated text. */
function getBannerPanel() {
  const { file, replaces } = screen.content;
  return [
    make("h2", {}, screen.name),
    note(`A big animated text, in ${file}.gfx. It takes the place of the game's ${replaces}.`),
    block(number("Frames, 30 a second", () => screen.content, "frames", { min: 1, max: 127 })),
    note("The game writes in the texts called Text_0, Text_1 and Text_2."),
    note("The sounds, and when the players can move again, are not in this file: they stay where they are when you move the marks."),
    ...getKeysHelp(),
  ];
}

/** With nothing selected, for changes to a screen of the game: what is changed so far. */
function getChangePanel() {
  const { change: changes, file } = screen.content;
  return [
    make("h2", {}, screen.name !== "" ? screen.name : "Not changed yet"),
    note(`${screen.name !== "" ? "Changes to" : "This is"} ${file}.gfx, a screen of the game.`),
    ...(isUsualView() ? [] : [make("div", { class: "buttons" }, button("Show the usual pieces again", () => {
      showUsual();
      show();
    }))]),
    make("h3", {}, "The game's pieces that are different"),
    ...(changes.length === 0 ? [note("None yet. Drag one, or press Delete to hide it in the game.")] : [make("ul", { class: "changes" }, ...changes.map(one => {
      const piece = getPieceOfPath(one.piece);
      const what = [one.hidden && "hidden", (one.x != null || one.y != null) && "moved", (one.scaleX != null || one.scaleY != null) && "another size"].filter(Boolean).join(", ");
      return make("li", {}, make("button", { class: "plain", title: one.piece, disabled: piece === null, onclick: () => select([piece.key]) }, one.piece.split("/").at(-1), make("small", {}, ` ${what}`)));
    }))]),
    note("The game shows many of its pieces only at times. The eye in the list puts one away or brings it back, only here in the editor."),
    ...getKeysHelp(),
  ];
}

function getKeysHelp() {
  return [
    make("h3", {}, "Keys"),
    make("dl", { class: "keys" }, ...[
      ["Arrows", "1 pixel, with Shift 10"], ["Shift + click", "select several"], ["Double click", "into a group, Esc out"], ["Ctrl + click", "the smallest piece there"],
      ["Alt while dragging", "no snap"],
      ["Shift while resizing", "the same shape"], ["Ctrl + wheel", "zoom"], ["Space + drag", "move the view"], ["Ctrl + D", "duplicate"], ["Ctrl + C, X, V", "also between screens"],
      ["Ctrl + G", "group, with Shift ungroup"], ["Ctrl + ] and [", "to the front, to the back"], ["Delete", "remove"], ["P", "play, pause"], ["Comma, full stop", "one frame back, on"],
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

/** A piece of the game. */
function getGamePanel(key) {
  const piece = () => getPiece(key);
  const { part, canChange, isTurned, isRemoved } = piece();
  const what = { clip: "Pieces", text: "Text", texture: "Texture", shape: "Shape", other: "Something the editor cannot draw" }[part.type];
  const places = getPlaceCount(piece().clip);
  const free = { isWhole: false };
  const parts = [
    make("h2", {}, `The game's: ${getTitle(piece())}`),
    note(`${what}. ${key.slice(2).replaceAll("/", " / ")}`),
  ];
  if (part.texture != null) {
    parts.push(note(`Texture ${part.texture}, ${part.width} x ${part.height}.`));
  }
  if (!canChange) {
    parts.push(note("The game puts several pieces here one after the other, and none has a name, so it cannot be changed. What it is in can."));
  } else {
    parts.push(
      make("h3", {}, "Place"),
      block(number("X", piece, "x", free), number("Y", piece, "y", free),
        ...(isTurned ? [] : [number("Times as wide", piece, "scaleX", { step: 0.01 }), number("Times as high", piece, "scaleY", { step: 0.01 })])),
      ...(part.moves ? [note("It moves in the game. This is where it rests; the rest of its way goes along.")] : []),
      ...(places > 1 ? [note(`The game shows it in ${places} places: a change counts for all of them.`)] : []),
      make("h3", {}, "In the game"),
      ...(part.cutsTo != null ? [note("It is not seen: it cuts the pieces in front of it, so it cannot be hidden.")]
        : [block(checkField("Hide it in the game", () => piece().isRemoved, isOn => change(() => piece().isRemoved = isOn)))]));
  }
  if (!part.isShown) {
    parts.push(note("The game shows it only at times."));
  }
  parts.push(
    make("h3", {}, "Piece"),
    make("div", { class: "buttons" },
      button("Show only this", () => {
        showOnly(piece());
        show();
      }, "Only here in the editor"),
      canChange && part.clip != null ? button("+ Text inside", () => putInside(piece()), "A text of ours that goes along with this piece") : null,
      piece().change != null ? button("As the game has it", () => change(() => piece().reset())) : null));
  if (isRemoved) {
    parts.push(note("It shows here only while it is selected."));
  }
  return parts;
}

/** Puts a text at the corner of a piece, or of the stage when the piece begins outside of it. */
function putInside(piece) {
  const { x, y } = getStageBounds(piece.key);
  const corner = getInnerArea(piece.key, { x: Math.max(0, x), y: Math.max(0, y), width: 0, height: 0 }) ?? { x: 0, y: 0 };
  add([{ type: "text", name: "Text1", x: Math.round(corner.x), y: Math.round(corner.y), width: 200, height: 34, size: 24, color: "#E8E2D0", sample: "Text" }], () => getListInside(piece));
}

function getPiecePanel(key) {
  const piece = () => getPiece(key);
  const { type } = piece();
  const inGroup = isInside(getParentKey(key));
  const getGroupTitle = () => {
    const group = getPiece(getParentKey(key));
    return group.parent != null ? group.parent.split("/").at(-1) : getTitle(group);
  };
  const cleanName = name => name.replace(/[^A-Za-z0-9_]/g, "").replace(/^[^A-Za-z]+/, "").replace(/^[a-z]/, letter => letter.toUpperCase());
  const place = [number("X", piece, "x"), number("Y", piece, "y")];
  if (type !== "group") {
    place.push(number("Width", piece, "width", { min: 1 }), number("Height", piece, "height", { min: 1 }));
  }
  if (piece().repeat == null) {
    place.push(numberField("Turned (degrees)", () => piece().rotation ?? 0, value => change(() => {
      if (value === 0) {
        delete piece().rotation;
      } else {
        piece().rotation = value;
      }
    }, `rotation${key}`), { min: -360, max: 360, isWhole: false }));
  }
  return [
    make("h2", {}, TYPES[type]),
    block(textField("Name", () => piece().name ?? "", name => change(() => rename(key, cleanName(name)), `name${key}`), { placeholder: "none: the mod does not touch it" })),
    make("h3", {}, inGroup ? `Place in ${getGroupTitle()}` : "Place"),
    block(...place),
    make("h3", {}, "On the stage"),
    getAlignButtons(() => [piece()], () => getInnerArea(getParentKey(key), { x: 0, y: 0, ...STAGE }) ?? getBounds(piece())),
    ...{ texture: getTextureFields, text: getTextFields, fill: getFillFields, group: getGroupFields, picture: getPictureFields, box: () => [] }[type](piece, key),
    ...(piece().repeat != null ? [] : getAnimationFields(piece, inGroup)),
    make("h3", {}, "Piece"),
    make("div", { class: "buttons" }, button("Forward", () => bring(1), "Ctrl+]"), button("Back", () => bring(-1), "Ctrl+["), button("Duplicate", duplicate, "Ctrl+D"),
      type === "group" ? button("Ungroup", ungroup, "Ctrl+Shift+G") : button("Group", group, "Ctrl+G"), button("Remove", remove, "Delete")),
  ];
}

function getAnimationFields(piece, inGroup) {
  const { animate, name } = piece();
  const title = make("h3", {}, "Animation");
  const openButton = isTimelineOpen() ? null : button("Open the timeline", toggleTimeline);
  if (isBanner() && inGroup) {
    return [title, note("In a big text a group can move, but not one piece inside it.")];
  }
  if (animate == null) {
    return [title, note(isTimelineOpen() ? "It stands still. Change one of its values in the timeline to begin." : "It stands still."), make("div", { class: "buttons" }, openButton)];
  }
  return [
    title,
    ...(isBanner() || isChange() ? [] : [block(checkField("The game plays it over and over", () => piece().animate.repeats ?? false, isOn => change(() => {
      if (isOn) {
        piece().animate.repeats = true;
      } else {
        delete piece().animate.repeats;
      }
    })))]),
    ...(isChange() ? [note("On a screen of the game it always plays over and over.")] : []),
    ...(!isBanner() && !isChange() && !animate.repeats ? [note(name != null ? `It waits until the mod plays it: Animation("${name}").Play().` : "It waits until the mod plays it, so it needs a name.")] : []),
    note("The place above is where it starts from. The marks are in the timeline."),
    make("div", { class: "buttons" }, openButton, button("Take the animation out", () => change(() => delete piece().animate))),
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
