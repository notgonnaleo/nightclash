import { make } from "./dom.js";

// The fields of a properties panel. Each one is { element, refresh }: `get` gives what it shows, `set` runs at every change.
// refresh() leaves alone a field that is being written in.

/** `isWhole`: only whole numbers, as usual when a step is 1. */
export function numberField(label, get, set, { min = -20000, max = 20000, step = 1, isWhole = step === 1 } = {}) {
  const input = make("input", { type: "number", min, max, step });
  input.oninput = () => {
    const value = Number(input.value);
    if (input.value !== "" && Number.isFinite(value) && value >= min && value <= max) {
      set(isWhole ? Math.round(value) : value);
    }
  };
  return wrap(label, input, [input], () => input.value = get());
}

export function textField(label, get, set, { lines = 1, wide = true, placeholder = "" } = {}) {
  const input = lines > 1 ? make("textarea", { rows: lines, placeholder, spellcheck: false }) : make("input", { type: "text", placeholder, spellcheck: false });
  input.oninput = () => set(input.value);
  return wrap(label, input, [input], () => input.value = get(), wide);
}

export function selectField(label, options, get, set, { wide = false } = {}) {
  const input = make("select", {}, ...options.map(([value, text]) => new Option(text, value)));
  input.onchange = () => set(input.value);
  return wrap(label, input, [input], () => input.value = get(), wide);
}

export function colorField(label, get, set) {
  const picker = make("input", { type: "color", "aria-label": `${label}, pick` });
  const code = make("input", { type: "text", maxLength: 7, spellcheck: false });
  picker.oninput = () => {
    code.value = picker.value.toUpperCase();
    set(code.value);
  };
  code.oninput = () => {
    if (/^#[0-9a-f]{6}$/i.test(code.value)) {
      picker.value = code.value;
      set(code.value.toUpperCase());
    }
  };
  return wrap(label, make("div", { class: "row" }, picker, code), [picker, code], () => picker.value = code.value = get(), true);
}

export function checkField(label, get, set) {
  const input = make("input", { type: "checkbox" });
  input.onchange = () => set(input.checked);
  return { element: make("label", { class: "check field wide", style: "flex-direction: row" }, input, label), refresh: () => input.checked = get() };
}

function wrap(label, content, inputs, show, wide = false) {
  const refresh = () => {
    if (!inputs.includes(document.activeElement)) {
      show();
    }
  };
  for (const input of inputs) {
    input.addEventListener("blur", () => setTimeout(refresh)); // what was not a value goes back to the last one
  }
  return { element: make("label", { class: wide ? "field wide" : "field" }, make("span", {}, label), content), refresh };
}
