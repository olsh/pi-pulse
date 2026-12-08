import assert from "node:assert/strict";
import { basename } from "node:path";
import { setTimeout as wait } from "node:timers/promises";
import { test } from "node:test";
import type { ExtensionAPI } from "@earendil-works/pi-coding-agent";
import extension from "./index.ts";
import { displayText, readConfig, Reporter } from "./reporter.ts";

type Payload = Record<string, unknown>;
const config = { endpoint: new URL("http://127.0.0.1:47832/v1/snapshot"), environment: "Host" };
const ok = () => new Response(null, { status: 204 });

async function until(check: () => boolean) {
  for (let i = 0; i < 100; i++) {
    if (check()) return;
    await wait(10);
  }
  assert.ok(check(), "expected reporter update");
}

test("configuration is opt-in and remote URLs require HTTPS and a token", () => {
  const token = "x".repeat(32);
  assert.equal(readConfig({}), undefined);
  for (const url of ["bad", "http://192.168.0.1:47832", "http://user@localhost", "http://127.0.0.1/private",
    "https://guest.test", "http://localhost/?key=hidden", "file:///tmp"]) {
    assert.equal(readConfig({ PI_PULSE_URL: url }), undefined, url);
  }
  const local = readConfig({ PI_PULSE_URL: "http://127.0.0.1:47832", PI_PULSE_LABEL: "  Windows\nHost  " });
  assert.equal(local?.environment, "Windows Host");
  assert.equal(local?.endpoint.pathname, "/v1/snapshot");
  assert.equal(readConfig({ PI_PULSE_URL: "https://host.test:47832", PI_PULSE_TOKEN: token })?.token, token);
  assert.equal(displayText("a😀", 2), "a");
});

test("Pi hooks preserve Working across Ask, read Pi's title, and preserve instance across reload", async (t) => {
  const env = process.env.PI_PULSE_URL;
  process.env.PI_PULSE_URL = "http://127.0.0.1:47832";
  t.after(() => {
    if (env === undefined) delete process.env.PI_PULSE_URL;
    else process.env.PI_PULSE_URL = env;
  });
  const bodies: Payload[] = [];
  t.mock.method(globalThis, "fetch", async (_url: URL, init: RequestInit) => {
    bodies.push(JSON.parse(init.body as string));
    return ok();
  });

  let title: string | undefined;
  type Callback = (...args: unknown[]) => unknown;
  const handlers = new Map<string, Callback>();
  const fakePi = { on: (name: string, handler: Callback) => handlers.set(name, handler), getSessionName: () => title };
  const emit = (name: string, event: object = {}) =>
    assert.equal(handlers.get(name)?.(event, { cwd: process.cwd() }), undefined, name);
  t.after(() => emit("session_shutdown"));
  extension(fakePi as unknown as ExtensionAPI);

  emit("session_start");
  await until(() => bodies.length === 1);
  assert.equal(bodies[0].state, "ready");
  assert.equal(bodies[0].title, basename(process.cwd()));
  emit("agent_start");
  await until(() => bodies.at(-1)?.state === "working");
  assert.equal(handlers.has("agent_end"), false);

  emit("ui_prompt_start", { title: "private question text" });
  await until(() => bodies.at(-1)?.announce === true);
  assert.equal(bodies.at(-1)?.state, "ask");
  assert.equal(bodies.filter(body => body.announce).length, 1);
  assert.equal(JSON.stringify(bodies).includes("private question text"), false);
  emit("ui_prompt_end", { answer: "private answer text" });
  await until(() => bodies.at(-1)?.state === "working");
  emit("agent_settled");
  await until(() => bodies.at(-1)?.state === "ready");
  assert.equal(JSON.stringify(bodies).includes("private answer text"), false);

  title = "Renamed";
  emit("session_info_changed", { name: title });
  await until(() => bodies.at(-1)?.title === title);
  emit("session_shutdown");
  extension(fakePi as unknown as ExtensionAPI);
  const before = bodies.length;
  emit("session_start");
  await until(() => bodies.length > before);
  assert.equal(bodies.at(-1)?.instanceId, bodies[0].instanceId);
  assert.equal(bodies.at(-1)?.title, title);
  assert.ok(bodies.every((body, index) => index === 0 || Number(body.sequence) > Number(bodies[index - 1].sequence)));

  emit("ui_prompt_start");
  await until(() => bodies.at(-1)?.announce === true);
  emit("ui_prompt_end");
  await until(() => bodies.at(-1)?.state === "ready");
  assert.equal(bodies.filter(body => body.announce).length, 2);
});

test("a stalled receiver holds at most one request; the latest state wins", async (t) => {
  const bodies: Payload[] = [];
  t.mock.method(globalThis, "fetch", async (_url: URL, init: RequestInit) => {
    bodies.push(JSON.parse(init.body as string));
    if (bodies.length === 1) await new Promise((_, reject) => {
      init.signal!.addEventListener("abort", () => reject(new Error("aborted")), { once: true });
    });
    return ok();
  });
  const reporter = new Reporter(config, { id: "test-id", sequence: 0, askId: 0 }, "Demo");
  t.after(() => reporter.stop());
  reporter.start();
  await until(() => bodies.length === 1);
  reporter.setWorking(true);
  reporter.beginAsk();
  reporter.endAsk();
  reporter.rename("Latest");
  await wait(25);
  assert.equal(bodies.length, 1);
  for (let i = 0; i < 40 && bodies.length < 2; i++) await wait(100);
  assert.deepEqual(bodies.map(body => body.state), ["ready", "working"]);
  assert.equal(bodies[1].title, "Latest");
});

test("retrying snapshots after a lost announcement response never repeats the announcement", async (t) => {
  const bodies: Payload[] = [];
  t.mock.method(globalThis, "fetch", async (_url: URL, init: RequestInit) => {
    const body = JSON.parse(init.body as string);
    bodies.push(body);
    if (body.announce) throw new Error("response lost");
    return ok();
  });
  const reporter = new Reporter(config, { id: "test-id", sequence: 0, askId: 0 }, "Demo");
  t.after(() => reporter.stop());
  reporter.start();
  reporter.beginAsk();
  await until(() => bodies.some(body => body.announce));
  await wait(5_100); // actual heartbeat
  assert.equal(bodies.filter(body => body.announce).length, 1);
  assert.equal(bodies.at(-1)?.announce, false);
  assert.equal(bodies.at(-1)?.state, "ask");
});
