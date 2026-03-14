import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { z } from "zod";

import { gameIntentSchema, PROTOCOL_VERSION } from "@sts2mcp/protocol";

import { WebSocketGameBridge } from "./bridge/WebSocketGameBridge.js";
import { Sts2ControlService } from "./server/Sts2ControlService.js";

const bridge = new WebSocketGameBridge({
  host: process.env.STS2_BRIDGE_HOST,
  port: process.env.STS2_BRIDGE_PORT === undefined ? undefined : Number(process.env.STS2_BRIDGE_PORT),
});

const service = new Sts2ControlService(bridge);

const server = new McpServer({
  name: "sts2mcp",
  version: PROTOCOL_VERSION,
});

server.registerTool(
  "sts2_get_snapshot",
  {
    title: "Get Slay the Spire 2 Snapshot",
    description: "Return the most recent game snapshot from the connected Slay the Spire 2 mod.",
    inputSchema: {},
  },
  async () => {
    const snapshot = await service.getSnapshot();
    return {
      content: [
        {
          type: "text",
          text: snapshot === null ? "No active Slay the Spire 2 session." : JSON.stringify(snapshot, null, 2),
        },
      ],
      structuredContent: {
        snapshot,
      },
    };
  },
);

server.registerTool(
  "sts2_list_actions",
  {
    title: "List Available Slay the Spire 2 Actions",
    description: "Return the semantic actions currently available in the active Slay the Spire 2 state.",
    inputSchema: {},
  },
  async () => {
    const actions = await service.listActions();
    return {
      content: [
        {
          type: "text",
          text: actions.length === 0 ? "No currently available actions." : JSON.stringify(actions, null, 2),
        },
      ],
      structuredContent: {
        actions,
      },
    };
  },
);

server.registerTool(
  "sts2_send_intent",
  {
    title: "Send Slay the Spire 2 Intent",
    description: "Send a semantic game intent such as play_card, choose_reward, or end_turn.",
    inputSchema: z.object({
      sessionId: z.string().optional(),
      snapshotVersion: z.number().int().nonnegative().optional(),
      name: gameIntentSchema.shape.name,
      arguments: z.record(z.string(), z.unknown()).default({}),
    }).shape,
  },
  async (arguments_) => {
    const result = await service.sendIntent({
      protocolVersion: PROTOCOL_VERSION,
      sessionId: arguments_.sessionId,
      snapshotVersion: arguments_.snapshotVersion,
      name: arguments_.name,
      arguments: arguments_.arguments,
    });

    return {
      content: [
        {
          type: "text",
          text: JSON.stringify(result, null, 2),
        },
      ],
      structuredContent: {
        result,
      },
    };
  },
);

server.registerTool(
  "sts2_wait_for_change",
  {
    title: "Wait for Slay the Spire 2 Change",
    description: "Block until the game snapshot changes or a timeout is reached.",
    inputSchema: z.object({
      sinceVersion: z.number().int().nonnegative().nullable().default(null),
      timeoutMs: z.number().int().positive().max(30_000).default(5_000),
    }).shape,
  },
  async (arguments_) => {
    const snapshot = await service.waitForChange(arguments_.sinceVersion, arguments_.timeoutMs);
    return {
      content: [
        {
          type: "text",
          text:
            snapshot === null
              ? "Timed out waiting for a snapshot change."
              : JSON.stringify(snapshot, null, 2),
        },
      ],
      structuredContent: {
        snapshot,
      },
    };
  },
);

server.registerTool(
  "sts2_get_log_tail",
  {
    title: "Get Slay the Spire 2 Bridge Logs",
    description: "Return recent bridge log lines for debugging connectivity or intent handling.",
    inputSchema: z.object({
      limit: z.number().int().positive().max(500).default(50),
    }).shape,
  },
  async (arguments_) => {
    const lines = await service.getLogTail(arguments_.limit);
    return {
      content: [
        {
          type: "text",
          text: lines.join("\n"),
        },
      ],
      structuredContent: {
        lines,
      },
    };
  },
);

const transport = new StdioServerTransport();
await server.connect(transport);
