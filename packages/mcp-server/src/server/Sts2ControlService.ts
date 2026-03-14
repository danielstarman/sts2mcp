import {
  gameIntentSchema,
  PROTOCOL_VERSION,
  type AvailableAction,
  type GameIntent,
  type GameSnapshot,
  type IntentResult,
} from "@sts2mcp/protocol";

import type { GameBridge } from "../bridge/GameBridge.js";

export class Sts2ControlService {
  public constructor(private readonly bridge: GameBridge) {}

  public async getSnapshot(): Promise<GameSnapshot | null> {
    return this.bridge.getSnapshot();
  }

  public async listActions(): Promise<AvailableAction[]> {
    return this.bridge.listActions();
  }

  public async sendIntent(intent: GameIntent): Promise<IntentResult> {
    const parsedIntent = gameIntentSchema.parse(intent);
    const snapshot = await this.bridge.getSnapshot();

    if (snapshot === null) {
      return this.rejected("No active Slay the Spire 2 session is attached.");
    }

    if (parsedIntent.sessionId !== undefined && parsedIntent.sessionId !== snapshot.sessionId) {
      return this.rejected(
        `Session mismatch: received ${parsedIntent.sessionId} but active session is ${snapshot.sessionId}.`,
        snapshot.snapshotVersion,
      );
    }

    if (
      parsedIntent.snapshotVersion !== undefined &&
      parsedIntent.snapshotVersion !== snapshot.snapshotVersion
    ) {
      return this.rejected(
        `Snapshot version mismatch: received ${parsedIntent.snapshotVersion} but current version is ${snapshot.snapshotVersion}.`,
        snapshot.snapshotVersion,
      );
    }

    if (!this.isActionAvailable(snapshot, parsedIntent.name)) {
      return this.rejected(
        `Action ${parsedIntent.name} is not currently available on screen ${snapshot.screen.kind}.`,
        snapshot.snapshotVersion,
      );
    }

    return this.bridge.dispatchIntent(parsedIntent);
  }

  public async waitForChange(
    sinceVersion: number | null,
    timeoutMs = 5_000,
  ): Promise<GameSnapshot | null> {
    return this.bridge.waitForSnapshotChange(sinceVersion, timeoutMs);
  }

  public async getLogTail(limit = 50): Promise<string[]> {
    return this.bridge.getLogTail(limit);
  }

  private rejected(reason: string, snapshotVersion: number | null = null): IntentResult {
    return {
      protocolVersion: PROTOCOL_VERSION,
      accepted: false,
      status: "rejected",
      reason,
      snapshotVersion,
      emittedAt: new Date().toISOString(),
    };
  }

  private isActionAvailable(snapshot: GameSnapshot, intentName: GameIntent["name"]): boolean {
    return snapshot.availableActions.some((action) => action.name === intentName);
  }
}
