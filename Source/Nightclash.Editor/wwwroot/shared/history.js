/** What undo and redo go through. An entry is whatever the editor needs to go back to that moment. */
export class History {
  #entries;
  #now = 0;
  #tag = null;
  #taggedAt = 0;

  constructor(first) {
    this.#entries = [first];
  }

  get canUndo() {
    return this.#now > 0;
  }

  get canRedo() {
    return this.#now < this.#entries.length - 1;
  }

  /** Adds a moment. Changes with the same tag, one right after the other (typing a number), count as one. */
  add(entry, tag = null) {
    const TOGETHER_MS = 1200;
    const MOST = 300;

    const now = Date.now();
    const goesTogether = tag !== null && tag === this.#tag && now - this.#taggedAt < TOGETHER_MS && !this.canRedo && this.#now > 0;
    this.#entries.length = this.#now + (goesTogether ? 0 : 1);
    this.#entries.push(entry);
    if (this.#entries.length > MOST) {
      this.#entries.shift();
    }
    this.#now = this.#entries.length - 1;
    this.#tag = tag;
    this.#taggedAt = now;
  }

  get now() {
    return this.#entries[this.#now];
  }

  /** Changes the moment we are at, without making a step. */
  update(entry) {
    this.#entries[this.#now] = entry;
  }

  undo() {
    this.#tag = null;
    return this.canUndo ? this.#entries[--this.#now] : null;
  }

  redo() {
    this.#tag = null;
    return this.canRedo ? this.#entries[++this.#now] : null;
  }
}
