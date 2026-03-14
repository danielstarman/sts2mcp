# Sts2McpBridge

C# mod for Slay the Spire 2 (Godot 4.5.1 / .NET 9.0) that bridges the game to the MCP server over WebSocket.

## Prerequisites

- [.NET 9.0 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)
- [Godot 4.5.1 Mono](https://godotengine.org/download/archive/4.5.1-stable/) (the .NET version, for .pck export)
- Slay the Spire 2 installed via Steam

## Setup

1. Copy `local.props.example` to `local.props` and fill in your paths:
   - `STS2GamePath` — your STS2 install directory (e.g. `C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2`)
   - `GodotExePath` — path to the Godot 4.5.1 Mono executable

2. Build and deploy:
   ```bash
   cd game-mod/Sts2McpBridge
   dotnet build -c Release
   ```

   The MSBuild targets automatically:
   - Generate `project.godot` and `mod_manifest.json`
   - Copy the DLL to `<STS2GamePath>/mods/Sts2McpBridge/`
   - Export the `.pck` file using Godot headless mode

## Architecture

```
AI Agent --(MCP/stdio)--> MCP Server --(WebSocket :47152)--> This Mod
```

### Key Files

| File | Purpose |
|------|---------|
| `ModEntry.cs` | `[ModInitializer]` entry point — sets up Harmony and starts bridge |
| `BridgeLifecycle.cs` | Singleton managing WebSocket connection on background thread |
| `Bridge/WebSocketBridgeClient.cs` | WebSocket transport — sends/receives JSON messages |
| `Bridge/IntentDispatcher.cs` | Intent dispatch interface + placeholder implementation |
| `Protocol/BridgeMessages.cs` | Wire format DTOs (hello, snapshot, log, intent_result) |
| `Protocol/GameSnapshot.cs` | Game state DTOs (screen, player, combat, cards, etc.) |
| `Protocol/GameIntent.cs` | Intent + result DTOs |
| `Protocol/HardcodedSnapshot.cs` | Static factory for MVP menu-screen snapshot |
| `Protocol/UtcDateTimeOffsetConverter.cs` | JSON converter for Z-suffix DateTime format |

### JSON Serialization

The TypeScript MCP server uses camelCase field names (defined by Zod schemas in `packages/protocol`). The C# records use PascalCase. Serialization options in `WebSocketBridgeClient` handle the mapping:

- `PropertyNamingPolicy = JsonNamingPolicy.CamelCase` — PascalCase records serialize as camelCase
- `UtcDateTimeOffsetConverter` — DateTimeOffset serializes with `Z` suffix (not `+00:00`)

### Current State (Milestone 1)

The mod loads in STS2, connects to the MCP server, and sends a hardcoded menu-screen snapshot. This proves the full communication loop works. The placeholder intent dispatcher rejects all intents.

### Future Milestones

- **Milestone 2**: Live snapshot extraction using game hooks (`Hook.AfterCombatStart`, etc.)
- **Milestone 3**: Intent handling — routing intents to game actions (`PlayCardAction`, `EndPlayerTurnAction`, etc.)

## Environment Variables

| Variable | Default | Description |
|----------|---------|-------------|
| `STS2_BRIDGE_HOST` | `127.0.0.1` | WebSocket host |
| `STS2_BRIDGE_PORT` | `47152` | WebSocket port |

## Testing the Loop

1. Build the MCP server: `pnpm build` (from project root)
2. Start the MCP server (it listens on `:47152`)
3. Build and deploy the mod: `dotnet build -c Release`
4. Launch STS2
5. Use an MCP client to call:
   - `sts2_get_snapshot` — returns the hardcoded "menu" snapshot
   - `sts2_get_log_tail` — shows "Sts2McpBridge connected" message
   - `sts2_send_intent` — returns rejection from placeholder dispatcher
