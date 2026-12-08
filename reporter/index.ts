import type { ExtensionAPI } from "@earendil-works/pi-coding-agent";
import { randomUUID } from "node:crypto";
import { basename } from "node:path";
import { Reporter, readConfig, type Instance } from "./reporter.ts";

const instanceKey = Symbol.for("olsh.pi-pulse.v1.instance");
const globals = globalThis as typeof globalThis & { [instanceKey]?: Instance };

export default function (pi: ExtensionAPI) {
  const config = readConfig(process.env);
  if (!config) return;

  // Pi can recreate the extension runtime on /reload, /new and /resume.
  // Keep one ID and monotonic counters for the actual running process.
  const instance = globals[instanceKey] ??= { id: randomUUID(), sequence: 0, askId: 0 };
  let reporter: Reporter | undefined;
  let folder = "Pi";
  pi.on("session_start", (_event, ctx) => {
    reporter?.stop();
    folder = basename(ctx.cwd) || "Pi";
    reporter = new Reporter(config, instance, pi.getSessionName() || folder);
    reporter.start();
  });
  pi.on("session_info_changed", (event) => reporter?.rename(event.name || folder));
  pi.on("agent_start", () => reporter?.setWorking(true));
  pi.on("agent_settled", () => reporter?.setWorking(false));
  // The outer span is coalesced by Pi. Never inspect either prompt event's payload.
  pi.on("ui_prompt_start", () => reporter?.beginAsk());
  pi.on("ui_prompt_end", () => reporter?.endAsk());
  pi.on("session_shutdown", () => {
    reporter?.stop();
    reporter = undefined;
  });
}
