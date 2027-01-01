# Match data server

A Cloudflare Worker with a D1 database. It receives the match files described in [docs/match-data.md](../docs/match-data.md), lets an installation delete its data, and hands the data to the developer.

## Run it locally

Node 22.19 or newer.

```sh
cd server
npm ci
npm run check
npm test
```

`npm test` starts the Worker several times with a fresh local D1 in a temporary folder. It needs no Cloudflare account. Set `EXTRA_DOCUMENT` to the path of a match file to check that the server accepts exactly those bytes.

To try it by hand:

```sh
npx wrangler d1 migrations apply DB --local
npx wrangler dev --var DEV_KEY:local-only
```

## Deploy (owner only)

1. `npm ci`
2. `npx wrangler login`
3. Create the database: `npx wrangler d1 create tft-planer-data --jurisdiction eu --update-config false`. The jurisdiction keeps the database in the EU and can only be set now.
4. Put the printed database ID into `wrangler.jsonc` in place of `SET-AT-DEPLOY`.
5. `npm run migrate`
6. `npm run deploy`. A first deploy on an account asks you to choose a `workers.dev` name.
7. Make a developer key with `openssl rand -hex 32`, store it somewhere safe, then run `npx wrangler secret put DEV_KEY` and paste it. Without the secret the export always answers 401.
8. Smoke test (replace the address):

```sh
BASE=https://tft-planer-data.YOUR-NAME.workers.dev
curl -i $BASE/v1/health
printf '{"schema":1,"match":"00000000-0000-4000-8000-000000000001","install":"00000000-0000-4000-8000-000000000002","rounds":[]}' \
  | gzip | curl -i -X POST -H 'Content-Type: application/json' -H 'Content-Encoding: gzip' --data-binary @- $BASE/v1/matches
curl -i -X DELETE $BASE/v1/installs/00000000-0000-4000-8000-000000000002
curl -i $BASE/v1/matches
```

Expected: 200, 204, 204, 401. The second line sends the same headers as the apps. A 415 there would mean that Cloudflare unpacks the body before the Worker sees it, which the local tests cannot show.

9. In the Cloudflare dashboard, check that Workers Logs and traces are off for this Worker.
10. Put the address into `Adresse` in `windows/TFTPlaner/Spieldaten.cs` and `adresse` in `app/Spieldaten.swift`.

## Beyond the contract

* The developer key is sent as `Authorization: Bearer <key>`.
* `409` when a match ID is already stored for another installation.
* `404` for unknown paths, `500` for a failure inside the server.
* `429` also when the storage ceiling is reached.
* A `400` from the field check names the place, for example `match.rounds[3].board[0].r`. It never repeats what was sent.
* `received` is the time a match first arrived. Sending it again does not restart the 12 months.

## What it protects against

* Large uploads: at most 64 KB compressed, counted while reading, and 256 KB unpacked. Unpacking stops at the limit, so a gzip bomb is never unpacked in full.
* Free text: every field has a type and a range, lists have a maximum length, keys match `^[a-z0-9_.-]{1,64}$`, unknown fields are rejected. The server stores its own re-serialised and re-compressed copy, so text hidden in a repeated JSON key or in the gzip header is dropped.
* Floods from one address: per minute 10 uploads, 5 deletes and 60 export calls. The export limit counts every call, right key or wrong, before the key is looked at. IPv6 addresses are counted per /64 network.
* Filling the free plan: uploads stop with `429` above `MAX_ROWS` (25000) or `MAX_BYTES` (200 MB of compressed data), both in `wrangler.jsonc`.
* Guessing the key: it is compared in constant time.
* Old data: a daily job at 03:17 UTC deletes matches that arrived more than 12 months ago.

## Addresses and logs

The Worker writes no IP address and no request body anywhere. The address is only used as the key of Cloudflare's rate limit counter. Workers Logs, invocation logs, traces and Logpush are switched off in `wrangler.jsonc`, which matters because invocation logs would record request headers including the address. The code has no log calls, and errors are turned into a bare status. Do not run `wrangler tail` on the live Worker: it shows request headers to whoever runs it. Cloudflare itself still processes addresses as the network operator.

## Limits of this design

* Anyone can upload made-up matches that fit the format. There is no way to tell them apart.
* Deleting needs only the installation ID, which is random and known to that installation and to the developer.
* Rate limits are approximate and counted separately in each Cloudflare location.
* Uploads running at the same moment can pass the storage ceiling by a few matches.
* A determined flood from many addresses can use up the daily free allowance. Uploads then fail until 00:00 UTC.
* D1 Time Travel is always on. Deleted rows stay restorable by the account owner for 7 days on the free plan (30 on the paid plan). "Delete my data" and the 12 month limit take effect in the database at once, but not in that history.
* The free plan allows 10 ms of CPU per request. If large export calls fail, ask for fewer matches per call (`PAGE` in `auswertung/holen.py`).
