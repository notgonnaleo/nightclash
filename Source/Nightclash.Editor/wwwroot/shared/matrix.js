// How things on the stage are stretched, turned and moved: the six numbers of matrix() in CSS.

export const SAME = [1, 0, 0, 1, 0, 0];

/** What is moved by `inner` and then by `outer`. */
export function multiply(outer, inner) {
  const [a, b, c, d, x, y] = outer;
  const [a2, b2, c2, d2, x2, y2] = inner;
  return [a * a2 + c * b2, b * a2 + d * b2, a * c2 + c * d2, b * c2 + d * d2, a * x2 + c * y2 + x, b * x2 + d * y2 + y];
}

export const getPlace = ([a, b, c, d, x, y], point) => ({ x: a * point.x + c * point.y + x, y: b * point.x + d * point.y + y });

/** The upright rectangle around where a rectangle goes. */
export function getArea(matrix, { x, y, width, height }) {
  const corners = [[x, y], [x + width, y], [x, y + height], [x + width, y + height]].map(([left, top]) => getPlace(matrix, { x: left, y: top }));
  const left = Math.min(...corners.map(corner => corner.x));
  const top = Math.min(...corners.map(corner => corner.y));
  return { x: left, y: top, width: Math.max(...corners.map(corner => corner.x)) - left, height: Math.max(...corners.map(corner => corner.y)) - top };
}

/** The matrix that takes back what this one does. Null when it leaves nothing to see. */
export function invert([a, b, c, d, x, y]) {
  const size = a * d - b * c;
  return size === 0 ? null : [d / size, -b / size, -c / size, a / size, (c * y - d * x) / size, (b * x - a * y) / size];
}

/** An SVG path after the matrix. Only for paths with nothing but points (M, L, Q, Z). */
export function movePath(matrix, path) {
  return path.replace(/(-?[\d.]+(?:E-?\d+)?) (-?[\d.]+(?:E-?\d+)?)/g, (_, x, y) => {
    const point = getPlace(matrix, { x: Number(x), y: Number(y) });
    return `${point.x.toFixed(2)} ${point.y.toFixed(2)}`;
  });
}
