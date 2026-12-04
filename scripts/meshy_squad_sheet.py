#!/usr/bin/env python3
"""Squad heroes + assault rifle in ONE Meshy generation (user, 1 Dec 2026: fewer credits).
  py -3 meshy_squad_sheet.py image   -> image-to-image (nano-banana-2, 6 cr): the 5 menu heroes in a T-pose,
                                        empty hands, plus the menu assault rifle, all spaced apart on one sheet
  py -3 meshy_squad_sheet.py model   -> image-to-3D of that sheet (meshy-6 + 2K texture, 30 cr)
Pieces are split afterwards with scripts/mixamo/glb_to_lite_obj.js --split-pieces.
Task ids are saved after every request, so a re-run resumes and never pays twice. Budget 60."""
import os, sys, io, json, base64, time, urllib.request
import meshy_tool as m
import meshy_frost_generate as g
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ART = os.path.join(ROOT, "unity", "Assets", "Resources", "UI", "MenuHD")
OUT = os.path.join(os.path.expanduser("~"), "Downloads", "Squad_Meshy")
g.OUT = OUT
g.STATE = os.path.join(OUT, "tasks.json")
g.BUDGET = int(os.environ.get("MESHY_BUDGET", "60"))
HEROES = ["Soldier", "Ranger", "Heavy", "Sniper", "Medic"]
I2I = "openapi/v1/image-to-image"
I23 = "openapi/v1/image-to-3d"

PROMPT = (
    "Character turnaround sheet for a 3D model, plain pure white background, soft even lighting, no shadows, no text. "
    "Top row: the five characters from the first reference image, in the same order left to right (blue soldier with "
    "green helmet and backpack, red ranger with goggles, yellow armored heavy, purple hooded sniper, pink-haired medic), "
    "same faces, colors, outfits and chunky chibi proportions. Each one stands straight facing the camera in a strict "
    "T-pose: arms stretched straight out to the sides at shoulder height, open empty hands, NO weapons, legs slightly "
    "apart, full body visible from helmet to boots. All five the same height, clearly separated by wide white gaps, "
    "nothing touching or overlapping. Bottom row, centered and well apart from the characters: the assault rifle from "
    "the second reference image, alone, in a flat side view with the barrel pointing right, same blue and orange colors.")


def png_uri(img):
    b = io.BytesIO()
    img.save(b, "PNG")
    return "data:image/png;base64," + base64.b64encode(b.getvalue()).decode()


def hero_strip():
    ims = [Image.open(os.path.join(ART, "Menu_Hero_%s.png" % k)).convert("RGBA") for k in HEROES]
    ims = [i.resize((int(i.width * 700 / i.height), 700)) for i in ims]
    w = sum(i.width for i in ims) + 60 * (len(ims) + 1)
    sheet = Image.new("RGBA", (w, 780), (255, 255, 255, 255))
    x = 60
    for i in ims:
        sheet.alpha_composite(i, (x, 40))
        x += i.width + 60
    return sheet.convert("RGB")


def rifle_card():
    r = Image.open(os.path.join(ART, "Menu_Weapon_AssaultRifle.png")).convert("RGBA")
    bg = Image.new("RGBA", r.size, (255, 255, 255, 255))
    bg.alpha_composite(r)
    return bg.convert("RGB")


def poll(path, tid):
    url = m.BASE_URL + "/" + path + "/" + tid
    while True:
        r = m.request_json(url)
        if r["status"] == "SUCCEEDED":
            return r
        if r["status"] in ("FAILED", "CANCELED", "EXPIRED"):
            raise SystemExit("task failed: %s" % r.get("task_error"))
        time.sleep(5)


def step_image(s):
    os.makedirs(OUT, exist_ok=True)
    strip = hero_strip()
    strip.save(os.path.join(OUT, "ref_heroes.png"))
    g.spend(s, "sheet.image", 6, I2I, {
        "ai_model": "nano-banana-2", "prompt": PROMPT, "aspect_ratio": "16:9",
        "reference_image_urls": [png_uri(strip), png_uri(rifle_card())]})
    r = poll(I2I, s["sheet.image"])
    m.download_model(r["image_urls"][0], os.path.join(OUT, "sheet.png"))


def step_model(s):
    g.spend(s, "sheet.model", 30, I23, {
        "input_task_id": s["sheet.image"], "ai_model": "meshy-6", "should_texture": True, "enable_pbr": False,
        "should_remesh": True, "topology": "triangle", "target_polycount": 60000,
        "target_formats": ["glb", "obj"]})
    r = poll(I23, s["sheet.model"])
    for fmt in ("glb", "obj"):
        if r["model_urls"].get(fmt):
            m.download_model(r["model_urls"][fmt], os.path.join(OUT, "sheet." + fmt))
    tex = (r.get("texture_urls") or [{}])[0]
    if tex.get("base_color"):
        m.download_model(tex["base_color"], os.path.join(OUT, "sheet_base.png"))
    if r.get("thumbnail_url"):
        m.download_model(r["thumbnail_url"], os.path.join(OUT, "sheet_thumb.png"))


if __name__ == "__main__":
    s = g.load() if os.path.exists(g.STATE) else {}
    print("balance before:", g.balance(), "spent so far:", s.get("_spent", 0))
    {"image": step_image, "model": step_model}[sys.argv[1]](s)
    print("balance after:", g.balance(), "spent:", s.get("_spent"))
