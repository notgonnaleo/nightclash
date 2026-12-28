import { STAGE } from "./document.js";

// The lines a dragged piece sticks to: the edges and the middle of the stage and of the other pieces.

export function getLines(rectangles) {
  const all = [{ x: 0, y: 0, ...STAGE }, ...rectangles];
  return {
    x: [...new Set(all.flatMap(one => [one.x, one.x + one.width / 2, one.x + one.width]))],
    y: [...new Set(all.flatMap(one => [one.y, one.y + one.height / 2, one.y + one.height]))],
  };
}

/** How far to go so that one of `places` is on a line, and that line. { by: 0, line: null } with none near. */
export function snap(places, lines, reach) {
  let nearest = { by: 0, line: null };
  let shortest = reach;
  for (const line of lines) {
    for (const place of places) {
      const distance = Math.abs(line - place);
      if (distance < shortest || (distance === shortest && nearest.line === null)) {
        shortest = distance;
        nearest = { by: line - place, line };
      }
    }
  }
  return nearest;
}
