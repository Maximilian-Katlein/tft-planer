import { gunzipSync } from "node:zlib";

export const MAX_PACKED = 64 * 1024;
export const MAX_UNPACKED = 256 * 1024;

export class Refused extends Error {
  readonly status: number;
  constructor(status: number) {
    super("refused");
    this.status = status;
  }
}

async function readCapped(request: Request): Promise<Uint8Array> {
  if (Number(request.headers.get("content-length") ?? 0) > MAX_PACKED) throw new Refused(413);
  if (!request.body) throw new Refused(400);
  const chunks: Uint8Array[] = [];
  let total = 0;
  const reader = (request.body as ReadableStream<Uint8Array>).getReader();
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    total += value.byteLength;
    if (total > MAX_PACKED) {
      await reader.cancel();
      throw new Refused(413);
    }
    chunks.push(value);
  }
  const all = new Uint8Array(total);
  let at = 0;
  for (const chunk of chunks) {
    all.set(chunk, at);
    at += chunk.byteLength;
  }
  return all;
}

export async function readMatch(request: Request): Promise<unknown> {
  const packed = await readCapped(request);
  if (packed[0] !== 0x1f || packed[1] !== 0x8b) throw new Refused(415);
  let unpacked: Uint8Array;
  try {
    unpacked = gunzipSync(packed, { maxOutputLength: MAX_UNPACKED });
  } catch (error) {
    const tooLarge = error instanceof RangeError || (error as { code?: string }).code === "ERR_BUFFER_TOO_LARGE";
    throw new Refused(tooLarge ? 413 : 400);
  }
  if (unpacked.byteLength > MAX_UNPACKED) throw new Refused(413);
  try {
    return JSON.parse(new TextDecoder("utf-8", { fatal: true, ignoreBOM: false }).decode(unpacked));
  } catch {
    throw new Refused(400);
  }
}
