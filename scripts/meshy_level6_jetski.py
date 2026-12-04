#!/usr/bin/env python3
"""Level 6 intro: snow jet ski (jet-ski hull on skis). Hard budget: 100 credits (MESHY_BUDGET).
Two variants (2 x 30 credits); task ids saved after every request, so a re-run resumes and never pays twice."""
import os, sys, json
import meshy_tool as m

OUT = os.path.join(os.path.expanduser("~"), "Downloads", "Level6_JetSki_Meshy")
STATE = os.path.join(OUT, "tasks.json")
T2 = "openapi/v2/text-to-3d"
BUDGET = int(os.environ.get("MESHY_BUDGET", "100"))

MODELS = {
    "JetSkiA": ("meshy-6", 20, 9000,
        "Sporty snow jet ski vehicle, sleek glossy jet ski hull mounted on two front snow skis with a rear "
        "rubber track, bright red and white racing livery with black stripes, black padded seat, chrome "
        "handlebars, small tinted windshield, headlight, no rider, stylized mobile racing game vehicle"),
    "JetSkiB": ("meshy-6", 20, 9000,
        "Futuristic arctic racing jet ski on snow skis, aggressive pointed hull, orange and white sport "
        "paint with number decals, black seat, chrome handlebars, front ski runners and rear snow track, "
        "no rider, stylized cartoon racing game vehicle, clean shapes"),
}

def load():
    return json.load(open(STATE)) if os.path.exists(STATE) else {}

def save(s):
    os.makedirs(OUT, exist_ok=True)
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
    print("balance before:", balance(), "spent so far:", s.get("_spent", 0), flush=True)
    names = only or list(MODELS)
    for n in names:
        model, cost, poly, prompt = MODELS[n]
        spend(s, n + ".preview", cost, T2, {"mode": "preview", "prompt": prompt, "ai_model": model,
              "should_remesh": True, "topology": "triangle", "target_polycount": poly})
    for n in names:
        m.poll_task(T2, s[n + ".preview"], 900)
        spend(s, n + ".refine", 10, T2, {"mode": "refine", "preview_task_id": s[n + ".preview"], "ai_model": MODELS[n][0]})
    for n in names:
        r = m.poll_task(T2, s[n + ".refine"], 900)
        d = os.path.join(OUT, n)
        for fmt in ("obj", "glb"):
            if r["model_urls"].get(fmt):
                m.download_model(r["model_urls"][fmt], os.path.join(d, n + "." + fmt))
        m.download_model(r["texture_urls"][0]["base_color"], os.path.join(d, n + "_base.png"))
        if r.get("thumbnail_url"):
            m.download_model(r["thumbnail_url"], os.path.join(d, n + "_thumb.png"))
    print("balance after:", balance(), "spent:", s.get("_spent"), flush=True)

if __name__ == "__main__":
    main(sys.argv[1:])
