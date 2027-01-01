import { gunzipSync, gzipSync } from "node:zlib";
import { MAX_UNPACKED, Refused, readMatch } from "./body";
import { Invalid, UUID, match as checkMatch } from "./validate";

export interface Env {
  DB: D1Database;
  DEV_KEY?: string;
  MAX_ROWS: string;
  MAX_BYTES: string;
  POST_LIMIT: RateLimit;
  DELETE_LIMIT: RateLimit;
  KEY_LIMIT: RateLimit;
}

interface Match {
  match: string;
  install: string;
  app?: string | null;
  coach?: string[] | null;
  placement?: number | null;
}

interface Stored {
  owner: string | null;
  old_size: number | null;
  first_received: string | null;
  row_count: number;
  byte_count: number;
}

interface Row {
  seq: number;
  received: string;
  data: number[] | ArrayBuffer;
}

const DEFAULT_LIMIT = 200;
const MAX_LIMIT = 500;
const PAGE = 50;

const status = (code: number, message?: string): Response =>
  new Response(message ?? null, {
    status: code,
    headers: { "cache-control": "no-store", ...(code === 429 ? { "retry-after": "60" } : {}) },
  });

function source(request: Request): string {
  const address = request.headers.get("cf-connecting-ip") ?? "unknown";
  if (!address.includes(":")) return address;
  const [head = "", tail] = address.split("::");
  const front = head ? head.split(":") : [];
  const back = tail ? tail.split(":") : [];
  const gap = tail === undefined ? [] : Array(Math.max(0, 8 - front.length - back.length)).fill("0");
  return [...front, ...gap, ...back].slice(0, 4).join(":");
}

async function limit(limiter: RateLimit, request: Request): Promise<void> {
  const { success } = await limiter.limit({ key: source(request) });
  if (!success) throw new Refused(429);
}

async function receive(request: Request, env: Env): Promise<Response> {
  await limit(env.POST_LIMIT, request);
  const data = await readMatch(request);
  checkMatch(data, "match");
  const entry = data as Match;
  const packed = gzipSync(new TextEncoder().encode(JSON.stringify(data)));
  const id = entry.match.toLowerCase();
  const install = entry.install.toLowerCase();

  const stored = await env.DB.prepare(
    `SELECT m.install AS owner, m.size AS old_size, m.received AS first_received, t.row_count, t.byte_count
     FROM totals t LEFT JOIN matches m ON m.match_id = ?1 WHERE t.id = 1`,
  )
    .bind(id)
    .first<Stored>();
  if (!stored) return status(500);
  if (stored.owner !== null && stored.owner !== install) return status(409);
  const rows = stored.row_count + (stored.owner === null ? 1 : 0);
  const bytes = stored.byte_count - (stored.old_size ?? 0) + packed.byteLength;
  if (rows > Number(env.MAX_ROWS) || bytes > Number(env.MAX_BYTES)) return status(429);

  try {
    await env.DB.batch([
      env.DB.prepare("DELETE FROM matches WHERE match_id = ?1 AND install = ?2").bind(id, install),
      env.DB.prepare(
        `INSERT INTO matches (match_id, install, received, app, coach, placement, size, data)
         VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8)`,
      ).bind(
        id,
        install,
        stored.first_received ?? new Date().toISOString(),
        entry.app ?? null,
        entry.coach?.join(",") ?? null,
        entry.placement ?? null,
        packed.byteLength,
        new Uint8Array(packed),
      ),
    ]);
  } catch (error) {
    if (String(error).includes("UNIQUE")) return status(409);
    throw error;
  }
  return status(204);
}

async function forget(request: Request, env: Env, install: string): Promise<Response> {
  await limit(env.DELETE_LIMIT, request);
  if (!UUID.test(install)) return status(400);
  await env.DB.prepare("DELETE FROM matches WHERE install = ?1").bind(install.toLowerCase()).run();
  return status(204);
}

async function allowed(request: Request, env: Env): Promise<boolean> {
  const given = /^Bearer (.+)$/.exec(request.headers.get("authorization") ?? "")?.[1];
  if (!env.DEV_KEY || !given) return false;
  const encoder = new TextEncoder();
  const [a, b] = await Promise.all(
    [given, env.DEV_KEY].map((value) => crypto.subtle.digest("SHA-256", encoder.encode(value))),
  );
  return crypto.subtle.timingSafeEqual(a!, b!);
}

function whole(value: string | null, fallback: number, min: number): number {
  if (value === null) return fallback;
  if (!/^\d{1,15}$/.test(value) || Number(value) < min) throw new Refused(400);
  return Number(value);
}

function lines(env: Env, after: number, wanted: number): ReadableStream<Uint8Array> {
  let last = after;
  let left = wanted;
  let page: Row[] = [];
  const encoder = new TextEncoder();
  const decoder = new TextDecoder();
  return new ReadableStream<Uint8Array>({
    async pull(controller) {
      if (page.length === 0 && left > 0) {
        const result = await env.DB.prepare(
          "SELECT seq, received, data FROM matches WHERE seq > ?1 ORDER BY seq LIMIT ?2",
        )
          .bind(last, Math.min(PAGE, left))
          .all<Row>();
        page = result.results;
      }
      const row = page.shift();
      if (!row) {
        controller.close();
        return;
      }
      last = row.seq;
      left -= 1;
      const json = decoder.decode(gunzipSync(new Uint8Array(row.data), { maxOutputLength: MAX_UNPACKED * 2 }));
      controller.enqueue(
        encoder.encode(`{"seq":${row.seq},"received":${JSON.stringify(row.received)},"data":${json}}\n`),
      );
    },
  });
}

async function hand(request: Request, env: Env, url: URL): Promise<Response> {
  await limit(env.KEY_LIMIT, request);
  if (!(await allowed(request, env))) return status(401);
  const after = whole(url.searchParams.get("after"), 0, 0);
  const wanted = Math.min(whole(url.searchParams.get("limit"), DEFAULT_LIMIT, 1), MAX_LIMIT);
  return new Response(lines(env, after, wanted), {
    headers: { "content-type": "application/x-ndjson", "cache-control": "no-store" },
  });
}

async function route(request: Request, env: Env): Promise<Response> {
  const url = new URL(request.url);
  const { pathname } = url;
  if (request.method === "GET" && pathname === "/v1/health") return status(200);
  if (pathname === "/v1/matches") {
    if (request.method === "POST") return receive(request, env);
    if (request.method === "GET") return hand(request, env, url);
  }
  const install = /^\/v1\/installs\/([^/]+)$/.exec(pathname)?.[1];
  if (install !== undefined && request.method === "DELETE") return forget(request, env, install);
  return status(404);
}

export default {
  async fetch(request: Request, env: Env): Promise<Response> {
    try {
      return await route(request, env);
    } catch (error) {
      if (error instanceof Refused) return status(error.status);
      if (error instanceof Invalid) return status(400, error.path);
      return status(500);
    }
  },

  async scheduled(controller: ScheduledController, env: Env): Promise<void> {
    const cutoff = new Date(controller.scheduledTime);
    cutoff.setUTCFullYear(cutoff.getUTCFullYear() - 1);
    await env.DB.prepare("DELETE FROM matches WHERE received < ?1").bind(cutoff.toISOString()).run();
  },
} satisfies ExportedHandler<Env>;
