# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

sts2mcp is a Slay the Spire 2 automation workspace. An MCP server exposes semantic game control (snapshots, legal actions, typed intents) to AI agents. A C# bridge mod running inside STS2 communicates with the server over WebSocket.

## Commands

```bash
pnpm install          # install all workspace dependencies
pnpm build            # build all packages (runs tsc in each)
pnpm test             # run all tests (vitest in each package)

# Single package
pnpm --filter @sts2mcp/protocol build
pnpm --filter @sts2mcp/protocol test
pnpm --filter @sts2mcp/mcp-server build
pnpm --filter @sts2mcp/mcp-server test

# Run a single test file
pnpm --filter @sts2mcp/mcp-server exec vitest run test/Sts2ControlService.test.ts
```

The C# project (`game-mod/Sts2McpBridge`) is source-only — no dotnet build is wired into the workspace.

## Architecture

### Communication Flow

```
AI Agent ──(MCP/stdio)──▶ MCP Server ──(WebSocket :47152)──▶ STS2 Game Mod
```

### Workspace Packages (pnpm workspace, `packages/*`)

**`packages/protocol`** (`@sts2mcp/protocol`) — Shared schema library. All wire types (snapshots, intents, actions, bridge messages) are defined as Zod schemas in a single `src/index.ts`. TypeScript types are inferred from Zod. Exports `PROTOCOL_VERSION` constant (`"0.1.0"`). This is the single source of truth for the mod ↔ server contract.

**`packages/mcp-server`** (`@sts2mcp/mcp-server`) — The MCP server. Key layers:
- `src/index.ts` — Entry point. Registers 5 MCP tools (`sts2_get_snapshot`, `sts2_list_actions`, `sts2_send_intent`, `sts2_wait_for_change`, `sts2_get_log_tail`), connects via `StdioServerTransport`.
- `src/server/Sts2ControlService.ts` — Validation layer. Checks session ID, snapshot version staleness, and action legality before dispatching intents to the bridge.
- `src/bridge/GameBridge.ts` — Interface for game communication.
- `src/bridge/WebSocketGameBridge.ts` — Production implementation. Accepts mod connections, sends `dispatch_intent` messages, correlates responses by `requestId`.
- `src/bridge/InMemoryGameBridge.ts` — In-memory implementation used by tests.

### Game Mod (`game-mod/Sts2McpBridge`)

C# (.NET 8) bridge skeleton. Connects to `ws://127.0.0.1:47152`, sends `hello`/`snapshot`/`log` messages, receives `dispatch_intent`. Currently a scaffold — `PlaceholderIntentDispatcher` rejects all intents. Not compiled as part of the Node workspace.

### Example Payloads

`protocol/examples/` contains reference JSON files (combat snapshot, play-card intent, dispatch message) used by protocol tests to validate schemas.

## Key Design Patterns

- **Zod-first protocol**: Schemas define both runtime validation and TypeScript types. All data crossing the WebSocket boundary is validated against these schemas.
- **Bridge pattern**: `GameBridge` interface allows swapping WebSocket (production) vs InMemory (test) implementations.
- **Snapshot versioning**: Intents include `snapshotVersion` to prevent acting on stale game state. The service rejects mismatched versions.
- **Request/response correlation**: `WebSocketGameBridge` uses UUID `requestId` to match async intent dispatches to results.

## Environment Variables

- `STS2_BRIDGE_HOST` — WebSocket host (default: `127.0.0.1`)
- `STS2_BRIDGE_PORT` — WebSocket port (default: `47152`)
