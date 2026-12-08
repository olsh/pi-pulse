import {readFileSync} from "node:fs";
import {request as httpRequest} from "node:http";
import {request as httpsRequest} from "node:https";
import {isIPv4} from "node:net";
import {join} from "node:path";

export type Config = { endpoint: URL; environment: string; token?: string };
export type Instance = { id: string; sequence: number; askId: number };
type Ask = { id: number; phase: "registering" | "readyToAnnounce" | "attempted" };

export function displayText(value: string, max: number): string {
    return value.replace(/[\p{Cc}\p{Cf}]/gu, " ").trim().slice(0, max).replace(/[\uD800-\uDBFF]$/u, "");
}

export function readConfig(agentDir: string, token?: string): Config | undefined {
    try {
        const json = readFileSync(join(agentDir, "extensions", "pi-pulse.json"), "utf8");
        const settings: unknown = JSON.parse(json.replace(/^\uFEFF/, ""));
        if (!settings || typeof settings !== "object" || !("url" in settings) || typeof settings.url !== "string") return;
        const label = "label" in settings ? settings.label : undefined;
        if (label !== undefined && typeof label !== "string") return;
        const endpoint = new URL(settings.url);
        if (endpoint.username || endpoint.password || endpoint.search || endpoint.hash || endpoint.pathname !== "/") return;
        if (endpoint.protocol === "http:") {
            if (!["127.0.0.1", "localhost"].includes(endpoint.hostname)) {
                // URL canonicalizes shorthand, hex, and octal IPv4; only accept the literal dotted-decimal host.
                const literalHost = /^http:\/\/([^/:?#\\]+)(?=[:/?#]|$)/i.exec(settings.url)?.[1];
                if (literalHost !== endpoint.hostname || !isPrivateIPv4(endpoint.hostname)) return;
                // LAN HTTP is unauthenticated; never forward a token left over from HTTPS.
                token = undefined;
            }
        } else if (endpoint.protocol !== "https:" || !token) {
            return;
        }
        if (token && !/^[!-~]{32,256}$/.test(token)) return;
        endpoint.pathname = "/v1/snapshot";
        return {endpoint, token: token || undefined, environment: displayText(label ?? "", 48) || "Local"};
    } catch {
        return;
    }
}

function isPrivateIPv4(host: string): boolean {
    if (!isIPv4(host)) return false;
    const [first, second] = host.split(".").map(Number);
    return first === 10 || (first === 172 && second >= 16 && second <= 31) || (first === 192 && second === 168);
}

type Post = (config: Config, payload: string, signal: AbortSignal, directory?: string) => Promise<number | undefined>;

const post: Post = (config, payload, signal, directory) => new Promise((resolve, reject) => {
    // Pi's global fetch can use a proxy meant for model traffic. Never send
    // Pulse metadata or the token through that proxy, even for localhost.
    const request = config.endpoint.protocol === "https:" ? httpsRequest : httpRequest;
    const outgoing = request(config.endpoint, {
        agent: false,
        method: "POST",
        rejectUnauthorized: true,
        signal,
        headers: {
            "content-type": "application/json",
            "content-length": Buffer.byteLength(payload),
            // Older receivers reject unknown JSON fields but ignore this optional header.
            ...(directory ? {"pi-pulse-directory": encodeURIComponent(directory.toWellFormed())} : {}),
            ...(config.token ? {authorization: "Bearer " + config.token} : {}),
        },
    }, response => {
        resolve(response.statusCode);
        response.destroy();
    });
    outgoing.on("error", reject).end(payload);
});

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
    readonly #post: Post;
    readonly #directory?: string;

    constructor(config: Config, instance: Instance, title: string, directory?: string, transport: Post = post) {
        this.#config = config;
        this.#instance = instance;
        this.#post = transport;
        this.#title = displayText(title, 160) || "Pi";
        // Never turn a path into display metadata, even if a caller bypasses basename.
        if (directory && !/[\\/]/.test(directory)) this.#directory = displayText(directory, 160) || undefined;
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
        this.#ask = {id: ++this.#instance.askId, phase: "registering"};
        this.#schedule();
    }

    endAsk() {
        if (!this.#ask) return;
        this.#ask = undefined;
        this.#schedule();
    }

    #schedule() {
        this.#dirty = true;
        // No Pi hook waits for DNS, TLS, or a receiver response.
        queueMicrotask(() => void this.#flush());
    }

    async #flush() {
        if (!this.#active || !this.#dirty || this.#request) return;
        this.#dirty = false;
        const controller = this.#request = new AbortController();
        const timeout = setTimeout(() => controller.abort(), 2_000).unref();
        const ask = this.#ask;
        const announce = ask?.phase === "readyToAnnounce";
        if (announce) ask.phase = "attempted";
        try {
            const status = await this.#post(this.#config, JSON.stringify({
                instanceId: this.#instance.id,
                sequence: ++this.#instance.sequence,
                title: this.#title,
                environment: this.#config.environment,
                state: ask ? "ask" : this.#working ? "working" : "ready",
                askId: ask?.id,
                announce,
            }), controller.signal, this.#directory);
            // Reconnect can retry registering an Ask, but never retry the announcement:
            // the receiver may have displayed it even if its response was lost.
            if (status === 204 && ask?.phase === "registering" && this.#ask === ask) {
                ask.phase = "readyToAnnounce";
                this.#dirty = true;
            }
        } catch {
            // Offline, invalid TLS, and timeouts are intentionally silent.
        } finally {
            clearTimeout(timeout);
            this.#request = undefined;
            if (this.#active && this.#dirty) this.#schedule();
        }
    }
}
