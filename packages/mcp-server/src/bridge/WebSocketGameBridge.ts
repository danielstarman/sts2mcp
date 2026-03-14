import { randomUUID } from "node:crypto";

import {
  bridgeMessageSchema,
  type AvailableAction,
  type BridgeMessage,
  type GameIntent,
  type GameSnapshot,
  type IntentResult,
} from "@sts2mcp/protocol";
import { WebSocketServer, type WebSocket } from "ws";

import type { GameBridge } from "./GameBridge.js";

type PendingIntent = {
  resolve: (result: IntentResult) => void;
  reject: (error: Error) => void;
  timeout: NodeJS.Timeout;
};

export type WebSocketGameBridgeOptions = {
  host?: string;
  port?: number;
  intentTimeoutMs?: number;
};

export class WebSocketGameBridge implements GameBridge {
  private readonly logs: string[] = [];
  private readonly pendingIntents = new Map<string, PendingIntent>();
  private readonly listeners = new Set<(snapshot: GameSnapshot | null) => void>();
  private readonly server: WebSocketServer;
  private activeSocket: WebSocket | null = null;
  private snapshot: GameSnapshot | null = null;

  public constructor(options: WebSocketGameBridgeOptions = {}) {
    this.server = new WebSocketServer({
      host: options.host ?? "127.0.0.1",
      port: options.port ?? 47152,
    });

    this.server.on("connection", (socket) => {
      if (this.activeSocket !== null && this.activeSocket !== socket) {
        this.activeSocket.close(1000, "superseded");
      }

      this.activeSocket = socket;
      this.appendLog("info", "game mod connected");

      socket.on("message", (message) => {
        this.handleMessage(message.toString());
      });

      socket.on("close", () => {
        if (this.activeSocket === socket) {
          this.activeSocket = null;
          this.snapshot = null;
          this.notifySnapshotListeners(null);
          this.appendLog("warn", "game mod disconnected");
        }
      });

      socket.on("error", (error) => {
        this.appendLog("error", `socket error: ${error.message}`);
      });
    });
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

      const listener = (snapshot: GameSnapshot | null) => {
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
    if (this.activeSocket === null || this.activeSocket.readyState !== this.activeSocket.OPEN) {
      throw new Error("No active Slay the Spire 2 mod bridge connection.");
    }

    const requestId = randomUUID();
    const payload = {
      type: "dispatch_intent",
      requestId,
      intent,
    } satisfies BridgeMessage;

    return new Promise((resolve, reject) => {
      const timeout = setTimeout(() => {
        this.pendingIntents.delete(requestId);
        reject(new Error(`Timed out waiting for ${intent.name} intent result.`));
      }, 10_000);

      this.pendingIntents.set(requestId, { resolve, reject, timeout });
      this.activeSocket?.send(JSON.stringify(payload));
    });
  }

  public async getLogTail(limit: number): Promise<string[]> {
    return this.logs.slice(-limit);
  }

  public async listActions(): Promise<AvailableAction[]> {
    return this.snapshot?.availableActions ?? [];
  }

  public async close(): Promise<void> {
    for (const pending of this.pendingIntents.values()) {
      clearTimeout(pending.timeout);
      pending.reject(new Error("Bridge is shutting down."));
    }

    this.pendingIntents.clear();
    await new Promise<void>((resolve, reject) => {
      this.server.close((error) => {
        if (error) {
          reject(error);
          return;
        }

        resolve();
      });
    });
  }

  private handleMessage(rawMessage: string): void {
    let parsed: BridgeMessage;

    try {
      parsed = bridgeMessageSchema.parse(JSON.parse(rawMessage));
    } catch (error) {
      const message = error instanceof Error ? error.message : "Unknown bridge parse failure.";
      this.appendLog("error", `invalid bridge message: ${message}`);
      return;
    }

    switch (parsed.type) {
      case "hello":
        this.appendLog("info", `hello from ${parsed.sessionId} mod=${parsed.modVersion}`);
        break;
      case "snapshot":
        this.snapshot = parsed.snapshot;
        this.appendLog("debug", `snapshot version=${parsed.snapshot.snapshotVersion}`);
        this.notifySnapshotListeners(parsed.snapshot);
        break;
      case "intent_result": {
        const pending = this.pendingIntents.get(parsed.requestId);
        if (pending === undefined) {
          this.appendLog("warn", `no pending intent for request ${parsed.requestId}`);
          return;
        }

        clearTimeout(pending.timeout);
        this.pendingIntents.delete(parsed.requestId);
        pending.resolve(parsed.result);
        break;
      }
      case "log":
        this.appendLog(parsed.level, parsed.message, parsed.at);
        break;
      case "dispatch_intent":
        this.appendLog("warn", "mod attempted to dispatch an intent back to the server");
        break;
    }
  }

  private notifySnapshotListeners(snapshot: GameSnapshot | null): void {
    for (const listener of this.listeners) {
      listener(snapshot);
    }
  }

  private appendLog(level: string, message: string, at?: string): void {
    this.logs.push(`[${level}] ${at ?? new Date().toISOString()} ${message}`);
  }
}
