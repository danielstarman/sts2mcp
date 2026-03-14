# Sts2McpBridge

This project is the in-game half of `sts2mcp`. It intentionally stops at a loader-agnostic bridge scaffold because the current machine does not have a local STS2 install or `dotnet`, and the exact mod entrypoint should be verified against the installed game's loader.

## What Is Implemented

- Protocol DTOs that mirror the MCP bridge contract.
- A localhost WebSocket client that:
  - connects to `ws://127.0.0.1:47152`
  - sends `hello`, `snapshot`, and `log` messages
  - receives `dispatch_intent` requests
  - returns `intent_result` messages
- A placeholder intent dispatcher so the transport can be exercised before gameplay hooks exist.

## What Needs Wiring Against The Real Game

- Mod loader entrypoint and lifecycle hooks.
- Snapshot extraction from actual STS2 game state.
- Semantic intent handlers that call into combat, map, reward, shop, and menu systems.
- Harmony or equivalent patch registration once the installed game assemblies are confirmed.
