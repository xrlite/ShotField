import { spawn } from "node:child_process";
import path from "node:path";
import { fileURLToPath } from "node:url";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const server = spawn(process.execPath, [path.join(__dirname, "shotfield_mcp_server.mjs")], {
  stdio: ["pipe", "pipe", "pipe"],
});

const requests = [
  { jsonrpc: "2.0", id: 1, method: "initialize", params: {} },
  { jsonrpc: "2.0", id: 2, method: "tools/list", params: {} },
  { jsonrpc: "2.0", id: 3, method: "tools/call", params: { name: "execute_code", arguments: {} } },
  { jsonrpc: "2.0", id: 4, method: "tools/call", params: { name: "object.spawn", arguments: { assetId: "umbrella", title: "Umbrella", position: { x: 0.2, y: 0, z: 0.2 }, yawDeg: 0, approval: true } } },
  { jsonrpc: "2.0", id: 5, method: "tools/call", params: { name: "object.spawn", arguments: { assetId: "../bad", title: "x", position: { x: 0, y: 0, z: 0 }, yawDeg: 0 } } },
  { jsonrpc: "2.0", id: 6, method: "tools/call", params: { name: "camera.set_trajectory", arguments: { camera: "B", keys: [{ seconds: 0, position: { x: 0, y: 0.3, z: -0.6 }, yawDeg: 0, pitchDeg: 0, fovDeg: 52 }, { seconds: 4, position: { x: 0, y: 0.3, z: -0.3 }, yawDeg: 0, pitchDeg: 0, fovDeg: 45 }] } } },
];

let buf = "";
const replies = new Map();
server.stdout.on("data", (d) => {
  buf += d.toString("utf8");
  for (let idx = buf.indexOf("\n"); idx >= 0; idx = buf.indexOf("\n")) {
    const line = buf.slice(0, idx).trim();
    buf = buf.slice(idx + 1);
    if (line) {
      const m = JSON.parse(line);
      replies.set(m.id, m);
    }
  }
  if (replies.size === requests.length) {
    server.kill();
    assertEq(replies.get(1).result.serverInfo.name, "shotfield-mcp-gateway", "initialize");
    assertEq(replies.get(2).result.tools.length, 7, "7 tools exposed");
    assertEq(replies.get(3).result.isError, true, "reject execute_code");
    assertEq(replies.get(4).result.isError, true, "reject self-approval");
    assertEq(replies.get(5).result.isError, true, "reject path traversal");
    assertEq(replies.get(6).result.isError, false, "accept valid trajectory");
    console.log("PASS shotfield_mcp_server stdio: 6/6 checks");
  }
});

function assertEq(a, b, label) {
  if (a !== b) {
    console.error(`FAIL ${label}: expected ${b}, got ${a}`);
    process.exit(1);
  }
}

for (const r of requests) server.stdin.write(JSON.stringify(r) + "\n");
