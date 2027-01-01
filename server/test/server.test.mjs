import assert from "node:assert/strict";
import { execFile, spawn } from "node:child_process";
import { randomBytes, randomUUID } from "node:crypto";
import { mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { createServer } from "node:net";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { after, before, describe, test } from "node:test";
import { fileURLToPath } from "node:url";
import { promisify } from "node:util";
import { gzipSync } from "node:zlib";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const wrangler = join(root, "node_modules", "wrangler", "bin", "wrangler.js");
const KEY = randomBytes(24).toString("hex");
const run = promisify(execFile);

let work;
let addresses = 0;
const address = () => `10.${(addresses >> 16) & 255}.${(addresses >> 8) & 255}.${addresses++ & 255}`;

const environment = () => ({
  ...process.env,
  CI: "1",
  WRANGLER_SEND_METRICS: "false",
  XDG_CONFIG_HOME: join(work, "config"),
  WRANGLER_LOG_PATH: join(work, "logs"),
  WRANGLER_REGISTRY_PATH: join(work, "registry"),
});

const freePort = () =>
  new Promise((resolve) => {
    const probe = createServer();
    probe.listen(0, "127.0.0.1", () => {
      const { port } = probe.address();
      probe.close(() => resolve(port));
    });
  });

const d1 = (state, ...args) =>
  run(process.execPath, [wrangler, "d1", ...args, "--local", "--persist-to", state], {
    cwd: root,
    env: environment(),
  });

async function start({ vars = { DEV_KEY: KEY }, seed } = {}) {
  const state = await mkdtemp(join(work, "state-"));
  await d1(state, "migrations", "apply", "DB");
  if (seed) {
    const file = join(state, "seed.sql");
    await writeFile(file, seed);
    await d1(state, "execute", "DB", "--file", file);
  }
  const port = await freePort();
  const inspector = await freePort();
  const child = spawn(
    process.execPath,
    [
      wrangler, "dev", "--ip", "127.0.0.1", "--port", String(port), "--inspector-port", String(inspector),
      "--persist-to", state, "--env-file", join(work, "empty.env"),
      ...Object.entries(vars).flatMap(([name, value]) => ["--var", `${name}:${value}`]),
    ],
    { cwd: root, env: environment(), detached: true, stdio: ["ignore", "pipe", "pipe"] },
  );
  let output = "";
  child.stdout.on("data", (chunk) => (output += chunk));
  child.stderr.on("data", (chunk) => (output += chunk));
  const base = `http://127.0.0.1:${port}`;
  const stop = async () => {
    if (child.exitCode !== null || child.signalCode !== null) return;
    const gone = new Promise((resolve) => child.once("exit", resolve));
    process.kill(-child.pid, "SIGTERM");
    await gone;
  };
  const deadline = Date.now() + 240_000;
  for (;;) {
    try {
      if ((await fetch(`${base}/v1/health`, { signal: AbortSignal.timeout(5_000) })).status === 200) break;
    } catch {}
    if (Date.now() > deadline || child.exitCode !== null) {
      await stop();
      throw new Error(`server did not start\n${output}`);
    }
    await new Promise((resolve) => setTimeout(resolve, 200));
  }
  return { base, stop };
}

const unit = (extra) => ({ u: "garen", s: 2, r: 0, c: 3, p: null, i: ["da_voidstaff"], ...extra });

const fullRound = () => ({
  round: "3-2",
  comp: "set-19-backstage-access",
  gold: [32, null],
  level: [5, 6],
  xp: 4,
  hp: 78,
  streak: -2,
  rolls: 3,
  shopRead: true,
  shops: [["garen", "draven"], []],
  bought: ["garen"],
  augments: ["da_pandorasitemsiiplus"],
  board: [unit()],
  bench: [unit({ r: null, c: null, p: 8 })],
  items: ["da_component_sparringgloves"],
  enemy: [unit({ i: [] })],
  advice: [
    {
      t: 12,
      gold: { do: "LEVEL_ROLL", n: 20, level: 6, until: "draven", stars: 2 },
      buy: [{ u: "garen", s: 2, field: true }],
      place: [{ u: "garen", r: 0, c: 3, bench: null, for: null }],
      sell: [{ u: "lillia", p: null }],
      build: { item: "da_voidstaff", u: null },
      hold: null,
      share: 0.62,
    },
  ],
  ai: { item: "da_voidstaff", u: null },
  odds: { top4: 0.55, win: null, fight: 0.4 },
  won: null,
  fixes: [{ was: null, is: "garen", s: 2, at: "board" }],
});

const sample = (extra = {}) => ({
  schema: 1,
  match: randomUUID(),
  install: randomUUID(),
  app: "0.27.0",
  os: "windows",
  lang: "de",
  rank: "ohne",
  patch: "19.2b",
  coach: ["engine"],
  day: "2027-01-01",
  minutes: 34,
  placement: 3,
  lastRound: "5-1",
  level: 8,
  hp: 22,
  rounds: [fullRound()],
  ...extra,
});

const emptyRound = () => ({
  round: "1-2",
  comp: null,
  gold: [null, null],
  level: [null, null],
  xp: null,
  hp: null,
  streak: null,
  rolls: 0,
  shopRead: false,
  shops: [],
  bought: [],
  augments: [],
  board: [],
  bench: [],
  items: [],
  enemy: [],
  advice: [],
  ai: null,
  odds: null,
  won: null,
  fixes: [],
});

const send = (server, body, { ip = address(), headers = {} } = {}) =>
  fetch(`${server.base}/v1/matches`, {
    method: "POST",
    body,
    headers: { "cf-connecting-ip": ip, ...headers },
    ...(body instanceof ReadableStream ? { duplex: "half" } : {}),
  });

const post = (server, value, options) => send(server, gzipSync(JSON.stringify(value)), options);

const remove = (server, install, ip = address()) =>
  fetch(`${server.base}/v1/installs/${install}`, { method: "DELETE", headers: { "cf-connecting-ip": ip } });

const ask = (server, query = "", { key = KEY, ip = address(), authorization } = {}) =>
  fetch(`${server.base}/v1/matches${query}`, {
    headers: {
      "cf-connecting-ip": ip,
      ...(authorization !== undefined ? { authorization } : key === null ? {} : { authorization: `Bearer ${key}` }),
    },
  });

async function lines(server, query = "") {
  const response = await ask(server, query);
  assert.equal(response.status, 200);
  assert.equal(response.headers.get("content-type"), "application/x-ndjson");
  const text = await response.text();
  assert.ok(text === "" || text.endsWith("\n"));
  return text.split("\n").filter(Boolean).map((line) => JSON.parse(line));
}

async function everything(server) {
  const all = [];
  let last = 0;
  for (;;) {
    const page = await lines(server, `?after=${last}&limit=500`);
    if (page.length === 0) return all;
    all.push(...page);
    last = page.at(-1).seq;
  }
}

const find = async (server, id) => (await everything(server)).filter((row) => row.data.match.toLowerCase() === id.toLowerCase());

const tick = (server, time) => fetch(`${server.base}/cdn-cgi/local/scheduled?cron=17+3+*+*+*&time=${time}&format=json`);

before(async () => {
  work = await mkdtemp(join(tmpdir(), "tft-data-test-"));
  await writeFile(join(work, "empty.env"), "");
});

after(async () => {
  await rm(work, { recursive: true, force: true });
});

describe("main server", () => {
  let server;
  before(async () => (server = await start()));
  after(async () => server?.stop());

  test("health answers 200", async () => {
    assert.equal((await fetch(`${server.base}/v1/health`)).status, 200);
  });

  test("unknown paths and methods answer 404", async () => {
    assert.equal((await fetch(`${server.base}/`)).status, 404);
    assert.equal((await fetch(`${server.base}/v1/matches`, { method: "PUT" })).status, 404);
    assert.equal((await fetch(`${server.base}/v1/installs/`, { method: "DELETE" })).status, 404);
    assert.equal((await fetch(`${server.base}/v1/installs/${randomUUID()}`)).status, 404);
  });

  test("a full match is stored and exported unchanged", async () => {
    const value = sample();
    assert.equal((await post(server, value)).status, 204);
    const [row] = await find(server, value.match);
    assert.deepEqual(row.data, value);
    assert.ok(Number.isInteger(row.seq));
    assert.ok(!Number.isNaN(Date.parse(row.received)));
  });

  test("the headers the Windows app sends are accepted", async () => {
    const value = sample();
    const response = await post(server, value, {
      headers: { "content-type": "application/json", "content-encoding": "gzip" },
    });
    assert.equal(response.status, 204);
    assert.equal((await find(server, value.match)).length, 1);
  });

  test("a document written by the Windows app is accepted unchanged", async () => {
    const bytes = await readFile(process.env.EXTRA_DOCUMENT ?? join(root, "test", "windows-app.json"));
    const response = await send(server, gzipSync(bytes), {
      headers: { "content-type": "application/json", "content-encoding": "gzip" },
    });
    assert.equal(response.status, 204, await response.text());
    const value = JSON.parse(bytes.toString("utf8"));
    const [row] = await find(server, value.match);
    assert.deepEqual(row.data, value);
  });

  test("unknown values as null and empty lists are accepted", async () => {
    const value = sample({ placement: null, level: null, hp: null, rank: "gold", coach: [], rounds: [emptyRound()] });
    assert.equal((await post(server, value)).status, 204);
    const bare = { schema: 1, match: randomUUID(), install: randomUUID(), rounds: [] };
    assert.equal((await post(server, bare)).status, 204);
  });

  test("pretty printed input comes out as one line per match", async () => {
    const value = sample();
    assert.equal((await send(server, gzipSync(JSON.stringify(value, null, 2)))).status, 204);
    assert.equal((await find(server, value.match)).length, 1);
  });

  test("text hidden in a repeated key or a gzip header is not stored", async () => {
    const value = sample();
    const json = JSON.stringify(value).replace('"app":', '"app":"my secret words","app":');
    const packed = gzipSync(json);
    const named = Buffer.concat([packed.subarray(0, 10), Buffer.from("hidden name\0"), packed.subarray(10)]);
    named[3] = 0x08;
    assert.equal((await send(server, named)).status, 204);
    const text = await (await ask(server, "?limit=500")).text();
    assert.ok(!text.includes("secret words"));
    assert.ok(!text.includes("hidden name"));
  });

  test("415 for a body that is not gzip", async () => {
    assert.equal((await send(server, JSON.stringify(sample()))).status, 415);
    assert.equal((await send(server, "")).status, 415);
    assert.equal((await send(server, JSON.stringify(sample()), { headers: { "content-encoding": "gzip" } })).status, 415);
  });

  test("400 for broken gzip, broken text and broken JSON", async () => {
    const packed = gzipSync(JSON.stringify(sample()));
    assert.equal((await send(server, packed.subarray(0, packed.length - 12))).status, 400);
    assert.equal((await send(server, Buffer.from([0x1f, 0x8b, 1, 2, 3, 4, 5, 6, 7, 8]))).status, 400);
    assert.equal((await send(server, gzipSync("{not json"))).status, 400);
    assert.equal((await send(server, gzipSync(Buffer.from([0x22, 0xff, 0xfe, 0x22])))).status, 400);
    assert.equal((await send(server, gzipSync("[".repeat(200_000)))).status, 400);
    for (const other of ["null", "[]", "3", '"text"']) {
      assert.equal((await send(server, gzipSync(other))).status, 400, other);
    }
  });

  const round = (change) => (value) => change(value.rounds[0]);
  const advice = (change) => (value) => change(value.rounds[0].advice[0]);
  const broken = {
    "wrong schema": (v) => (v.schema = 2),
    "schema as text": (v) => (v.schema = "1"),
    "no match": (v) => delete v.match,
    "no install": (v) => delete v.install,
    "no rounds": (v) => delete v.rounds,
    "null rounds": (v) => (v.rounds = null),
    "match not a UUID": (v) => (v.match = "abc"),
    "install without hyphens": (v) => (v.install = v.install.replaceAll("-", "")),
    "unknown field": (v) => (v.name = "somebody"),
    "__proto__ field": (v) => Object.defineProperty(v, "__proto__", { value: "x", enumerable: true }),
    "constructor field": (v) => (v.constructor = "x"),
    "unknown field in round": round((r) => (r.note = "hi")),
    "unknown field in unit": round((r) => (r.board[0].name = "x")),
    "unknown field in advice": advice((a) => (a.text = "x")),
    "unknown field in odds": round((r) => (r.odds.round = "3-2")),
    "free text as unit": round((r) => (r.board[0].u = "hello there friend")),
    "upper case key": round((r) => (r.bought = ["DA_Garen"])),
    "key too long": round((r) => (r.comp = "a".repeat(65))),
    "key with at sign": round((r) => (r.items = ["a@b"])),
    "app as text": (v) => (v.app = "latest build"),
    "unknown coach": (v) => (v.coach = ["other"]),
    "coach as text": (v) => (v.coach = "engine"),
    "impossible day": (v) => (v.day = "2027-02-30"),
    "placement 9": (v) => (v.placement = 9),
    "placement 0": (v) => (v.placement = 0),
    "fractional hp": (v) => (v.hp = 3.5),
    "unit without key": round((r) => delete r.board[0].u),
    "row 4": round((r) => (r.board[0].r = 4)),
    "bench slot on board": round((r) => (r.board[0].p = 1)),
    "row on bench": round((r) => (r.bench[0].r = 1)),
    "bench slot 9": round((r) => (r.bench[0].p = 9)),
    "one gold number": round((r) => (r.gold = [1])),
    "gold as text": round((r) => (r.gold = ["1", 2])),
    "buy not a list": advice((a) => (a.buy = a.buy[0])),
    "build as list": advice((a) => (a.build = [a.build])),
    "advice without gold": advice((a) => delete a.gold),
    "gold without do": advice((a) => (a.gold.do = null)),
    "unknown do": advice((a) => (a.gold.do = "WAIT")),
    "share above 1": advice((a) => (a.share = 1.5)),
    "odds below 0": round((r) => (r.odds.fight = -0.1)),
    "won as number": round((r) => (r.won = 1)),
    "fix without target": round((r) => (r.fixes[0].is = null)),
    "null list": round((r) => (r.board = null)),
    "41 shops": round((r) => (r.shops = Array(41).fill([]))),
    "13 advice entries": round((r) => (r.advice = Array(13).fill(r.advice[0]))),
    "21 fixes": round((r) => (r.fixes = Array(21).fill(r.fixes[0]))),
    "81 rounds": (v) => (v.rounds = Array(81).fill(v.rounds[0])),
  };

  test("400 for everything outside the contract", async () => {
    for (const [name, change] of Object.entries(broken)) {
      const value = structuredClone(sample());
      change(value);
      assert.equal((await post(server, value)).status, 400, name);
      if (value.match) assert.equal((await find(server, value.match)).length, 0, name);
    }
  });

  test("the longest allowed lists are accepted", async () => {
    const round = fullRound();
    round.shops = Array(40).fill(["garen"]);
    round.advice = Array(12).fill(round.advice[0]);
    round.fixes = Array(20).fill(round.fixes[0]);
    assert.equal((await post(server, sample({ rounds: Array(20).fill(round) }))).status, 204);
  });

  test("the unpacked limit is exactly 256 KB", async () => {
    const value = sample();
    const json = JSON.stringify(value);
    const exact = json + " ".repeat(256 * 1024 - json.length);
    assert.equal((await send(server, gzipSync(exact))).status, 204);
    assert.equal((await send(server, gzipSync(`${exact} `))).status, 413);
  });

  test("a gzip bomb answers 413 and the server stays up", async () => {
    const bomb = gzipSync(Buffer.alloc(60 * 1024 * 1024), { level: 9 });
    assert.ok(bomb.length < 64 * 1024, `bomb has ${bomb.length} bytes`);
    for (let i = 0; i < 5; i++) assert.equal((await send(server, bomb)).status, 413);
    assert.equal((await fetch(`${server.base}/v1/health`)).status, 200);
  });

  test("unpacking stops at the limit instead of reading the whole stream", async () => {
    const bomb = gzipSync(Buffer.alloc(20 * 1024 * 1024));
    const cut = bomb.subarray(0, bomb.length - 2000);
    assert.equal((await send(server, cut)).status, 413);
    const small = gzipSync(Buffer.alloc(100 * 1024));
    assert.equal((await send(server, small.subarray(0, small.length - 12))).status, 400);
  });

  test("413 for more than 64 KB compressed, with and without a length header", async () => {
    const large = gzipSync(randomBytes(80 * 1024));
    assert.equal((await send(server, large)).status, 413);
    let at = 0;
    const stream = new ReadableStream({
      pull(controller) {
        if (at >= large.length) return controller.close();
        controller.enqueue(new Uint8Array(large.subarray(at, (at += 4096))));
      },
    });
    assert.equal((await send(server, stream)).status, 413);
  });

  test("sending a match again replaces it and gives it a new seq", async () => {
    const value = sample({ placement: null });
    assert.equal((await post(server, value)).status, 204);
    const [first] = await find(server, value.match);
    assert.equal((await post(server, sample())).status, 204);
    const again = { ...value, match: value.match.toUpperCase(), install: value.install.toUpperCase(), placement: 2 };
    assert.equal((await post(server, again)).status, 204);
    const rows = await find(server, value.match);
    assert.equal(rows.length, 1);
    assert.equal(rows[0].data.placement, 2);
    assert.ok(rows[0].seq > first.seq);
    assert.equal(rows[0].received, first.received);
    const later = await lines(server, `?after=${first.seq}`);
    assert.ok(later.some((row) => row.data.match === again.match));
  });

  test("409 when another installation sends the same match", async () => {
    const value = sample();
    assert.equal((await post(server, value)).status, 204);
    assert.equal((await post(server, { ...value, install: randomUUID(), placement: 8 })).status, 409);
    const [row] = await find(server, value.match);
    assert.equal(row.data.install, value.install);
    assert.equal(row.data.placement, 3);
  });

  test("delete removes everything from one installation only", async () => {
    const install = randomUUID();
    const mine = [sample({ install }), sample({ install })];
    const other = sample();
    for (const value of [...mine, other]) assert.equal((await post(server, value)).status, 204);
    assert.equal((await remove(server, install.toUpperCase())).status, 204);
    for (const value of mine) assert.equal((await find(server, value.match)).length, 0);
    assert.equal((await find(server, other.match)).length, 1);
    assert.equal((await remove(server, install)).status, 204);
    assert.equal((await remove(server, randomUUID())).status, 204);
  });

  test("400 for a delete without a UUID", async () => {
    assert.equal((await remove(server, "everything")).status, 400);
    assert.equal((await remove(server, "%27%20OR%201=1")).status, 400);
  });

  test("401 without the right developer key", async () => {
    assert.equal((await ask(server, "", { key: null })).status, 401);
    assert.equal((await ask(server, "", { key: "wrong" })).status, 401);
    assert.equal((await ask(server, "", { key: `${KEY}x` })).status, 401);
    assert.equal((await ask(server, "", { authorization: KEY })).status, 401);
    assert.equal((await ask(server, `?key=${KEY}`, { key: null })).status, 401);
  });

  test("the export is ordered by seq and honours after and limit", async () => {
    for (let i = 0; i < 3; i++) assert.equal((await post(server, sample())).status, 204);
    const all = await everything(server);
    const seqs = all.map((row) => row.seq);
    assert.deepEqual(seqs, [...seqs].sort((a, b) => a - b));
    const two = await lines(server, `?after=${seqs[0]}&limit=2`);
    assert.deepEqual(two.map((row) => row.seq), seqs.slice(1, 3));
    assert.deepEqual(await lines(server, `?after=${seqs.at(-1)}`), []);
    for (const query of ["?after=-1", "?after=x", "?limit=0", "?limit=2.5"]) {
      assert.equal((await ask(server, query)).status, 400, query);
    }
  });

  test("429 after too many uploads from one address, others are not affected", async () => {
    const ip = "192.0.2.10";
    const answers = [];
    for (let i = 0; i < 21; i++) answers.push(await post(server, sample(), { ip }));
    const limited = answers.find((response) => response.status === 429);
    assert.ok(limited);
    assert.equal(limited.headers.get("retry-after"), "60");
    assert.equal(answers[0].status, 204);
    assert.equal((await post(server, sample())).status, 204);
  });

  test("addresses of one IPv6 network share a limit", async () => {
    const codes = [];
    for (let i = 0; i < 21; i++) {
      codes.push((await post(server, sample(), { ip: `2001:db8:1:2::${i + 1}` })).status);
    }
    assert.ok(codes.includes(429));
  });

  test("429 after too many deletes from one address", async () => {
    const codes = [];
    for (let i = 0; i < 11; i++) codes.push((await remove(server, randomUUID(), "192.0.2.20")).status);
    assert.equal(codes[0], 204);
    assert.ok(codes.includes(429));
  });

  test("429 after too many wrong keys from one address, even for the right key", async () => {
    const ip = "192.0.2.30";
    const codes = [];
    for (let i = 0; i < 121 && codes.at(-1) !== 429; i++) codes.push((await ask(server, "", { key: "guess", ip })).status);
    assert.equal(codes[0], 401);
    assert.equal(codes.at(-1), 429);
    assert.equal((await ask(server, "", { ip })).status, 429);
    assert.equal((await ask(server)).status, 200);
  });
});

describe("developer key not set", () => {
  let server;
  before(async () => (server = await start({ vars: {} })));
  after(async () => server?.stop());

  test("the export always answers 401", async () => {
    for (const key of [null, "", "undefined", "null", KEY]) {
      assert.equal((await ask(server, "", { key })).status, 401);
    }
  });
});

describe("ceiling on rows", () => {
  let server;
  before(async () => (server = await start({ vars: { DEV_KEY: KEY, MAX_ROWS: "2" } })));
  after(async () => server?.stop());

  test("429 when full, replacing still works, deleting makes room", async () => {
    const first = sample();
    const second = sample();
    assert.equal((await post(server, first)).status, 204);
    assert.equal((await post(server, second)).status, 204);
    assert.equal((await post(server, sample())).status, 429);
    assert.equal((await post(server, { ...first, placement: 1 })).status, 204);
    assert.equal((await everything(server)).length, 2);
    assert.equal((await remove(server, second.install)).status, 204);
    assert.equal((await post(server, sample())).status, 204);
    assert.equal((await post(server, sample())).status, 429);
  });
});

describe("ceiling on bytes", () => {
  let server;
  before(async () => (server = await start({ vars: { DEV_KEY: KEY, MAX_BYTES: "1200" } })));
  after(async () => server?.stop());

  test("429 when the stored bytes would pass the limit", async () => {
    let stored = 0;
    let status = 204;
    while (status === 204 && stored < 20) {
      status = (await post(server, sample())).status;
      if (status === 204) stored += 1;
    }
    assert.equal(status, 429);
    assert.ok(stored >= 1 && stored < 5, `stored ${stored}`);
    assert.equal((await everything(server)).length, stored);
  });
});

describe("paging and retention", () => {
  let server;
  const old = sample({ match: "00000000-0000-4000-8000-000000000001" });
  before(async () => {
    const hex = (value) => gzipSync(JSON.stringify(value)).toString("hex");
    const insert = (id, received, value) =>
      `INSERT INTO matches (match_id, install, received, size, data) VALUES ('${id}', '${value.install}', '${received}', 100, X'${hex(value)}');`;
    const recent = new Date(Date.now() - 300 * 86_400_000).toISOString();
    const filler = Array.from({ length: 505 }, (_, i) => insert(`filler-${i}`, recent, { ...old, match: randomUUID() }));
    const seed = [insert(old.match, new Date(Date.now() - 400 * 86_400_000).toISOString(), old), ...filler].join("\n");
    server = await start({ seed });
  });
  after(async () => server?.stop());

  test("limit is 200 by default and at most 500", async () => {
    assert.equal((await lines(server)).length, 200);
    assert.equal((await lines(server, "?limit=501")).length, 500);
    assert.equal((await lines(server, "?limit=100000")).length, 500);
    assert.equal((await lines(server, "?limit=51")).length, 51);
    assert.equal((await everything(server)).length, 506);
  });

  test("the daily job removes matches older than 12 months and nothing else", async () => {
    const value = sample();
    assert.equal((await post(server, value)).status, 204);
    const response = await tick(server, Date.now());
    assert.equal(response.status, 200);
    assert.equal((await response.json()).outcome, "ok");
    assert.equal((await everything(server)).length, 506);
    assert.equal((await find(server, old.match)).length, 0);
    await tick(server, Date.now() + 90 * 86_400_000);
    assert.deepEqual((await everything(server)).map((row) => row.data.match), [value.match]);
    await tick(server, Date.now() + 367 * 86_400_000);
    assert.deepEqual(await everything(server), []);
  });
});

describe("what is shipped", () => {
  test("request logging is off and the code writes no log lines", async () => {
    const config = JSON.parse(await readFile(join(root, "wrangler.jsonc"), "utf8"));
    assert.equal(config.observability.enabled, false);
    assert.equal(config.observability.logs.enabled, false);
    assert.equal(config.observability.logs.invocation_logs, false);
    assert.equal(config.observability.traces.enabled, false);
    assert.equal(config.logpush, false);
    assert.deepEqual(config.triggers.crons, ["17 3 * * *"]);
    for (const name of ["index.ts", "body.ts", "validate.ts"]) {
      assert.ok(!(await readFile(join(root, "src", name), "utf8")).includes("console."), name);
    }
  });
});
