import { make } from "./dom.js";

/** Shows a question. Gives the text of the button that was pressed, null for Escape. `buttons`: the last one is the main one. */
export function ask(title, text, buttons) {
  return open(title, [make("p", {}, text)], buttons, button => button);
}

/** Asks for a line of text. Null when it was cancelled. */
export function askText(title, text, button) {
  const input = make("input", { type: "text", spellcheck: false, autocomplete: "off", "aria-label": title });
  return open(title, [make("p", {}, text), input], ["Cancel", button], pressed => pressed === button ? input.value.trim() : null);
}

function open(title, content, buttons, getAnswer) {
  return new Promise(resolve => {
    const main = buttons.at(-1);
    const form = make("form", { method: "dialog" }, make("h2", {}, title), ...content,
      make("div", { class: "buttons" }, ...buttons.map(text => make("button", { value: text, type: text === main ? "submit" : "button", class: text === main ? "main" : "" }, text))));
    const dialog = make("dialog", {}, form);
    for (const button of form.querySelectorAll("button[type=button]")) {
      button.onclick = () => dialog.close(button.value);
    }
    dialog.onclose = () => {
      dialog.remove();
      resolve(dialog.returnValue === "" ? null : getAnswer(dialog.returnValue));
    };
    document.body.append(dialog);
    dialog.showModal();
    (form.querySelector("input") ?? form.querySelector("button.main")).focus();
  });
}
