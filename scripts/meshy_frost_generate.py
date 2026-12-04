#!/usr/bin/env python3
"""Level 6 "Frozen Avalanche Pass" Meshy assets. Hard budget: 100 credits.
Task ids are saved after every request, so a re-run resumes and never pays twice."""
import os, sys, json, time
import meshy_tool as m

OUT = os.path.join(os.path.expanduser("~"), "Downloads", "Level6_Meshy")
STATE = os.path.join(OUT, "tasks.json")
T2 = "openapi/v2/text-to-3d"
BUDGET = int(os.environ.get("MESHY_BUDGET", "100"))

# name: (model, preview cost, polycount, t-pose, prompt)
MODELS = {
    "FrostGiant": ("meshy-6", 20, 20000, True,
        "Stylized cartoon frost giant monster, huge muscular humanoid made of pale blue ice and snow, "
        "jagged ice crystal armor on shoulders and forearms, white frozen beard, glowing cyan eyes, "
        "short ice horns, standing upright in a T-pose, arms straight out, legs apart, mobile game boss"),
    "IceArch": ("meshy-6", 20, 12000, False,
        "Massive ancient frozen stone gateway arch, two thick rock pillars and one arch on top, covered in "
        "snow and hanging icicles, blue ice crystals at the base, wide open passage, stylized game prop"),
    "IceCrystals": ("meshy-6-lite", 5, 3000, False,
        "Cluster of large sharp blue ice crystals growing from a small snowy rock, stylized game prop"),
    "SnowPine": ("meshy-6-lite", 5, 4000, False,
        "Stylized cartoon pine tree heavily covered in thick white snow, short brown trunk, game prop"),
}

def load():
    return json.load(open(STATE)) if os.path.exists(STATE) else {}

def save(s):
    json.dump(s, open(STATE, "w"), indent=1)

def balance():
    return m.request_json(m.BASE_URL + "/openapi/v1/balance").get("balance")

def post(path, body):
    return m.request_json(m.BASE_URL + "/" + path, data=body, method="POST")["result"]

def spend(s, key, cost, path, body):
    if key in s:
        return s[key]
    used = s.get("_spent", 0)
    if used + cost > BUDGET:
        raise SystemExit("budget stop at %s (spent %d)" % (key, used))
    s[key] = post(path, body)
    s["_spent"] = used + cost
    save(s)
    return s[key]

def main(only):
    s = load()
    print("balance before:", balance(), "spent so far:", s.get("_spent", 0))
    names = only or list(MODELS)
    for n in names:
        model, cost, poly, tpose, prompt = MODELS[n]
        body = {"mode": "preview", "prompt": prompt, "ai_model": model,
                "should_remesh": True, "topology": "triangle", "target_polycount": poly}
        if tpose:
            body["pose_mode"] = "t-pose"
        spend(s, n + ".preview", cost, T2, body)
    for n in names:
        m.poll_task(T2, s[n + ".preview"], 900)
        spend(s, n + ".refine", 10, T2, {"mode": "refine", "preview_task_id": s[n + ".preview"],
                                          "ai_model": MODELS[n][0]})
    for n in names:
        r = m.poll_task(T2, s[n + ".refine"], 900)
        d = os.path.join(OUT, n)
        for fmt in ("obj", "glb"):
            if r["model_urls"].get(fmt):
                m.download_model(r["model_urls"][fmt], os.path.join(d, n + "." + fmt))
        m.download_model(r["texture_urls"][0]["base_color"], os.path.join(d, n + "_base.png"))
        if r.get("thumbnail_url"):
            m.download_model(r["thumbnail_url"], os.path.join(d, n + "_thumb.png"))
    print("balance after:", balance(), "spent:", s.get("_spent"))

if __name__ == "__main__":
    main(sys.argv[1:])
