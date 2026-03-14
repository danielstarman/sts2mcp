import { z } from "zod";

export const PROTOCOL_VERSION = "0.1.0";

export const screenKindSchema = z.enum([
  "menu",
  "combat",
  "map",
  "reward",
  "shop",
  "event",
  "rest",
  "deck",
  "settings",
  "run_complete",
  "unknown",
]);

export const intentNameSchema = z.enum([
  "start_run",
  "open_screen",
  "play_card",
  "choose_target",
  "use_potion",
  "end_turn",
  "choose_reward",
  "select_map_node",
  "buy_item",
  "make_event_choice",
  "proceed",
  "save_and_quit",
]);

export const parameterTypeSchema = z.enum([
  "string",
  "number",
  "boolean",
  "string[]",
  "number[]",
  "object",
]);

export const actionParameterSchema = z.object({
  name: z.string().min(1),
  type: parameterTypeSchema,
  required: z.boolean(),
  description: z.string().min(1),
});

export const availableActionSchema = z.object({
  name: intentNameSchema,
  description: z.string().min(1),
  requiresSnapshotVersion: z.boolean(),
  parameters: z.array(actionParameterSchema).default([]),
});

export const entitySchema = z.object({
  id: z.string().min(1),
  name: z.string().min(1),
  currentHealth: z.number().int().nonnegative(),
  maxHealth: z.number().int().positive(),
  block: z.number().int().nonnegative().default(0),
  intents: z.array(z.string()).default([]),
  statuses: z.array(z.string()).default([]),
});

export const cardViewSchema = z.object({
  instanceId: z.string().min(1),
  cardId: z.string().min(1),
  name: z.string().min(1),
  zone: z.enum(["hand", "draw", "discard", "exhaust", "limbo"]),
  cost: z.number().int(),
  upgraded: z.boolean(),
  playable: z.boolean(),
  targets: z.array(z.string()).default([]),
});

export const choiceSchema = z.object({
  id: z.string().min(1),
  label: z.string().min(1),
  kind: z.string().min(1),
  metadata: z.record(z.string(), z.unknown()).default({}),
});

export const screenStateSchema = z.object({
  kind: screenKindSchema,
  label: z.string().min(1),
  canProgress: z.boolean(),
});

export const playerStateSchema = z.object({
  classId: z.string().min(1),
  name: z.string().min(1),
  currentHealth: z.number().int().nonnegative(),
  maxHealth: z.number().int().positive(),
  gold: z.number().int().nonnegative(),
  energy: z.number().int().nonnegative(),
  block: z.number().int().nonnegative(),
  relics: z.array(z.string()).default([]),
  potions: z.array(z.string()).default([]),
});

export const combatStateSchema = z.object({
  turn: z.number().int().positive(),
  phase: z.enum(["player_turn", "enemy_turn", "resolving"]),
  player: entitySchema,
  enemies: z.array(entitySchema),
  cards: z.array(cardViewSchema),
});

export const gameSnapshotSchema = z.object({
  protocolVersion: z.literal(PROTOCOL_VERSION),
  sessionId: z.string().min(1),
  runId: z.string().nullable(),
  snapshotVersion: z.number().int().nonnegative(),
  connectedAt: z.string().datetime(),
  updatedAt: z.string().datetime(),
  screen: screenStateSchema,
  player: playerStateSchema.nullable(),
  combat: combatStateSchema.nullable(),
  choices: z.array(choiceSchema),
  availableActions: z.array(availableActionSchema),
  annotations: z.record(z.string(), z.unknown()).default({}),
});

export const gameIntentSchema = z.object({
  protocolVersion: z.literal(PROTOCOL_VERSION),
  sessionId: z.string().min(1).optional(),
  snapshotVersion: z.number().int().nonnegative().optional(),
  name: intentNameSchema,
  arguments: z.record(z.string(), z.unknown()).default({}),
});

export const intentResultSchema = z.object({
  protocolVersion: z.literal(PROTOCOL_VERSION),
  accepted: z.boolean(),
  status: z.enum(["accepted", "rejected", "dispatched"]),
  reason: z.string().nullable(),
  snapshotVersion: z.number().int().nonnegative().nullable(),
  emittedAt: z.string().datetime(),
});

export const helloMessageSchema = z.object({
  type: z.literal("hello"),
  protocolVersion: z.literal(PROTOCOL_VERSION),
  sessionId: z.string().min(1),
  modVersion: z.string().min(1),
});

export const snapshotMessageSchema = z.object({
  type: z.literal("snapshot"),
  snapshot: gameSnapshotSchema,
});

export const intentDispatchMessageSchema = z.object({
  type: z.literal("dispatch_intent"),
  requestId: z.string().min(1),
  intent: gameIntentSchema,
});

export const intentResultMessageSchema = z.object({
  type: z.literal("intent_result"),
  requestId: z.string().min(1),
  result: intentResultSchema,
});

export const logMessageSchema = z.object({
  type: z.literal("log"),
  level: z.enum(["debug", "info", "warn", "error"]),
  message: z.string().min(1),
  at: z.string().datetime(),
});

export const bridgeMessageSchema = z.discriminatedUnion("type", [
  helloMessageSchema,
  snapshotMessageSchema,
  intentDispatchMessageSchema,
  intentResultMessageSchema,
  logMessageSchema,
]);

export type ActionParameter = z.infer<typeof actionParameterSchema>;
export type AvailableAction = z.infer<typeof availableActionSchema>;
export type CardView = z.infer<typeof cardViewSchema>;
export type Choice = z.infer<typeof choiceSchema>;
export type CombatState = z.infer<typeof combatStateSchema>;
export type GameIntent = z.infer<typeof gameIntentSchema>;
export type GameSnapshot = z.infer<typeof gameSnapshotSchema>;
export type IntentName = z.infer<typeof intentNameSchema>;
export type IntentResult = z.infer<typeof intentResultSchema>;
export type BridgeMessage = z.infer<typeof bridgeMessageSchema>;
