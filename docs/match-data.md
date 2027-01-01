# Match data

TFT-Planer can send one file per match to the developer, so the Engine coach can be improved with what really happened in games. The app asks once and sends nothing before you say yes. You can change your answer in the settings, look at every file before it goes out, and delete everything you sent.

## What is sent

One JSON file per match. Everything in it is listed here.

| Field | Meaning |
|---|---|
| `schema` | Version of this format, currently `1` |
| `match` | Random ID of the match |
| `install` | Random ID of the installation, made by the app. It is not linked to your Riot account |
| `app`, `os`, `lang` | App version, `windows` or `mac`, `de` or `en` |
| `rank` | The rank chosen in the settings |
| `patch` | TFT patch of the comp data |
| `coach` | Coaches used in this match: `normal`, `sologesang`, `engine` |
| `day`, `minutes` | Date and length of the match |
| `placement` | 1 to 8, or `null` when unknown |
| `lastRound`, `level`, `hp` | Last known state |
| `rounds` | One entry per round, see below |

Each round:

| Field | Meaning |
|---|---|
| `round` | For example `3-2` |
| `comp` | Key of the comp the coach was playing for |
| `gold`, `level` | Two numbers: at the start and at the end of the round, each can be `null` |
| `xp`, `hp`, `streak` | At the start of the round. Losing streaks are negative |
| `rolls`, `shopRead` | Counted rerolls, and whether the shop could be read at all |
| `shops`, `bought` | Units offered, one list per shop, and units bought |
| `augments` | Your augments |
| `board` | Your units before the fight: `u` unit, `s` stars, `r` row 0 to 3 from the front, `c` column 0 to 6, `i` items |
| `bench` | The same with `p` bench slot 0 to 8 instead of row and column |
| `items` | Items and components not yet on a unit |
| `enemy` | The opponent's units in the fight, in the same form as `board`, without a name |
| `advice` | What the Engine coach said, see below |
| `ai` | Item and unit chosen by the AI in the background: `item`, `u` |
| `odds` | Predicted chances from 0 to 1: `top4`, `win`, `fight` |
| `won` | Result of the fight, or `null` |
| `fixes` | Right-click corrections: `was` unit the app had assumed or `null`, `is` real unit, `s` stars, `at` `board` or `bench` |

Each entry in `advice`:

| Field | Meaning |
|---|---|
| `t` | Seconds since the start of the round |
| `gold` | `do` one of `SAVE`, `XP`, `LEVEL`, `ROLL`, `LEVEL_ROLL`, `n` amount, `level`, `until` unit, `stars` |
| `buy` | `u` unit, `s` stars afterwards, `field` true when it goes on the board |
| `place` | `u` unit, `r`, `c`, `bench` slot it comes from or `null`, `for` unit it replaces or `null` |
| `sell` | `u` unit, `p` bench slot or `null` |
| `build` | `item`, `u` unit |
| `hold` | `item`, `u` unit |
| `share` | How sure the Engine was about the comp, 0 to 1 |

`buy`, `place` and `sell` are lists. `build`, `hold` and `ai` are one object or `null`, and `u` in them can be `null`. A round holds at most 40 shops, 12 entries of advice and 20 corrections.

Units, items, augments and comps are keys from the app's data files. They match `^[a-z0-9_.-]{1,64}$`. Optional single values are sent as `null` when unknown, lists are sent empty. An `advice` entry never has an unknown `gold.do`.

## What is never sent

- Names of players, yours or anyone else's
- Screenshots, video or sound
- Texts written by the AI, your API key, file paths or your account
- The server does not store IP addresses

## Storage

The files are stored in a private database at Cloudflare in the EU that only the developer can read. Each match is deleted after 12 months. **Delete my data** in the settings removes everything sent from your installation from the database at once.

Two copies can last a little longer. Cloudflare keeps a restore history of the database for 7 days. The developer downloads matches to analyse them, and deleted matches disappear from those downloads with the next full download.

## Server

| Request | Answer |
|---|---|
| `GET /v1/health` | `200` |
| `POST /v1/matches` with a gzip body | `204`, sending the same match again replaces it |
| `DELETE /v1/installs/<install>` | `204` |
| `GET /v1/matches?after=<seq>&limit=<n>` with `Authorization: Bearer <developer key>` | One JSON object per line: `{"seq":…,"received":"…","data":{…}}` |

Errors: `400` broken or an unknown field, `401` wrong key, `404` unknown path, `409` the match belongs to another installation, `413` larger than 64 KB packed or 256 KB unpacked, `415` not gzip, `429` too many requests or storage full.
