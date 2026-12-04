#!/usr/bin/env python3
"""Level 7 "Frozen Lake" Meshy assets. Separate hard budget of 100 credits
(3 models + 1 prop = 90, rig 5 + attack animation 3 = 98)."""
import os
import meshy_frost_generate as g

g.OUT = os.path.join(os.path.expanduser("~"), "Downloads", "Level7_Meshy")
g.STATE = os.path.join(g.OUT, "tasks.json")
g.MODELS = {
    "Yeti": ("meshy-6", 20, 18000, True,
        "Stylized cartoon yeti monster, huge hunched gorilla-like beast with thick shaggy white fur, dark blue "
        "face and hands, big fangs, long arms, standing upright in a T-pose, arms straight out, legs apart"),
    "IceSerpent": ("meshy-6", 20, 20000, False,
        "Stylized cartoon ice serpent dragon rearing up vertically like a cobra, one coil at the base, long "
        "thick neck, head facing forward with open jaws and horns, blue scales, crystal spikes down its back, no wings"),
    "IceWolf": ("meshy-6-lite", 5, 5000, False,
        "Stylized cartoon snow wolf monster in a running pose, white and ice blue fur, sharp ice crystals on "
        "its back, glowing eyes, full body, mobile game enemy"),
    "Shipwreck": ("meshy-6-lite", 5, 8000, False,
        "Old wooden sailing shipwreck stuck tilted in ice, broken mast, torn sail, covered in snow and icicles, "
        "stylized game prop"),
}

if __name__ == "__main__":
    g.main([])
