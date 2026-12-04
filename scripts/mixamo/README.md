# Model tools (Level 1 desert)

Needs Node 18+ and `npm install meshoptimizer@0.22.0` in this folder.

| Script | What it does |
|---|---|
| `fbx_to_lite_obj.js <in.fbx> <outDir> <Name> 35000 <Name>.png` | Meshy FBX (1M+ triangles) → light OBJ for Mixamo upload |
| `mixamo_fix.js <in.fbx> <out.fbx> --inplace detrend` | makes a Mixamo clip play in place (removes forward hips travel) |
| `mixamo_fix.js <in.fbx> <out.fbx> --strip-mesh` | animation-only file (drops mesh/skin/textures: 10 MB → 0.4 MB) |
| `mixamo_fix.js <in.fbx> <out.fbx> --strip-tex` | drops the embedded texture (the game loads its own) |
| `obj_simplify.js <in.obj> <out.obj> 700 Name` | simplifies an OBJ, keeping UV seams (`POSONLY=1` welds by position and smears textures — avoid) |
| `skinned_lod.js <in.fbx> <out.fbx> 12000` | quality LOD of a rigged Mixamo FBX: same skeleton/skin/animation, fewer triangles (squad copies) |
| `texture_pad.js <mesh.obj> <in.png> <out.jpg> 4096` | fills the unused atlas texels with nearby colour (no orange bleed at seams / far away) |
| `glb_to_lite_obj.js <in.glb> <outDir> <Name> 0.2 1024 [Part=meshRegex] [--split-pieces] [--scale 0.01]` | Sketchfab GLB → light OBJ (+ part OBJs, one object per material) and resized JPG textures; needs `pngjs` + `jpeg-js` too |
| `road_fbx_to_tile.js <in.fbx> <out.obj> 11.88 0.94 15000` | Meshy road FBX → seamless game road tile (metres, ends clipped, simplified) |

Quality rules for Level 1: keep each model's own texture (2048+, ASTC 4x4) and its Meshy normal map;
simplify only with meshoptimizer (error < 0.5 %); never replace a texture with a flat colour.

Level 1 files made with these: `Assets/Resources/ArmyRun/Mixamo/Soldier/*`, `.../ZombieBoss/*`.
The road texture `Assets/Resources/ArmyRun/Level1/DesertRoad.jpg` is a top-down render of the Meshy road tile.
