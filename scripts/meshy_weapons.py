#!/usr/bin/env python3
"""In-game 3D guns for the WEAPONS menu (Shotgun / Sniper / Minigun; the Assault Rifle model already exists).
Shotgun + Sniper: image-to-3D from the menu card art so the held gun matches the card.
Minigun: its card art is low-res, so text-to-3D with a prompt describing the same look.
Budget 100 credits; task ids saved after each request so a re-run resumes without paying twice."""
import os, sys, json, base64
import meshy_tool as m
import meshy_frost_generate as g

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ART = os.path.join(ROOT, "unity", "Assets", "Resources", "UI", "MenuHD")
OUT = os.path.join(os.path.expanduser("~"), "Downloads", "Weapons_Meshy")
g.OUT = OUT
g.STATE = os.path.join(OUT, "tasks.json")
g.BUDGET = int(os.environ.get("MESHY_BUDGET", "100"))
I2 = "openapi/v1/image-to-3d"
T2 = "openapi/v2/text-to-3d"

IMAGE_GUNS = ["Shotgun", "Sniper"]
MINIGUN_PROMPT = ("Stylized cartoon minigun gatling gun, mobile game weapon, six rotating steel barrels, chunky white "
                  "cylindrical body with orange bands and small red lights, glowing orange muzzle ring, top carry "
                  "handle, rear grip, clean hard-surface, side view, single object")


def data_uri(path):
    with open(path, "rb") as f:
        return "data:image/png;base64," + base64.b64encode(f.read()).decode()


def fetch(r, n):
    d = os.path.join(OUT, n)
    for fmt in ("obj", "glb"):
        if r["model_urls"].get(fmt):
            m.download_model(r["model_urls"][fmt], os.path.join(d, n + "." + fmt))
    tex = r.get("texture_urls") or []
    if tex and tex[0].get("base_color"):
        m.download_model(tex[0]["base_color"], os.path.join(d, n + "_base.png"))
    if r.get("thumbnail_url"):
        m.download_model(r["thumbnail_url"], os.path.join(d, n + "_thumb.png"))


def main():
    os.makedirs(OUT, exist_ok=True)
    s = g.load()
    print("balance before:", g.balance(), "spent so far:", s.get("_spent", 0))
    for n in IMAGE_GUNS:
        g.spend(s, n + ".i2", 30, I2, {
            "image_url": data_uri(os.path.join(ART, "Menu_Weapon_" + n + ".png")),
            "ai_model": "meshy-6", "should_texture": True, "enable_pbr": False,
            "should_remesh": True, "topology": "triangle", "target_polycount": 6000})
    g.spend(s, "Minigun.preview", 20, T2, {"mode": "preview", "prompt": MINIGUN_PROMPT, "ai_model": "meshy-6",
                                           "should_remesh": True, "topology": "triangle", "target_polycount": 6000})
    m.poll_task(T2, s["Minigun.preview"], 900)
    g.spend(s, "Minigun.refine", 10, T2, {"mode": "refine", "preview_task_id": s["Minigun.preview"], "ai_model": "meshy-6"})
    for n in IMAGE_GUNS:
        fetch(m.poll_task(I2, s[n + ".i2"], 900), n)
    fetch(m.poll_task(T2, s["Minigun.refine"], 900), "Minigun")
    print("balance after:", g.balance(), "spent:", s.get("_spent"))


if __name__ == "__main__":
    main()
