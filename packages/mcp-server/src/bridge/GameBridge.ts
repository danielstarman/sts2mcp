import type { AvailableAction, GameIntent, GameSnapshot, IntentResult } from "@sts2mcp/protocol";

export interface GameBridge {
  getSnapshot(): Promise<GameSnapshot | null>;
  waitForSnapshotChange(sinceVersion: number | null, timeoutMs: number): Promise<GameSnapshot | null>;
  dispatchIntent(intent: GameIntent): Promise<IntentResult>;
  getLogTail(limit: number): Promise<string[]>;
  listActions(): Promise<AvailableAction[]>;
}
