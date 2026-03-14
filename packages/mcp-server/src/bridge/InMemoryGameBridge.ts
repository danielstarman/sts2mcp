import type {
  AvailableAction,
  GameIntent,
  GameSnapshot,
  IntentResult,
} from "@sts2mcp/protocol";
import { PROTOCOL_VERSION } from "@sts2mcp/protocol";

import type { GameBridge } from "./GameBridge.js";

type SnapshotListener = (snapshot: GameSnapshot | null) => void;

export class InMemoryGameBridge implements GameBridge {
  public readonly dispatchedIntents: GameIntent[] = [];
  private readonly listeners = new Set<SnapshotListener>();

  public constructor(
    private snapshot: GameSnapshot | null,
    private readonly logs: string[] = [],
  ) {}

  public updateSnapshot(snapshot: GameSnapshot | null): void {
    this.snapshot = snapshot;
    for (const listener of this.listeners) {
      listener(snapshot);
    }
  }

  public async getSnapshot(): Promise<GameSnapshot | null> {
    return this.snapshot;
  }

  public async waitForSnapshotChange(
    sinceVersion: number | null,
    timeoutMs: number,
  ): Promise<GameSnapshot | null> {
    if (this.snapshot !== null && sinceVersion !== this.snapshot.snapshotVersion) {
      return this.snapshot;
    }

    return new Promise((resolve) => {
      const timeout = setTimeout(() => {
        this.listeners.delete(listener);
        resolve(null);
      }, timeoutMs);

      const listener: SnapshotListener = (snapshot) => {
        if (snapshot === null) {
          return;
        }

        if (sinceVersion === null || snapshot.snapshotVersion !== sinceVersion) {
          clearTimeout(timeout);
          this.listeners.delete(listener);
          resolve(snapshot);
        }
      };

      this.listeners.add(listener);
    });
  }

  public async dispatchIntent(intent: GameIntent): Promise<IntentResult> {
    this.dispatchedIntents.push(intent);
    this.logs.push(`[info] dispatched ${intent.name}`);

    return {
      protocolVersion: PROTOCOL_VERSION,
      accepted: true,
      status: "accepted",
      reason: null,
      snapshotVersion: this.snapshot?.snapshotVersion ?? null,
      emittedAt: new Date().toISOString(),
    };
  }

  public async getLogTail(limit: number): Promise<string[]> {
    return this.logs.slice(-limit);
  }

  public async listActions(): Promise<AvailableAction[]> {
    return this.snapshot?.availableActions ?? [];
  }
}
