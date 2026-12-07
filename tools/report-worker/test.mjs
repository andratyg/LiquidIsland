// node --test test.mjs  (no network: fetch and KV are fakes)
import test from "node:test";
import assert from "node:assert/strict";
import worker, { clean, allow, newer, title, body } from "./src/index.js";

function kv() {
  const m = new Map();
  return { m, get: async (k) => (m.has(k) ? m.get(k) : null), put: async (k, v) => { m.set(k, v); } };
}

function hub() {
  const issues = [];
  const calls = [];
  globalThis.fetch = async (url, init) => {
    const u = new URL(url);
    const path = u.pathname.replace(/^\/repos\/o\/r/, "");
    const data = init.body ? JSON.parse(init.body) : null;
    calls.push(init.method + " " + path);
    const json = (v, s = 200) => new Response(JSON.stringify(v), { status: s });
    if (init.method === "GET" && path === "/issues") {
      const label = u.searchParams.get("labels");
      return json(issues.filter((i) => i.labels.includes(label)));
    }
    if (init.method === "POST" && path === "/issues") {
      const i = { number: issues.length + 1, state: "open", comments: [], ...data };
      issues.push(i);
      return json(i, 201);
    }
    const m = path.match(/^\/issues\/(\d+)(\/comments)?$/);
    const i = m && issues[Number(m[1]) - 1];
    if (i && init.method === "PATCH") { Object.assign(i, data); return json(i); }
    if (i && init.method === "POST" && m[2]) { i.comments.push(data.body); return json({}, 201); }
    return json({}, 404);
  };
  return { issues, calls };
}

const sample = (over) => ({
  sidik: "cc24a07887b7", kind: "crash", type: "System.ApplicationException", message: "boom",
  frames: ["Tyg.Island.OnPaint", "System.Windows.Forms.Control.WndProc"], detail: "x\n```\n@someone",
  version: "3.0.8", official: true, commit: "abc1234", os: "10.0.26100.0", bits: 64, uptime: 3,
  lang: "id", log: ["12:00:00 slow 40ms"], count: 1, ...over,
});

const env = () => ({ REPORTS: kv(), GITHUB_TOKEN: "t", GITHUB_REPO: "o/r" });
const post = (e, r, ip = "1.2.3.4") => worker.fetch(new Request("https://w/", {
  method: "POST", body: JSON.stringify(r), headers: { "cf-connecting-ip": ip },
}), e);

test("clean rejects bad shapes and bounds fields", () => {
  assert.equal(clean(sample({ sidik: "nothex!" })), null);
  assert.equal(clean(sample({ kind: "other" })), null);
  assert.equal(clean(sample({ version: "3.0" })), null);
  const c = clean(sample({ message: "m".repeat(9000), extra: "dropped", frames: Array(99).fill("f") }));
  assert.equal(c.message.length, 500);
  assert.equal(c.frames.length, 40);
  assert.equal("extra" in c, false);
});

test("newer compares versions numerically", () => {
  assert.equal(newer("3.0.10", "3.0.9"), true);
  assert.equal(newer("3.0.9", "3.0.9"), false);
  assert.equal(newer("2.9.9", "3.0.0"), false);
});

test("title names the first Tyg frame and the count", () => {
  assert.equal(title(clean(sample()), 3), "[Crash] ApplicationException di Tyg.Island.OnPaint (×3)");
  assert.match(title(clean(sample({ kind: "hang" })), 1), /^\[Macet\] macet di /);
});

test("body keeps report text inside fences that cannot break", () => {
  const b = body(clean(sample()));
  assert.equal(b.includes("```\n@someone"), false);
  assert.equal((b.match(/```/g) || []).length % 2, 0);
});

test("rate limit: 5 per address per hour", async () => {
  const e = env();
  const now = new Date("2026-12-07T10:00:00Z");
  for (let i = 0; i < 5; i++) assert.equal(await allow(e, "9.9.9.9", now), true);
  assert.equal(await allow(e, "9.9.9.9", now), false);
  assert.equal(await allow(e, "8.8.8.8", now), true);
});

test("first report creates, the next comments, closed reopens only on newer", async () => {
  const h = hub();
  const e = env();
  let res = await post(e, sample());
  assert.equal(res.status, 200);
  assert.deepEqual(await res.json(), { ok: true });
  assert.equal(h.issues.length, 1);
  assert.deepEqual(h.issues[0].labels, ["laporan", "jenis:crash", "sidik:cc24a07887b7"]);

  await post(e, sample({ count: 2 }), "5.5.5.5");
  assert.equal(h.issues.length, 1);
  assert.match(h.issues[0].title, /×3\)$/);
  assert.equal(h.issues[0].comments.length, 1);

  h.issues[0].state = "closed";
  await post(e, sample({ version: "3.0.8" }), "6.6.6.6");
  assert.equal(h.issues[0].state, "closed");
  assert.equal(h.issues[0].comments.length, 1);

  await post(e, sample({ version: "3.0.9" }), "7.7.7.7");
  assert.equal(h.issues[0].state, "open");
  assert.equal(h.issues[0].comments.length, 2);
});

test("bad input and wrong method get no detail back", async () => {
  hub();
  const e = env();
  const bad = await post(e, { hello: 1 });
  assert.equal(bad.status, 400);
  assert.deepEqual(await bad.json(), { ok: false });
  const get = await worker.fetch(new Request("https://w/"), e);
  assert.equal(get.status, 405);
});

test("GitHub failure answers 502 without detail", async () => {
  globalThis.fetch = async () => new Response("{}", { status: 401 });
  const res = await post(env(), sample());
  assert.equal(res.status, 502);
  assert.deepEqual(await res.json(), { ok: false });
});
