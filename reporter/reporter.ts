export type Config = { endpoint: URL; environment: string; token?: string };
export type Instance = { id: string; sequence: number; askId: number };
type Ask = { id: number; delivered: boolean; announceAttempted: boolean };

export function displayText(value: string, max: number): string {
  return value.replace(/[\p{Cc}\p{Cf}]/gu, " ").trim().slice(0, max).replace(/[\uD800-\uDBFF]$/u, "");
}

export function readConfig(env: NodeJS.ProcessEnv): Config | undefined {
  if (!env.PI_PULSE_URL) return;
  try {
    const endpoint = new URL(env.PI_PULSE_URL);
    if (endpoint.username || endpoint.password || endpoint.search || endpoint.hash || endpoint.pathname !== "/") return;
    const token = env.PI_PULSE_TOKEN || undefined;
    if (token && !/^[!-~]{32,256}$/.test(token)) return;
    if (endpoint.protocol === "http:") {
      if (!["127.0.0.1", "localhost"].includes(endpoint.hostname)) return;
    } else if (endpoint.protocol !== "https:" || !token) {
      return;
    }
    endpoint.pathname = "/v1/snapshot";
    return { endpoint, token, environment: displayText(env.PI_PULSE_LABEL || "", 48) || "Local" };
  } catch {
    return;
  }
}

export class Reporter {
  #title: string;
  #working = false;
  #ask?: Ask;
  #heartbeat?: NodeJS.Timeout;
  #request?: AbortController;
  #dirty = false;
  #active = false;

  readonly #config: Config;
  readonly #instance: Instance;

  constructor(config: Config, instance: Instance, title: string) {
    this.#config = config;
    this.#instance = instance;
    this.#title = displayText(title, 160) || "Pi";
  }

  start() {
    if (this.#active) return;
    this.#active = true;
    this.#heartbeat = setInterval(() => this.#schedule(), 5_000).unref();
    this.#schedule();
  }

  stop() {
    this.#active = false;
    clearInterval(this.#heartbeat);
    this.#request?.abort();
  }

  rename(title: string) {
    const next = displayText(title, 160) || "Pi";
    if (next === this.#title) return;
    this.#title = next;
    this.#schedule();
  }

  setWorking(working: boolean) {
    if (this.#working === working) return;
    this.#working = working;
    this.#schedule();
  }

  beginAsk() {
    if (this.#ask) return;
    this.#ask = { id: ++this.#instance.askId, delivered: false, announceAttempted: false };
    this.#schedule();
  }

  endAsk() {
    if (!this.#ask) return;
    this.#ask = undefined;
    this.#schedule();
  }

  #schedule() {
    this.#dirty = true;
    // No Pi hook waits for DNS, TLS, the network, or even fetch setup.
    queueMicrotask(() => void this.#flush());
  }

  async #flush() {
    if (!this.#active || !this.#dirty || this.#request) return;
    this.#dirty = false;
    const controller = this.#request = new AbortController();
    const timeout = setTimeout(() => controller.abort(), 2_000).unref();
    const ask = this.#ask;
    const announce = !!ask?.delivered && !ask.announceAttempted;
    if (announce) ask.announceAttempted = true;
    try {
      const response = await fetch(this.#config.endpoint, {
        method: "POST",
        redirect: "error",
        headers: {
          "content-type": "application/json",
          ...(this.#config.token ? { authorization: "Bearer " + this.#config.token } : {}),
        },
        signal: controller.signal,
        body: JSON.stringify({
          instanceId: this.#instance.id,
          sequence: ++this.#instance.sequence,
          title: this.#title,
          environment: this.#config.environment,
          state: ask ? "ask" : this.#working ? "working" : "ready",
          askId: ask?.id,
          announce,
        }),
      });
      // Reconnect can retry registering an Ask, but never retry the announcement:
      // the receiver may have displayed it even if its response was lost.
      if (response.status === 204 && ask && this.#ask === ask && !ask.delivered) {
        ask.delivered = true;
        this.#dirty = true;
      }
      await response.body?.cancel();
    } catch {
      // Offline, invalid TLS, and timeouts are intentionally silent.
    } finally {
      clearTimeout(timeout);
      this.#request = undefined;
      if (this.#active && this.#dirty) this.#schedule();
    }
  }
}
