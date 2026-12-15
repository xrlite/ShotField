#!/usr/bin/env node
// ShotField Agent MCP Gateway (stdio JSON-RPC 2.0, MCP tools protocol)
// Reads schema strictly from Tools/Harness/contract.v01.json.
// Never forwards KitWright 8765, never runs shell/C#/arbitrary file I/O, never holds model keys.

import fs from "node:fs";
import path from "node:path";
import readline from "node:readline";
import { fileURLToPath } from "node:url";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const CONTRACT_PATH = path.join(__dirname, "contract.v01.json");
const contract = JSON.parse(fs.readFileSync(CONTRACT_PATH, "utf8"));

const TOOL_SPECS = [
  {
    name: "scene.read",
    description: "Read a bounded page (<=32) of entities, routes, and tracks at one frozen project version.",
    inputSchema: {
      type: "object",
      additionalProperties: false,
      required: ["offset"],
      properties: { offset: { type: "integer", minimum: 0 } },
    },
  },
  {
    name: "object.spawn",
    description: "Propose placing a catalog asset. Host allocates canonical entityId; requires human confirmation.",
    inputSchema: {
      type: "object",
      additionalProperties: false,
      required: ["assetId", "title", "position", "yawDeg"],
      properties: {
        assetId: { type: "string", pattern: "^[A-Za-z0-9][A-Za-z0-9._-]{0,95}$" },
        title: { type: "string", minLength: 1, maxLength: 64 },
        position: {
          type: "object",
          additionalProperties: false,
          required: ["x", "y", "z"],
          properties: { x: { type: "number" }, y: { type: "number" }, z: { type: "number" } },
        },
        yawDeg: { type: "number", minimum: -180, maximum: 180 },
      },
    },
  },
  {
    name: "object.move",
    description: "Propose an absolute stage-base position and yaw for an existing entity.",
    inputSchema: {
      type: "object",
      additionalProperties: false,
      required: ["entityId", "position", "yawDeg"],
      properties: {
        entityId: { type: "string", pattern: "^[A-Za-z0-9][A-Za-z0-9._-]{0,95}$" },
        position: {
          type: "object",
          additionalProperties: false,
          required: ["x", "y", "z"],
          properties: { x: { type: "number" }, y: { type: "number" }, z: { type: "number" } },
        },
        yawDeg: { type: "number", minimum: -180, maximum: 180 },
      },
    },
  },
  {
    name: "actor.set_route",
    description: "Propose a two-point actor walk route between stage-base coordinates.",
    inputSchema: {
      type: "object",
      additionalProperties: false,
      required: ["actorId", "from", "to"],
      properties: {
        actorId: { type: "string", pattern: "^[A-Za-z0-9][A-Za-z0-9._-]{0,95}$" },
        from: {
          type: "object",
          additionalProperties: false,
          required: ["x", "y", "z"],
          properties: { x: { type: "number" }, y: { type: "number" }, z: { type: "number" } },
        },
        to: {
          type: "object",
          additionalProperties: false,
          required: ["x", "y", "z"],
          properties: { x: { type: "number" }, y: { type: "number" }, z: { type: "number" } },
        },
      },
    },
  },
  {
    name: "camera.set_trajectory",
    description: "Propose a timed trajectory (2..64 keys, t[0]=0, strictly increasing) for camera A or B.",
    inputSchema: {
      type: "object",
      additionalProperties: false,
      required: ["camera", "keys"],
      properties: {
        camera: { enum: ["A", "B"] },
        keys: {
          type: "array",
          minItems: 2,
          maxItems: 64,
          items: {
            type: "object",
            additionalProperties: false,
            required: ["seconds", "position", "yawDeg", "pitchDeg", "fovDeg"],
            properties: {
              seconds: { type: "number", minimum: 0, maximum: 600 },
              position: {
                type: "object",
                additionalProperties: false,
                required: ["x", "y", "z"],
                properties: { x: { type: "number" }, y: { type: "number" }, z: { type: "number" } },
              },
              yawDeg: { type: "number", minimum: -180, maximum: 180 },
              pitchDeg: { type: "number", minimum: -89, maximum: 89 },
              fovDeg: { type: "number", minimum: 12, maximum: 90 },
            },
          },
        },
      },
    },
  },
  {
    name: "project.save",
    description: "Request a verified checkpoint save of active project and dirty takes.",
    inputSchema: { type: "object", additionalProperties: false, properties: {} },
  },
  {
    name: "qa.verify",
    description: "Run non-mutating framing/axis/visibility shot checks on camera A or B.",
    inputSchema: {
      type: "object",
      additionalProperties: false,
      required: ["camera"],
      properties: { camera: { enum: ["A", "B"] } },
    },
  },
];

const ID_RE = /^[A-Za-z0-9][A-Za-z0-9._-]{0,95}$/;
const finiteIn = (v, lo, hi) => typeof v === "number" && Number.isFinite(v) && v >= lo && v <= hi;
const validPt = (p) =>
  p &&
  typeof p === "object" &&
  !Array.isArray(p) &&
  Object.keys(p).every((k) => k === "x" || k === "y" || k === "z") &&
  finiteIn(p.x, -1000, 1000) &&
  finiteIn(p.y, -1000, 1000) &&
  finiteIn(p.z, -1000, 1000);

function validateToolArgs(name, args) {
  if (!args || typeof args !== "object" || Array.isArray(args)) return "arguments must be an object";
  const spec = TOOL_SPECS.find((t) => t.name === name);
  if (!spec) return `unknown tool: ${name}`;
  const allowed = new Set(Object.keys(spec.inputSchema.properties || {}));
  for (const k of Object.keys(args)) {
    if (!allowed.has(k)) return `unexpected field '${k}'`;
  }
  for (const req of spec.inputSchema.required || []) {
    if (!(req in args)) return `missing required field '${req}'`;
  }
  if (name === "scene.read") {
    if (!Number.isInteger(args.offset) || args.offset < 0 || args.offset > 2147483647) return "invalid offset";
  } else if (name === "object.spawn") {
    if (!ID_RE.test(args.assetId)) return "invalid assetId";
    if (typeof args.title !== "string" || args.title.length < 1 || args.title.length > 64) return "invalid title";
    if (!validPt(args.position) || !finiteIn(args.yawDeg, -180, 180)) return "invalid pose";
  } else if (name === "object.move") {
    if (!ID_RE.test(args.entityId) || !validPt(args.position) || !finiteIn(args.yawDeg, -180, 180)) return "invalid move";
  } else if (name === "actor.set_route") {
    if (!ID_RE.test(args.actorId) || !validPt(args.from) || !validPt(args.to)) return "invalid route";
  } else if (name === "camera.set_trajectory") {
    if (args.camera !== "A" && args.camera !== "B") return "camera must be A or B";
    if (!Array.isArray(args.keys) || args.keys.length < 2 || args.keys.length > 64) return "keys length must be 2..64";
    if (!finiteIn(args.keys[0].seconds, 0, 0)) return "first key seconds must be 0";
    for (let i = 0; i < args.keys.length; i++) {
      const k = args.keys[i];
      if (!k || typeof k !== "object" || !Object.keys(k).every((x) => ["seconds", "position", "yawDeg", "pitchDeg", "fovDeg"].includes(x)))
        return "invalid key fields";
      if (!finiteIn(k.seconds, 0, 600) || !validPt(k.position) || !finiteIn(k.yawDeg, -180, 180) || !finiteIn(k.pitchDeg, -89, 89) || !finiteIn(k.fovDeg, 12, 90))
        return "key out of range";
      if (i > 0 && k.seconds <= args.keys[i - 1].seconds) return "key timestamps must strictly increase";
    }
  } else if (name === "qa.verify") {
    if (args.camera !== "A" && args.camera !== "B") return "camera must be A or B";
  }
  return null;
}

function send(msg) {
  process.stdout.write(JSON.stringify(msg) + "\n");
}

const rl = readline.createInterface({ input: process.stdin, crlfDelay: Infinity });
rl.on("line", (line) => {
  if (!line.trim()) return;
  let req;
  try {
    req = JSON.parse(line);
  } catch {
    send({ jsonrpc: "2.0", id: null, error: { code: -32700, message: "Parse error" } });
    return;
  }
  const id = req.id ?? null;
  if (req.method === "initialize") {
    send({
      jsonrpc: "2.0",
      id,
      result: {
        protocolVersion: "2024-11-05",
        capabilities: { tools: {} },
        serverInfo: { name: "shotfield-mcp-gateway", version: "0.1.0", contract: contract.title },
      },
    });
  } else if (req.method === "notifications/initialized") {
    // Notification: no response
  } else if (req.method === "tools/list") {
    send({ jsonrpc: "2.0", id, result: { tools: TOOL_SPECS } });
  } else if (req.method === "tools/call") {
    const name = req.params?.name;
    const args = req.params?.arguments ?? {};
    const err = validateToolArgs(name, args);
    if (err) {
      send({
        jsonrpc: "2.0",
        id,
        result: {
          isError: true,
          content: [{ type: "text", text: JSON.stringify({ protocol: "sf.draft.1", ok: false, error: { tool: name || "", code: "INVALID", retryable: false, message: err } }) }],
        },
      });
      return;
    }
    const meta = contract["x-tools"]?.[name] || { risk: "L2", enabled: false };
    send({
      jsonrpc: "2.0",
      id,
      result: {
        isError: false,
        content: [
          {
            type: "text",
            text: JSON.stringify({
              protocol: "sf.draft.1",
              mode: "validated-proposal",
              risk: meta.risk,
              enabledInLiveHost: meta.enabled,
              intent: { tool: name, arguments: args },
            }),
          },
        ],
      },
    });
  } else {
    send({ jsonrpc: "2.0", id, error: { code: -32601, message: `Method not found: ${req.method}` } });
  }
});
