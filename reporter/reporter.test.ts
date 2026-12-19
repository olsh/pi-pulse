import assert from "node:assert/strict";
import {mkdirSync, mkdtempSync, rmSync, writeFileSync} from "node:fs";
import {createServer} from "node:http";
import {tmpdir} from "node:os";
import {join} from "node:path";
import {setTimeout as wait} from "node:timers/promises";
import {test, type TestContext} from "node:test";
import {createEventBus, type ExtensionAPI} from "@earendil-works/pi-coding-agent";
import extension from "./index.ts";
import {displayText, readConfig, Reporter} from "./reporter.ts";

type Payload = Record<string, unknown>;
const config = {endpoint: new URL("http://127.0.0.1:47832/v1/snapshot"), environment: "Host"};

async function until(check: () => boolean) {
    for (let i = 0; i < 100; i++) {
        if (check()) return;
        await wait(10);
    }
    assert.ok(check(), "expected reporter update");
}

function temporaryAgentDir(t: TestContext) {
    const dir = mkdtempSync(join(tmpdir(), "pi-pulse-"));
    t.after(() => rmSync(dir, {recursive: true, force: true}));
    mkdirSync(join(dir, "extensions"));
    const write = (json: string) => writeFileSync(join(dir, "extensions", "pi-pulse.json"), json);
    return {dir, write, configure: (settings: object) => write(JSON.stringify(settings))};
}

test("global extension configuration is opt-in and rejects unsafe URLs", (t) => {
    const {dir, write, configure} = temporaryAgentDir(t);
    const token = "x".repeat(32);
    assert.equal(readConfig(dir), undefined);
    for (const json of ["{", "null", "[]", "{}", '{"url":123}', '{"url":"http://localhost","label":42}']) {
        write(json);
        assert.equal(readConfig(dir), undefined, json);
    }
    for (const url of ["bad", "http://user@localhost", "http://127.0.0.1/private", "http://localhost/?key=hidden",
        "http://localhost/#anchor", "file:///tmp", "http://0.0.0.0", "http://8.8.8.8", "http://172.15.1.1",
        "http://172.32.1.1", "http://192.169.1.1", "http://[::1]", "http://host.lan:47832",
        "http://192.168.1.010:47832", "http://0xc0a80108", "http://192.168.264"]) {
        configure({url});
        assert.equal(readConfig(dir, token), undefined, url);
    }
    configure({url: "http://127.0.0.1:47832", label: "  Windows\nHost  "});
    const local = readConfig(dir);
    assert.equal(local?.environment, "Windows Host");
    assert.equal(local?.endpoint.href, "http://127.0.0.1:47832/v1/snapshot");
    write('\uFEFF{"url":"http://localhost:47832"}');
    assert.equal(readConfig(dir)?.endpoint.origin, "http://localhost:47832");
    for (const host of ["10.0.0.1", "172.16.0.1", "172.31.0.1", "192.168.0.1"]) {
        const url = `http://${host}:47832`;
        configure({url});
        const lan = readConfig(dir);
        assert.equal(lan?.endpoint.href, `${url}/v1/snapshot`);
        assert.equal(lan?.token, undefined);
        assert.deepEqual(readConfig(dir, token), lan);
    }
    configure({url: "https://host.test:47832", token});
    assert.equal(readConfig(dir), undefined);
    assert.equal(readConfig(dir, "short"), undefined);
    const remote = readConfig(dir, token);
    assert.equal(remote?.token, token);
    assert.equal(remote?.environment, "Local");
    assert.equal(displayText("a😀", 2), "a");
});

test("Pi hooks ignore headless runs and report Ask before startup and after reload", async (t) => {
    const bodies: Payload[] = [];
    const token = "x".repeat(32);
    const rawDirectory = process.platform === "win32" ? "pi-pulse % café" : "pi-pulse % café\\docs";
    const directory = process.platform === "win32" ? "pi-pulse % café" : "pi-pulse % café\uFF3Cdocs";
    const cwd = join(tmpdir(), "private-parent", rawDirectory);
    const server = createServer(async (request, response) => {
        assert.equal(request.url, "/v1/snapshot");
        assert.equal(request.headers.authorization, `Bearer ${token}`);
        assert.equal(request.headers["pi-pulse-directory"], encodeURIComponent(directory));
        let body = "";
        for await (const chunk of request.setEncoding("utf8")) body += chunk;
        bodies.push(JSON.parse(body));
        response.writeHead(204).end();
    });
    await new Promise<void>(resolve => server.listen(0, "127.0.0.1", resolve));
    const address = server.address();
    assert.ok(address && typeof address !== "string");
    const {dir, configure} = temporaryAgentDir(t);
    const url = `http://127.0.0.1:${address.port}`;
    for (const [key, value] of Object.entries({PI_CODING_AGENT_DIR: dir, PI_PULSE_TOKEN: token})) {
        const original = process.env[key];
        process.env[key] = value;
        t.after(() => {
            if (original === undefined) delete process.env[key];
            else process.env[key] = original;
        });
    }
    t.after(() => new Promise<void>(resolve => server.close(() => resolve())));
    // Pi can override global fetch with a model proxy. The reporter must not use it.
    t.mock.method(globalThis, "fetch", () => {
        throw new Error("wrong transport");
    });

    let title: string | undefined;
    type Callback = (...args: unknown[]) => unknown;
    const runtime = (mode: "tui" | "rpc" | "print" | "json", getSessionName: () => string | undefined) => {
        const handlers = new Map<string, Callback>();
        const events = createEventBus();
        const pi = {on: (name: string, handler: Callback) => handlers.set(name, handler), getSessionName, events};
        const ctx = {cwd, mode, hasUI: mode === "tui" || mode === "rpc"};
        const emit = (name: string, event: object = {}) =>
            assert.equal(handlers.get(name)?.(event, ctx), undefined, name);
        const startAsk = (flowId: string, data: object = {}) =>
            events.emit("@eko24ive/pi-ask:started", {version: 1, flowId, ...data});
        const completeAsk = (flowId: string, data: object = {}) =>
            events.emit("@eko24ive/pi-ask:completed", {version: 1, flowId, ...data});
        t.after(() => emit("session_shutdown"));
        return {pi: pi as unknown as ExtensionAPI, handlers, emit, startAsk, completeAsk};
    };
    const {pi: fakePi, handlers, emit, startAsk, completeAsk} = runtime("tui", () => title);
    extension(fakePi);
    assert.equal(handlers.size, 0);
    configure({url, label: "First label"});
    extension(fakePi);

    // A subagent can load this extension in the same process and has its own event bus.
    const worker = runtime("print", () => "Subagent");
    extension(worker.pi);
    worker.emit("ui_prompt_start", {kind: "custom"});
    worker.startAsk("headless-startup");
    await wait(25);
    assert.equal(bodies.length, 0, "headless startup must not announce Ask before session_start");
    worker.emit("session_start");
    worker.emit("agent_start");

    const json = runtime("json", () => "JSON run");
    extension(json.pi);
    json.emit("session_start");
    json.emit("agent_start");

    emit("ui_prompt_start", {kind: "custom"}); // a generic startup dialog
    await wait(25);
    assert.equal(bodies.length, 0);
    emit("ui_prompt_end", {kind: "custom"});

    // A resumed Ask can open and close while an earlier startup hook is still pending.
    emit("ui_prompt_start", {kind: "custom"});
    startAsk("resumed", {source: "ask:resume"});
    await until(() => bodies.at(-1)?.announce === true);
    assert.equal(bodies[0].state, "ask");
    assert.equal(bodies[0].title, directory);
    assert.equal(bodies[0].environment, "First label");
    assert.equal(Object.hasOwn(bodies[0], "directory"), false); // legacy JSON payload
    completeAsk("resumed", {result: {cancelled: true}});
    emit("ui_prompt_end", {kind: "custom"});
    await until(() => bodies.at(-1)?.state === "ready");
    emit("session_start");
    const afterResume = bodies.length;
    emit("ui_prompt_start", {kind: "custom"}); // e.g. /ask-settings
    await wait(25);
    emit("ui_prompt_end", {kind: "custom"});
    assert.ok(bodies.slice(afterResume).every(body => body.state === "ready" && !body.announce));

    emit("agent_start");
    await until(() => bodies.at(-1)?.state === "working");
    assert.equal(handlers.has("agent_end"), false);
    const whileWorking = bodies.length;
    emit("ui_prompt_start", {kind: "select", title: "Settings"});
    startAsk("unsupported", {version: 2});
    await wait(25);
    emit("ui_prompt_end", {kind: "select"});
    assert.ok(bodies.slice(whileWorking).every(body => body.state === "working" && !body.announce));

    startAsk("real-ask", {source: "tool", questions: [{prompt: "private question text"}]});
    await until(() => bodies.at(-1)?.announce === true);
    const askId = bodies.at(-1)?.askId;
    startAsk("real-ask"); // duplicate lifecycle event
    startAsk("overlapping");
    completeAsk("unrelated");
    emit("ui_prompt_end", {kind: "custom"});
    completeAsk("real-ask");
    const whileAsking = bodies.length;
    await wait(25);
    assert.ok(bodies.slice(whileAsking).every(body => body.state === "ask" && body.askId === askId && !body.announce));
    assert.equal(bodies.at(-1)?.state, "ask");
    assert.equal(bodies.filter(body => body.announce).length, 2);
    assert.equal(JSON.stringify(bodies).includes("private question text"), false);
    completeAsk("overlapping", {result: {answer: "private answer text"}});
    await until(() => bodies.at(-1)?.state === "working");
    emit("agent_settled");
    await until(() => bodies.at(-1)?.state === "ready");
    assert.equal(JSON.stringify(bodies).includes("private answer text"), false);

    title = "Renamed";
    emit("session_info_changed", {name: title});
    await until(() => bodies.at(-1)?.title === title);
    emit("session_shutdown");
    configure({url, label: "Reloaded label"});
    extension(fakePi);
    const before = bodies.length;
    emit("session_start");
    await until(() => bodies.length > before);
    assert.equal(bodies.at(-1)?.instanceId, bodies[0].instanceId);
    assert.equal(bodies.at(-1)?.title, title);
    assert.equal(bodies.at(-1)?.environment, "Reloaded label");
    assert.ok(bodies.every((body, index) => index === 0 || Number(body.sequence) > Number(bodies[index - 1].sequence)));

    startAsk("replayed", {source: "ask:replay"});
    await until(() => bodies.at(-1)?.announce === true);
    assert.ok(Number(bodies.at(-1)?.askId) > Number(askId));
    completeAsk("replayed");
    await until(() => bodies.at(-1)?.state === "ready");
    assert.equal(bodies.filter(body => body.announce).length, 3);

    emit("session_before_compact", {reason: "manual"});
    await until(() => bodies.at(-1)?.state === "working");
    emit("session_compact_failed", {reason: "manual", aborted: true});
    await until(() => bodies.at(-1)?.state === "ready");
    emit("session_before_compact", {reason: "manual"});
    await until(() => bodies.at(-1)?.state === "working");
    emit("session_compact", {reason: "manual"});
    await until(() => bodies.at(-1)?.state === "ready");

    emit("agent_start");
    await until(() => bodies.at(-1)?.state === "working");
    emit("session_before_compact", {reason: "threshold"});
    emit("session_compact", {reason: "threshold"});
    await wait(25);
    assert.equal(bodies.at(-1)?.state, "working");
    emit("agent_settled");
    await until(() => bodies.at(-1)?.state === "ready");

    const beforeRpc = bodies.length;
    const rpc = runtime("rpc", () => "RPC main");
    extension(rpc.pi);
    emit("session_shutdown");
    rpc.emit("session_start");
    await until(() => bodies.length > beforeRpc);
    assert.equal(bodies.at(-1)?.title, "RPC main");
    assert.ok(bodies.every(body => !["Subagent", "JSON run"].includes(String(body.title))));
});

test("a stalled receiver holds at most one request; the latest state wins", async (t) => {
    const bodies: Payload[] = [];
    const reporter = new Reporter(config, {
        id: "test-id",
        sequence: 0,
        askId: 0
    }, "Demo", undefined, async (_config, payload, signal) => {
        bodies.push(JSON.parse(payload));
        if (bodies.length === 1) await new Promise((_, reject) => {
            signal.addEventListener("abort", () => reject(new Error("aborted")), {once: true});
        });
        return 204;
    });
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
    const reporter = new Reporter(config, {
        id: "test-id",
        sequence: 0,
        askId: 0
    }, "Demo", undefined, async (_config, payload) => {
        const body = JSON.parse(payload);
        bodies.push(body);
        if (body.announce) throw new Error("response lost");
        return 204;
    });
    t.after(() => reporter.stop());
    reporter.start();
    reporter.beginAsk();
    await until(() => bodies.some(body => body.announce));
    await wait(5_100); // actual heartbeat
    assert.equal(bodies.filter(body => body.announce).length, 1);
    assert.equal(bodies.at(-1)?.announce, false);
    assert.equal(bodies.at(-1)?.state, "ask");
});
