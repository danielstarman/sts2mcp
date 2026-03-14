import { describe, expect, it } from "vitest";
import {
  PROTOCOL_VERSION,
  type GameIntent,
  type GameSnapshot,
} from "@sts2mcp/protocol";

import { InMemoryGameBridge } from "../src/bridge/InMemoryGameBridge.js";
import { Sts2ControlService } from "../src/server/Sts2ControlService.js";

function buildSnapshot(version: number): GameSnapshot {
  return {
    protocolVersion: PROTOCOL_VERSION,
    sessionId: "session-1",
    runId: "run-1",
    snapshotVersion: version,
    connectedAt: "2026-03-10T01:00:00.000Z",
    updatedAt: `2026-03-10T01:00:0${version}.000Z`,
    screen: {
      kind: "combat",
      label: "Combat",
      canProgress: false,
    },
    player: {
      classId: "ironclad",
      name: "Ironclad",
      currentHealth: 65,
      maxHealth: 80,
      gold: 99,
      energy: 3,
      block: 0,
      relics: ["Burning Blood"],
      potions: ["Strength Potion"],
    },
    combat: {
      turn: 1,
      phase: "player_turn",
      player: {
        id: "player",
        name: "Ironclad",
        currentHealth: 65,
        maxHealth: 80,
        block: 0,
        intents: [],
        statuses: [],
      },
      enemies: [
        {
          id: "jaw-worm-1",
          name: "Jaw Worm",
          currentHealth: 38,
          maxHealth: 40,
          block: 0,
          intents: ["attack"],
          statuses: [],
        },
      ],
      cards: [
        {
          instanceId: "card-1",
          cardId: "strike_red",
          name: "Strike",
          zone: "hand",
          cost: 1,
          upgraded: false,
          playable: true,
          targets: ["jaw-worm-1"],
        },
      ],
    },
    choices: [],
    availableActions: [
      {
        name: "play_card",
        description: "Play a card from hand.",
        requiresSnapshotVersion: true,
        parameters: [
          {
            name: "instanceId",
            type: "string",
            required: true,
            description: "Card instance id.",
          },
          {
            name: "targetId",
            type: "string",
            required: false,
            description: "Optional target id.",
          },
        ],
      },
      {
        name: "end_turn",
        description: "End the current turn.",
        requiresSnapshotVersion: true,
        parameters: [],
      },
    ],
    annotations: {},
  };
}

describe("Sts2ControlService", () => {
  it("returns the latest snapshot and available actions", async () => {
    const bridge = new InMemoryGameBridge(buildSnapshot(1));
    const service = new Sts2ControlService(bridge);

    const snapshot = await service.getSnapshot();
    const actions = await service.listActions();

    expect(snapshot?.snapshotVersion).toBe(1);
    expect(actions.map((action) => action.name)).toEqual(["play_card", "end_turn"]);
  });

  it("rejects intents when no game is attached", async () => {
    const bridge = new InMemoryGameBridge(null);
    const service = new Sts2ControlService(bridge);

    const result = await service.sendIntent({
      protocolVersion: PROTOCOL_VERSION,
      name: "end_turn",
      arguments: {},
    });

    expect(result.accepted).toBe(false);
    expect(result.reason).toContain("No active Slay the Spire 2 session");
  });

  it("rejects intents that are stale against the current snapshot", async () => {
    const bridge = new InMemoryGameBridge(buildSnapshot(3));
    const service = new Sts2ControlService(bridge);

    const result = await service.sendIntent({
      protocolVersion: PROTOCOL_VERSION,
      name: "end_turn",
      snapshotVersion: 2,
      arguments: {},
    });

    expect(result.accepted).toBe(false);
    expect(result.reason).toContain("Snapshot version mismatch");
  });

  it("rejects intents that are not currently legal", async () => {
    const bridge = new InMemoryGameBridge(buildSnapshot(3));
    const service = new Sts2ControlService(bridge);

    const result = await service.sendIntent({
      protocolVersion: PROTOCOL_VERSION,
      name: "buy_item",
      snapshotVersion: 3,
      arguments: {},
    });

    expect(result.accepted).toBe(false);
    expect(result.reason).toContain("Action buy_item is not currently available");
  });

  it("dispatches valid intents to the bridge", async () => {
    const bridge = new InMemoryGameBridge(buildSnapshot(4));
    const service = new Sts2ControlService(bridge);
    const intent: GameIntent = {
      protocolVersion: PROTOCOL_VERSION,
      name: "play_card",
      snapshotVersion: 4,
      arguments: {
        instanceId: "card-1",
        targetId: "jaw-worm-1",
      },
    };

    const result = await service.sendIntent(intent);

    expect(result.accepted).toBe(true);
    expect(bridge.dispatchedIntents).toEqual([intent]);
  });

  it("waits for a newer snapshot version", async () => {
    const bridge = new InMemoryGameBridge(buildSnapshot(4));
    const service = new Sts2ControlService(bridge);
    const waitPromise = service.waitForChange(4, 250);

    bridge.updateSnapshot(buildSnapshot(5));

    await expect(waitPromise).resolves.toMatchObject({
      snapshotVersion: 5,
    });
  });

  it("returns recent logs from the bridge", async () => {
    const bridge = new InMemoryGameBridge(buildSnapshot(4), [
      "[info] bridge connected",
      "[info] snapshot v4",
    ]);
    const service = new Sts2ControlService(bridge);

    await expect(service.getLogTail(10)).resolves.toEqual([
      "[info] bridge connected",
      "[info] snapshot v4",
    ]);
  });
});
