declare module "node:zlib" {
  export function gunzipSync(data: Uint8Array, options?: { maxOutputLength?: number }): Uint8Array;
  export function gzipSync(data: Uint8Array): Uint8Array;
}
