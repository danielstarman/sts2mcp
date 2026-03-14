import { readFile } from "node:fs/promises";
import { resolve } from "node:path";

import { describe, expect, it } from "vitest";

import {
  bridgeMessageSchema,
  gameIntentSchema,
  gameSnapshotSchema,
} from "../src/index.js";

async function loadJson(relativePath: string): Promise<unknown> {
  const absolutePath = resolve(import.meta.dirname, "../../../", relativePath);
  const raw = await readFile(absolutePath, "utf8");
  return JSON.parse(raw);
}

describe("protocol schemas", () => {
  it("accepts the example combat snapshot", async () => {
    const payload = await loadJson("protocol/examples/combat-snapshot.json");

    expect(() => gameSnapshotSchema.parse(payload)).not.toThrow();
  });

  it("accepts the example play-card intent", async () => {
    const payload = await loadJson("protocol/examples/play-card-intent.json");

    expect(() => gameIntentSchema.parse(payload)).not.toThrow();
  });

  it("accepts the example dispatch-intent envelope", async () => {
    const payload = await loadJson("protocol/examples/dispatch-intent-message.json");

    expect(() => bridgeMessageSchema.parse(payload)).not.toThrow();
  });
});
