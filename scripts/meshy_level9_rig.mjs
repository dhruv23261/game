// Rig the Level 9 Meshy models (made by meshy_level9_assets.mjs) and fetch their clips, straight into the
// L8Rig folder layout: Resources/Level9/<Name>/Walk.fbx (+ Attack/Roar/Death.fbx) + Body_Mat0.png.
// Costs: rig 5 (Walk comes free with it), each extra clip 3. Hard budget 60. Resumable (tasks in rig_tasks.json).
// Usage: node meshy_level9_rig.mjs
import fs from "node:fs";
import path from "node:path";
import os from "node:os";

const KEY = process.env.MESHY_API_KEY || fs.readFileSync(new URL("./meshy_tool.py", import.meta.url), "utf8").match(/msy_[A-Za-z0-9]+/)[0];
const BASE = "https://api.meshy.ai";
const SRC = path.join(os.homedir(), "Downloads", "Level9_Assets_Meshy");
const STATE = path.join(SRC, "rig_tasks.json");
const DEST = new URL("../unity/Assets/Resources/Level9/", import.meta.url);
const BUDGET = +(process.env.MESHY_BUDGET || 60);

// Attack = 127 (as JungleTitan), Roar = Angry Ground Stomp 255, Death = Dead 8
const MODELS = [
  ["BossBrute", 3.2, [["Attack", 127], ["Roar", 255]]],
  ["BossArmored", 2.6, [["Attack", 127], ["Roar", 255]]],
  ["BossMutantRed", 2.0, [["Attack", 127], ["Roar", 255]]],
  ["BossMutantGreen", 3.4, [["Attack", 127], ["Death", 8]]],
  ["RedEnemy", 1.2, []],
];

const load = () => (fs.existsSync(STATE) ? JSON.parse(fs.readFileSync(STATE, "utf8")) : {});
let S = load();
const save = () => fs.writeFileSync(STATE, JSON.stringify(S, null, 1));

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

function reserve(key, cost) {
  if (S[key]) return false;
  const used = S._spent || 0;
  if (used + cost > BUDGET) throw new Error(`budget stop at ${key} (spent ${used})`);
  S._spent = used + cost;   // reserved synchronously, so parallel jobs can't overspend
  return true;
}

async function spend(key, cost, p, body) {
  if (S[key]) return S[key];
  reserve(key, cost);
  try { S[key] = (await api(p, body)).result; } catch (e) { S._spent -= cost; save(); throw e; }
  save();
  return S[key];
}

async function poll(p, id) {
  for (let i = 0; i < 300; i++) {
    const r = await api(p + "/" + id);
    if (r.status === "SUCCEEDED") return r;
    if (["FAILED", "EXPIRED", "CANCELED"].includes(r.status)) throw new Error(id + " " + JSON.stringify(r.task_error));
    await new Promise((ok) => setTimeout(ok, 10000));
  }
  throw new Error("timeout " + id);
}

async function download(url, file) {
  if (fs.existsSync(file)) return;
  const r = await fetch(url);
  if (!r.ok) throw new Error("download " + r.status + " " + url);
  fs.writeFileSync(file, Buffer.from(await r.arrayBuffer()));
  console.log("  saved", file, fs.statSync(file).size);
}

async function one([name, height, clips]) {
  const src = JSON.parse(fs.readFileSync(path.join(SRC, "tasks.json"), "utf8"))[name];
  if (!src) throw new Error("no image-to-3d task for " + name);
  const d = new URL(name + "/", DEST);
  fs.mkdirSync(d, { recursive: true });
  fs.copyFileSync(path.join(SRC, name, name + "_Albedo.png"), new URL("Body_Mat0.png", d));
  const rig = await spend(name + ".rig", 5, "openapi/v1/rigging", { input_task_id: src, height_meters: height });
  const rg = await poll("openapi/v1/rigging", rig);
  await download(rg.result.basic_animations.walking_fbx_url, new URL("Walk.fbx", d));
  console.log(name, "rigged");
  await Promise.all(clips.map(async ([clip, action]) => {
    const a = await spend(`${name}.anim${action}`, 3, "openapi/v1/animations", { rig_task_id: rig, action_id: action });
    const ar = await poll("openapi/v1/animations", a);
    await download(ar.result.animation_fbx_url, new URL(clip + ".fbx", d));
  }));
}

async function main() {
  console.log("balance before:", (await api("openapi/v1/balance")).balance);
  const pick = process.env.ONLY ? MODELS.filter((m) => process.env.ONLY.split(",").includes(m[0])) : MODELS;
  const res = await Promise.allSettled(pick.map(one));
  res.forEach((r, i) => r.status === "rejected" && console.error("ERROR", pick[i][0], r.reason.message));
  console.log("balance after:", (await api("openapi/v1/balance")).balance, "reserved:", S._spent);
}
main().catch((e) => { console.error("ERROR", e.message); process.exit(1); });
