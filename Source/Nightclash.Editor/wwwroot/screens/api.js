// The editor's server (Nightclash.Editor). Every call gives { status, body }; body.message says what is wrong.

export const getScreens = () => call("GET", "screens");
export const getScreen = name => call("GET", `screens/${name}`);
export const createScreen = (name, content) => call("POST", "screens", { name, content });
export const updateScreen = (name, version, content) => call("PUT", `screens/${name}`, { version, content });
export const getGameScreenNames = () => call("GET", "game-screens");
export const getGameScreen = file => call("GET", `game-screens/${file}`);

async function call(method, path, body) {
  try {
    const answer = await fetch(`/api/${path}`, {
      method,
      headers: body ? { "Content-Type": "application/json" } : {},
      body: body ? JSON.stringify(body) : undefined,
    });
    const text = await answer.text();
    return { status: answer.status, body: text === "" ? { message: `the server answered ${answer.status}` } : JSON.parse(text) };
  } catch {
    return { status: 0, body: { message: "the editor's server is not running" } };
  }
}
