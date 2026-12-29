// Small helpers to build pieces of page.

export const find = id => document.getElementById(id);

/** An element with its properties (`class`, `style` as text, `data` as an object, the rest as they are) and what is in it. */
export function make(tag, properties = {}, ...children) {
  const element = document.createElement(tag);
  for (const [name, value] of Object.entries(properties)) {
    if (name === "class") {
      element.className = value;
    } else if (name === "style") {
      element.style.cssText = value;
    } else if (name === "data") {
      Object.assign(element.dataset, value);
    } else if (name in element) {
      element[name] = value;
    } else {
      element.setAttribute(name, value);
    }
  }
  element.append(...children.filter(child => child != null));
  return element;
}

/** Whether the player of the keys is writing in a field, which then has its own shortcuts. */
export function isWriting() {
  const element = document.activeElement;
  return element != null && (element.matches("input:not([type=checkbox], [type=color]), textarea, select") || element.closest("dialog") != null);
}
