export type Check = (value: unknown, path: string) => void;

export class Invalid extends Error {
  readonly path: string;
  constructor(path: string) {
    super("invalid");
    this.path = path;
  }
}

const must = (ok: boolean, path: string): void => {
  if (!ok) throw new Invalid(path);
};

const text = (pattern: RegExp): Check => (v, p) => must(typeof v === "string" && pattern.test(v), p);

const int = (min: number, max: number): Check => (v, p) =>
  must(typeof v === "number" && Number.isInteger(v) && v >= min && v <= max, p);

const num = (min: number, max: number): Check => (v, p) =>
  must(typeof v === "number" && Number.isFinite(v) && v >= min && v <= max, p);

const bool: Check = (v, p) => must(typeof v === "boolean", p);

const oneOf = (...allowed: unknown[]): Check => (v, p) => must(allowed.includes(v), p);

const optional = (check: Check): Check => (v, p) => {
  if (v !== null) check(v, p);
};

const never: Check = (_, p) => must(false, p);

const list = (item: Check, max: number): Check => (v, p) => {
  must(Array.isArray(v) && v.length <= max, p);
  (v as unknown[]).forEach((entry, i) => item(entry, `${p}[${i}]`));
};

const pair = (item: Check): Check => (v, p) => {
  must(Array.isArray(v) && v.length === 2, p);
  (v as unknown[]).forEach((entry, i) => optional(item)(entry, `${p}[${i}]`));
};

const object = (fields: Record<string, Check>, required: string[] = []): Check => {
  const known = new Map(Object.entries(fields));
  return (v, p) => {
    must(typeof v === "object" && v !== null && !Array.isArray(v), p);
    const record = v as Record<string, unknown>;
    for (const name of required) must(Object.hasOwn(record, name) && record[name] !== null, `${p}.${name}`);
    for (const name of Object.keys(record)) {
      const check = known.get(name);
      if (!check) throw new Invalid(`${p}: unknown field`);
      check(record[name], `${p}.${name}`);
    }
  };
};

export const UUID = /^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$/;

const uuid = text(UUID);
const key = text(/^[a-z0-9_.-]{1,64}$/);
const round = text(/^[0-9]{1,2}-[0-9]{1,2}$/);
const maybeKey = optional(key);
const stars = int(0, 5);
const level = int(1, 20);
const gold = int(0, 999);
const hp = optional(int(0, 200));
const chance = optional(num(0, 1));
const row = optional(int(0, 3));
const column = optional(int(0, 6));
const slot = optional(int(0, 8));
const items = list(key, 6);

const day: Check = (v, p) => {
  text(/^\d{4}-\d{2}-\d{2}$/)(v, p);
  const time = Date.parse(`${v as string}T00:00:00Z`);
  must(!Number.isNaN(time) && new Date(time).toISOString().startsWith(v as string), p);
};

const boardUnit = object({ u: key, s: stars, r: row, c: column, p: optional(never), i: items }, ["u"]);
const benchUnit = object({ u: key, s: stars, r: optional(never), c: optional(never), p: slot, i: items }, ["u"]);

const chosen = optional(object({ item: key, u: maybeKey }, ["item"]));

const advice = object(
  {
    t: optional(num(0, 3600)),
    gold: object(
      {
        do: oneOf("SAVE", "XP", "LEVEL", "ROLL", "LEVEL_ROLL"),
        n: optional(gold),
        level: optional(level),
        until: maybeKey,
        stars: optional(stars),
      },
      ["do"],
    ),
    buy: list(object({ u: key, s: optional(stars), field: optional(bool) }, ["u"]), 20),
    place: list(object({ u: key, r: row, c: column, bench: slot, for: maybeKey }, ["u"]), 30),
    sell: list(object({ u: key, p: slot }, ["u"]), 20),
    build: chosen,
    hold: chosen,
    share: chance,
  },
  ["gold"],
);

const roundEntry = object(
  {
    round,
    comp: maybeKey,
    gold: pair(gold),
    level: pair(level),
    xp: optional(int(0, 200)),
    hp,
    streak: optional(int(-99, 99)),
    rolls: optional(int(0, 999)),
    shopRead: optional(bool),
    shops: list(list(key, 10), 40),
    bought: list(key, 100),
    augments: list(key, 10),
    board: list(boardUnit, 40),
    bench: list(benchUnit, 12),
    items: list(key, 60),
    enemy: list(boardUnit, 40),
    advice: list(advice, 12),
    ai: chosen,
    odds: optional(object({ top4: chance, win: chance, fight: chance })),
    won: optional(bool),
    fixes: list(
      object({ was: maybeKey, is: key, s: optional(stars), at: oneOf("board", "bench") }, ["is", "at"]),
      20,
    ),
  },
  ["round"],
);

export const match = object(
  {
    schema: oneOf(1),
    match: uuid,
    install: uuid,
    app: optional(text(/^\d{1,4}(\.\d{1,4}){1,3}(-[a-z0-9]{1,12})?$/)),
    os: optional(oneOf("windows", "mac")),
    lang: optional(oneOf("de", "en")),
    rank: maybeKey,
    patch: maybeKey,
    coach: list(oneOf("normal", "sologesang", "engine"), 3),
    day: optional(day),
    minutes: optional(num(0, 1440)),
    placement: optional(int(1, 8)),
    lastRound: optional(round),
    level: optional(level),
    hp,
    rounds: list(roundEntry, 80),
  },
  ["schema", "match", "install", "rounds"],
);
