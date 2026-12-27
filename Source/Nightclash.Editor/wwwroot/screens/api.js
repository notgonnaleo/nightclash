// The editor's server (Nightclash.Editor). Every call gives { status, body }; body.message says what is wrong.

export const getScreenNames = () => call("GET", "");
export const getScreen = name => call("GET", `/${name}`);
export const createScreen = name => call("POST", "", { name });
export const updateScreen = (name, version, content) => call("PUT", `/${name}`, { version, content });

async function call(method, path, body) {
  try {
    const answer = await fetch(`/api/screens${path}`, {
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
