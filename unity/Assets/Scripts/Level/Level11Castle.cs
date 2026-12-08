using System.Collections.Generic;
using UnityEngine;
using MobControl.Crowd;

namespace MobControl.Level
{
    /// <summary>
    /// World 2, Level 11 "CASTLE GATE" (content level 12). Same play as Level 10 (the squad holds the near end, three
    /// lanes, red army down the middle) at a castle by moonlight:
    ///   far up the road a huge castle wall: the red army pours out of its big GATE, the side lanes come out of two
    ///   small arches; gate towers, battlements, wall cannons, the keep with lit windows behind, a big moon.
    ///   LEFT   "+1" tiles down a torch-lit lane; a spiked wooden BARRICADE (HP) holds them back.
    ///   MIDDLE the red army on the cobbled road from the gate.
    ///   RIGHT  an enemy CANNON cart (HP) guards golden "+50". Shoot it down = cannon captured: the cannons on the
    ///          castle wall turn and drop a volley of cannonballs into the army.
    ///   BOSSES leap down from the top of the wall, land with a crash and walk in.
    /// Rides on Level 10's lane pieces (J10Drift / J10Blocker) and Level 9's setup (camera, roam width).
    /// Routine: Crowd/ZombieRoadWaveSpawner.Level10Ruins.cs (castle = true).
    /// </summary>
    public static class Level11Castle
    {
        public const float WALL_Z = 78f;      // course-local z of the castle wall's face
        public const float WALL_H = 7f;
        public const float GATE_HALF = 2.3f;  // the army's gate (army runway is ±1.9)
        public const float ARCH_HALF = 0.95f; // the side-lane arches

        public static bool IsActive { get; private set; }
        private static readonly List<Transform> s_wallCannons = new List<Transform>();
        private static Transform s_course;

        public static void SetActive(bool on)
        {
            IsActive = on;
            if (!on) ResetRun();
        }

        public static void ResetRun()
        {
            s_wallCannons.Clear();
            s_course = null;
        }

        /// <summary>World z of the wall face (where the bosses leap from).</summary>
        public static float WallWorldZ => (s_course != null ? s_course.position.z : 0f) + WALL_Z;

        // ───────────────────────── materials ─────────────────────────

        private static Material s_cobble, s_cobble2, s_flag, s_stone, s_stoneDark, s_stoneTop, s_grass, s_wood, s_woodDark, s_iron,
                                s_roof, s_banner, s_gold, s_window, s_moon, s_flameOut, s_flameIn, s_hill;
        private static Material M(ref Material m, string n, Color c, float g = 0.08f, float met = 0f) => m != null ? m : (m = Level2Arena.Lit(n, c, g, met));
        private static Material U(ref Material m, string n, Color c) => m != null ? m : (m = Level2Arena.Unlit(n, c));
        private static Material Cobble => M(ref s_cobble, "M_J11C_Cobble", new Color(0.46f, 0.45f, 0.48f), 0.12f);
        private static Material Cobble2 => M(ref s_cobble2, "M_J11C_Cobble2", new Color(0.4f, 0.39f, 0.43f), 0.12f);
        private static Material Flag => M(ref s_flag, "M_J11C_Flag", new Color(0.58f, 0.56f, 0.56f), 0.1f);
        public static Material Stone => M(ref s_stone, "M_J11C_Stone", new Color(0.56f, 0.55f, 0.6f), 0.06f);
        public static Material StoneDark => M(ref s_stoneDark, "M_J11C_StoneDark", new Color(0.38f, 0.37f, 0.43f), 0.06f);
        private static Material StoneTop => M(ref s_stoneTop, "M_J11C_StoneTop", new Color(0.64f, 0.63f, 0.68f), 0.06f);
        private static Material Grass => M(ref s_grass, "M_J11C_Grass", new Color(0.2f, 0.32f, 0.22f), 0.04f);
        public static Material Wood => M(ref s_wood, "M_J11C_Wood", new Color(0.55f, 0.37f, 0.2f), 0.08f);
        public static Material WoodDark => M(ref s_woodDark, "M_J11C_WoodDark", new Color(0.34f, 0.22f, 0.12f), 0.08f);
        public static Material Iron => M(ref s_iron, "M_J11C_Iron", new Color(0.16f, 0.16f, 0.18f), 0.5f, 0.6f);
        private static Material Roof => M(ref s_roof, "M_J11C_Roof", new Color(0.25f, 0.2f, 0.42f), 0.15f);
        private static Material Banner => M(ref s_banner, "M_J11C_Banner", new Color(0.72f, 0.1f, 0.1f), 0.1f);
        public static Material Gold => M(ref s_gold, "M_J11C_Gold", new Color(0.95f, 0.72f, 0.2f), 0.5f, 0.6f);
        private static Material Window => U(ref s_window, "M_J11C_Window", new Color(1f, 0.78f, 0.32f, 1f));
        private static Material Moon => U(ref s_moon, "M_J11C_Moon", new Color(0.95f, 0.95f, 0.86f, 1f));
        public static Material FlameOut => U(ref s_flameOut, "M_J11C_FlameOut", new Color(1f, 0.45f, 0.08f, 1f));
        public static Material FlameIn => U(ref s_flameIn, "M_J11C_FlameIn", new Color(1f, 0.88f, 0.35f, 1f));
        private static Material Hill => M(ref s_hill, "M_J11C_Hill", new Color(0.14f, 0.2f, 0.2f), 0.02f);

        private static float Hash01(float v)
        {
            float s = Mathf.Sin(v * 12.9898f + 78.233f) * 43758.5453f;
            return s - Mathf.Floor(s);
        }

        // ───────────────────────── the castle approach ─────────────────────────

        public static void BuildCastle(Transform course, float z0, float z1, float barrierFromZ)
        {
            s_course = course;
            s_wallCannons.Clear();
            var root = new GameObject("J11_Castle").transform;
            root.SetParent(course, false);
            float half = Level10Ruins.DECK_HALF;
            float laneEnd = WALL_Z;                       // lanes run from barrierFromZ to the wall
            float laneLen = laneEnd - barrierFromZ, laneMid = (barrierFromZ + laneEnd) * 0.5f;

            // ground: dark grass, the cobbled road (two tones in strips), a flagstone square where the squad stands
            J9Art.Box(root, "Grass", new Vector3(0f, -0.14f, (z0 + z1) * 0.5f + 40f), new Vector3(160f, 0.1f, z1 - z0 + 220f), Grass, false);
            int ci = 0;
            for (float z = barrierFromZ; z < z1; z += 2f, ci++)
            {
                var c = J9Art.Box(root, "Cobble", new Vector3(0f, -0.06f, z + 1f), new Vector3(half * 2f, 0.12f, 1.98f), ci % 2 == 0 ? Cobble : Cobble2, false);
                c.GetComponent<Renderer>().receiveShadows = true;
            }
            int fi = 0;
            for (float z = z0; z < barrierFromZ; z += 1.2f, fi++)
                for (int x = -3; x <= 3; x++)
                {
                    var f = J9Art.Box(root, "Flag", new Vector3(x * 1.2f + (fi % 2) * 0.6f - 0.3f, -0.05f, z + 0.6f), new Vector3(1.16f, 0.1f, 1.16f),
                                      (x + fi) % 3 == 0 ? Cobble2 : Flag, false);
                    f.GetComponent<Renderer>().receiveShadows = true;
                }

            // lane walls: low stone walls with a capstone, a torch every few metres
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s < 0 ? Level10Ruins.DIV_L : Level10Ruins.DIV_R;
                J9Art.Box(root, "LaneWall", new Vector3(x, 0.35f, laneMid), new Vector3(0.4f, 0.7f, laneLen), Stone, true);
                J9Art.Box(root, "LaneWallCap", new Vector3(x, 0.74f, laneMid), new Vector3(0.48f, 0.08f, laneLen), StoneTop, false);
                J9Art.Box(root, "LaneWallEnd", new Vector3(x, 0.6f, barrierFromZ + 0.2f), new Vector3(0.6f, 1.2f, 0.6f), StoneDark, true);
                Torch(root, new Vector3(x, 1.2f, barrierFromZ + 0.2f), 0.55f, s * 3.1f);
                for (float z = barrierFromZ + 10f; z < laneEnd - 4f; z += 11f)
                    Torch(root, new Vector3(x, 0.78f, z), 0.4f, z * 0.37f + s);
            }

            // courtyard walls on both sides with battlements (merlons) and a torch now and then
            for (int s = -1; s <= 1; s += 2)
            {
                float wx = s * (half + 0.5f);
                float wl = laneEnd - z0;
                J9Art.Box(root, "SideWall", new Vector3(wx, 1.4f, (z0 + laneEnd) * 0.5f), new Vector3(1.0f, 2.8f, wl), Stone, true);
                J9Art.Box(root, "SideWallCap", new Vector3(wx, 2.86f, (z0 + laneEnd) * 0.5f), new Vector3(1.1f, 0.12f, wl), StoneTop, false);
                for (float z = z0 + 0.6f; z < laneEnd; z += 1.4f)
                    J9Art.Box(root, "Merlon", new Vector3(wx, 3.22f, z), new Vector3(1.0f, 0.6f, 0.7f), Stone, false);
                for (float z = z0 + 6f; z < laneEnd - 2f; z += 14f)
                {
                    J9Art.Box(root, "Buttress", new Vector3(wx - s * 0.55f, 1.2f, z), new Vector3(0.3f, 2.4f, 0.9f), StoneDark, false);
                    Torch(root, new Vector3(wx - s * 0.75f, 2.1f, z), 0.45f, z * 0.21f + s * 2f);
                }
            }

            BuildGateWall(root, half);
            BuildKeep(root);

            // the moon (unlit: shines through the night mist) and dark hills
            J9Art.Prim(PrimitiveType.Sphere, root, "Moon", new Vector3(-22f, 46f, 150f), Vector3.one * 12f, Moon);
            for (int i = 0; i < 6; i++)
            {
                float x = -60f + i * 24f + Hash01(i * 2.2f) * 8f;
                float h = 18f + Hash01(i * 3.7f) * 16f;
                J9Art.Prim(PrimitiveType.Sphere, root, "Hill", new Vector3(x, -3f, WALL_Z + 60f + Hash01(i * 1.3f) * 20f), new Vector3(34f, h * 2f, 26f), Hill);
            }
        }

        private static void BuildGateWall(Transform root, float half)
        {
            float z = WALL_Z, d = 2.4f, zc = z + d * 0.5f;
            // the wall in solid pieces around three openings: the gate (middle) and two arches (side lanes)
            float lx = Level10Ruins.LANE_L_X, rx = Level10Ruins.LANE_R_X;
            float[] cuts = { lx - ARCH_HALF, lx + ARCH_HALF, -GATE_HALF, GATE_HALF, rx - ARCH_HALF, rx + ARCH_HALF };
            float[] segs = { -40f, cuts[0], cuts[1], cuts[2], cuts[3], cuts[4], cuts[5], 40f };
            for (int i = 0; i < segs.Length; i += 2)
            {
                float a = segs[i], b = segs[i + 1];
                J9Art.Box(root, "Wall", new Vector3((a + b) * 0.5f, WALL_H * 0.5f, zc), new Vector3(b - a, WALL_H, d), Stone, true);
            }
            // above the openings
            J9Art.Box(root, "GateTop", new Vector3(0f, (4.8f + WALL_H) * 0.5f, zc), new Vector3(GATE_HALF * 2f, WALL_H - 4.8f, d), Stone, false);
            for (int s = -1; s <= 1; s += 2)
                J9Art.Box(root, "ArchTop", new Vector3(s * rx, (2.6f + WALL_H) * 0.5f, zc), new Vector3(ARCH_HALF * 2f, WALL_H - 2.6f, d), Stone, false);
            // dark insides of the openings + a stone frame
            J9Art.Box(root, "GateDark", new Vector3(0f, 2.4f, z + d + 0.3f), new Vector3(GATE_HALF * 2f, 4.8f, 0.2f), Iron, false);
            J9Art.Box(root, "GateFrame", new Vector3(0f, 4.95f, z - 0.05f), new Vector3(GATE_HALF * 2f + 0.6f, 0.4f, 0.3f), StoneDark, false);
            for (int s = -1; s <= 1; s += 2)
            {
                J9Art.Box(root, "GateJamb", new Vector3(s * (GATE_HALF + 0.15f), 2.4f, z - 0.05f), new Vector3(0.3f, 4.8f, 0.3f), StoneDark, false);
                J9Art.Box(root, "ArchFrame", new Vector3(s * rx, 2.75f, z - 0.05f), new Vector3(ARCH_HALF * 2f + 0.4f, 0.3f, 0.25f), StoneDark, false);
            }
            // the raised portcullis: iron bars hanging in the top of the gate, spikes pointing down
            for (float x = -GATE_HALF + 0.3f; x <= GATE_HALF - 0.2f; x += 0.45f)
            {
                J9Art.Box(root, "Portcullis", new Vector3(x, 4.35f, z + 0.2f), new Vector3(0.1f, 0.9f, 0.1f), Iron, false);
                J9Art.Prim(PrimitiveType.Cube, root, "Spike", new Vector3(x, 3.85f, z + 0.2f), new Vector3(0.12f, 0.12f, 0.12f), Iron, Quaternion.Euler(0f, 0f, 45f));
            }
            J9Art.Box(root, "PortcullisBar", new Vector3(0f, 4.6f, z + 0.2f), new Vector3(GATE_HALF * 2f, 0.1f, 0.1f), Iron, false);

            // battlements along the top
            for (float x = -30f; x <= 30f; x += 1.5f)
                J9Art.Box(root, "Merlon", new Vector3(x, WALL_H + 0.4f, z + 0.3f), new Vector3(0.9f, 0.8f, 0.6f), Stone, false);
            J9Art.Box(root, "WallWalk", new Vector3(0f, WALL_H + 0.02f, zc), new Vector3(80f, 0.06f, d), StoneTop, false);

            // gate towers with pointed roofs and red banners
            for (int s = -1; s <= 1; s += 2)
            {
                float tx = s * 6.3f;
                J9Art.Prim(PrimitiveType.Cylinder, root, "Tower", new Vector3(tx, 5.5f, z + 0.6f), new Vector3(3.6f, 5.5f, 3.6f), Stone, null, true);
                J9Art.Prim(PrimitiveType.Cylinder, root, "TowerTop", new Vector3(tx, 11.2f, z + 0.6f), new Vector3(4.0f, 0.3f, 4.0f), StoneTop);
                for (int m = 0; m < 8; m++)
                {
                    float a = m * Mathf.PI * 2f / 8f;
                    J9Art.Box(root, "TowerMerlon", new Vector3(tx + Mathf.Cos(a) * 1.8f, 11.8f, z + 0.6f + Mathf.Sin(a) * 1.8f), new Vector3(0.6f, 0.8f, 0.6f), Stone, false);
                }
                Spire(root, new Vector3(tx, 12.2f, z + 0.6f), 2.2f, 4.2f);
                J9Art.Box(root, "Banner", new Vector3(tx, 7.5f, z - 1.25f), new Vector3(1.4f, 3.2f, 0.05f), Banner, false);
                J9Art.Box(root, "BannerGold", new Vector3(tx, 8.2f, z - 1.28f), new Vector3(0.6f, 0.6f, 0.03f), Gold, false);
                J9Art.Box(root, "TowerWindow", new Vector3(tx, 9.6f, z - 1.2f), new Vector3(0.45f, 0.9f, 0.05f), Window, false);
                Torch(root, new Vector3(s * (GATE_HALF + 0.55f), 3.6f, z - 0.4f), 0.6f, s * 5f);
            }

            // cannons on the wall top: they fire into the army once the player captures a cannon cart
            float[] cx = { -10.5f, -4.4f, 4.4f, 10.5f };
            for (int i = 0; i < cx.Length; i++)
            {
                var c = new GameObject("WallCannon").transform;
                c.SetParent(root, false);
                c.localPosition = new Vector3(cx[i], WALL_H + 0.35f, z + 0.9f);
                J9Art.Box(c, "Carriage", new Vector3(0f, 0f, 0f), new Vector3(0.7f, 0.4f, 1.0f), WoodDark, false);
                J9Art.Prim(PrimitiveType.Cylinder, c, "Barrel", new Vector3(0f, 0.35f, -0.6f), new Vector3(0.45f, 0.75f, 0.45f), Iron, Quaternion.Euler(80f, 0f, 0f));
                s_wallCannons.Add(c);
            }
        }

        private static void BuildKeep(Transform root)
        {
            // the keep behind the wall: big blocky halls and tall towers with lit windows
            float kz = WALL_Z + 18f;
            J9Art.Box(root, "KeepHall", new Vector3(0f, 7f, kz + 6f), new Vector3(18f, 14f, 12f), StoneDark, false);
            J9Art.Prim(PrimitiveType.Cube, root, "KeepRoof", new Vector3(0f, 15.5f, kz + 6f), new Vector3(13f, 13f, 12f), Roof, Quaternion.Euler(0f, 0f, 45f));
            for (int i = -2; i <= 2; i++)
                for (int f = 0; f < 3; f++)
                    if (Hash01(i * 3.1f + f * 1.7f) > 0.3f)
                        J9Art.Box(root, "KeepWindow", new Vector3(i * 3.2f, 3.5f + f * 3.5f, kz - 0.05f), new Vector3(0.7f, 1.3f, 0.05f), Window, false);
            float[] tx = { -11f, 11f, -5f, 5f };
            float[] th = { 20f, 18f, 24f, 22f };
            for (int i = 0; i < tx.Length; i++)
            {
                float z = kz + (i < 2 ? 2f : 12f);
                J9Art.Prim(PrimitiveType.Cylinder, root, "KeepTower", new Vector3(tx[i], th[i] * 0.5f, z), new Vector3(4f, th[i] * 0.5f, 4f), StoneDark);
                Spire(root, new Vector3(tx[i], th[i], z), 2.6f, 6f);
                J9Art.Box(root, "KeepTowerWin", new Vector3(tx[i], th[i] - 4f, z - 2.02f), new Vector3(0.6f, 1.2f, 0.05f), Window, false);
            }
        }

        /// <summary>Pointed roof: a stack of shrinking cylinders + a gold tip (cheap cone).</summary>
        private static void Spire(Transform root, Vector3 basePos, float radius, float height)
        {
            const int steps = 5;
            for (int i = 0; i < steps; i++)
            {
                float k = 1f - i / (float)steps;
                float h = height / steps;
                J9Art.Prim(PrimitiveType.Cylinder, root, "Spire", basePos + Vector3.up * (h * (i + 0.5f)), new Vector3(radius * 2f * k, h * 0.5f, radius * 2f * k), Roof);
            }
            J9Art.Prim(PrimitiveType.Sphere, root, "SpireTip", basePos + Vector3.up * (height + 0.2f), Vector3.one * 0.4f, Gold);
        }

        private static void Torch(Transform root, Vector3 at, float size, float phase)
        {
            J9Art.Box(root, "TorchStick", at + new Vector3(0f, -size * 0.35f, 0f), new Vector3(0.1f, size * 0.7f, 0.1f), WoodDark, false);
            J9Art.Prim(PrimitiveType.Cylinder, root, "TorchCup", at, new Vector3(0.22f, 0.06f, 0.22f), Iron);
            J11Flame.Create(root, at + Vector3.up * 0.04f, size, phase);
        }

        // ───────────────────────── wall cannon volley ─────────────────────────

        /// <summary>Every wall cannon fires: cannonballs arc down into the army runway between
        /// <paramref name="nearZ"/> and <paramref name="farZ"/> (world z).</summary>
        public static void FireVolley(float nearZ, float farZ, int shotsPerCannon)
        {
            int n = 0;
            for (int i = 0; i < s_wallCannons.Count; i++)
            {
                var c = s_wallCannons[i];
                if (c == null) continue;
                for (int k = 0; k < shotsPerCannon; k++, n++)
                {
                    Vector3 from = c.position + new Vector3(0f, 0.4f, -1.2f);
                    float z = Mathf.Lerp(nearZ, farZ, (n * 0.37f + Random.value * 0.4f) % 1f);
                    Vector3 to = new Vector3(Random.Range(Level10Ruins.ARMY_MIN_X + 0.4f, Level10Ruins.ARMY_MAX_X - 0.4f), 0f, z);
                    J11Cannonball.Launch(s_course, from, to, n * 0.16f);
                }
            }
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  Level 11 blockers (built into a J10Blocker body): a spiked wooden barricade, an enemy cannon cart.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class J11Pieces
    {
        public static void BuildBarricade(Transform body, out float halfDepth, out float height)
        {
            halfDepth = 0.55f;
            height = 1.6f;
            // three thick logs across, sharpened stakes leaning toward the squad, iron bands
            for (int i = 0; i < 3; i++)
                J9Art.Prim(PrimitiveType.Cylinder, body, "Log", new Vector3(0f, 0.25f + i * 0.42f, 0.1f), new Vector3(0.4f, 0.75f, 0.4f),
                           i % 2 == 0 ? Level11Castle.Wood : Level11Castle.WoodDark, Quaternion.Euler(0f, 0f, 90f), i == 0);
            for (int i = 0; i < 4; i++)
            {
                float x = -0.54f + i * 0.36f;
                J9Art.Prim(PrimitiveType.Cylinder, body, "Stake", new Vector3(x, 0.85f, -0.22f), new Vector3(0.14f, 0.75f, 0.14f), Level11Castle.Wood,
                           Quaternion.Euler(-28f, 0f, 0f));
                J9Art.Prim(PrimitiveType.Cube, body, "StakeTip", new Vector3(x, 1.5f, -0.58f), new Vector3(0.12f, 0.12f, 0.12f), Level11Castle.WoodDark,
                           Quaternion.Euler(-28f, 45f, 0f));
            }
            for (int s = -1; s <= 1; s += 2)
                J9Art.Box(body, "Band", new Vector3(s * 0.5f, 0.65f, -0.1f), new Vector3(0.08f, 1.2f, 0.5f), Level11Castle.Iron, false);
        }

        public static void BuildCannonCart(Transform body, out float halfDepth, out float height)
        {
            halfDepth = 0.9f;
            height = 1.4f;
            // wooden carriage on two big spoked wheels, a fat black barrel aimed at the squad, cannonballs stacked behind
            J9Art.Box(body, "Carriage", new Vector3(0f, 0.55f, 0.15f), new Vector3(0.9f, 0.4f, 1.6f), Level11Castle.WoodDark, true);
            J9Art.Prim(PrimitiveType.Cube, body, "Trail", new Vector3(0f, 0.3f, 0.95f), new Vector3(0.5f, 0.2f, 0.9f), Level11Castle.WoodDark, Quaternion.Euler(-14f, 0f, 0f));
            J9Art.Prim(PrimitiveType.Cylinder, body, "Barrel", new Vector3(0f, 0.95f, -0.25f), new Vector3(0.55f, 0.9f, 0.55f), Level11Castle.Iron,
                       Quaternion.Euler(-80f, 0f, 0f), true);
            J9Art.Prim(PrimitiveType.Cylinder, body, "Muzzle", new Vector3(0f, 1.1f, -1.12f), new Vector3(0.7f, 0.08f, 0.7f), Level11Castle.Iron,
                       Quaternion.Euler(-80f, 0f, 0f));
            J9Art.Prim(PrimitiveType.Cylinder, body, "Ring", new Vector3(0f, 0.95f, -0.25f), new Vector3(0.6f, 0.05f, 0.6f), Level11Castle.Gold,
                       Quaternion.Euler(-80f, 0f, 0f));
            for (int s = -1; s <= 1; s += 2)
            {
                J9Art.Prim(PrimitiveType.Cylinder, body, "Wheel", new Vector3(s * 0.55f, 0.5f, 0f), new Vector3(1.0f, 0.06f, 1.0f), Level11Castle.Wood,
                           Quaternion.Euler(0f, 0f, 90f));
                J9Art.Prim(PrimitiveType.Cylinder, body, "Hub", new Vector3(s * 0.6f, 0.5f, 0f), new Vector3(0.25f, 0.06f, 0.25f), Level11Castle.Iron,
                           Quaternion.Euler(0f, 0f, 90f));
            }
            for (int i = 0; i < 3; i++)
                J9Art.Prim(PrimitiveType.Sphere, body, "Ball", new Vector3(-0.15f + i * 0.15f, 0.12f + (i == 1 ? 0.18f : 0f), 1.0f), Vector3.one * 0.24f, Level11Castle.Iron);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  Torch flame: orange outer + yellow core (unlit), flickers. Two spheres, scale only.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class J11Flame : MonoBehaviour
    {
        private Transform outer, inner;
        private float size, phase;

        public static J11Flame Create(Transform parent, Vector3 localPos, float size, float phase)
        {
            var go = new GameObject("J11_Flame");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var f = go.AddComponent<J11Flame>();
            f.size = size;
            f.phase = phase;
            f.outer = J9Art.Prim(PrimitiveType.Sphere, go.transform, "Outer", new Vector3(0f, size * 0.4f, 0f), new Vector3(size * 0.6f, size, size * 0.6f), Level11Castle.FlameOut).transform;
            f.inner = J9Art.Prim(PrimitiveType.Sphere, go.transform, "Inner", new Vector3(0f, size * 0.28f, 0f), new Vector3(size * 0.32f, size * 0.55f, size * 0.32f), Level11Castle.FlameIn).transform;
            return f;
        }

        private void Update()
        {
            float t = Time.time * 8f + phase;
            float a = 1f + 0.15f * Mathf.Sin(t) + 0.08f * Mathf.Sin(t * 2.3f + 1.1f);
            float thin = 1f - 0.5f * (a - 1f);
            outer.localScale = new Vector3(size * 0.6f * thin, size * a, size * 0.6f * thin);
            outer.localPosition = new Vector3(0f, size * 0.4f * a, 0f);
            inner.localScale = new Vector3(size * 0.32f, size * 0.55f * (1f + 0.15f * Mathf.Sin(t * 1.7f + 2f)), size * 0.32f);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  A cannonball from the wall: muzzle flash + boom, a high arc, a big blast in the army where it lands.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class J11Cannonball : MonoBehaviour
    {
        private Vector3 from, to;
        private float delay, t, dur;
        private bool fired;
        private Transform ball;

        public static void Launch(Transform parent, Vector3 from, Vector3 to, float delay)
        {
            var go = new GameObject("J11_Cannonball");
            if (parent != null) go.transform.SetParent(parent, true);   // goes with the course when the level resets
            var b = go.AddComponent<J11Cannonball>();
            b.from = from; b.to = to; b.delay = delay;
            b.dur = Mathf.Clamp(Vector3.Distance(from, to) / 38f, 0.7f, 1.4f);
            go.transform.position = from;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (!fired)
            {
                delay -= dt;
                if (delay > 0f) return;
                fired = true;
                L2Explosion.Spawn(from, 0.9f, true);   // muzzle flash
                MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(from);
                ball = J9Art.Prim(PrimitiveType.Sphere, transform, "Ball", Vector3.zero, Vector3.one * 0.55f, Level11Castle.Iron).transform;
            }
            t += dt / dur;
            float k = Mathf.Clamp01(t);
            Vector3 p = Vector3.Lerp(from, to, k);
            p.y += Mathf.Sin(k * Mathf.PI) * 6f;
            transform.position = p;
            if (k < 1f) return;

            Vector3 at = to + Vector3.up * 0.3f;
            L2Explosion.Spawn(at, 2.6f, false);
            HordeCrowd.Instance?.KillInRadius(to, 2.6f);
            L3ZombieBrute.BlastNear(to, 1.2f);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.18f);
            Destroy(gameObject);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  A boss leaps down from the top of the castle wall (it holds still meanwhile), lands with a crash.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class J11Leap : MonoBehaviour
    {
        private const float DUR = 1.15f, ARC = 3.5f;
        private Vector3 from, to;
        private float t;
        private L3ZombieBrute boss;

        /// <summary>Puts <paramref name="b"/> on top of the wall at x and makes it jump down in front of the gate.</summary>
        public static void Begin(L3ZombieBrute b, float x)
        {
            if (b == null) return;
            var l = b.gameObject.AddComponent<J11Leap>();
            l.boss = b;
            float wz = Level11Castle.WallWorldZ;
            l.from = new Vector3(x, Level11Castle.WALL_H + 0.1f, wz + 0.9f);
            l.to = new Vector3(x, 0f, wz - 6.5f);
            b.Hold = DUR + 0.35f;
            b.transform.position = l.from;
        }

        private void LateUpdate()
        {
            t += Time.deltaTime / DUR;
            float k = Mathf.Clamp01(t);
            Vector3 p = Vector3.Lerp(from, to, k);
            p.y = Mathf.Lerp(from.y, 0f, k * k) + Mathf.Sin(k * Mathf.PI) * ARC;
            transform.position = p;
            if (k < 1f) return;

            transform.position = to;
            L3Art.Dust(to, new Vector3(2.4f, 0.2f, 2.4f), 30, L3Art.SandA, L3Art.SandB, 4f);
            HordeCrowd.Instance?.KillInRadius(to, 2.2f);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.45f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayLand(0.9f);
            Destroy(this);
        }
    }
}
