#!/usr/bin/env python3
"""Level 7 final boss, second (scarier) version. One model: 30 credits."""
import os
import meshy_frost_generate as g

g.OUT = os.path.join(os.path.expanduser("~"), "Downloads", "Level7_Boss2_Meshy")
g.STATE = os.path.join(g.OUT, "tasks.json")
g.MODELS = {
    "IceSerpent": ("meshy-6", 20, 24000, False,
        "Terrifying giant ice leviathan serpent boss rearing up to strike, thick muscular dark navy blue scaled "
        "body with one coil at the base, huge head lowered forward, gaping jaws full of long jagged fangs, glowing "
        "red eyes, crown of massive black horns, rows of sharp cyan ice blades along neck and back, menacing, "
        "stylized game monster, no wings"),
}

if __name__ == "__main__":
    g.main([])
