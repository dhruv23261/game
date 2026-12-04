// Level 9 "Temple Bridge" champion for Meshy (node port of meshy_frost_generate.py + meshy_rig.py; Python is gone).
// One rigged model: preview 20 + refine 10 + rig 5 + Attack 3 + Roar 3 = 41 credits. Hard budget 50.
// Task ids are saved after every request in tasks.json, so a re-run resumes and never pays twice.
// Usage: node meshy_level9.mjs            (generate → refine → rig → clips → download)
//        node meshy_level9.mjs balance
import fs from "node:fs";
import path from "node:path";
import os from "node:os";

const KEY = process.env.MESHY_API_KEY || fs.readFileSync(new URL("./meshy_tool.py", import.meta.url), "utf8").match(/msy_[A-Za-z0-9]+/)[0];
const BASE = "https://api.meshy.ai";
const OUT = path.join(os.homedir(), "Downloads", "Level9_Meshy");
const STATE = path.join(OUT, "tasks.json");
const BUDGET = +(process.env.MESHY_BUDGET || 50);
const T2 = "openapi/v2/text-to-3d";

const NAME = "JungleTitan";
const HEIGHT = 3.4;
const PROMPT =
  "Heroic giant gorilla commando champion, huge muscular silverback gorilla standing upright like a human, " +
  "wearing chunky blue and steel sci-fi armor plates on chest, shoulders and forearms, big four-barrel rocket " +
  "launcher mounted on the right shoulder, metal gauntlets, determined face, stylized mobile game hero, " +
  "standing upright in a T-pose, arms straight out, legs apart";
const CLIPS = [["Attack", 127], ["Roar", 255]];

fs.mkdirSync(path.join(OUT, NAME), { recursive: true });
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

async function spend(s, key, cost, p, body) {
  if (s[key]) return s[key];
  const used = s._spent || 0;
  if (used + cost > BUDGET) throw new Error(`budget stop at ${key} (spent ${used})`);
  s[key] = (await api(p, body)).result;
  s._spent = used + cost;
  save(s);
  return s[key];
}

async function poll(p, id) {
  for (let i = 0; i < 400; i++) {
    const r = await api(p + "/" + id);
    console.log(`  ${p.split("/").pop()} ${id.slice(0, 8)}: ${r.status} ${r.progress ?? ""}`);
    if (r.status === "SUCCEEDED") return r;
    if (r.status === "FAILED" || r.status === "EXPIRED" || r.status === "CANCELED")
      throw new Error(id + " " + JSON.stringify(r.task_error));
    await new Promise((ok) => setTimeout(ok, 8000));
  }
  throw new Error("timeout " + id);
}

async function download(url, file) {
  const r = await fetch(url);
  if (!r.ok) throw new Error("download " + r.status + " " + url);
  fs.writeFileSync(file, Buffer.from(await r.arrayBuffer()));
  console.log("  saved", file, fs.statSync(file).size);
}

async function main() {
  if (process.argv[2] === "balance") return console.log("balance:", await balance());
  const s = load();
  console.log("balance before:", await balance(), "spent so far:", s._spent || 0);
  const d = path.join(OUT, NAME);

  const prev = await spend(s, NAME + ".preview", 20, T2, {
    mode: "preview", prompt: PROMPT, ai_model: "meshy-6", should_remesh: true,
    topology: "triangle", target_polycount: 22000, pose_mode: "t-pose",
  });
  const pr = await poll(T2, prev);
  if (pr.thumbnail_url) await download(pr.thumbnail_url, path.join(d, "preview_thumb.png"));

  const ref = await spend(s, NAME + ".refine", 10, T2, { mode: "refine", preview_task_id: prev, ai_model: "meshy-6" });
  const rr = await poll(T2, ref);
  if (rr.model_urls?.glb) await download(rr.model_urls.glb, path.join(d, NAME + ".glb"));
  await download(rr.texture_urls[0].base_color, path.join(d, "Body_Mat0.png"));
  if (rr.thumbnail_url) await download(rr.thumbnail_url, path.join(d, NAME + "_thumb.png"));

  const rig = await spend(s, NAME + ".rig", 5, "openapi/v1/rigging", { input_task_id: ref, height_meters: HEIGHT });
  const rg = await poll("openapi/v1/rigging", rig);
  await download(rg.result.basic_animations.walking_fbx_url, path.join(d, "Walk.fbx"));

  for (const [clip, action] of CLIPS) {
    const a = await spend(s, `${NAME}.anim${action}`, 3, "openapi/v1/animations", { rig_task_id: rig, action_id: action });
    const ar = await poll("openapi/v1/animations", a);
    await download(ar.result.animation_fbx_url, path.join(d, clip + ".fbx"));
  }
  console.log("balance after:", await balance(), "spent:", s._spent);
}

main().catch((e) => { console.error("ERROR", e.message); process.exit(1); });
