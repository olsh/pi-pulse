import { getAgentDir, type ExtensionAPI, type ExtensionContext } from "@earendil-works/pi-coding-agent";
import { randomUUID } from "node:crypto";
import { basename } from "node:path";
import { Reporter, readConfig, type Instance } from "./reporter.ts";

const instanceKey = Symbol.for("olsh.pi-pulse.v1.instance");
const globals = globalThis as typeof globalThis & { [instanceKey]?: Instance };

export default function (pi: ExtensionAPI) {
  const config = readConfig(getAgentDir(), process.env.PI_PULSE_TOKEN);
  if (!config) return;

  // Pi can recreate the extension runtime on /reload, /new and /resume.
  // Keep one ID and monotonic counters for the actual running process.
  const instance = globals[instanceKey] ??= { id: randomUUID(), sequence: 0, askId: 0 };
  let reporter: Reporter | undefined;
  let folder = "Pi";
  let agentWorking = false;
  let compacting = false;
  const updateWorking = () => reporter?.setWorking(agentWorking || compacting);
  const ensureReporter = (ctx: ExtensionContext) => {
    if (!reporter) {
      // POSIX permits literal backslashes in basenames; show them without sending a path separator.
      const directory = basename(ctx.cwd).replaceAll("\\", "\uFF3C");
      folder = directory || "Pi";
      reporter = new Reporter(config, instance, pi.getSessionName() || folder, directory);
      updateWorking();
      reporter.start();
    }
    return reporter;
  };
  pi.on("session_start", (_event, ctx) => { ensureReporter(ctx); });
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
  // Pi coalesces the outer span. A startup prompt can arrive before our
  // session_start handler; use the context but never inspect the prompt payload.
  pi.on("ui_prompt_start", (_event, ctx) => ensureReporter(ctx).beginAsk());
  pi.on("ui_prompt_end", () => reporter?.endAsk());
  pi.on("session_shutdown", () => {
    reporter?.stop();
    reporter = undefined;
    agentWorking = false;
    compacting = false;
  });
}
