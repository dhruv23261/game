using System.Collections.Generic;
using UnityEngine;
using TMPro;

namespace MobControl.Level
{
    /// <summary>
    /// LEVEL 1 — DESERT HIGHWAY, 3 LANES (reference "Level 1 – Start: Spawn → Choose → Grow Squad → Fight Boss").
    ///
    ///   x:  −5.4 ……… −1.8 ┊ −1.8 ……… +1.8 ┊ +1.8 ……… +5.4      (amber-lit dividers from the Meshy 3-lane road)
    ///       ZOMBIE LANE     WEAPON LANE       SOLDIER LANE
    ///
    ///   • LEFT  — the old baked zombie crowd pours down the lane; close zombies cut across the dividers and charge,
    ///             so no lane is completely safe. Big ×2 / ×3 gates hide behind the thickest hordes (risk = reward).
    ///   • MIDDLE — empty road with WEAPON PARTS (golden rifles: 3 parts = WEAPON UP, +30 % fire rate) and
    ///             weapon crates (shoot them open for a fire-rate boost; running into a closed one costs soldiers).
    ///   • RIGHT — a column of "+N" signs (+1 → +2 → +3 → orange +5): stay on it to grow the squad.
    ///   • The Zombie Queen waits at the end of the road (visible from far away); the fight starts when you reach her.
    ///   • Squad + commander = the Meshy Tactical Soldier (ArmyRunSoldier).
    /// </summary>
    public partial class ArmyRunLevel
    {
        private static bool DesertLevel => ArmyRunEnvironment.Desert;

        // lanes (ArmyRunEnvironment.Desert: road ±5.4, dividers ±1.8)
        // left / right lane centre and the zombie lane band (road drawn 0.8×: dividers ±1.52, edge lines ±4.32)
        private const float LANE_C = 3.65f * ArmyRunEnvironment.ROAD_X_SCALE;            // 2.92
        private const float ZLANE_IN = 1.8f, ZLANE_OUT = 4.12f;
        private const float DESERT_BOSS_Z = 330f;          // metres from the start
        private const float DESERT_BOSS_HP = 900f;         // reference shows 899 — scaled up for a big army (ScaleBossHp)
        private const float DESERT_BOSS_HEIGHT_X = 3.4f;
        private const float SIGN_SPACING = 4.2f;           // boards spaced out: each one reads on its own
        private const int PARTS_PER_WEAPON = 3;
        private const float PART_FIRE_MULT = 1.3f;

        private const string ST_SPAWN = "SPAWN & FLOW", ST_GATE = "PICK YOUR LANE", ST_GROW = "GROW SQUAD", ST_BOSS = "FIGHT BOSS";

        private GameObject commanderVisual;
        private readonly List<Renderer> hiddenCommanderRenderers = new List<Renderer>();

        private class Pickup { public Transform tr, spin; public bool used; public float phase; }
        private readonly List<Pickup> pickups = new List<Pickup>();
        private int partsCollected;
        private static Material s_goldMat;

        // ═════════════════════════════════════ Layout ══

        private void BuildDesertTrack()
        {
            stages.Clear();
            pendingSigns.Clear(); rollerZs.Clear(); minusRunCounter = 0;
            pickups.Clear(); partsCollected = 0;

            AddLaneTitles(9f);

            // ── 1 · SPAWN & FLOW — thin zombie lane, +1 signs, first weapon parts ──
            AddStage(0f, ST_SPAWN, "Pick a lane!");
            AddZombieLane(34f, 98f, 0.35f, 0.8f, 0f);                       // first 9 s are calm: learn to steer
            AddPlaqueStrip(6f, 97f, LANE_C, 2, SIGN_SPACING);
            AddWeaponPart(30f); AddWeaponPart(55f); AddWeaponPart(80f);
            AddZombieWall(82f, 0.5f);                                         // every lane: fight through
            AddPowerCrate(94f, 0f, 25);                       // weapon crate

            // ── 2 · PICK YOUR LANE — thicker horde guarding a ×2 gate, +2 signs, 3 more parts ──
            AddStage(100f, ST_GATE, "Weapons · Soldiers · or the x2 gate?");
            AddZombieLane(100f, 192f, 0.8f, 1.2f, 0.03f);
            AddPlaqueStrip(101f, 190f, LANE_C, 3, SIGN_SPACING);
            AddWeaponPart(120f); AddWeaponPart(145f); AddWeaponPart(170f);
            AddNeonGate(158f, -LANE_C, 'x', 2, 1.25f);                         // behind the horde
            AddZombieWall(176f, 0.75f);
            AddPowerCrate(188f, 0f, 60);

            // ── 3 · GROW SQUAD — the thickest horde, +3 then orange +5, a ×3 gate ──
            AddStage(196f, ST_GROW, "Grow your squad!");
            AddZombieLane(196f, 300f, 1.2f, 1.6f, 0.05f);
            AddPlaqueStrip(197f, 265f, LANE_C, 5, SIGN_SPACING);
            AddPlaqueStrip(266f, 300f, LANE_C, 10, SIGN_SPACING);
            AddWeaponPart(215f); AddWeaponPart(240f); AddWeaponPart(265f);
            AddNeonGate(256f, -LANE_C, 'x', 3, 1.25f);
            AddZombieWall(280f, 0.95f);
            AddPowerCrate(292f, 0f, 120);

            // ── 4 · FIGHT BOSS — the Zombie Queen and her escort across all lanes ──
            AddStage(DESERT_BOSS_Z - 26f, ST_BOSS, "Dodge her slams!");
            AddSwarm(DESERT_BOSS_Z - 22f, DESERT_BOSS_Z + 3f, -ZLANE_OUT, ZLANE_OUT, 0.3f, 0.04f);
            AddDesertBoss(DESERT_BOSS_Z);
            FlushPlaqueSigns();
            levelLength = DESERT_BOSS_Z - BIG_ARENA_Z;
        }

        /// <summary>Zombies in the left lane, density ramping d0 → d1 (per m²).</summary>
        // ═════════════════════════════════════ Wooden ammo crate (middle lane) ══

        private const int POWER_CRATE = 2;                                   // Target.rewardValue marker → bullet power ×2
        private const string BOX_MODEL = "ArmyRun/Level1/WoodenBox";          // drop the user's box model here (FBX/OBJ/prefab)
        private static Material s_crateWood, s_crateDark, s_crateMetal;

        /// <summary>
        /// Wooden ammo crate: its number is its HP. Shoot it until it bursts → BULLET POWER ×2 for the rest of the run.
        /// Running into a closed crate costs soldiers (like the barrels). Uses the user's box model when it is in
        /// Resources/ArmyRun/Level1/WoodenBox, otherwise a built-in plank crate.
        /// </summary>
        private void AddPowerCrate(float z, float x, int hp)
        {
            var go = NewOnTrack("PowerCrate", x, z);
            var vis = NewChild(go.transform, "Visual");
            const float S = 1.5f;                                            // crate edge (m)
            var model = Resources.Load<GameObject>(BOX_MODEL);
            if (model != null)
            {
                var m = Instantiate(model, vis);
                m.name = "BoxModel";
                Bounds b = ArmyRunModels.MeasureBounds(m);
                float k = S / Mathf.Max(0.01f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)));
                m.transform.localScale *= k;
                Vector3 c = vis.InverseTransformPoint(b.center), mn = vis.InverseTransformPoint(b.min);
                m.transform.localPosition = new Vector3(-c.x * k, -mn.y * k, -c.z * k);
                foreach (var col in m.GetComponentsInChildren<Collider>(true)) Destroy(col);
                // the box's own hand-painted texture + normal map (M_WoodenBox ships the Standard normal-map variant)
                var boxMat = Resources.Load<Material>("ArmyRun/Level1/M_WoodenBox");
                foreach (var r in m.GetComponentsInChildren<Renderer>(true))
                {
                    if (boxMat != null)
                    {
                        var mats = r.sharedMaterials;
                        for (int i = 0; i < mats.Length; i++) mats[i] = boxMat;
                        r.sharedMaterials = mats;
                    }
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
            else
            {
                if (s_crateWood == null)
                {
                    s_crateWood = ArmyRunEnvironment.LitMat("CrateWood", new Color(0.70f, 0.47f, 0.24f), 0.15f);
                    s_crateDark = ArmyRunEnvironment.LitMat("CrateFrame", new Color(0.42f, 0.26f, 0.12f), 0.1f);
                    s_crateMetal = ArmyRunEnvironment.LitMat("CrateMetal", new Color(0.55f, 0.57f, 0.6f), 0.6f);
                }
                float h = S * 0.5f;
                CreateBox(vis, "Body", new Vector3(0f, h, 0f), new Vector3(S - 0.06f, S - 0.06f, S - 0.06f), s_crateWood);
                // planks (horizontal grooves) on the faces the camera sees
                for (int i = 1; i < 4; i++)
                {
                    float y = S * i / 4f;
                    CreateBox(vis, "Groove", new Vector3(0f, y, -h + 0.01f), new Vector3(S - 0.1f, 0.025f, 0.02f), s_crateDark);
                    CreateBox(vis, "GrooveTop", new Vector3(0f, S - 0.02f, -h + S * i / 4f), new Vector3(S - 0.1f, 0.02f, 0.025f), s_crateDark);
                }
                // dark frame on all 12 edges + a diagonal brace on the front
                foreach (float a in new[] { -1f, 1f })
                    foreach (float b2 in new[] { -1f, 1f })
                    {
                        CreateBox(vis, "EdgeY", new Vector3(a * h, h, b2 * h), new Vector3(0.14f, S, 0.14f), s_crateDark);
                        CreateBox(vis, "EdgeX", new Vector3(0f, h + a * h, b2 * h), new Vector3(S, 0.14f, 0.14f), s_crateDark);
                        CreateBox(vis, "EdgeZ", new Vector3(a * h, h + b2 * h, 0f), new Vector3(0.14f, 0.14f, S), s_crateDark);
                        CreateBox(vis, "Corner", new Vector3(a * h, h + b2 * h, -h), new Vector3(0.2f, 0.2f, 0.04f), s_crateMetal);
                    }
                var brace = CreateBox(vis, "Brace", new Vector3(0f, h, -h - 0.02f), new Vector3(S * 1.25f, 0.13f, 0.05f), s_crateDark);
                brace.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            }
            // what is inside, printed on the front: glowing bullets + "x2"
            var icon = CreateLabel(go.transform, "x2", new Vector3(0f, S * 0.55f, -S * 0.5f - 0.08f), 13f, new Color(1f, 0.82f, 0.2f), new Color(0.45f, 0.18f, 0f));
            icon.transform.localRotation = Quaternion.identity;
            var tag = CreateLabel(go.transform, "BULLET POWER", new Vector3(0f, S + 0.35f, 0f), 6f, new Color(1f, 0.85f, 0.35f), new Color(0.4f, 0.16f, 0f));
            ArmyRunFX.AddBlobShadow(go.transform, S + 0.3f);
            var label = CreateLabel(go.transform, hp.ToString(), new Vector3(0f, S + 1.15f, 0f), 12f, Color.white, new Color(0.3f, 0.14f, 0.02f));
            targets.Add(new Target
            {
                kind = Kind.Barrel, tr = go.transform, visual = vis, halfWidth = S * 0.55f, depth = S * 0.5f, hp = hp, maxHp = hp,
                label = label, reward = Reward.FireRate, rewardValue = POWER_CRATE, rends = vis.GetComponentsInChildren<Renderer>(true), coins = 8
            });
            tag.transform.SetParent(go.transform, true);
        }

        /// <summary>
        /// ZOMBIE WALL: the horde breaks over the dividers and blocks all three lanes for 6 m — whichever lane you
        /// chose, you have to shoot through it (the road slows to a crawl while it is in front of you).
        /// A red "ZOMBIE WALL!" sign on the road warns you a few seconds before.
        /// </summary>
        private void AddZombieWall(float z, float density)
        {
            AddSwarm(z, z + 6f, -ZLANE_OUT, ZLANE_OUT, density, 0.05f);      // not lane-bound: spans every lane
            var warn = CreateLabel(trackRoot, "ZOMBIE WALL!", new Vector3(0f, 0.06f, z - 9f), 9f, new Color(1f, 0.35f, 0.3f), new Color(0.35f, 0f, 0f));
            warn.transform.localRotation = Quaternion.Euler(70f, 0f, 0f);    // painted on the road, readable from the chase camera
        }

        private void AddZombieLane(float z0, float z1, float d0, float d1, float bigChance)
            => AddSwarmRamp(z0, z1, -ZLANE_OUT, -ZLANE_IN, d0, d1, bigChance);

        /// <summary>Big words painted over each lane at the start, so the choice is clear in the first second.</summary>
        private void AddLaneTitles(float z)
        {
            void Title(float x, string txt, Color c, Color o)
            {
                var l = CreateLabel(trackRoot, txt, new Vector3(x, 0.05f, z), 7f, c, o);
                l.transform.localRotation = Quaternion.Euler(70f, 0f, 0f);    // lies on the road, readable from the chase camera
            }
            Title(-LANE_C, "ZOMBIES", new Color(1f, 0.4f, 0.35f), new Color(0.35f, 0f, 0f));
            Title(0f, "WEAPONS", new Color(1f, 0.85f, 0.3f), new Color(0.4f, 0.2f, 0f));
            Title(LANE_C, "+ SOLDIERS", new Color(0.55f, 0.85f, 1f), new Color(0f, 0.15f, 0.45f));
        }

        // ═════════════════════════════════════ Weapon parts (middle lane) ══

        /// <summary>Golden rifle spinning over a glowing ring: run through it to collect. 3 parts = WEAPON UP.</summary>
        private void AddWeaponPart(float z)
        {
            var go = NewOnTrack("WeaponPart", 0f, z);
            go.transform.localScale = Vector3.one * 1.5f;                     // big enough to read from the chase camera
            Color glow = new Color(1f, 0.75f, 0.2f);
            CreatePrimitive(PrimitiveType.Cylinder, go.transform, "Ring", new Vector3(0f, 0.02f, 0f), new Vector3(1.5f, 0.01f, 1.5f), FlatMat(new Color(glow.r, glow.g, glow.b, 0.45f)));
            CreatePrimitive(PrimitiveType.Cylinder, go.transform, "Beam", new Vector3(0f, 1.3f, 0f), new Vector3(0.9f, 1.3f, 0.9f), FlatMat(new Color(glow.r, glow.g, glow.b, 0.16f)));
            var spin = NewChild(go.transform, "Spin");
            spin.localPosition = new Vector3(0f, 1.05f, 0f);
            var src = Resources.Load<GameObject>("ArmyRun/Level1/RifleLow");
            var mf = src != null ? src.GetComponentInChildren<MeshFilter>() : null;
            if (s_goldMat == null)
            {
                Shader sh = Shader.Find("Standard") ?? Shader.Find("Mobile/Diffuse");
                s_goldMat = new Material(sh) { name = "WeaponPartGold", color = new Color(1f, 0.78f, 0.25f) };
                if (s_goldMat.HasProperty("_Metallic")) s_goldMat.SetFloat("_Metallic", 0.75f);
                if (s_goldMat.HasProperty("_Glossiness")) s_goldMat.SetFloat("_Glossiness", 0.7f);
                if (s_goldMat.HasProperty("_EmissionColor")) { s_goldMat.EnableKeyword("_EMISSION"); s_goldMat.SetColor("_EmissionColor", new Color(0.35f, 0.22f, 0.02f)); }
            }
            if (mf != null && mf.sharedMesh != null)
            {
                var gun = new GameObject("Rifle");
                gun.transform.SetParent(spin, false);
                gun.transform.localPosition = new Vector3(0f, -0.1f, -0.12f * 1.6f);
                gun.transform.localScale = Vector3.one * 1.6f;
                gun.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var mr = gun.AddComponent<MeshRenderer>();
                mr.sharedMaterial = s_goldMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            else CreateBox(spin, "Part", Vector3.zero, new Vector3(0.9f, 0.25f, 0.25f), s_goldMat);
            ArmyRunFX.AddBlobShadow(go.transform, 1.2f);
            pickups.Add(new Pickup { tr = go.transform, spin = spin, phase = z * 0.37f });
        }

        private void UpdatePickups(float dt)
        {
            if (pickups.Count == 0) return;
            Vector3 lp = LeaderPos;
            float R = CrowdRadius, t = Time.time;
            for (int i = 0; i < pickups.Count; i++)
            {
                var p = pickups[i];
                if (p.used || p.tr == null) continue;
                Vector3 gp = p.tr.position;
                float dz = gp.z - lp.z;
                bool show = dz < 60f;
                if (p.tr.gameObject.activeSelf != show) p.tr.gameObject.SetActive(show);
                if (!show) continue;
                p.spin.localRotation = Quaternion.Euler(0f, t * 140f + p.phase * 57f, 0f);
                p.spin.localPosition = new Vector3(0f, 1.05f + Mathf.Sin(t * 3f + p.phase) * 0.12f, 0f);
                if (dz > 0.2f) continue;
                p.used = true;
                if (Mathf.Abs(lp.x - gp.x) <= 1.2f + R * SQUAD_X_SQUEEZE * 0.5f) CollectWeaponPart(gp);
                p.tr.gameObject.SetActive(false);
            }
        }

        private void CollectWeaponPart(Vector3 gp)
        {
            partsCollected++;
            int have = (partsCollected - 1) % PARTS_PER_WEAPON + 1;
            fx?.Sparkle(gp + Vector3.up * 1.1f, new Color(1f, 0.82f, 0.3f), 18, 0.9f);
            Snd?.PlayCoinSpend();
            SpawnFloatText(gp + new Vector3(0f, 2.4f, 0.4f), $"WEAPON PART {have}/{PARTS_PER_WEAPON}", new Color(1f, 0.85f, 0.3f), 6.5f);
            if (have < PARTS_PER_WEAPON) return;
            weaponLevel++;
            fireMultiplier *= PART_FIRE_MULT;
            Vector3 lp = LeaderPos;
            fx?.Shockwave(lp, 7f, new Color(1f, 0.85f, 0.3f, 1f));
            fx?.Sparkle(lp + Vector3.up, new Color(1f, 0.85f, 0.3f), 36, CrowdRadius);
            ShowBanner("", $"WEAPON UP! LV.{weaponLevel}", "+30% fire rate");
            Snd?.PlayGunUpgrade();
            Shake(0.12f);
        }

        // ═════════════════════════════════════ Neon gates ══

        private void AddNeonGatePair(float z, char opL, int vL, char opR, int vR)
        {
            Gate a = AddNeonGate(z, -PAIR_X, opL, vL, PAIR_HALF);
            Gate b = AddNeonGate(z, PAIR_X, opR, vR, PAIR_HALF);
            a.pair = b; b.pair = a;
        }

        /// <summary>
        /// Glowing gate like the reference: bright neon frame with a soft halo, a see-through tinted panel and a big
        /// number. Same Gate data as the classic gate, so UpdateGates handles passing it.
        /// </summary>
        private Gate AddNeonGate(float z, float x, char op, int value, float halfWidth)
        {
            Color c = op == '-' ? new Color(1f, 0.22f, 0.2f) : op == 'x' ? new Color(1f, 0.25f, 0.9f) : new Color(0.2f, 0.65f, 1f);
            Color dark = op == '-' ? new Color(0.4f, 0.02f, 0.02f) : op == 'x' ? new Color(0.38f, 0.02f, 0.4f) : new Color(0.02f, 0.18f, 0.5f);
            var go = new GameObject($"NeonGate_{op}{value}");
            go.transform.SetParent(trackRoot, false);
            go.transform.localPosition = new Vector3(x, 0f, z);

            float w = halfWidth * 2f - 0.2f, h = 3.4f, t = 0.2f;              // taller than the 1.6 m soldiers
            Material core = FlatMat(Color.Lerp(c, Color.white, 0.45f));
            Material halo = FlatMat(new Color(c.r, c.g, c.b, 0.35f));
            // frame (bright core) + halo (wider, translucent) = cheap glow without post-processing
            CreateBox(go.transform, "L", new Vector3(-w * 0.5f, h * 0.5f, 0f), new Vector3(t, h, t), core);
            CreateBox(go.transform, "R", new Vector3(w * 0.5f, h * 0.5f, 0f), new Vector3(t, h, t), core);
            CreateBox(go.transform, "T", new Vector3(0f, h, 0f), new Vector3(w + t, t, t), core);
            CreateBox(go.transform, "B", new Vector3(0f, 0.06f, 0f), new Vector3(w + t, 0.1f, t), core);
            CreateBox(go.transform, "HaloL", new Vector3(-w * 0.5f, h * 0.5f, 0.02f), new Vector3(t * 2.6f, h + t * 1.6f, 0.02f), halo);
            CreateBox(go.transform, "HaloR", new Vector3(w * 0.5f, h * 0.5f, 0.02f), new Vector3(t * 2.6f, h + t * 1.6f, 0.02f), halo);
            CreateBox(go.transform, "HaloT", new Vector3(0f, h, 0.02f), new Vector3(w + t * 2.6f, t * 2.6f, 0.02f), halo);
            var panel = CreateBox(go.transform, "Panel", new Vector3(0f, h * 0.5f, 0.03f), new Vector3(w - t, h - t, 0.02f), FlatMat(new Color(c.r, c.g, c.b, 0.32f)));
            // light spill on the asphalt
            var spill = CreateBox(go.transform, "Spill", new Vector3(0f, 0.012f, -0.4f), new Vector3(w + 0.6f, 0.01f, 1.4f), FlatMat(new Color(c.r, c.g, c.b, 0.22f)));
            spill.transform.SetParent(go.transform, true);

            string txt = op == 'x' ? $"x{value}" : (op == '-' ? $"-{value}" : $"+{value}");
            var label = CreateLabel(go.transform, txt, new Vector3(0f, h * 0.55f, -0.08f), value >= 10 ? 17f : 20f, Color.white, dark);

            var gate = new Gate
            {
                tr = go.transform, halfWidth = halfWidth, op = op, value = value, panel = panel.GetComponent<Renderer>(), label = label,
                baseX = x, color = c
            };
            gates.Add(gate);
            return gate;
        }

        // ═════════════════════════════════════ Boss ══

        /// <summary>The Zombie Queen waits at the end of the road (visible from the start); the fight starts when you reach her.</summary>
        private void AddDesertBoss(float z)
        {
            var go = NewOnTrack("Boss_ZombieQueen", 0f, z);
            var body = Instantiate(bossTemplate, go.transform);
            body.name = "Visual";
            body.transform.localPosition = Vector3.zero;
            body.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            body.SetActive(true);
            ArmyRunFX.AddBlobShadow(go.transform, 3.6f);
            var t = new Target
            {
                kind = Kind.Boss, tr = go.transform, visual = body.transform, halfWidth = 1.7f, depth = 1.1f,
                hp = DESERT_BOSS_HP, maxHp = DESERT_BOSS_HP, baseScale = body.transform.localScale, spawned = true
            };
            targets.Add(t);
            master = new Big
            {
                rig = body.GetComponentInChildren<ArmyRigBase>(),
                t = t, isMaster = true, name = "ZOMBIE QUEEN", walkSpeed = 1.1f, slamInterval = 3.4f, slamTimer = 2.2f,
                slamRadius = 3.2f, slamFrac = 0.28f, stompKills = 4, rends = body.GetComponentsInChildren<Renderer>(true),
                landed = true, engaged = false
            };
            bigs.Add(master);
            AttachBigBar(master, soldierHeight * DESERT_BOSS_HEIGHT_X + 0.9f, 3.4f);
            masterSpawned = true;                 // no sky-drop: she is already on the road
        }

        // ═════════════════════════════════════ Squad models ══

        /// <summary>Squad copies: simplified skinned soldier. Returns null when the soldier assets are missing.</summary>
        private GameObject BuildDesertUnitTemplate()
        {
            if (!DesertLevel || !ArmyRunSoldier.Available) return null;
            float h = soldierHeight / UNIT_SCALE;            // formation scales copies by UNIT_SCALE
            var t = ArmyRunSoldier.BuildTemplate("Soldier_UnitTemplate", h, transform, 48);   // finer grid: closer to your full model (fewer copies on screen pay for it)
            if (t != null) ArmyRunFX.AddBlobShadow(t.transform, 1.0f);
            return t;
        }

        /// <summary>Puts the full-detail soldier on the commander and hides his old model (restored on teardown).</summary>
        private void SwapCommanderVisual(bool on)
        {
            if (!on)
            {
                foreach (var r in hiddenCommanderRenderers) if (r != null) r.forceRenderingOff = false;
                hiddenCommanderRenderers.Clear();
                if (commanderVisual != null) Destroy(commanderVisual);
                commanderVisual = null;
                return;
            }
            if (runner == null || commanderVisual != null || !DesertLevel || !ArmyRunSoldier.Available) return;
            float h = soldierHeight / UNIT_SCALE;
            var tmpl = ArmyRunSoldier.BuildTemplate("Soldier_Commander", h, transform, 0);
            if (tmpl == null) return;
            // forceRenderingOff: the runner toggles 'enabled' on its renderers itself (home screen), this stays independent
            foreach (var r in runner.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r.forceRenderingOff || r.name == "BlobShadow" || r is ParticleSystemRenderer) continue;
                r.forceRenderingOff = true;
                hiddenCommanderRenderers.Add(r);
            }
            tmpl.name = "ArmyRun_CommanderSoldier";
            tmpl.transform.SetParent(runner.transform, false);
            tmpl.transform.localPosition = Vector3.zero;
            tmpl.transform.localRotation = Quaternion.identity;
            float ls = runner.transform.lossyScale.y;
            tmpl.transform.localScale = Vector3.one / Mathf.Max(1e-4f, ls);
            tmpl.SetActive(true);
            tmpl.GetComponent<ArmySoldierRig>()?.Revive(0f);
            commanderVisual = tmpl;
        }

        /// <summary>Victory: the squad and the commander switch to the taunt.</summary>
        private void SquadTaunt()
        {
            foreach (var u in units) if (u.rig != null) u.rig.Taunt();
            if (commanderVisual != null) commanderVisual.GetComponent<ArmySoldierRig>()?.Taunt();
        }
    }
}
