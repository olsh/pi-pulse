import { getAgentDir, type ExtensionAPI } from "@earendil-works/pi-coding-agent";
import { randomUUID } from "node:crypto";
import { basename } from "node:path";
import { Reporter, readConfig, type Instance } from "./reporter.ts";

const instanceKey = Symbol.for("olsh.pi-pulse.v1.instance");
const globals = globalThis as typeof globalThis & { [instanceKey]?: Instance };

// Only read the lifecycle fields, never the questions or answers in these events.
function askFlowId(event: unknown): string | undefined {
  if (event && typeof event === "object" && "version" in event && event.version === 1 &&
      "flowId" in event && typeof event.flowId === "string" && event.flowId) return event.flowId;
}

export default function (pi: ExtensionAPI) {
  const config = readConfig(getAgentDir(), process.env.PI_PULSE_TOKEN);
  if (!config) return;

  // Pi can recreate the extension runtime on /reload, /new and /resume.
  // Keep one ID and monotonic counters for the actual running process.
  const instance = globals[instanceKey] ??= { id: randomUUID(), sequence: 0, askId: 0 };
  let reporter: Reporter | undefined;
  const activeAsks = new Set<string>();
  let folder = "Pi";
  let agentWorking = false;
  let compacting = false;
  const updateWorking = () => reporter?.setWorking(agentWorking || compacting);
  pi.on("session_start", (_event, ctx) => {
    if (reporter) return;
    // POSIX permits literal backslashes in basenames; show them without sending a path separator.
    const directory = basename(ctx.cwd).replaceAll("\\", "\uFF3C");
    folder = directory || "Pi";
    reporter = new Reporter(config, instance, pi.getSessionName() || folder, directory);
    updateWorking();
    if (activeAsks.size) reporter.beginAsk();
    reporter.start();
  });
  pi.on("session_info_changed", (event) => reporter?.rename(event.name || folder));
  pi.on("agent_start", () => { agentWorking = true; updateWorking(); });
  pi.on("agent_settled", () => { agentWorking = false; updateWorking(); });
  // Automatic compaction is part of the agent run. Manual compaction is not.
  const setCompacting = (reason: string, value: boolean) => {
    if (reason !== "manual") return;
    compacting = value;
    updateWorking();
  };
  pi.on("session_before_compact", (event) => setCompacting(event.reason, true));
  pi.on("session_compact", (event) => setCompacting(event.reason, false));
  pi.on("session_compact_failed", (event) => setCompacting(event.reason, false));
  // Generic UI spans include settings. Listen for pi-ask's validated flows instead.
  // A resumed Ask can open before our session_start handler creates the reporter.
  const unsubscribeStarted = pi.events.on("@eko24ive/pi-ask:started", (event) => {
    const id = askFlowId(event);
    if (!id) return;
    activeAsks.add(id);
    reporter?.beginAsk();
  });
  const unsubscribeCompleted = pi.events.on("@eko24ive/pi-ask:completed", (event) => {
    const id = askFlowId(event);
    if (id && activeAsks.delete(id) && !activeAsks.size) reporter?.endAsk();
  });
  pi.on("session_shutdown", () => {
    unsubscribeStarted();
    unsubscribeCompleted();
    activeAsks.clear();
    reporter?.stop();
    reporter = undefined;
    agentWorking = false;
    compacting = false;
  });
}
