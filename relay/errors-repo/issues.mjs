// Fetches the error reports that are due from the relay of BibleStudy and turns them into issues of this private repository.
// Runs in the workflow next to it; the original is relay/errors-repo/ in Trofline/BibleStudy (see relay/README.md there).
const { RELAY, GITHUB_REPOSITORY, GITHUB_TOKEN, ACTIONS_ID_TOKEN_REQUEST_URL, ACTIONS_ID_TOKEN_REQUEST_TOKEN } = process.env;

async function call(url, token, method = "GET", body, fine) {
  const r = await fetch(url, { method, headers: { authorization: `Bearer ${token}`, "content-type": "application/json" }, body: body && JSON.stringify(body) });
  if (!r.ok && r.status !== fine) throw new Error(`${r.status} for ${method} ${new URL(url).host}${new URL(url).pathname}`);
  return r;
}
// the pass GitHub signs for this run: the relay checks that it comes from this repository
const pass = (await (await call(ACTIONS_ID_TOKEN_REQUEST_URL + "&audience=biblestudy-relay", ACTIONS_ID_TOKEN_REQUEST_TOKEN)).json()).value;
const issues = (path, ...more) => call(`https://api.github.com/repos/${GITHUB_REPOSITORY}/issues${path}`, GITHUB_TOKEN, ...more);

const { due } = await (await call(RELAY + "/errors/due", pass)).json();
let opened = 0, updated = 0;
for (const { key, number, title, body, version, last, newer } of due) {
  const done = n => call(RELAY + "/errors/shown", pass, "POST", { key, number: n, version, last });
  if (number === null) {
    await done((await (await issues("", "POST", { title, body })).json()).number);
    opened++;
    continue;
  }
  const got = await issues("/" + number, "GET", undefined, 410);
  if (got.status === 410) { await done(null); continue; }   // deleted here: a new one comes with the next run
  const old = await got.json();
  // closed as settled, but a newer version still has it: open again ("not planned" stays closed)
  const again = old.state === "closed" && old.state_reason !== "not_planned" && newer;
  await issues("/" + number, "PATCH", again ? { title, body, state: "open" } : { title, body });
  await done(number);
  updated++;
}
console.log(`${due.length} due, ${opened} opened, ${updated} brought up to date`);
