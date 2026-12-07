// Tyg problem reports: one GitHub issue per fingerprint (sidik)
// Secrets: GITHUB_TOKEN (fine-grained, Issues read/write on one repo), GITHUB_REPO ("owner/name")
// KV binding: REPORTS (rate limits, counts, highest version seen)

const MAX_BODY = 72 * 1024;
const PER_IP_HOUR = 5;
const PER_DAY = 200;
const KINDS = { error: "Error", crash: "Crash", hang: "Macet" };

export default {
  async fetch(request, env) {
    if (request.method !== "POST") return reply(405, false);
    const size = Number(request.headers.get("content-length") || "0");
    if (size > MAX_BODY) return reply(413, false);
    let text;
    try { text = await request.text(); } catch { return reply(400, false); }
    if (text.length > MAX_BODY) return reply(413, false);
    let report;
    try { report = clean(JSON.parse(text)); } catch { report = null; }
    if (!report) return reply(400, false);

    const ip = request.headers.get("cf-connecting-ip") || "unknown";
    if (!(await allow(env, ip, new Date()))) return reply(429, false);

    try {
      await file(env, report);
      return reply(200, true);
    } catch (e) {
      console.log("report failed: " + (e && e.message));
      return reply(502, false);
    }
  },
};

function reply(status, ok) {
  return new Response(JSON.stringify({ ok }), { status, headers: { "content-type": "application/json" } });
}

// Only known fields, bounded, as strings or string lists
export function clean(r) {
  if (!r || typeof r !== "object") return null;
  const str = (v, max) => (typeof v === "string" ? v : v == null ? "" : String(v)).slice(0, max);
  const list = (v, n, max) => (Array.isArray(v) ? v.slice(0, n).map((x) => str(x, max)) : []);
  const out = {
    sidik: str(r.sidik, 12),
    kind: str(r.kind, 10),
    type: str(r.type, 200),
    message: str(r.message, 500),
    frames: list(r.frames, 40, 300),
    detail: str(r.detail, 16384),
    version: str(r.version, 20),
    official: r.official === true,
    commit: str(r.commit, 12),
    os: str(r.os, 40),
    bits: Number(r.bits) === 32 ? 32 : 64,
    uptime: Math.max(0, Math.min(1e6, Math.round(Number(r.uptime) || 0))),
    lang: r.lang === "en" ? "en" : "id",
    log: list(r.log, 30, 260),
    count: Math.max(1, Math.min(1e6, Math.round(Number(r.count) || 1))),
    seconds: Math.max(0, Math.min(1e6, Math.round(Number(r.seconds) || 0))),
  };
  if (!/^[0-9a-f]{12}$/.test(out.sidik)) return null;
  if (!KINDS[out.kind]) return null;
  if (!/^\d+\.\d+\.\d+$/.test(out.version)) return null;
  if (!/^[0-9a-f]*$/.test(out.commit)) out.commit = "";
  return out;
}

// KV counters: 5 per address per hour, 200 a day in all
export async function allow(env, ip, now) {
  const hour = now.toISOString().slice(0, 13);
  const day = now.toISOString().slice(0, 10);
  const ipKey = "ip:" + (await hashed(ip)) + ":" + hour;
  const dayKey = "day:" + day;
  const [ipN, dayN] = await Promise.all([env.REPORTS.get(ipKey), env.REPORTS.get(dayKey)]);
  const a = Number(ipN || 0), b = Number(dayN || 0);
  if (a >= PER_IP_HOUR || b >= PER_DAY) return false;
  await Promise.all([
    env.REPORTS.put(ipKey, String(a + 1), { expirationTtl: 7200 }),
    env.REPORTS.put(dayKey, String(b + 1), { expirationTtl: 172800 }),
  ]);
  return true;
}

// Addresses never stored as they are
async function hashed(ip) {
  const d = await crypto.subtle.digest("SHA-256", new TextEncoder().encode("tyg-report|" + ip));
  return [...new Uint8Array(d)].slice(0, 8).map((x) => x.toString(16).padStart(2, "0")).join("");
}

export function newer(a, b) {
  const x = a.split(".").map(Number), y = b.split(".").map(Number);
  for (let i = 0; i < 3; i++) if ((x[i] || 0) !== (y[i] || 0)) return (x[i] || 0) > (y[i] || 0);
  return false;
}

// Text inside a fence can never close it
function fence(text, lang) {
  return "```" + (lang || "") + "\n" + String(text).replace(/`{3,}/g, "'''") + "\n```";
}

function where(r) {
  const first = r.frames.find((f) => f.startsWith("Tyg.")) || r.frames[0] || "?";
  return first.length > 80 ? first.slice(0, 80) : first;
}

export function title(r, total) {
  const what = r.kind === "hang" ? "macet" : r.type.split(".").pop();
  return "[" + KINDS[r.kind] + "] " + what + " di " + where(r) + " (×" + total + ")";
}

function facts(r) {
  return [
    "Versi: " + r.version + (r.official ? " (resmi" + (r.commit ? ", " + r.commit : "") + ")" : " (tidak resmi)"),
    "Windows: " + r.os + ", " + r.bits + "-bit, bahasa " + r.lang,
    "Berjalan: " + r.uptime + " menit" + (r.seconds ? ", macet " + r.seconds + " detik" : ""),
    "Jumlah di mesin ini: " + r.count,
  ].join("\n");
}

export function body(r) {
  return [
    "Laporan otomatis dari Tyg, dikirim dengan persetujuan pemakai. Sidik `" + r.sidik + "`.",
    "",
    fence(facts(r)),
    "",
    "**" + KINDS[r.kind] + "**",
    fence(r.type + ": " + r.message),
    "",
    "**Jejak**",
    fence(r.frames.join("\n") || "-"),
    "",
    "<details><summary>Detail</summary>",
    "",
    fence(r.detail || "-"),
    "",
    "</details>",
    "",
    "<details><summary>Catatan teknis</summary>",
    "",
    fence(r.log.join("\n") || "-"),
    "",
    "</details>",
  ].join("\n");
}

export function comment(r, total) {
  return "Terjadi lagi (total ×" + total + ").\n\n" + fence(facts(r));
}

async function gh(env, method, path, payload) {
  const res = await fetch("https://api.github.com/repos/" + env.GITHUB_REPO + path, {
    method,
    headers: {
      authorization: "Bearer " + env.GITHUB_TOKEN,
      accept: "application/vnd.github+json",
      "x-github-api-version": "2022-11-28",
      "user-agent": "tyg-report-worker",
      "content-type": "application/json",
    },
    body: payload ? JSON.stringify(payload) : undefined,
  });
  if (!res.ok) throw new Error("github " + method + " " + path.split("?")[0] + " " + res.status);
  return res.status === 204 ? null : res.json();
}

// One issue per sidik: create, or count, comment, and reopen on a newer version
export async function file(env, r) {
  const label = "sidik:" + r.sidik;
  const countKey = "n:" + r.sidik, maxKey = "max:" + r.sidik;
  const [n, max] = await Promise.all([env.REPORTS.get(countKey), env.REPORTS.get(maxKey)]);
  const total = Number(n || 0) + r.count;
  const found = await gh(env, "GET", "/issues?state=all&per_page=1&labels=" + encodeURIComponent(label));
  const issue = Array.isArray(found) && found.length ? found[0] : null;
  const seen = max || "0.0.0";
  await env.REPORTS.put(countKey, String(total));
  if (newer(r.version, seen)) await env.REPORTS.put(maxKey, r.version);

  if (!issue) {
    await gh(env, "POST", "/issues", {
      title: title(r, total),
      body: body(r),
      labels: ["laporan", "jenis:" + r.kind, label],
    });
    return "created";
  }
  const patch = { title: title(r, total) };
  if (issue.state === "closed") {
    // Old builds still report a fixed bug; only a newer one reopens it
    if (!newer(r.version, seen)) { await gh(env, "PATCH", "/issues/" + issue.number, patch); return "counted"; }
    patch.state = "open";
  }
  await gh(env, "PATCH", "/issues/" + issue.number, patch);
  await gh(env, "POST", "/issues/" + issue.number + "/comments", { body: comment(r, total) });
  return patch.state === "open" ? "reopened" : "commented";
}
