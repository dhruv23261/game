// Level 9 "Ocean Bridge" characters from the user's ZombieSquad_Level1_Assets PNGs (Meshy image-to-3D, NO rig yet —
// the user rigs later). Cheapest textured model: meshy-6-lite + texture (meshy-5 retired Dec 2026). Hard budget 100.
// Environment pieces (road, walls, platform, +1 gate, posts) are NOT generated — built in Unity from the PNG textures.
// Task ids saved in tasks.json after every request, so a re-run resumes and never pays twice.
// Usage: node meshy_level9_assets.mjs [srcDir]     |  node meshy_level9_assets.mjs balance
import fs from "node:fs";
import path from "node:path";
import os from "node:os";

const KEY = process.env.MESHY_API_KEY || fs.readFileSync(new URL("./meshy_tool.py", import.meta.url), "utf8").match(/msy_[A-Za-z0-9]+/)[0];
const BASE = "https://api.meshy.ai";
const SRC = process.argv[2] && process.argv[2] !== "balance" ? process.argv[2]
  : path.join(os.homedir(), "Downloads", "ZS9_assets", "ZombieSquad_Level1_Assets", "Characters");
const OUT = path.join(os.homedir(), "Downloads", "Level9_Assets_Meshy");
const STATE = path.join(OUT, "tasks.json");
const BUDGET = +(process.env.MESHY_BUDGET || 100);
const COST = +(process.env.MESHY_COST || 20);
const EP = "openapi/v1/image-to-3d";

const MODELS = [
  ["BossBrute", "Bosses/Boss_Brute_01.png", 20000],
  ["BossArmored", "Bosses/Boss_Armored_02.png", 20000],
  ["BossMutantRed", "Bosses/Boss_Mutant_03.png", 16000],
  ["BossMutantGreen", "Bosses/Boss_Mutant_04.png", 20000],
  ["RedEnemy", "Enemies/Enemy_Red_01_Idle.png", 4000],
];

fs.mkdirSync(OUT, { recursive: true });
const load = () => (fs.existsSync(STATE) ? JSON.parse(fs.readFileSync(STATE, "utf8")) : {});
const save = (s) => fs.writeFileSync(STATE, JSON.stringify(s, null, 1));

async function api(p, body) {
  const r = await fetch(BASE + "/" + p, {
    method: body ? "POST" : "GET",
    headers: { Authorization: "Bearer " + KEY, "Content-Type": "application/json" },
    body: body ? JSON.stringify(body) : undefined,
  });
  const t = await r.text();
  if (!r.ok) throw new Error(p + " " + r.status + " " + t);
  return JSON.parse(t);
}
const balance = async () => (await api("openapi/v1/balance")).balance;

async function poll(id) {
  for (let i = 0; i < 400; i++) {
    const r = await api(EP + "/" + id);
    console.log(`  ${id.slice(0, 8)}: ${r.status} ${r.progress ?? ""}`);
    if (r.status === "SUCCEEDED") return r;
    if (["FAILED", "EXPIRED", "CANCELED"].includes(r.status)) throw new Error(id + " " + JSON.stringify(r.task_error));
    await new Promise((ok) => setTimeout(ok, 10000));
  }
  throw new Error("timeout " + id);
}

async function download(url, file) {
  const r = await fetch(url);
  if (!r.ok) throw new Error("download " + r.status + " " + url);
  fs.writeFileSync(file, Buffer.from(await r.arrayBuffer()));
  console.log("  saved", file, fs.statSync(file).size);
}

async function one(s, [name, rel, poly]) {
  const d = path.join(OUT, name);
  fs.mkdirSync(d, { recursive: true });
  if (fs.existsSync(path.join(d, name + ".glb"))) return console.log(name, "done already");
  if (!s[name]) {
    const used = s._spent || 0;
    if (used + COST > BUDGET) throw new Error(`budget stop at ${name} (spent ${used})`);
    const uri = "data:image/png;base64," + fs.readFileSync(path.join(SRC, rel)).toString("base64");
    s[name] = (await api(EP, {
      image_url: uri, ai_model: "meshy-6-lite", should_texture: true, enable_pbr: false,
      should_remesh: true, topology: "triangle", target_polycount: poly,
    })).result;
    s._spent = used + COST;
    save(s);
  }
  console.log(name, "task", s[name]);
  const r = await poll(s[name]);
  await download(r.model_urls.glb, path.join(d, name + ".glb"));
  if (r.texture_urls?.[0]?.base_color) await download(r.texture_urls[0].base_color, path.join(d, name + "_Albedo.png"));
  if (r.thumbnail_url) await download(r.thumbnail_url, path.join(d, name + "_thumb.png"));
}

async function main() {
  if (process.argv[2] === "balance") return console.log("balance:", await balance());
  const s = load();
  console.log("balance before:", await balance(), "spent so far:", s._spent || 0);
  // submit all first (they run in parallel on Meshy), then collect
  const pick = process.env.ONLY ? MODELS.filter((m) => process.env.ONLY.split(",").includes(m[0])) : MODELS;
  const results = await Promise.allSettled(pick.map((m) => one(s, m)));
  results.forEach((r, i) => r.status === "rejected" && console.error("ERROR", pick[i][0], r.reason.message));
  console.log("balance after:", await balance(), "spent:", s._spent);
}

main().catch((e) => { console.error("ERROR", e.message); process.exit(1); });
