// Loads the real Companion scripts, in the order index.html lists them, into an isolated VM
// context with a minimal DOM, fetch, storage, WebSocket and a manually advanced clock.
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import vm from 'node:vm';

const webRoot = fileURLToPath(new URL('../../FrameHub.Companion/wwwroot/', import.meta.url));
const indexHtml = readFileSync(webRoot + 'index.html', 'utf8');
const scripts = [...indexHtml.matchAll(/<script src="\/(js\/[\w-]+\.js)/g)].map(match => match[1])
    .map(path => new vm.Script(readFileSync(webRoot + path, 'utf8'), { filename: webRoot + path }));
const markup = [...indexHtml.matchAll(/<([a-z0-9]+)\b([^>]*?)\sid="([\w-]+)"([^>]*)>/g)]
    .map(([, tag, before, id, after]) => ({ tag, id, classes: /class="([^"]*)"/.exec(before + after)?.[1] ?? '' }));

class FakeElement {
    constructor(tag, classes = '') {
        this.tagName = tag.toUpperCase();
        this.className = classes;
        this.children = [];
        this.attributes = new Map();
        this.listeners = new Map();
        this.htmlWrites = [];
        this.style = {};
        this.disabled = false;
        this.checked = false;
        this.title = '';
        this.text = '';
        this.ownValue = null;
        this.queried = new Map();
    }

    get classList() {
        const read = () => new Set(this.className.split(/\s+/).filter(Boolean));
        const write = set => { this.className = [...set].join(' '); };
        return {
            add: name => write(read().add(name)),
            remove: name => { const set = read(); set.delete(name); write(set); },
            contains: name => read().has(name),
            toggle: (name, force) => {
                const set = read();
                const on = force === undefined ? !set.has(name) : Boolean(force);
                if (on) set.add(name); else set.delete(name);
                write(set);
                return on;
            }
        };
    }

    get textContent() { return this.text + this.children.map(child => child.textContent).join(''); }
    set textContent(value) { this.children = []; this.text = String(value); }
    set innerHTML(value) { this.children = []; this.text = ''; this.htmlWrites.push(value); }
    get innerHTML() { return this.htmlWrites.at(-1) ?? ''; }
    get firstChild() { return this.children[0] ?? null; }

    // A select without an explicit choice reports its first option, as a browser does.
    get value() { return this.ownValue ?? (this.tagName === 'SELECT' ? this.children[0]?.value ?? '' : ''); }
    set value(next) { this.ownValue = String(next); }

    appendChild(child) { this.children.push(child); return child; }
    removeChild(child) { this.children.splice(this.children.indexOf(child), 1); return child; }
    replaceChildren(...next) { this.text = ''; this.children = next; }
    setAttribute(name, value) { this.attributes.set(name, String(value)); }
    getAttribute(name) { return this.attributes.get(name) ?? null; }

    querySelector(selector) {
        if (!this.queried.has(selector)) this.queried.set(selector, new FakeElement('span'));
        return this.queried.get(selector);
    }

    getContext() { return new Proxy({}, { get: (target, name) => target[name] ?? (() => {}) }); }

    addEventListener(type, handler) {
        this.listeners.set(type, [...(this.listeners.get(type) ?? []), handler]);
    }

    /** Dispatches and then settles: the page's listeners do not return their promises. */
    async fire(type) {
        const event = { preventDefault() {} };
        for (const handler of this.listeners.get(type) ?? []) handler(event);
        await settle();
    }

    /** Depth-first search of rendered descendants by class name. */
    find(className) {
        return this.children.flatMap(child => [
            ...(child.classList.contains(className) ? [child] : []),
            ...child.find(className)
        ]);
    }
}

class FakeStorage {
    constructor(entries) { this.map = new Map(Object.entries(entries)); }
    getItem(key) { return this.map.get(key) ?? null; }
    setItem(key, value) { this.map.set(key, String(value)); }
    removeItem(key) { this.map.delete(key); }
}

class FakeClock {
    constructor() { this.now = 1_000_000; this.timers = new Map(); this.nextId = 1; }
    add(handler, delay, repeat) {
        this.timers.set(this.nextId, { handler, at: this.now + delay, every: repeat ? delay : null });
        return this.nextId++;
    }
    get intervals() { return [...this.timers.values()].filter(timer => timer.every !== null).map(timer => timer.every); }
    get timeouts() { return [...this.timers.values()].filter(timer => timer.every === null).map(timer => timer.at - this.now); }

    async advance(ms) {
        const end = this.now + ms;
        for (;;) {
            const due = [...this.timers].filter(([, t]) => t.at <= end).sort((a, b) => a[1].at - b[1].at)[0];
            if (!due) break;
            const [id, timer] = due;
            this.now = timer.at;
            if (timer.every === null) this.timers.delete(id); else timer.at += timer.every;
            timer.handler();
            await settle();
        }
        this.now = end;
    }
}

/** Lets every already-resolved promise chain in the page run to completion. */
export async function settle() {
    for (let i = 0; i < 5; i++) await new Promise(resolve => setImmediate(resolve));
}

export function reply(status, body) {
    return { status, ok: status >= 200 && status < 300, json: async () => structuredClone(body), blob: async () => body };
}

export function deferred() {
    let resolve;
    const promise = new Promise(done => { resolve = done; });
    return { promise, resolve };
}

export function loadPage({ credential = null, hash = '', local = {}, session = {} } = {}) {
    const elements = new Map(markup.map(({ tag, id, classes }) => [id, new FakeElement(tag, classes)]));
    const documentListeners = new FakeElement('document');
    const windowListeners = new FakeElement('window');
    const clock = new FakeClock();
    const routes = new Map();
    const requests = [];
    const sockets = [];
    const revokedUrls = [];
    const historyUrls = [];

    class FakeWebSocket {
        static CONNECTING = 0;
        static OPEN = 1;
        constructor(url, protocols) {
            this.url = url;
            this.protocols = protocols;
            this.readyState = FakeWebSocket.CONNECTING;
            this.closed = false;
            sockets.push(this);
        }
        open() { this.readyState = FakeWebSocket.OPEN; this.onopen?.(); }
        receive(data) { this.onmessage?.({ data: JSON.stringify(data) }); }
        close() { this.closed = true; this.readyState = 3; this.onclose?.(); }
    }

    let objectUrls = 0;
    const context = vm.createContext({
        console,
        localStorage: new FakeStorage({ ...(credential ? { companion_credential: credential } : {}), ...local }),
        sessionStorage: new FakeStorage(session),
        navigator: { language: 'en-US', languages: ['en-US'] },
        location: { hash, pathname: '/', search: '', protocol: 'http:', host: 'companion.test' },
        history: { replaceState: (_, __, url) => historyUrls.push(url) },
        document: {
            readyState: 'loading',
            documentElement: new FakeElement('html'),
            getElementById: id => elements.get(id) ?? null,
            createElement: tag => new FakeElement(tag),
            querySelectorAll: () => [],
            addEventListener: (type, handler) => documentListeners.addEventListener(type, handler)
        },
        addEventListener: (type, handler) => windowListeners.addEventListener(type, handler),
        dispatchEvent: () => true,
        CustomEvent: class { constructor(type, init) { this.type = type; this.detail = init?.detail; } },
        URL: {
            createObjectURL: () => `blob:${++objectUrls}`,
            revokeObjectURL: url => revokedUrls.push(url)
        },
        WebSocket: FakeWebSocket,
        setTimeout: (handler, delay = 0) => clock.add(handler, delay, false),
        setInterval: (handler, delay) => clock.add(handler, delay, true),
        clearTimeout: id => clock.timers.delete(id),
        clearInterval: id => clock.timers.delete(id),
        fetch: async (url, options = {}) => {
            const method = options.method ?? 'GET';
            requests.push({ method, url, headers: options.headers ?? {}, body: options.body && JSON.parse(options.body) });
            const handler = routes.get(`${method} ${url.split('?')[0]}`);
            return handler ? handler(url) : reply(404, null);
        },
        readClock: () => clock.now
    });
    context.window = context;
    vm.runInContext('Date.now = readClock;', context);
    for (const script of scripts) script.runInContext(context);

    return {
        clock,
        sockets,
        revokedUrls,
        historyUrls,
        requests,
        el(id) {
            const element = elements.get(id);
            if (!element) throw new Error(`index.html has no element with id "${id}"`);
            return element;
        },
        /** Registers a response (or a function returning one) for "METHOD /path". */
        on(route, response) {
            routes.set(route, typeof response === 'function' ? response : () => response);
        },
        sent(route) { return requests.filter(r => `${r.method} ${r.url.split('?')[0]}` === route); },
        run(code) { return vm.runInContext(code, context); },
        t(key) { return context.FrameHubI18n.t(key); },
        storedCredential() { return context.localStorage.getItem('companion_credential'); },
        async start() { await documentListeners.fire('DOMContentLoaded'); await settle(); },
        async unload() { await windowListeners.fire('beforeunload'); }
    };
}
