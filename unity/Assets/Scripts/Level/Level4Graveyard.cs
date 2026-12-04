using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using TMPro;
using MobControl.Combat;
using MobControl.Crowd;
using MobControl.UI;

namespace MobControl.Level
{
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  LEVEL 4 — "HAUNTED GRAVEYARD" (content level 5). Replaces the old Factory Conveyor level.
    //
    //  ACT 1  Moonlit cemetery run: math gates, OPEN GRAVES (zombies keep crawling out until you shoot the
    //         tombstone and seal it), GHOST WISPS (weave across the path, drain soldiers on contact),
    //         HOLY LANTERNS (shoot one when the horde is around it: a burst of light wipes them out).
    //  ACT 2  The crypt: hold the line while the dead pour out of a mausoleum; side graves keep opening.
    //  ACT 3  THE GRAVE LORD: bone eruptions down a lane, raises the dead, and twice hides behind a SOUL
    //         SHIELD fed by soul candles — shoot every candle to break it and stun him.
    //
    //  Everything is built from primitives + generated textures (no new art needed). Driven by
    //  ZombieRoadWaveSpawner.Level4GraveyardRoutine. Shared helpers: L5Art.Prim / DuneMesh, L5Fx, L5Drift,
    //  L6Art.ConeAt, L7Hud, L8Rig, Level3Bridge.HurtTeam / SquadOverlap.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class Level4Graveyard
    {
        public static readonly Vector3 CAMERA_OFFSET = new Vector3(0f, 8.8f, -6.7f);
        public static readonly Vector3 CAMERA_ROTATION = new Vector3(35f, 0f, 0f);
        public const float CAMERA_FIT_HALF_WIDTH = 3.65f;
        public const float RUN_LATERAL_SPEED = 1.0f;
        public const float HOLD_LATERAL_SPEED = 0.6f;

        public static bool IsActive { get; private set; }

        private static GameObject s_course;

        // ── helicopter drop intro: the squad is hidden inside the chopper until it jumps out ──
        private static readonly List<Renderer> s_hiddenRends = new List<Renderer>();
        private static readonly List<Behaviour> s_frozen = new List<Behaviour>();
        private static readonly List<KeyValuePair<Transform, Vector3>> s_scales = new List<KeyValuePair<Transform, Vector3>>();
        private static PlayerRunnerController s_shootLock;

        /// <summary>Hide every visible renderer of <paramref name="root"/> (restored by ShowBody / RestoreSquad).</summary>
        public static void HideBody(Transform root)
        {
            if (root == null) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                if (r != null && r.enabled) { r.enabled = false; s_hiddenRends.Add(r); }
        }

        /// <summary>Show what HideBody hid under <paramref name="root"/>.</summary>
        public static void ShowBody(Transform root)
        {
            if (root == null) return;
            for (int i = s_hiddenRends.Count - 1; i >= 0; i--)
            {
                var r = s_hiddenRends[i];
                if (r == null) { s_hiddenRends.RemoveAt(i); continue; }
                if (r.transform == root || r.transform.IsChildOf(root)) { r.enabled = true; s_hiddenRends.RemoveAt(i); }
            }
        }

        /// <summary>Script switched off while its body is flown / jumped by the intro (restored by RestoreSquad).</summary>
        public static void Freeze(Behaviour b, Transform scaleOf = null)
        {
            if (b == null) return;
            if (b.enabled) { b.enabled = false; s_frozen.Add(b); }
            if (scaleOf != null) s_scales.Add(new KeyValuePair<Transform, Vector3>(scaleOf, scaleOf.localScale));
        }

        public static void LockShooting(PlayerRunnerController leader)
        {
            if (leader == null) return;
            leader.ExternalShootingControl = true;
            s_shootLock = leader;
        }

        /// <summary>Everything the intro hid / froze / locked goes back to normal (also on reset / leaving the level,
        /// so the squad can never stay invisible).</summary>
        public static void RestoreSquad()
        {
            foreach (var r in s_hiddenRends) if (r != null) r.enabled = true;
            s_hiddenRends.Clear();
            foreach (var kv in s_scales) if (kv.Key != null) kv.Key.localScale = kv.Value;
            s_scales.Clear();
            foreach (var b in s_frozen) if (b != null) b.enabled = true;
            s_frozen.Clear();
            if (s_shootLock != null) { s_shootLock.ExternalShootingControl = false; s_shootLock = null; }
        }

        public static void SetActive(bool on)
        {
            IsActive = on;
            if (on) L4Night.Ensure();
            else
            {
                ResetRun();
                L4Night.Kill();
            }
        }

        public static void ResetRun()
        {
            RestoreSquad();
            L4Ghoul.ClearAll();
            L4Castle.ClearAll();
            L4Grave.ClearRegistry();
            L4Wisp.ClearAll();
            L4Lantern.ClearRegistry();
            L4BoneSpikes.ClearAll();
            L4RaiseCircle.ClearAll();
            L4SoulCandle.ClearAll();
            L4GraveLord.ClearAll();
            if (s_course != null) { Object.Destroy(s_course); s_course = null; }
            if (IsActive) L4Night.Ensure();
        }

        public static void RegisterCourse(GameObject course)
        {
            if (s_course != null && s_course != course) Object.Destroy(s_course);
            s_course = course;
        }

        /// <summary>Bullet routing for every Level 4 target (called from Level2Arena.TryBulletHit).</summary>
        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            if (!IsActive) return false;
            return L4Ghoul.TryBulletHit(p, step, damage) || L4Castle.TryBulletHit(p, step, damage) ||
                   L4SoulCandle.TryBulletHit(p, step, damage) || L4Wisp.TryBulletHit(p, step, damage) ||
                   L4Lantern.TryBulletHit(p, step, damage) || L4Grave.TryBulletHit(p, step, damage) ||
                   L4GraveLord.TryBulletHit(p, step, damage);
        }

        /// <summary>Drum blasts (Level2Arena.Explode) also hurt the Grave Lord and seal graves.</summary>
        public static void BlastNear(Vector3 at, float radius)
        {
            if (!IsActive) return;
            L4Grave.SealNear(at, radius, false);
            L4Wisp.KillNear(at, radius);
            L4GraveLord.BlastNear(at, radius);
        }

        /// <summary>
        /// A holy lantern bursts: every zombie and wisp in the light dies, open graves nearby are sealed and the
        /// Grave Lord is scorched. Never hurts the squad. Returns how many zombies it took.
        /// </summary>
        public static int HolyBurst(Vector3 at, float radius)
        {
            var c = HordeCrowd.Instance;
            int killed = c != null ? c.KillInRadius(at, radius) : 0;
            for (int i = MobUnit.Active.Count - 1; i >= 0; i--)
            {
                if (i >= MobUnit.Active.Count) continue;
                var mu = MobUnit.Active[i];
                if (mu == null || mu.IsDead || mu.Team != MobTeam.Enemy) continue;
                Vector3 d = mu.transform.position - at; d.y = 0f;
                if (d.magnitude > radius) continue;
                mu.TakeDamage(mu.MaxHealth);
                killed++;
            }
            killed += L4Wisp.KillNear(at, radius);
            L4Grave.SealNear(at, radius, true);
            L4GraveLord.HolyNear(at, radius);
            L4HolyFlash.Spawn(at, radius);
            Shake(0.3f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(at);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayGunUpgrade();
            Pop(killed >= 6 ? "HOLY LIGHT! x" + killed : "HOLY LIGHT!");
            return killed;
        }

        public static void Shake(float k) => Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(k);
        public static void Pop(string text) => ZombieRunnerUIManager.Instance?.ShowMultiplierPop(text);

        // ───────────────────────── road + roadside ─────────────────────────

        public static Material FloorMaterial => L4Art.Road;

        private static int s_segCounter;

        /// <summary>Both sides of one 30 m road segment: grassy banks, iron fence, tombstones, dead trees,
        /// candles and far-off mausoleums.</summary>
        public static void BuildSegmentSides(Transform root, float segLen)
        {
            if (root == null) return;
            int seg = s_segCounter++;
            for (int s = -1; s <= 1; s += 2)
            {
                var bank = new GameObject(s < 0 ? "L4_BankL" : "L4_BankR");
                bank.transform.SetParent(root, false);
                bank.AddComponent<MeshFilter>().sharedMesh = L5Art.DuneMesh(s, segLen);   // same heightfield, dead-grass skin
                var mr = bank.AddComponent<MeshRenderer>();
                mr.sharedMaterial = L4Art.Grass;
                mr.shadowCastingMode = ShadowCastingMode.Off;

                int k = seg * 2 + (s > 0 ? 1 : 0);
                L4Art.Fence(root, s * (L5Art.ROAD_EDGE + 0.25f), segLen);

                // two short rows of tombstones on the slope
                for (int i = 0; i < 5; i++)
                {
                    float z = segLen * (0.08f + 0.19f * i) + ((k + i) % 3) * 0.6f;
                    float d = 1.3f + ((k * 7 + i * 3) % 4) * 0.95f;
                    float y = L5Art.DuneHeight(d, z, segLen, s) - 0.05f;
                    L4Art.Tombstone(root, new Vector3(s * (L5Art.ROAD_EDGE + d), y, z), 0.85f + 0.15f * ((k + i) % 3), (k * 37 + i * 61) % 30 - 15f, (k + i) % 4);
                }
                // a crooked dead tree
                {
                    float z = segLen * (0.3f + 0.35f * (k % 2));
                    float d = 4.8f + (k % 3) * 1.4f;
                    float y = L5Art.DuneHeight(d, z, segLen, s) - 0.1f;
                    L4Art.DeadTree(root, new Vector3(s * (L5Art.ROAD_EDGE + d), y, z), 3.2f + 0.5f * (k % 3), k * 53f);
                }
                // candles by a grave now and then
                if ((k % 3) == 1)
                {
                    float z = segLen * 0.55f;
                    float y = L5Art.DuneHeight(1.0f, z, segLen, s);
                    L4Art.Candles(root, new Vector3(s * (L5Art.ROAD_EDGE + 1.0f), y, z), k);
                }
                // far-off mausoleum silhouettes
                if (((seg + (s > 0 ? 1 : 0)) % 2) == 0)
                    L4Art.Mausoleum(root, new Vector3(s * (17f + (k % 3) * 3f), L5Art.DuneHeight(14f, segLen * 0.5f, segLen, s) - 0.4f, segLen * 0.5f), 1.3f, s * -12f, false);
            }
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  ART: materials, generated textures, primitive props
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class L4Art
    {
        public static readonly Color GhostGreen = new Color(0.45f, 1f, 0.62f, 0.9f);
        public static readonly Color SoulPuff = new Color(0.55f, 1f, 0.75f, 0.55f);
        public static readonly Color DirtPuff = new Color(0.32f, 0.26f, 0.22f, 0.8f);
        public static readonly Color HolyGold = new Color(1f, 0.88f, 0.5f, 0.85f);
        public static readonly Color BoneChip = new Color(0.92f, 0.88f, 0.76f, 1f);

        private static Material s_road, s_grass, s_stone, s_stoneDark, s_moss, s_bone, s_wood, s_iron, s_dirt, s_hole,
                                s_ghost, s_ghostSoft, s_flame, s_wax, s_warn, s_holy, s_holySoft, s_gold, s_glass, s_rune;
        private static Texture2D s_grassTex, s_stoneTex;

        public static Material Grass => s_grass != null ? s_grass : (s_grass = Tiled(Level2Arena.Lit("M_L4_Grass", new Color(0.62f, 0.7f, 0.6f), 0.05f), GrassTex, 3f));
        public static Material Stone => s_stone != null ? s_stone : (s_stone = Tiled(Level2Arena.Lit("M_L4_Stone", new Color(0.78f, 0.8f, 0.84f), 0.12f), StoneTex, 1f));
        public static Material StoneDark => s_stoneDark != null ? s_stoneDark : (s_stoneDark = Tiled(Level2Arena.Lit("M_L4_StoneDark", new Color(0.46f, 0.47f, 0.54f), 0.1f), StoneTex, 1f));
        public static Material Moss => s_moss != null ? s_moss : (s_moss = Level2Arena.Lit("M_L4_Moss", new Color(0.26f, 0.42f, 0.24f), 0.05f));
        public static Material Bone => s_bone != null ? s_bone : (s_bone = Level2Arena.Lit("M_L4_Bone", new Color(0.93f, 0.89f, 0.78f), 0.25f));
        public static Material Wood => s_wood != null ? s_wood : (s_wood = Level2Arena.Lit("M_L4_Wood", new Color(0.24f, 0.19f, 0.17f), 0.06f));
        public static Material Iron => s_iron != null ? s_iron : (s_iron = Level2Arena.Lit("M_L4_Iron", new Color(0.12f, 0.12f, 0.15f), 0.45f, 0.6f));
        public static Material Dirt => s_dirt != null ? s_dirt : (s_dirt = Level2Arena.Lit("M_L4_Dirt", new Color(0.34f, 0.27f, 0.22f), 0.04f));
        public static Material Hole => s_hole != null ? s_hole : (s_hole = Level2Arena.Unlit("M_L4_Hole", new Color(0.04f, 0.05f, 0.05f, 1f)));
        public static Material Ghost => s_ghost != null ? s_ghost : (s_ghost = Level2Arena.Unlit("M_L4_Ghost", new Color(0.55f, 1f, 0.7f, 1f)));
        public static Material GhostSoft => s_ghostSoft != null ? s_ghostSoft : (s_ghostSoft = Level2Arena.Unlit("M_L4_GhostSoft", new Color(0.45f, 1f, 0.65f, 0.55f), true));
        public static Material Flame => s_flame != null ? s_flame : (s_flame = Level2Arena.Unlit("M_L4_Flame", new Color(1f, 0.78f, 0.35f, 1f)));
        public static Material Wax => s_wax != null ? s_wax : (s_wax = Level2Arena.Lit("M_L4_Wax", new Color(0.95f, 0.92f, 0.82f), 0.2f));
        public static Material Warn => s_warn != null ? s_warn : (s_warn = Level2Arena.Unlit("M_L4_Warn", new Color(1f, 0.14f, 0.1f, 0.4f)));
        public static Material Holy => s_holy != null ? s_holy : (s_holy = Level2Arena.Unlit("M_L4_Holy", new Color(1f, 0.92f, 0.6f, 1f)));
        public static Material HolySoft => s_holySoft != null ? s_holySoft : (s_holySoft = Level2Arena.Unlit("M_L4_HolySoft", new Color(1f, 0.88f, 0.5f, 0.6f), true));
        public static Material Gold => s_gold != null ? s_gold : (s_gold = Level2Arena.Lit("M_L4_Gold", new Color(0.86f, 0.66f, 0.26f), 0.6f, 0.7f));
        public static Material Glass => s_glass != null ? s_glass : (s_glass = Level2Arena.Unlit("M_L4_Glass", new Color(1f, 0.86f, 0.45f, 0.85f)));
        public static Material Rune => s_rune != null ? s_rune : (s_rune = Level2Arena.Unlit("M_L4_Rune", new Color(0.4f, 1f, 0.55f, 0.75f), true));

        /// <summary>Old cemetery path: worn flagstones with dark joints, moss and dirt in the cracks.</summary>
        public static Material Road
        {
            get
            {
                if (s_road != null) return s_road;
                const int S = 256, CELL = 32;
                var tex = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "T_L4_Road", wrapMode = TextureWrapMode.Repeat };
                var px = new Color32[S * S];
                Color slabA = new Color(0.42f, 0.43f, 0.47f), slabB = new Color(0.55f, 0.55f, 0.58f);
                Color joint = new Color(0.16f, 0.15f, 0.15f), moss = new Color(0.25f, 0.36f, 0.22f), dirt = new Color(0.3f, 0.25f, 0.21f);
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        // running-bond slabs: every other row shifted by half a slab
                        int row = y / CELL;
                        int sx = x + ((row & 1) == 1 ? CELL / 2 : 0);
                        int col = (sx / CELL) % (S / CELL);
                        int lx = sx % CELL, ly = y % CELL;
                        float edge = Mathf.Min(Mathf.Min(lx, CELL - 1 - lx), Mathf.Min(ly, CELL - 1 - ly)) / (float)CELL;
                        float u = x / (float)S, v = y / (float)S;
                        float n = Fbm(u, v, 41);
                        Color c = Color.Lerp(slabA, slabB, Hash(col, row, 43) / 999f * 0.7f + n * 0.3f);
                        if (edge < 0.06f) c = Color.Lerp(joint, moss, Fbm(u, v, 44));
                        else if (edge < 0.12f) c *= 0.85f;
                        float m = Fbm(u, v, 45);
                        if (m > 0.62f) c = Color.Lerp(c, moss, (m - 0.62f) * 2.2f);
                        float d = Fbm(u, v, 46);
                        if (d > 0.66f) c = Color.Lerp(c, dirt, (d - 0.66f) * 2.5f);
                        int h = Hash(x, y, 47);
                        if (h < 14) c *= 0.8f;
                        c.a = 1f;
                        px[y * S + x] = c;
                    }
                tex.SetPixels32(px);
                tex.Apply(true, true);
                s_road = Level2Arena.Lit("M_L4_Road", new Color(0.82f, 0.84f, 0.92f), 0.18f);
                s_road.mainTexture = tex;
                return s_road;
            }
        }

        private static Texture2D GrassTex
        {
            get
            {
                if (s_grassTex != null) return s_grassTex;
                const int S = 128;
                s_grassTex = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "T_L4_Grass", wrapMode = TextureWrapMode.Repeat };
                var px = new Color32[S * S];
                Color a = new Color(0.17f, 0.24f, 0.2f), b = new Color(0.3f, 0.36f, 0.26f), dry = new Color(0.4f, 0.37f, 0.28f);
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float n = Fbm(x / (float)S, y / (float)S, 31);
                        Color c = Color.Lerp(a, b, Mathf.Clamp01(n * 1.5f - 0.2f));
                        if (Fbm(x / (float)S, y / (float)S, 33) > 0.64f) c = Color.Lerp(c, dry, 0.5f);
                        int h = Hash(x, y, 32);
                        if (h > 960) c *= 1.25f;
                        else if (h < 40) c *= 0.75f;
                        c.a = 1f;
                        px[y * S + x] = c;
                    }
                s_grassTex.SetPixels32(px);
                s_grassTex.Apply(true, true);
                return s_grassTex;
            }
        }

        private static Texture2D StoneTex
        {
            get
            {
                if (s_stoneTex != null) return s_stoneTex;
                const int S = 64;
                s_stoneTex = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "T_L4_Stone", wrapMode = TextureWrapMode.Repeat };
                var px = new Color32[S * S];
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float n = Fbm(x / (float)S, y / (float)S, 21);
                        float k = 0.78f + n * 0.3f;
                        if (Hash(x, y, 22) < 30) k *= 0.8f;
                        if (Fbm(x / (float)S, y / (float)S, 23) > 0.68f) { px[y * S + x] = new Color(0.55f * k, 0.72f * k, 0.5f * k, 1f); continue; }
                        px[y * S + x] = new Color(k, k, k, 1f);
                    }
                s_stoneTex.SetPixels32(px);
                s_stoneTex.Apply(true, true);
                return s_stoneTex;
            }
        }

        private static Material Tiled(Material m, Texture2D t, float tiling)
        {
            m.mainTexture = t;
            m.mainTextureScale = new Vector2(tiling, tiling);
            return m;
        }

        private static int Hash(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 982451653;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0x7fffffff) % 1000;
            }
        }

        private static float PNoise(float u, float v, int cells, int seed)
        {
            float x = u * cells, y = v * cells;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int ax = ((x0 % cells) + cells) % cells, ay = ((y0 % cells) + cells) % cells, bx = (ax + 1) % cells, by = (ay + 1) % cells;
            float a = Hash(ax, ay, seed), b = Hash(bx, ay, seed), c = Hash(ax, by, seed), d = Hash(bx, by, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy) / 999f;
        }

        private static float Fbm(float u, float v, int seed)
            => PNoise(u, v, 4, seed) * 0.5f + PNoise(u, v, 8, seed + 1) * 0.3f + PNoise(u, v, 16, seed + 2) * 0.2f;

        private static GameObject P(PrimitiveType t, Transform parent, string name, Vector3 pos, Vector3 scale, Material m, Quaternion? rot = null)
        {
            var go = L5Art.Prim(t, parent, name, pos, scale, m, rot);
            L5Art.NoShadow(go);
            return go;
        }

        // ── props ──

        /// <summary>Tombstone. Variant 0 = rounded slab, 1 = cross, 2 = obelisk, 3 = broken leaning slab.</summary>
        public static Transform Tombstone(Transform parent, Vector3 pos, float size, float yaw, int variant)
        {
            var root = new GameObject("L4_Tomb").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            root.localScale = Vector3.one * size;
            switch (variant)
            {
                case 1:
                    P(PrimitiveType.Cube, root, "Post", new Vector3(0f, 0.55f, 0f), new Vector3(0.18f, 1.1f, 0.16f), Stone);
                    P(PrimitiveType.Cube, root, "Arm", new Vector3(0f, 0.78f, 0f), new Vector3(0.62f, 0.16f, 0.15f), Stone);
                    P(PrimitiveType.Cube, root, "Base", new Vector3(0f, 0.06f, 0f), new Vector3(0.45f, 0.14f, 0.35f), StoneDark);
                    break;
                case 2:
                    P(PrimitiveType.Cube, root, "Base", new Vector3(0f, 0.12f, 0f), new Vector3(0.5f, 0.24f, 0.5f), StoneDark);
                    P(PrimitiveType.Cube, root, "Shaft", new Vector3(0f, 0.75f, 0f), new Vector3(0.28f, 1.1f, 0.28f), Stone);
                    L6Art.ConeAt(root, new Vector3(0f, 1.3f, 0f), 0.36f, 0.32f, Stone);
                    break;
                case 3:
                    P(PrimitiveType.Cube, root, "Slab", new Vector3(0.05f, 0.32f, 0f), new Vector3(0.58f, 0.66f, 0.13f), StoneDark, Quaternion.Euler(-14f, 0f, 11f));
                    P(PrimitiveType.Cube, root, "Chunk", new Vector3(-0.32f, 0.06f, 0.18f), new Vector3(0.2f, 0.12f, 0.16f), StoneDark, Quaternion.Euler(0f, 30f, 8f));
                    P(PrimitiveType.Sphere, root, "Moss", new Vector3(0.1f, 0.03f, -0.05f), new Vector3(0.7f, 0.08f, 0.4f), Moss);
                    break;
                default:
                    P(PrimitiveType.Cube, root, "Slab", new Vector3(0f, 0.36f, 0f), new Vector3(0.6f, 0.72f, 0.14f), Stone);
                    P(PrimitiveType.Cylinder, root, "Top", new Vector3(0f, 0.72f, 0f), new Vector3(0.6f, 0.07f, 0.6f), Stone, Quaternion.Euler(90f, 0f, 0f));
                    P(PrimitiveType.Cube, root, "Plaque", new Vector3(0f, 0.42f, -0.075f), new Vector3(0.36f, 0.2f, 0.01f), StoneDark);
                    break;
            }
            return root;
        }

        public static void DeadTree(Transform parent, Vector3 pos, float height, float yaw)
        {
            var root = new GameObject("L4_DeadTree").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            float r = height * 0.06f;
            P(PrimitiveType.Cylinder, root, "Trunk", new Vector3(0f, height * 0.3f, 0f), new Vector3(r * 2f, height * 0.3f, r * 2f), Wood, Quaternion.Euler(0f, 0f, 6f));
            P(PrimitiveType.Cylinder, root, "Upper", new Vector3(-height * 0.05f, height * 0.72f, 0f), new Vector3(r * 1.4f, height * 0.16f, r * 1.4f), Wood, Quaternion.Euler(0f, 0f, 18f));
            P(PrimitiveType.Cylinder, root, "BranchA", new Vector3(height * 0.14f, height * 0.6f, 0f), new Vector3(r, height * 0.17f, r), Wood, Quaternion.Euler(0f, 0f, -52f));
            P(PrimitiveType.Cylinder, root, "BranchB", new Vector3(-height * 0.16f, height * 0.5f, height * 0.04f), new Vector3(r, height * 0.15f, r), Wood, Quaternion.Euler(12f, 0f, 58f));
            P(PrimitiveType.Cylinder, root, "BranchC", new Vector3(height * 0.05f, height * 0.82f, -height * 0.06f), new Vector3(r * 0.7f, height * 0.12f, r * 0.7f), Wood, Quaternion.Euler(-35f, 0f, -24f));
            P(PrimitiveType.Sphere, root, "Roots", new Vector3(0f, 0.02f, 0f), new Vector3(r * 6f, r * 1.5f, r * 6f), Wood);
        }

        /// <summary>Wrought-iron fence along one road edge: posts with spear tips and two rails.</summary>
        public static void Fence(Transform parent, float x, float segLen)
        {
            var root = new GameObject("L4_Fence").transform;
            root.SetParent(parent, false);
            root.localPosition = new Vector3(x, 0f, 0f);
            const float GAP = 3f;
            for (float z = GAP * 0.5f; z < segLen; z += GAP)
            {
                P(PrimitiveType.Cube, root, "Post", new Vector3(0f, 0.55f, z), new Vector3(0.07f, 1.1f, 0.07f), Iron);
                L6Art.ConeAt(root, new Vector3(0f, 1.1f, z), 0.13f, 0.2f, Iron);
            }
            P(PrimitiveType.Cube, root, "RailLo", new Vector3(0f, 0.3f, segLen * 0.5f), new Vector3(0.05f, 0.05f, segLen), Iron);
            P(PrimitiveType.Cube, root, "RailHi", new Vector3(0f, 0.92f, segLen * 0.5f), new Vector3(0.05f, 0.05f, segLen), Iron);
        }

        public static void Candles(Transform parent, Vector3 pos, int seed)
        {
            var root = new GameObject("L4_Candles").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            for (int i = 0; i < 3; i++)
            {
                float a = seed * 1.7f + i * 2.1f;
                float h = 0.18f + 0.08f * ((seed + i) % 3);
                Vector3 p = new Vector3(Mathf.Cos(a) * 0.22f, 0f, Mathf.Sin(a) * 0.22f);
                P(PrimitiveType.Cylinder, root, "Wax", p + new Vector3(0f, h * 0.5f, 0f), new Vector3(0.07f, h * 0.5f, 0.07f), Wax);
                P(PrimitiveType.Sphere, root, "Flame", p + new Vector3(0f, h + 0.05f, 0f), new Vector3(0.06f, 0.1f, 0.06f), Flame);
            }
        }

        /// <summary>Stone mausoleum: steps, walls, columns, pediment and a door (glowing when <paramref name="open"/>).</summary>
        public static Transform Mausoleum(Transform parent, Vector3 pos, float scale, float yaw, bool open)
        {
            var root = new GameObject("L4_Mausoleum").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            root.localScale = Vector3.one * scale;
            P(PrimitiveType.Cube, root, "Steps", new Vector3(0f, 0.15f, -0.2f), new Vector3(4.6f, 0.3f, 4.4f), StoneDark);
            P(PrimitiveType.Cube, root, "Body", new Vector3(0f, 1.75f, 0.4f), new Vector3(3.6f, 2.9f, 3f), Stone);
            for (int i = -1; i <= 1; i += 2)
            {
                P(PrimitiveType.Cylinder, root, "Column", new Vector3(i * 1.55f, 1.6f, -1.35f), new Vector3(0.36f, 1.3f, 0.36f), Stone);
                P(PrimitiveType.Cube, root, "Cap", new Vector3(i * 1.55f, 2.95f, -1.35f), new Vector3(0.52f, 0.14f, 0.52f), StoneDark);
            }
            P(PrimitiveType.Cube, root, "Lintel", new Vector3(0f, 3.15f, -0.5f), new Vector3(4f, 0.3f, 2.2f), StoneDark);
            P(PrimitiveType.Cube, root, "RoofL", new Vector3(-1.05f, 3.65f, 0.1f), new Vector3(2.4f, 0.22f, 3.6f), StoneDark, Quaternion.Euler(0f, 0f, 24f));
            P(PrimitiveType.Cube, root, "RoofR", new Vector3(1.05f, 3.65f, 0.1f), new Vector3(2.4f, 0.22f, 3.6f), StoneDark, Quaternion.Euler(0f, 0f, -24f));
            P(PrimitiveType.Cube, root, "Cross", new Vector3(0f, 4.55f, -1.2f), new Vector3(0.12f, 0.7f, 0.12f), Stone);
            P(PrimitiveType.Cube, root, "CrossArm", new Vector3(0f, 4.65f, -1.2f), new Vector3(0.45f, 0.12f, 0.12f), Stone);
            P(PrimitiveType.Cube, root, "Door", new Vector3(0f, 1.2f, -1.12f), new Vector3(1.4f, 2.1f, 0.06f), open ? Ghost : Iron);
            if (open)
            {
                P(PrimitiveType.Quad, root, "DoorGlow", new Vector3(0f, 1.3f, -1.4f), new Vector3(3.2f, 3.4f, 1f), GhostSoft);
            }
            return root;
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  NIGHT — moon, low mist and fireflies on the camera, and far-off lightning that lights the graves
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L4Night : MonoBehaviour
    {
        private static L4Night s_inst;
        private Camera boundCam;
        private Transform rig;
        private ParticleSystem mist, flies;
        private Material mistMat, flyMat, moonMat, haloMat;
        private float boltT = 6f, flashT, baseAmbient = -1f, lastSet = -1f;
        private bool clearing;

        public static void Ensure()
        {
            if (s_inst == null) s_inst = new GameObject("L4_Night").AddComponent<L4Night>();
        }

        public static void Kill()
        {
            if (s_inst != null) Destroy(s_inst.gameObject);
            s_inst = null;
        }

        /// <summary>The Grave Lord is gone: the mist thins and the lightning stops.</summary>
        public static void Clearing()
        {
            if (s_inst == null) return;
            s_inst.clearing = true;
            if (s_inst.mist != null) { var em = s_inst.mist.emission; em.rateOverTime = 2f; }
        }

        /// <summary>User: no lightning / flashing light in this level — kept off everywhere (Flash() does nothing).</summary>
        public static bool LightningOn = false;
        /// <summary>Glowing fireflies over the graves — off (user).</summary>
        public static bool Fireflies = false;

        /// <summary>A lightning flash right now (boss moments). Off while LightningOn is false.</summary>
        public static void Flash()
        {
            if (s_inst != null && LightningOn) s_inst.flashT = 0.22f;
        }

        private void OnDestroy()
        {
            if (rig != null) Destroy(rig.gameObject);
            if (mistMat != null) Destroy(mistMat);
            if (flyMat != null) Destroy(flyMat);
            if (moonMat != null) Destroy(moonMat);
            if (haloMat != null) Destroy(haloMat);
            // only undo our own flash: another level may already have set its own light this frame
            if (baseAmbient > 0f && lastSet > 0f && Mathf.Approximately(RenderSettings.ambientIntensity, lastSet))
                RenderSettings.ambientIntensity = baseAmbient;
            if (s_inst == this) s_inst = null;
        }

        private void Update()
        {
            var cam = Camera.main;
            if (cam != null && cam != boundCam) Bind(cam);
            if (baseAmbient < 0f) baseAmbient = RenderSettings.ambientIntensity;

            float dt = Time.deltaTime;
            if (!clearing && LightningOn && Level2Arena.Running)
            {
                boltT -= dt;
                if (boltT <= 0f)
                {
                    boltT = Random.Range(9f, 15f);
                    flashT = 0.22f;
                }
            }
            if (flashT > 0f)
            {
                flashT -= dt;
                // a double flicker
                float k = flashT > 0.12f ? 1f : (flashT > 0.07f ? 0.2f : 0.8f);
                lastSet = flashT <= 0f ? -1f : baseAmbient * (1f + 0.9f * k);
                RenderSettings.ambientIntensity = flashT <= 0f ? baseAmbient : lastSet;
            }
        }

        private void Bind(Camera cam)
        {
            boundCam = cam;
            if (rig != null) Destroy(rig.gameObject);
            rig = new GameObject("L4_NightRig").transform;
            rig.SetParent(cam.transform, false);

            // moon + soft halo, far up and to the left (inside the far clip plane)
            if (moonMat == null) moonMat = new Material(Shader.Find("Sprites/Default")) { name = "M_L4_Moon", color = new Color(0.94f, 0.96f, 1f, 1f), mainTexture = Level2Arena.SoftDot };
            if (haloMat == null) haloMat = new Material(Shader.Find("Sprites/Default")) { name = "M_L4_MoonHalo", color = new Color(0.6f, 0.75f, 1f, 0.35f), mainTexture = Level2Arena.SoftDot };
            var halo = L5Art.Prim(PrimitiveType.Quad, rig, "MoonHalo", new Vector3(-26f, 30f, 95f), Vector3.one * 34f, haloMat);
            L5Art.NoShadow(halo);
            var moon = L5Art.Prim(PrimitiveType.Quad, rig, "Moon", new Vector3(-26f, 30f, 94.5f), Vector3.one * 11f, moonMat);
            L5Art.NoShadow(moon);

            // low mist drifting over the path
            var mg = new GameObject("L4_Mist");
            mg.transform.SetParent(rig, false);
            mg.transform.localPosition = new Vector3(0f, 2.8f, 18.4f);   // ≈ ground level, 0–20 m ahead of the squad
            mg.transform.localRotation = Quaternion.Euler(-35f, 0f, 0f);   // level with the ground under the tilted camera
            mist = mg.AddComponent<ParticleSystem>();
            mist.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = mist.main;
            main.loop = true;
            main.maxParticles = 60;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 8f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(3.5f, 6.5f);
            main.startColor = new Color(0.62f, 0.68f, 0.86f, 0.13f);
            main.prewarm = true;
            var shape = mist.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(18f, 0.6f, 22f);
            var vel = mist.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.x = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
            vel.y = new ParticleSystem.MinMaxCurve(0f, 0.05f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.4f, -0.1f);
            var col = mist.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var em = mist.emission; em.rateOverTime = clearing ? 2f : 9f;
            var r = mg.GetComponent<ParticleSystemRenderer>();
            if (mistMat == null) mistMat = new Material(Shader.Find("Sprites/Default")) { name = "M_L4_Mist", mainTexture = Level2Arena.SoftDot };
            r.sharedMaterial = mistMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            mist.Play();

            // fireflies / grave lights: OFF (user: no lights in this level)
            if (!Fireflies) return;
            var fg = new GameObject("L4_Fireflies");
            fg.transform.SetParent(rig, false);
            fg.transform.localPosition = new Vector3(0f, 3f, 17f);
            fg.transform.localRotation = Quaternion.Euler(-35f, 0f, 0f);
            flies = fg.AddComponent<ParticleSystem>();
            flies.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var fm = flies.main;
            fm.loop = true;
            fm.maxParticles = 40;
            fm.simulationSpace = ParticleSystemSimulationSpace.Local;
            fm.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4f);
            fm.startSpeed = 0f;
            fm.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.12f);
            fm.startColor = new Color(0.6f, 1f, 0.55f, 0.9f);
            fm.prewarm = true;
            var fs = flies.shape;
            fs.shapeType = ParticleSystemShapeType.Box;
            fs.scale = new Vector3(16f, 3f, 18f);
            var fn = flies.noise;
            fn.enabled = true;
            fn.strength = 0.6f;
            fn.frequency = 0.5f;
            var fem = flies.emission; fem.rateOverTime = 9f;
            var fr = fg.GetComponent<ParticleSystemRenderer>();
            if (flyMat == null) flyMat = new Material(Shader.Find("Sprites/Default")) { name = "M_L4_Firefly", mainTexture = Level2Arena.SoftDot };
            fr.sharedMaterial = flyMat;
            fr.shadowCastingMode = ShadowCastingMode.Off;
            fr.receiveShadows = false;
            flies.Play();
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  COURSE — everything of the run rides on it and scrolls with the road
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L4Course : MonoBehaviour
    {
        public static L4Course Build(float worldStartZ)
        {
            var go = new GameObject("L4_Course");
            go.transform.position = new Vector3(0f, 0f, worldStartZ);
            Level4Graveyard.RegisterCourse(go);
            return go.AddComponent<L4Course>();
        }

        private void Update()
        {
            if (!Level2Arena.Running) return;
            float v = Level2Arena.RoadSpeed;
            if (v > 0f) transform.position += Vector3.back * (v * Time.deltaTime);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  OPEN GRAVE — zombies claw their way out of it, one after another, while it is near the squad.
    //  Shoot the tombstone down (HP number) and the grave is sealed: "+N" souls set free join the squad.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L4Grave : MonoBehaviour
    {
        private static readonly List<L4Grave> s_all = new List<L4Grave>();
        public static void ClearRegistry() => s_all.Clear();

        private const float WAKE_DIST = 24f;
        private int hp, maxHp, reward, zombieHp, shownHp = -1;
        private float period, timer = 0.6f, walk, flash, t;
        private bool done;
        private Transform stone, glow;
        private TextMeshPro hpText;

        public static L4Grave Spawn(Transform parent, Vector3 localPos, int hp, int reward, int zombieHp, float period, float zombieWalk)
        {
            var go = new GameObject("L4_Grave");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var g = go.AddComponent<L4Grave>();
            g.hp = g.maxHp = Mathf.Max(3, hp);
            g.reward = Mathf.Max(0, reward);
            g.zombieHp = Mathf.Max(1, zombieHp);
            g.period = Mathf.Max(0.35f, period);
            g.walk = zombieWalk;

            // dirt mound with the dark pit, the tombstone at its head (the far end)
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Sphere, go.transform, "Mound", new Vector3(0f, -0.05f, 0f), new Vector3(1.5f, 0.3f, 2.3f), L4Art.Dirt));
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Quad, go.transform, "Pit", new Vector3(0f, 0.11f, -0.1f), new Vector3(0.85f, 1.5f, 1f), L4Art.Hole, Quaternion.Euler(90f, 0f, 0f)));
            var gl = L5Art.Prim(PrimitiveType.Quad, go.transform, "PitGlow", new Vector3(0f, 0.13f, -0.1f), new Vector3(1.3f, 2f, 1f), L4Art.GhostSoft, Quaternion.Euler(90f, 0f, 0f));
            L5Art.NoShadow(gl);
            g.glow = gl.transform;
            for (int i = 0; i < 3; i++)
                L5Art.NoShadow(L5Art.Prim(PrimitiveType.Sphere, go.transform, "Clod", new Vector3(-0.6f + i * 0.6f, 0.12f, -1.05f + (i % 2) * 0.15f), new Vector3(0.35f, 0.18f, 0.3f), L4Art.Dirt));
            g.stone = L4Art.Tombstone(go.transform, new Vector3(0f, 0f, 1.05f), 1.35f, 0f, 0);
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cube, g.stone, "Skull", new Vector3(0f, 0.56f, -0.08f), new Vector3(0.16f, 0.16f, 0.02f), L4Art.Bone));

            g.hpText = Level2Arena.Label(go.transform, new Vector3(0f, 2.05f, 1.05f), new Vector2(1.2f, 0.45f), "", Color.white, new Color32(20, 70, 30, 255));
            g.hpText.gameObject.AddComponent<L3FaceCamera>();
            if (g.reward > 0)
            {
                var lbl = Level2Arena.Label(go.transform, new Vector3(0f, 2.5f, 1.05f), new Vector2(1.6f, 0.55f), "SEAL +" + g.reward, new Color(0.55f, 1f, 0.6f), new Color32(0, 50, 20, 255));
                lbl.gameObject.AddComponent<L3FaceCamera>();
            }
            s_all.Add(g);
            return g;
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var g = s_all[i];
                if (g == null || g.done) continue;
                Vector3 c = g.stone.position;
                if (Mathf.Abs(c.x - p.x) > 0.6f) continue;
                if (c.z + 0.3f < p.z || c.z - 0.35f > p.z + step) continue;
                if (c.z - Level2Arena.LeaderZ > 28f) continue;
                BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.3f, 1.2f), c.z - 0.3f));
                g.hp -= Mathf.Max(1, damage);
                g.flash = 1f;
                if (g.hp <= 0) g.Seal(true);
                return true;
            }
            return false;
        }

        /// <summary>Blasts and holy light seal graves in reach (holy light also frees their souls).</summary>
        public static void SealNear(Vector3 at, float r, bool reward)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var g = s_all[i];
                if (g == null || g.done) continue;
                Vector3 d = g.transform.position - at; d.y = 0f;
                if (d.magnitude <= r + 0.8f) g.Seal(reward);
            }
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Seal(bool giveReward)
        {
            done = true;
            Vector3 c = stone.position + Vector3.up * 0.6f;
            for (int i = 0; i < 7; i++) L2Debris.Spawn(c, new Color(0.62f, 0.63f, 0.68f), 0.22f, 5.5f);
            L5Fx.Puff(c, 10, 0.6f, 1.2f, L4Art.DirtPuff, 0.9f);
            L5Fx.Puff(transform.position + Vector3.up * 0.4f, 12, 0.5f, 2.6f, L4Art.SoulPuff, 0.8f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayGatePass();
            if (giveReward && reward > 0 && PowerStripManager.Instance != null)
            {
                PowerStripManager.Instance.AddReserve(reward);
                Level4Graveyard.Pop("GRAVE SEALED!\n<size=55%>+" + reward + " SOULS FREED</size>");
            }
            else Level4Graveyard.Pop("GRAVE SEALED!");
            Destroy(stone.gameObject);
            if (glow != null) Destroy(glow.gameObject);
            foreach (var lbl in GetComponentsInChildren<TextMeshPro>(true)) Destroy(lbl.gameObject);
            hpText = null;
            // the empty, sealed mound stays behind on the path
        }

        private void Update()
        {
            float lz = Level2Arena.LeaderZ;
            if (transform.position.z < lz - 4f) { Destroy(gameObject); return; }
            if (done || !Level2Arena.Running) return;
            float dt = Time.deltaTime;
            t += dt;
            if (hp != shownHp && hpText != null) { shownHp = hp; hpText.text = hp.ToString(); }
            if (glow != null)
            {
                float k = 1f + 0.12f * Mathf.Sin(t * 5f);
                glow.localScale = new Vector3(1.3f * k, 2f * k, 1f);
            }
            if (flash > 0f)
            {
                flash = Mathf.MoveTowards(flash, 0f, dt * 8f);
                stone.localRotation = Quaternion.Euler(Mathf.Sin(t * 70f) * 6f * flash, 0f, 0f);
            }

            float dz = transform.position.z - lz;
            if (dz > WAKE_DIST || dz < 1.5f) return;
            timer -= dt;
            if (timer > 0f) return;
            timer = period * Random.Range(0.85f, 1.15f);
            var crowd = HordeCrowd.Ready ? HordeCrowd.Instance : null;
            Vector3 p = transform.position + new Vector3(Random.Range(-0.3f, 0.3f), 0f, -0.5f);
            if (crowd != null && crowd.AliveCount < 140) crowd.Spawn(p, walk, zombieHp);
            L5Fx.Puff(p + Vector3.up * 0.15f, 4, 0.4f, 1.1f, L4Art.DirtPuff, 0.6f);
            if (Random.value < 0.35f) L5Fx.Grains(p + Vector3.up * 0.2f, 4, 2.5f, L4Art.BoneChip, 0.08f);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  GHOST WISP — a green spirit flame that weaves across the path toward the squad. Touch = soldiers
    //  drained. Few HP: shoot it out of the air.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L4Wisp : MonoBehaviour
    {
        private static readonly List<L4Wisp> s_all = new List<L4Wisp>();
        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private const float HIT_R = 0.55f, MAX_X = 2.6f;
        private int hp, drain, shownHp = -1;
        private float speed, sway, freq, baseX, t, flash;
        private bool active, done;
        private Transform core, halo;
        private TextMeshPro hpText;

        public static L4Wisp Spawn(Transform parent, Vector3 localPos, int hp, float speed, float sway, int drain)
        {
            var go = new GameObject("L4_Wisp");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var w = go.AddComponent<L4Wisp>();
            w.hp = Mathf.Max(1, hp);
            w.speed = speed;
            w.sway = sway;
            w.freq = Random.Range(1.4f, 2.1f);
            w.t = Random.Range(0f, 6f);
            w.drain = Mathf.Max(1, drain);
            w.core = L5Art.Prim(PrimitiveType.Sphere, go.transform, "Core", new Vector3(0f, 1.1f, 0f), Vector3.one * 0.42f, L4Art.Ghost).transform;
            L5Art.NoShadow(w.core.gameObject);
            var h = L5Art.Prim(PrimitiveType.Quad, go.transform, "Halo", new Vector3(0f, 1.1f, 0f), Vector3.one * 1.6f, L4Art.GhostSoft);
            L5Art.NoShadow(h);
            h.AddComponent<L3FaceCamera>();
            w.halo = h.transform;
            // two little "eyes" so it reads as a spirit, not a ball
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Sphere, w.core, "EyeL", new Vector3(-0.17f, 0.08f, -0.42f), Vector3.one * 0.16f, L4Art.Hole));
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Sphere, w.core, "EyeR", new Vector3(0.17f, 0.08f, -0.42f), Vector3.one * 0.16f, L4Art.Hole));
            w.hpText = Level2Arena.Label(go.transform, new Vector3(0f, 1.85f, 0f), new Vector2(0.9f, 0.36f), "", Color.white, new Color32(0, 60, 25, 255));
            w.hpText.gameObject.AddComponent<L3FaceCamera>();
            s_all.Add(w);
            return w;
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var w = s_all[i];
                if (w == null || w.done || !w.active) continue;
                Vector3 c = w.transform.position;
                if (Mathf.Abs(c.x - p.x) > HIT_R) continue;
                if (c.z + HIT_R < p.z || c.z - HIT_R > p.z + step) continue;
                BulletImpactFx.Emit(new Vector3(p.x, 1.1f, c.z - HIT_R));
                w.hp -= Mathf.Max(1, damage);
                w.flash = 1f;
                if (w.hp <= 0) w.Burst(false);
                return true;
            }
            return false;
        }

        public static int KillNear(Vector3 at, float r)
        {
            int n = 0;
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var w = s_all[i];
                if (w == null || w.done) continue;
                Vector3 d = w.transform.position - at; d.y = 0f;
                if (d.magnitude > r) continue;
                w.Burst(false);
                n++;
            }
            return n;
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Burst(bool onTeam)
        {
            done = true;
            Vector3 c = core.position;
            L5Fx.Puff(c, onTeam ? 14 : 10, 0.4f, 1.6f, L4Art.SoulPuff, 0.7f);
            L5Fx.Grains(c, 12, 4f, L4Art.GhostGreen, 0.1f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieDie(false, c, true);
            Destroy(gameObject);
        }

        private void Update()
        {
            if (done || !Level2Arena.Running) return;
            float dt = Time.deltaTime;
            float lz = Level2Arena.LeaderZ;
            Vector3 pos = transform.position;
            float dz = pos.z - lz;
            if (!active)
            {
                if (dz > 26f) return;
                active = true;
                baseX = pos.x;
            }
            t += dt;
            pos.z -= speed * dt;
            pos.x = Mathf.Clamp(baseX + Mathf.Sin(t * freq) * sway, -MAX_X, MAX_X);
            transform.position = pos;

            float bob = Mathf.Sin(t * 4f) * 0.12f;
            core.localPosition = new Vector3(0f, 1.1f + bob, 0f);
            halo.localPosition = core.localPosition;
            float pulse = 1f + 0.15f * Mathf.Sin(t * 9f) + 0.4f * flash;
            halo.localScale = Vector3.one * 1.6f * pulse;
            flash = Mathf.MoveTowards(flash, 0f, dt * 6f);
            if (hp != shownHp) { shownHp = hp; hpText.text = hp.ToString(); }
            if (Time.frameCount % 3 == 0) L5Fx.Emit(core.position + Random.insideUnitSphere * 0.15f, new Vector3(0f, 0.4f, speed * 0.4f), Random.Range(0.18f, 0.3f), 0.6f, L4Art.SoulPuff);

            dz = pos.z - lz;
            if (dz <= 0.5f && dz > -0.9f && Level3Bridge.SquadOverlap(pos.x - HIT_R, pos.x + HIT_R) > 0.08f)
            {
                Level3Bridge.HurtTeam(drain, new Vector3(pos.x, 0f, lz), 0.15f);
                Level4Graveyard.Pop("SOUL DRAINED!");
                Level4Graveyard.Shake(0.2f);
                Burst(true);
                return;
            }
            if (dz < -3f) { done = true; Destroy(gameObject); }
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  HOLY LANTERN — an old lamp on an iron post. Shoot it open and it bursts into holy light: every zombie
    //  and wisp around it is gone, graves nearby are sealed. Best when the horde is all around it.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L4Lantern : MonoBehaviour
    {
        private static readonly List<L4Lantern> s_all = new List<L4Lantern>();
        public static void ClearRegistry() => s_all.Clear();

        private int hp, shownHp = -1;
        private float radius, flash, t;
        private bool done;
        private Transform lamp, glow;
        private TextMeshPro hpText;

        public static L4Lantern Spawn(Transform parent, Vector3 localPos, int hp, float radius)
        {
            var go = new GameObject("L4_Lantern");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var l = go.AddComponent<L4Lantern>();
            l.hp = Mathf.Max(2, hp);
            l.radius = radius;
            L5Art.Prim(PrimitiveType.Cylinder, go.transform, "Post", new Vector3(0f, 0.8f, 0f), new Vector3(0.1f, 0.8f, 0.1f), L4Art.Iron);
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cylinder, go.transform, "Foot", new Vector3(0f, 0.05f, 0f), new Vector3(0.4f, 0.05f, 0.4f), L4Art.StoneDark));
            l.lamp = new GameObject("Lamp").transform;
            l.lamp.SetParent(go.transform, false);
            l.lamp.localPosition = new Vector3(0f, 1.85f, 0f);
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cube, l.lamp, "Glass", Vector3.zero, new Vector3(0.38f, 0.48f, 0.38f), L4Art.Glass));
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cube, l.lamp, "CapTop", new Vector3(0f, 0.29f, 0f), new Vector3(0.48f, 0.08f, 0.48f), L4Art.Gold));
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cube, l.lamp, "CapBot", new Vector3(0f, -0.27f, 0f), new Vector3(0.44f, 0.06f, 0.44f), L4Art.Gold));
            L6Art.ConeAt(l.lamp, new Vector3(0f, 0.33f, 0f), 0.36f, 0.22f, L4Art.Gold);
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Sphere, l.lamp, "Flame", Vector3.zero, new Vector3(0.14f, 0.22f, 0.14f), L4Art.Holy));
            var g = L5Art.Prim(PrimitiveType.Quad, l.lamp, "Glow", Vector3.zero, Vector3.one * 1.8f, L4Art.HolySoft);
            L5Art.NoShadow(g);
            g.AddComponent<L3FaceCamera>();
            l.glow = g.transform;
            // a faint ring on the ground shows how far the light will reach
            var ring = L5Art.Prim(PrimitiveType.Quad, go.transform, "Reach", new Vector3(0f, 0.04f, 0f), new Vector3(radius * 2f, radius * 2f, 1f), L4Art.HolySoft, Quaternion.Euler(90f, 0f, 0f));
            L5Art.NoShadow(ring);
            var lbl = Level2Arena.Label(go.transform, new Vector3(0f, 2.75f, 0f), new Vector2(1.6f, 0.5f), "HOLY LIGHT", new Color(1f, 0.92f, 0.55f), new Color32(80, 50, 0, 255));
            lbl.gameObject.AddComponent<L3FaceCamera>();
            l.hpText = Level2Arena.Label(go.transform, new Vector3(0f, 2.35f, 0f), new Vector2(1f, 0.38f), "", Color.white, new Color32(80, 50, 0, 255));
            l.hpText.gameObject.AddComponent<L3FaceCamera>();
            s_all.Add(l);
            return l;
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var l = s_all[i];
                if (l == null || l.done) continue;
                Vector3 c = l.transform.position;
                if (Mathf.Abs(c.x - p.x) > 0.5f) continue;
                if (c.z + 0.3f < p.z || c.z - 0.3f > p.z + step) continue;
                if (c.z - Level2Arena.LeaderZ > 26f) continue;
                BulletImpactFx.Emit(new Vector3(p.x, 1.6f, c.z - 0.25f));
                l.hp -= Mathf.Max(1, damage);
                l.flash = 1f;
                if (l.hp <= 0) l.Burst();
                return true;
            }
            return false;
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Burst()
        {
            done = true;
            Level4Graveyard.HolyBurst(new Vector3(transform.position.x, 0f, transform.position.z), radius);
            Destroy(gameObject);
        }

        private void Update()
        {
            if (done) return;
            if (transform.position.z < Level2Arena.LeaderZ - 3f) { Destroy(gameObject); return; }
            float dt = Time.deltaTime;
            t += dt;
            if (hp != shownHp) { shownHp = hp; hpText.text = hp.ToString(); }
            flash = Mathf.MoveTowards(flash, 0f, dt * 7f);
            glow.localScale = Vector3.one * (1.8f + 0.2f * Mathf.Sin(t * 6f) + 0.8f * flash);
            lamp.localRotation = Quaternion.Euler(Mathf.Sin(t * 50f) * 8f * flash, 0f, Mathf.Sin(t * 1.6f) * 3f);
        }
    }

    /// <summary>The flash of a holy lantern: a quick golden dome and a ring that sweeps outward.</summary>
    public class L4HolyFlash : MonoBehaviour
    {
        private float t, radius;
        private Transform dome, ring;
        private Material mat;

        public static void Spawn(Vector3 at, float radius)
        {
            var go = new GameObject("L4_HolyFlash");
            go.transform.position = at;
            var f = go.AddComponent<L4HolyFlash>();
            f.radius = radius;
            f.mat = Level2Arena.Unlit("M_L4_HolyFlash", new Color(1f, 0.92f, 0.6f, 0.7f), true);
            var d = L5Art.Prim(PrimitiveType.Sphere, go.transform, "Dome", Vector3.zero, Vector3.one * 0.2f, f.mat);
            L5Art.NoShadow(d);
            f.dome = d.transform;
            var r = L5Art.Prim(PrimitiveType.Quad, go.transform, "Ring", new Vector3(0f, 0.08f, 0f), Vector3.one * 0.2f, L4Art.HolySoft, Quaternion.Euler(90f, 0f, 0f));
            L5Art.NoShadow(r);
            f.ring = r.transform;
            L5Fx.Puff(at + Vector3.up * 0.5f, 26, radius * 0.6f, 2.2f, L4Art.HolyGold, 1.2f);
            L5Fx.Grains(at + Vector3.up * 1f, 30, 7f, L4Art.HolyGold, 0.12f);
        }

        private void OnDestroy() { if (mat != null) Destroy(mat); }

        private void Update()
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / 0.45f);
            float s = Mathf.Lerp(0.2f, radius * 2.1f, 1f - (1f - k) * (1f - k));
            dome.localScale = new Vector3(s, s * 0.6f, s);
            ring.localScale = new Vector3(s * 1.15f, s * 1.15f, 1f);
            Color c = mat.color;
            c.a = 0.7f * (1f - k);
            mat.color = c;
            if (t >= 0.5f) Destroy(gameObject);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  THE CRYPT — the hold arena's set: a big open mausoleum the dead walk out of, graves and candles
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class L4Crypt
    {
        /// <summary>Builds the crypt <paramref name="doorAhead"/> m past the hold line at course Z <paramref name="localZ"/>.</summary>
        public static Transform Build(Transform course, float localZ, float doorAhead, bool pillars = true)
        {
            var root = new GameObject("L4_Crypt").transform;
            root.SetParent(course, false);
            root.localPosition = new Vector3(0f, 0f, localZ);
            // the crypt straddles the road: the horde streams out of its glowing door
            L4Art.Mausoleum(root, new Vector3(0f, 0f, doorAhead + 2.6f), 1.55f, 0f, true);
            for (int s = -1; s <= 1; s += 2)
            {
                L4Art.Tombstone(root, new Vector3(s * 3.1f, 0f, doorAhead - 3f), 1.3f, s * 10f, 2);
                L4Art.Tombstone(root, new Vector3(s * 3.3f, 0f, doorAhead - 7.5f), 1.1f, s * -8f, 1);
                L4Art.Candles(root, new Vector3(s * 2.75f, 0f, doorAhead - 1.2f), s > 0 ? 3 : 7);
                L4Art.DeadTree(root, new Vector3(s * 5.4f, 0f, doorAhead - 1f), 4.4f, s * 40f);
                // gate pillars of the cemetery wall
                if (!pillars) continue;
                // (pushed back with the rest: the near road stays clear for the helicopter drop)
                float pz = Mathf.Clamp(doorAhead - 30f, 2f, 14f);
                L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cube, root, "Pillar", new Vector3(s * 3.45f, 1.1f, pz), new Vector3(0.55f, 2.2f, 0.55f), L4Art.StoneDark));
                L6Art.ConeAt(root, new Vector3(s * 3.45f, 2.2f, pz), 0.6f, 0.45f, L4Art.Stone);
            }
            return root;
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  BONE ERUPTION — red strip down a lane, then a row of bone spikes bursts up along it.
    //  Soldiers standing in it are lost; zombies in it are skewered too.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L4BoneSpikes : MonoBehaviour
    {
        private static readonly List<L4BoneSpikes> s_all = new List<L4BoneSpikes>();
        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private float halfW, length, warn, t;
        private int lost;
        private bool erupted;
        private Transform strip;
        private readonly List<Transform> spikes = new List<Transform>(24);
        private Material warnMat;

        /// <summary>Strip centred on <paramref name="x"/>, from <paramref name="farZ"/> back toward the squad, <paramref name="length"/> long.</summary>
        public static void Spawn(float x, float farZ, float length, float width, float warnTime, int soldiersLost)
        {
            var go = new GameObject("L4_BoneSpikes");
            go.transform.position = new Vector3(x, 0f, farZ);
            var b = go.AddComponent<L4BoneSpikes>();
            b.halfW = width * 0.5f;
            b.length = Mathf.Max(3f, length);
            b.warn = warnTime;
            b.lost = soldiersLost;
            b.warnMat = new Material(L4Art.Warn);
            var q = L5Art.Prim(PrimitiveType.Quad, go.transform, "Warn", new Vector3(0f, 0.05f, -b.length * 0.5f), new Vector3(width, b.length, 1f), b.warnMat, Quaternion.Euler(90f, 0f, 0f));
            L5Art.NoShadow(q);
            b.strip = q.transform;
            s_all.Add(b);
        }

        private void OnDestroy()
        {
            s_all.Remove(this);
            if (warnMat != null) Destroy(warnMat);
        }

        private void Update()
        {
            if (!Level2Arena.Running) return;
            t += Time.deltaTime;
            if (!erupted)
            {
                Color c = warnMat.color;
                c.a = 0.22f + 0.32f * Mathf.Abs(Mathf.Sin(t * (t > warn * 0.6f ? 18f : 10f)));
                warnMat.color = c;
                if (t >= warn) Erupt();
                return;
            }
            float k = t - warn;
            // spikes shoot up fast, hold, then sink
            float h = k < 0.12f ? k / 0.12f : (k < 0.75f ? 1f : Mathf.Clamp01(1f - (k - 0.75f) / 0.35f));
            for (int i = 0; i < spikes.Count; i++)
            {
                var s = spikes[i];
                Vector3 sc = s.localScale;
                s.localScale = new Vector3(sc.x, Mathf.Max(0.01f, h) * (0.9f + 0.25f * ((i * 7) % 3)), sc.z);
            }
            if (k >= 1.15f) Destroy(gameObject);
        }

        private void Erupt()
        {
            erupted = true;
            if (strip != null) Destroy(strip.gameObject);
            float x = transform.position.x, farZ = transform.position.z;
            for (float d = 0.4f; d < length; d += 0.75f)
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    float ox = s * halfW * 0.45f + Random.Range(-0.12f, 0.12f);
                    var cone = L6Art.ConeAt(transform, new Vector3(ox, 0f, -d + Random.Range(-0.15f, 0.15f)), 0.32f, 1f, L4Art.Bone,
                                            Quaternion.Euler(Random.Range(-12f, 12f), 0f, Random.Range(-14f, 14f)));
                    cone.transform.localScale = new Vector3(0.32f, 0.01f, 0.32f);
                    spikes.Add(cone.transform);
                }
                var crowd = HordeCrowd.Instance;
                if (crowd != null) crowd.KillInRadius(new Vector3(x, 0f, farZ - d), halfW + 0.2f);
            }
            float lz = Level2Arena.LeaderZ;
            if (lz <= farZ + 0.5f && lz >= farZ - length - 0.8f && Level3Bridge.SquadOverlap(x - halfW, x + halfW) > 0.15f)
            {
                Level3Bridge.HurtTeam(lost, new Vector3(x, 0f, lz), 0.25f);
                Level4Graveyard.Pop("BONE ERUPTION!");
            }
            L5Fx.Grains(new Vector3(x, 0.3f, farZ - length * 0.5f), 26, 6f, L4Art.BoneChip, 0.12f);
            L5Fx.Puff(new Vector3(x, 0.1f, farZ - length * 0.5f), 12, length * 0.35f, 1.2f, L4Art.DirtPuff, 1f);
            Level4Graveyard.Shake(0.3f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(new Vector3(x, 0f, farZ - length * 0.5f));
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  RAISE THE DEAD — a green rune glows on the ground, then zombies climb out of it.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L4RaiseCircle : MonoBehaviour
    {
        private static readonly List<L4RaiseCircle> s_all = new List<L4RaiseCircle>();
        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private int n, zombieHp;
        private float delay, walk, t;
        private Transform rune;

        public static void Spawn(Vector3 at, int count, int zombieHp, float walk, float delay)
        {
            var go = new GameObject("L4_RaiseCircle");
            go.transform.position = new Vector3(at.x, 0f, at.z);
            var c = go.AddComponent<L4RaiseCircle>();
            c.n = Mathf.Max(1, count);
            c.zombieHp = Mathf.Max(1, zombieHp);
            c.walk = walk;
            c.delay = delay;
            var q = L5Art.Prim(PrimitiveType.Quad, go.transform, "Rune", new Vector3(0f, 0.06f, 0f), Vector3.one * 0.1f, L4Art.Rune, Quaternion.Euler(90f, 0f, 0f));
            L5Art.NoShadow(q);
            c.rune = q.transform;
            s_all.Add(c);
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (!Level2Arena.Running) return;
            float dt = Time.deltaTime;
            t += dt;
            float k = Mathf.Clamp01(t / delay);
            float s = Mathf.Lerp(0.1f, 2.4f, k) * (1f + 0.08f * Mathf.Sin(t * 14f));
            rune.localScale = new Vector3(s, s, 1f);
            rune.localRotation = Quaternion.Euler(90f, t * 90f, 0f);
            if (Time.frameCount % 2 == 0) L5Fx.Emit(transform.position + new Vector3(Random.Range(-1f, 1f), 0.1f, Random.Range(-1f, 1f)) * k, new Vector3(0f, 1.5f, 0f), 0.25f, 0.7f, L4Art.SoulPuff);
            if (t < delay) return;
            var crowd = HordeCrowd.Ready ? HordeCrowd.Instance : null;
            if (crowd != null)
                for (int i = 0; i < n; i++)
                {
                    float a = i / (float)n * Mathf.PI * 2f;
                    Vector3 p = transform.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.7f;
                    p.x = Mathf.Clamp(p.x, -2.6f, 2.6f);
                    crowd.Spawn(p, walk, zombieHp);
                }
            L5Fx.Puff(transform.position + Vector3.up * 0.2f, 10, 0.9f, 1.3f, L4Art.DirtPuff, 0.9f);
            Destroy(gameObject);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  SOUL CANDLE — feeds the Grave Lord's shield through a green tether. Shoot every candle to break it.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L4SoulCandle : MonoBehaviour
    {
        private static readonly List<L4SoulCandle> s_all = new List<L4SoulCandle>();
        public static int AliveCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < s_all.Count; i++) if (s_all[i] != null && !s_all[i].done) n++;
                return n;
            }
        }

        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private int hp, shownHp = -1;
        private float flash, t;
        private bool done;
        private Transform owner, flame, tether;
        private TextMeshPro hpText;

        public static L4SoulCandle Spawn(Vector3 worldPos, int hp, Transform owner)
        {
            var go = new GameObject("L4_SoulCandle");
            go.transform.position = new Vector3(worldPos.x, 0f, worldPos.z);
            var c = go.AddComponent<L4SoulCandle>();
            c.hp = Mathf.Max(3, hp);
            c.owner = owner;
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cylinder, go.transform, "Stand", new Vector3(0f, 0.12f, 0f), new Vector3(0.6f, 0.12f, 0.6f), L4Art.Iron));
            L5Art.Prim(PrimitiveType.Cylinder, go.transform, "Wax", new Vector3(0f, 0.7f, 0f), new Vector3(0.34f, 0.5f, 0.34f), L4Art.Bone);
            for (int i = 0; i < 4; i++)
                L5Art.NoShadow(L5Art.Prim(PrimitiveType.Sphere, go.transform, "Drip", new Vector3(Mathf.Cos(i * 1.6f) * 0.17f, 0.95f - i * 0.12f, Mathf.Sin(i * 1.6f) * 0.17f), new Vector3(0.1f, 0.2f, 0.1f), L4Art.Bone));
            var f = L5Art.Prim(PrimitiveType.Sphere, go.transform, "Flame", new Vector3(0f, 1.42f, 0f), new Vector3(0.28f, 0.48f, 0.28f), L4Art.Ghost);
            L5Art.NoShadow(f);
            c.flame = f.transform;
            var h = L5Art.Prim(PrimitiveType.Quad, f.transform, "Halo", Vector3.zero, new Vector3(4f, 2.6f, 1f), L4Art.GhostSoft);
            L5Art.NoShadow(h);
            h.AddComponent<L3FaceCamera>();
            var te = L5Art.Prim(PrimitiveType.Cube, null, "L4_Tether", Vector3.zero, Vector3.one * 0.06f, L4Art.Ghost);
            L5Art.NoShadow(te);
            c.tether = te.transform;
            c.hpText = Level2Arena.Label(go.transform, new Vector3(0f, 2.2f, 0f), new Vector2(1.1f, 0.42f), "", Color.white, new Color32(0, 60, 25, 255));
            c.hpText.gameObject.AddComponent<L3FaceCamera>();
            s_all.Add(c);
            L5Fx.Puff(go.transform.position + Vector3.up * 0.5f, 12, 0.5f, 2f, L4Art.SoulPuff, 0.8f);
            return c;
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var c = s_all[i];
                if (c == null || c.done) continue;
                Vector3 pos = c.transform.position;
                if (Mathf.Abs(pos.x - p.x) > 0.45f) continue;
                if (pos.z + 0.35f < p.z || pos.z - 0.35f > p.z + step) continue;
                BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.4f, 1.4f), pos.z - 0.35f));
                c.hp -= Mathf.Max(1, damage);
                c.flash = 1f;
                if (c.hp <= 0) c.Snuff();
                return true;
            }
            return false;
        }

        private void OnDestroy()
        {
            s_all.Remove(this);
            if (tether != null) Destroy(tether.gameObject);
        }

        private void Snuff()
        {
            done = true;
            Vector3 c = flame.position;
            L5Fx.Puff(c, 14, 0.5f, 2.2f, L4Art.SoulPuff, 0.9f);
            L5Fx.Grains(c, 16, 5f, L4Art.BoneChip, 0.1f);
            for (int i = 0; i < 4; i++) L2Debris.Spawn(c, L4Art.BoneChip, 0.18f, 4.5f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayGatePass();
            int left = AliveCount;
            Level4Graveyard.Pop(left > 0 ? "CANDLE OUT!\n<size=55%>" + left + " LEFT</size>" : "SHIELD BROKEN!");
            Destroy(gameObject);
        }

        private void Update()
        {
            if (done) return;
            float dt = Time.deltaTime;
            t += dt;
            if (hp != shownHp) { shownHp = hp; hpText.text = hp.ToString(); }
            flash = Mathf.MoveTowards(flash, 0f, dt * 7f);
            float k = 1f + 0.12f * Mathf.Sin(t * 11f) + 0.5f * flash;
            flame.localScale = new Vector3(0.28f * k, 0.48f * k, 0.28f * k);

            if (owner == null) { tether.gameObject.SetActive(false); return; }
            // tether from the flame to the Grave Lord's chest, wavering
            Vector3 a = flame.position, b = owner.position + Vector3.up * 2.4f;
            Vector3 mid = (a + b) * 0.5f;
            Vector3 d = b - a;
            float len = d.magnitude;
            tether.position = mid;
            tether.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            float w = 0.06f + 0.03f * Mathf.Sin(t * 17f);
            tether.localScale = new Vector3(w, w, len);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  THE GRAVE LORD — Level 4 boss. Climbs out of the earth, keeps his distance and casts:
    //    BONE ERUPTION  red strip down the squad's lane (two strips when enraged)
    //    RAISE THE DEAD runes on the ground that become zombies
    //    SOUL SHIELD    at 2/3 and 1/3 HP: immune behind a green shield fed by 3 soul candles; he slowly
    //                   heals. Snuff all three → the shield shatters and he is STUNNED (takes extra damage).
    //  If he reaches the squad he claws at it. Model: Resources/Level4/GraveLord (L8Rig: Walk, Attack, Roar,
    //  Death) — missing → the Level 3 brute in a ghostly skin.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L4GraveLord : MonoBehaviour
    {
        private enum St { Rise, Walk, Cast, Raise, Shield, Stunned, Maul, Dead }

        private const float HEIGHT = 4.1f, HALF_W = 1.3f;
        private const float STUN_TIME = 3.2f, STUN_DAMAGE_MUL = 1.6f;

        private static L4GraveLord s_boss;
        public static bool BossAlive => s_boss != null && s_boss.st != St.Dead;
        /// <summary>The living boss (rewarded-ad helicopter strike aims its missiles here), or null.</summary>
        public static Transform AliveBossTransform => BossAlive ? s_boss.transform : null;
        public float HpRatio => maxHp > 0 ? hp / (float)maxHp : 0f;

        public static void ClearAll()
        {
            if (s_boss != null) Destroy(s_boss.gameObject);
            s_boss = null;
            L4SoulCandle.ClearAll();
        }

        private St st = St.Rise;
        private bool enraged, struck;
        private int hp, maxHp, zombieHp, candleHp, shieldsUsed, next;
        private float stT, walkT, flash, castCd = 2.2f, holdZ, healAcc;
        private Transform visual, shield;
        private Material shieldMat;
        private L8Rig rig;
        private L7Hud hud;

        /// <param name="holdAhead">How far ahead of the squad he stops to cast.</param>
        /// <summary>Skip rising out of the ground: he is already standing (in a gateway) and starts walking at once.</summary>
        public void WalkOut()
        {
            if (st != St.Rise) return;
            visual.localPosition = Vector3.zero;
            hud.Show(true);
            st = St.Walk;
            stT = 0f;
        }

        public static L4GraveLord Spawn(Transform parent, Vector3 worldPos, int hp, int zombieHp, int candleHp, float holdAhead)
        {
            ClearAll();
            var go = new GameObject("L4_GraveLord");
            go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(worldPos.x, 0f, worldPos.z);
            go.transform.rotation = Quaternion.LookRotation(Vector3.back);
            var b = go.AddComponent<L4GraveLord>();
            s_boss = b;
            b.maxHp = b.hp = Mathf.Max(1, hp);
            b.zombieHp = zombieHp;
            b.candleHp = candleHp;
            b.holdZ = holdAhead;
            b.visual = new GameObject("Body").transform;
            b.visual.SetParent(go.transform, false);
            b.rig = new L8Rig(b.visual, "Level4/GraveLord", HEIGHT, new Color(0.62f, 1.05f, 0.78f));
            b.visual.localPosition = new Vector3(0f, -HEIGHT - 0.3f, 0f);
            b.hud = new L7Hud(go.transform, HEIGHT + 0.5f, 2.8f, "GRAVE LORD");
            b.hud.Offset(-0.9f);
            b.hud.Show(false);

            b.shieldMat = Level2Arena.Unlit("M_L4_SoulShield", new Color(0.45f, 1f, 0.6f, 0.28f));
            var sh = L5Art.Prim(PrimitiveType.Sphere, go.transform, "SoulShield", new Vector3(0f, HEIGHT * 0.5f, 0f), new Vector3(3.4f, HEIGHT * 1.25f, 3.4f), b.shieldMat);
            L5Art.NoShadow(sh);
            b.shield = sh.transform;
            sh.SetActive(false);

            // the ground splits open where he will rise
            Vector3 p = go.transform.position;
            L5Fx.Puff(p, 24, 1.6f, 1.8f, L4Art.DirtPuff, 1.3f);
            L5Fx.Grains(p + Vector3.up * 0.3f, 30, 7f, L4Art.BoneChip, 0.14f);
            for (int i = 0; i < 8; i++) L2Debris.Spawn(p + Vector3.up * 0.3f, new Color(0.34f, 0.27f, 0.22f), 0.26f, 7f);
            Level4Graveyard.Shake(0.45f);
            L4Night.Flash();
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(p);
            return b;
        }

        private void OnDestroy()
        {
            if (rig != null) rig.Dispose();
            if (shieldMat != null) Destroy(shieldMat);
            if (s_boss == this) s_boss = null;
        }

        private bool Hittable => st != St.Rise && st != St.Dead;

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            var b = s_boss;
            if (b == null || !b.Hittable) return false;
            Vector3 c = b.transform.position;
            float halfW = b.st == St.Shield ? 1.7f : HALF_W;
            if (Mathf.Abs(c.x - p.x) > halfW) return false;
            float front = b.st == St.Shield ? 1.7f : 0.9f;
            if (c.z + 0.9f < p.z || c.z - front > p.z + step) return false;
            BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.6f, HEIGHT * 0.75f), c.z - front));
            if (b.st == St.Shield) { b.flash = 0.6f; return true; }   // the shield soaks it up
            int d = Mathf.Max(1, damage);
            if (b.st == St.Stunned) d = Mathf.CeilToInt(d * STUN_DAMAGE_MUL);
            b.Damage(d);
            return true;
        }

        public static void BlastNear(Vector3 at, float r)
        {
            var b = s_boss;
            if (b == null || !b.Hittable || b.st == St.Shield) return;
            Vector3 d = b.transform.position - at; d.y = 0f;
            if (d.magnitude <= r + 1.2f) b.Damage(Mathf.Max(5, Mathf.CeilToInt(b.maxHp * 0.08f)));
        }

        /// <summary>Holy light scorches him (through the shield too, but weaker).</summary>
        public static void HolyNear(Vector3 at, float r)
        {
            var b = s_boss;
            if (b == null || !b.Hittable) return;
            Vector3 d = b.transform.position - at; d.y = 0f;
            if (d.magnitude > r + 1.5f) return;
            b.Damage(Mathf.Max(5, Mathf.CeilToInt(b.maxHp * (b.st == St.Shield ? 0.03f : 0.07f))), true);
        }

        private void Damage(int d, bool ignoreShield = false)
        {
            if (st == St.Shield && !ignoreShield) return;
            hp = Mathf.Max(0, hp - d);
            flash = 1f;
            if (hp <= 0)
            {
                st = St.Dead;
                stT = 0f;
                shield.gameObject.SetActive(false);
                L4SoulCandle.ClearAll();
                L4BoneSpikes.ClearAll();
                L4RaiseCircle.ClearAll();
                hud.Show(false);
                Level4Graveyard.Shake(0.5f);
                L4Night.Flash();
                MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieDie(true, transform.position, true);
                return;
            }
            if (st == St.Shield) return;
            // shield thresholds: 2/3 and 1/3 of his life
            float nextShield = shieldsUsed == 0 ? 0.66f : (shieldsUsed == 1 ? 0.33f : -1f);
            if (HpRatio <= nextShield) BeginShield();
        }

        private void BeginShield()
        {
            shieldsUsed++;
            st = St.Shield;
            stT = 0f;
            visual.localPosition = Vector3.zero;
            visual.localRotation = Quaternion.identity;
            shield.gameObject.SetActive(true);
            if (shieldsUsed >= 2) enraged = true;
            var leader = PlayerRunnerController.Instance;
            float lz = leader != null ? leader.transform.position.z : Level2Arena.LeaderZ;
            // three candles spread across the road between him and the squad
            float cz = Mathf.Lerp(lz, transform.position.z, 0.55f);
            L4SoulCandle.Spawn(new Vector3(-2.1f, 0f, cz + 1.2f), candleHp, transform);
            L4SoulCandle.Spawn(new Vector3(0f, 0f, cz + 2.6f), candleHp, transform);
            L4SoulCandle.Spawn(new Vector3(2.1f, 0f, cz + 1.2f), candleHp, transform);
            Level4Graveyard.Pop("SOUL SHIELD!\n<size=55%>SHOOT THE CANDLES</size>");
            L4Night.Flash();
            MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (st == St.Dead) { UpdateDeath(dt); return; }
            if (!Level2Arena.Running) { rig.Pose(L8Rig.WALK, walkT, 0f); return; }
            stT += dt;

            hud.Update(hp, maxHp, dt);
            flash = Mathf.MoveTowards(flash, 0f, dt * 7f);
            Color tint = Color.white;
            if (st == St.Stunned) tint = Color.Lerp(Color.white, new Color(1.7f, 1.6f, 0.9f), 0.5f + 0.5f * Mathf.Sin(Time.time * 12f));
            else if (enraged) tint = Color.Lerp(Color.white, new Color(0.8f, 1.6f, 0.9f), 0.5f + 0.5f * Mathf.Sin(Time.time * 6f));
            rig.Tint(Color.Lerp(tint, new Color(2f, 2.2f, 2f), flash * 0.6f));

            var leader = PlayerRunnerController.Instance;
            if (leader == null) return;
            Vector3 lp = leader.transform.position;

            switch (st)
            {
                case St.Rise:
                {
                    float k = Mathf.Clamp01(stT / 1.1f);
                    visual.localPosition = new Vector3(0f, -(HEIGHT + 0.3f) * (1f - k) * (1f - k), 0f);
                    rig.Pose(L8Rig.ROAR, Mathf.Max(0f, stT - 0.6f), dt);
                    if (Time.frameCount % 2 == 0) L5Fx.Puff(transform.position, 2, 1.2f, 1.4f, L4Art.DirtPuff, 1f);
                    if (stT >= 2.6f)
                    {
                        visual.localPosition = Vector3.zero;
                        hud.Show(true);
                        st = St.Walk;
                        stT = 0f;
                    }
                    break;
                }
                case St.Walk: UpdateWalk(dt, lp); break;
                case St.Cast: UpdateCast(dt, lp); break;
                case St.Raise: UpdateRaise(dt, lp); break;
                case St.Shield: UpdateShield(dt, lp); break;
                case St.Stunned: UpdateStunned(dt); break;
                case St.Maul: UpdateMaul(dt, lp); break;
            }
        }

        private void UpdateWalk(float dt, Vector3 lp)
        {
            Vector3 p = transform.position;
            // he hangs back to cast; enraged (or ignored long enough) he closes in to claw
            float stopZ = lp.z + (enraged ? 2.6f : holdZ);
            float speed = enraged ? 1.0f : 0.7f;
            if (p.z > stopZ)
            {
                p.z = Mathf.MoveTowards(p.z, stopZ, speed * (p.z - lp.z > 15f ? 2.5f : 1f) * dt);
                walkT += dt * Mathf.Min(1.8f, Mathf.Max(0.75f, speed * rig.Length(L8Rig.WALK) / rig.StrideM));
            }
            p.x = Mathf.MoveTowards(p.x, Mathf.Clamp(lp.x * 0.6f, -1.6f, 1.6f), 0.6f * dt);
            transform.position = p;
            rig.Pose(L8Rig.WALK, walkT, dt);

            if (p.z <= lp.z + 2.7f) { st = St.Maul; stT = 0f; struck = false; return; }
            castCd -= dt;
            if (castCd > 0f) return;
            stT = 0f;
            struck = false;
            st = (next++ % 3 == 2) ? St.Raise : St.Cast;
            if (st == St.Cast) MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieGroan();
        }

        /// <summary>Raises his claw, the strip(s) light up under the squad, the bones burst.</summary>
        private void UpdateCast(float dt, Vector3 lp)
        {
            float hitAt = rig.Length(L8Rig.ATTACK) * rig.ImpactFrac;
            const float WINDUP = 0.5f;
            rig.Pose(L8Rig.ATTACK, stT <= WINDUP ? hitAt * (stT / WINDUP) : hitAt + (stT - WINDUP), dt);
            if (!struck && stT >= WINDUP)
            {
                struck = true;
                float x = Mathf.Clamp(lp.x, -2.3f, 2.3f);
                float far = transform.position.z - 1.2f;
                float len = Mathf.Max(4f, far - lp.z + 2.5f);
                float warn = enraged ? 0.85f : 1.1f;
                L4BoneSpikes.Spawn(x, far, len, 1.9f, warn, enraged ? 8 : 6);
                if (enraged) L4BoneSpikes.Spawn(x > 0f ? x - 2.3f : x + 2.3f, far, len, 1.9f, warn + 0.35f, 6);
                L5Fx.Puff(transform.position + Vector3.up * 2.6f, 8, 0.6f, 1.2f, L4Art.SoulPuff, 0.9f);
            }
            if (stT >= WINDUP + 1.0f) Recover();
        }

        private void UpdateRaise(float dt, Vector3 lp)
        {
            rig.Pose(L8Rig.ROAR, stT, dt);
            if (!struck && stT >= 0.6f)
            {
                struck = true;
                int circles = enraged ? 3 : 2;
                float walk = 1.6f;
                for (int i = 0; i < circles; i++)
                {
                    float x = circles == 2 ? (i == 0 ? -1.5f : 1.5f) : -2f + i * 2f;
                    float z = Mathf.Lerp(lp.z, transform.position.z, 0.6f) + Random.Range(-0.8f, 0.8f);
                    L4RaiseCircle.Spawn(new Vector3(x, 0f, z), enraged ? 5 : 4, zombieHp, walk, 1.1f + i * 0.2f);
                }
                Level4Graveyard.Pop("RISE, MY DEAD!");
                L4Night.Flash();
                MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
            }
            if (stT >= 1.9f) Recover();
        }

        private void UpdateShield(float dt, Vector3 lp)
        {
            rig.Pose(L8Rig.ROAR, Mathf.Min(stT, 0.9f), dt);
            float pulse = 1f + 0.05f * Mathf.Sin(stT * 6f) + 0.08f * flash;
            shield.localScale = new Vector3(3.4f * pulse, HEIGHT * 1.25f * pulse, 3.4f * pulse);
            Color c = shieldMat.color;
            c.a = 0.22f + 0.1f * Mathf.Sin(stT * 4f) + 0.2f * flash;
            shieldMat.color = c;

            // while hidden he slowly mends and keeps raising a few dead
            healAcc += maxHp * 0.006f * dt;
            if (healAcc >= 1f)
            {
                int h = Mathf.FloorToInt(healAcc);
                healAcc -= h;
                hp = Mathf.Min(maxHp, hp + h);
            }
            if (stT > 2f && Mathf.Repeat(stT, 4.5f) < dt)
                L4RaiseCircle.Spawn(new Vector3(Random.Range(-2f, 2f), 0f, Mathf.Lerp(lp.z, transform.position.z, 0.7f)), 3, zombieHp, 1.6f, 1.2f);

            if (L4SoulCandle.AliveCount > 0) return;
            // every candle snuffed: the shield shatters and he reels
            shield.gameObject.SetActive(false);
            Vector3 sp = transform.position + Vector3.up * HEIGHT * 0.5f;
            L5Fx.Grains(sp, 40, 8f, L4Art.GhostGreen, 0.14f);
            L5Fx.Puff(sp, 20, 1.6f, 1.2f, L4Art.SoulPuff, 1.2f);
            Level4Graveyard.Shake(0.4f);
            Level4Graveyard.Pop("STUNNED!\n<size=55%>FIRE AT WILL!</size>");
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(sp);
            st = St.Stunned;
            stT = 0f;
        }

        private void UpdateStunned(float dt)
        {
            // slumped, swaying
            rig.Pose(L8Rig.DEATH, Mathf.Min(stT, 0.6f), dt);
            visual.localRotation = Quaternion.Euler(Mathf.Sin(stT * 3f) * 4f, 0f, Mathf.Sin(stT * 2.2f) * 5f);
            if (Time.frameCount % 4 == 0) L5Fx.Puff(transform.position + Vector3.up * (HEIGHT + 0.2f), 1, 0.3f, 0.6f, L4Art.HolyGold, 0.4f);
            if (stT < STUN_TIME) return;
            visual.localRotation = Quaternion.identity;
            Recover();
        }

        /// <summary>On top of the squad: he claws until he dies.</summary>
        private void UpdateMaul(float dt, Vector3 lp)
        {
            float hitAt = rig.Length(L8Rig.ATTACK) * rig.ImpactFrac;
            rig.Pose(L8Rig.ATTACK, stT <= 0.8f ? hitAt * (stT / 0.8f) : hitAt + (stT - 0.8f), dt);
            if (!struck && stT >= 0.8f)
            {
                struck = true;
                Level3Bridge.HurtTeam(enraged ? 9 : 6, new Vector3(lp.x, 0f, lp.z + 0.6f), 0.3f);
                L5Fx.Puff(new Vector3(lp.x, 0.2f, lp.z + 1f), 12, 1.1f, 1.6f, L4Art.SoulPuff, 1.1f);
                Level4Graveyard.Shake(0.35f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieAttack(lp);
            }
            if (stT >= 1.5f) { stT = 0f; struck = false; }
        }

        private void Recover()
        {
            st = St.Walk;
            stT = 0f;
            castCd = enraged ? Random.Range(1.2f, 1.8f) : Random.Range(2.1f, 2.8f);
        }

        private bool crumbled;
        private void UpdateDeath(float dt)
        {
            stT += dt;
            rig.Pose(L8Rig.DEATH, stT, dt);
            rig.Tint(Color.Lerp(Color.white, new Color(0.6f, 2f, 1f), Mathf.Clamp01(stT / 2f)));
            visual.localPosition = new Vector3(0f, -Mathf.Max(0f, stT - 2f) * 2.2f, 0f);
            if (Time.frameCount % 2 == 0) L5Fx.Emit(transform.position + new Vector3(Random.Range(-1f, 1f), Random.Range(0.5f, 3f), Random.Range(-0.6f, 0.6f)),
                                                    new Vector3(0f, 2.4f, 0f), Random.Range(0.25f, 0.45f), 1.1f, L4Art.SoulPuff);
            if (!crumbled && stT >= 2f)
            {
                crumbled = true;
                Vector3 p = transform.position + Vector3.up * 0.4f;
                L5Fx.Grains(p, 40, 8f, L4Art.BoneChip, 0.16f);
                L5Fx.Puff(p, 26, 1.8f, 2f, L4Art.DirtPuff, 1.3f);
                for (int i = 0; i < 10; i++) L2Debris.Spawn(p, L4Art.BoneChip, 0.24f, 7f);
                Level4Graveyard.Shake(0.45f);
            }
            if (stT >= 3.6f) Destroy(gameObject);
        }
    }
}

namespace MobControl.Level
{
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  GHOUL LEAPER (user, 28 Nov 2026: three small scary zombies that do something amazing) — the user's Meshy
    //  ghoul (Resources/Level4/Ghoul: Walk / Attack = "Leap and Punch" / Roar = "Zombie Scream" / Death), played by
    //  L8Rig. It claws up out of the ground screaming, scuttles at the squad, then LEAPS in a huge arc over the horde
    //  and slams down in front of the soldiers (shockwave, soldiers lost) and keeps clawing until it is shot down.
    //  It can be shot in mid-air.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L4Ghoul : MonoBehaviour
    {
        private static readonly List<L4Ghoul> s_all = new List<L4Ghoul>();
        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }
        public static int AliveCount { get { int n = 0; foreach (var g in s_all) if (g != null && g.st != St.Dead) n++; return n; } }

        public const string FOLDER = "Level4/Ghoul";
        private enum St { Wait, Rise, Walk, Crouch, Leap, Fight, Dead }
        private const float HIT_HALF_W = 0.55f, LEAP_TIME = 0.95f, LEAP_HEIGHT = 1.7f, CROUCH = 0.4f, PUNCH_PERIOD = 1.5f;
        private const int LEAP_LOST = 3, PUNCH_LOST = 1;

        private St st = St.Wait;
        private L8Rig rig;
        private Transform visual;
        private TextMeshPro hpText;
        private int hp, maxHp, shownHp = -1;
        private float height, speed, stT, walkT, delay, leapDist, flash, nextPunch;
        private Vector3 leapFrom, leapTo;

        public bool IsDead => st == St.Dead;

        public static L4Ghoul Spawn(Transform parent, Vector3 worldPos, int hp, float height, float delay)
        {
            var go = new GameObject("L4_Ghoul");
            go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(worldPos.x, 0f, worldPos.z);
            go.transform.rotation = Quaternion.LookRotation(Vector3.back);
            var g = go.AddComponent<L4Ghoul>();
            g.hp = g.maxHp = Mathf.Max(1, hp);
            g.height = height;
            g.delay = delay;
            g.speed = Random.Range(2.4f, 2.9f);
            g.leapDist = Random.Range(8.5f, 11f);
            g.Build();
            s_all.Add(g);
            return g;
        }

        private void Build()
        {
            visual = new GameObject("Body").transform;
            visual.SetParent(transform, false);
            rig = new L8Rig(visual, FOLDER, height, new Color(0.55f, 0.75f, 0.5f));
            visual.localPosition = Vector3.down * (height * 1.15f);   // buried until it claws its way up
            visual.gameObject.SetActive(false);
            hpText = Level2Arena.Label(transform, new Vector3(0f, height + 0.45f, 0f), new Vector2(1.6f, 0.6f), hp.ToString(),
                                       Color.white, new Color32(90, 20, 10, 255));
            hpText.gameObject.AddComponent<L3FaceCamera>();
            hpText.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            s_all.Remove(this);
            rig?.Dispose();
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var g = s_all[i];
                if (g == null || g.st == St.Dead || g.st == St.Wait) continue;
                Vector3 c = g.transform.position;
                if (Mathf.Abs(c.x - p.x) > HIT_HALF_W) continue;
                if (c.z + 0.5f < p.z || c.z - 0.5f > p.z + step) continue;
                g.TakeDamage(damage);
                return true;
            }
            return false;
        }

        private void TakeDamage(int d)
        {
            hp -= Mathf.Max(1, d);
            flash = 1f;
            if (hp > 0) return;
            hp = 0;
            st = St.Dead;
            stT = 0f;
            if (hpText != null) hpText.gameObject.SetActive(false);
            Vector3 c = transform.position + Vector3.up * height * 0.5f;
            L5Fx.Puff(transform.position + Vector3.up * 0.1f, 8, 0.6f, 1.2f, L4Art.DirtPuff, 0.8f);
            for (int i = 0; i < 6; i++) L2Debris.Spawn(c, new Color(0.45f, 0.55f, 0.4f), 0.16f, 4.5f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieDie(true, transform.position, true);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.12f);
        }

        private void Update()
        {
            var leader = PlayerRunnerController.Instance;
            float dt = Time.deltaTime;
            if (!Level2Arena.Running || leader == null)
            {
                if (st != St.Wait && st != St.Dead) rig.Pose(st == St.Walk ? L8Rig.WALK : L8Rig.ROAR, st == St.Walk ? walkT : stT, 0f);
                return;
            }
            stT += dt;
            flash = Mathf.MoveTowards(flash, 0f, dt * 6f);
            rig.Tint(Color.Lerp(Color.white, new Color(1.8f, 1.8f, 1.8f), flash));
            if (hpText != null && hp != shownHp) { shownHp = hp; hpText.text = hp.ToString(); }
            Vector3 lp = leader.transform.position;
            Vector3 p = transform.position;

            switch (st)
            {
                case St.Wait:
                    if (stT < delay) return;
                    st = St.Rise; stT = 0f;
                    visual.gameObject.SetActive(true);
                    hpText.gameObject.SetActive(true);
                    MobControl.Audio.ZombieSoundManager.Instance?.PlayRoar(p, 0.7f);
                    break;

                case St.Rise:
                {
                    // claws up out of the earth, then screams
                    float k = Mathf.Clamp01(stT / 0.9f);
                    visual.localPosition = Vector3.down * (height * 1.15f) * (1f - k) * (1f - k);
                    if (Time.frameCount % 3 == 0 && k < 1f) L5Fx.Puff(p + Vector3.up * 0.1f, 2, 0.4f, 1.2f, L4Art.DirtPuff, 0.6f);
                    rig.Pose(L8Rig.ROAR, stT, dt);
                    if (stT >= 0.9f + Mathf.Min(1.6f, rig.Length(L8Rig.ROAR) * 0.8f)) { st = St.Walk; stT = 0f; visual.localPosition = Vector3.zero; }
                    break;
                }

                case St.Walk:
                {
                    Vector3 spot = new Vector3(Mathf.Clamp(lp.x, -1.6f, 1.6f), 0f, lp.z);
                    float dz = p.z - lp.z;
                    float sp = speed * (dz > 16f ? 1.7f : 1f);
                    Vector3 to = spot - p; to.y = 0f;
                    p += Vector3.ClampMagnitude(to, sp * dt);
                    transform.position = p;
                    Face(lp, dt);
                    walkT += dt * Mathf.Clamp(sp * rig.Length(L8Rig.WALK) / Mathf.Max(0.3f, rig.StrideM), 0.8f, 2.2f);
                    rig.Pose(L8Rig.WALK, walkT, dt);
                    if (dz <= leapDist) { st = St.Crouch; stT = 0f; }
                    break;
                }

                case St.Crouch:
                    // winds up: the first frames of the leap clip (it crouches low)
                    rig.Pose(L8Rig.ATTACK, stT * 0.4f, dt);
                    Face(lp, dt);
                    if (stT >= CROUCH)
                    {
                        st = St.Leap; stT = 0f;
                        leapFrom = transform.position;
                        leapTo = new Vector3(Mathf.Clamp(lp.x + Random.Range(-0.5f, 0.5f), -1.8f, 1.8f), 0f, lp.z + 1.25f);
                        L5Fx.Puff(leapFrom + Vector3.up * 0.1f, 6, 0.5f, 1.4f, L4Art.DirtPuff, 0.7f);
                        MobControl.Audio.ZombieSoundManager.Instance?.PlayRoar(leapFrom, 0.55f);
                    }
                    break;

                case St.Leap:
                {
                    // the huge arc over the horde, the punch lands with it
                    float k = Mathf.Clamp01(stT / LEAP_TIME);
                    Vector3 to = new Vector3(leapTo.x, 0f, leader.transform.position.z + 1.25f);   // tracks the squad
                    Vector3 q = Vector3.Lerp(leapFrom, to, k);
                    q.y = Mathf.Sin(k * Mathf.PI) * LEAP_HEIGHT;
                    transform.position = q;
                    Face(lp, dt);
                    float clip = rig.Length(L8Rig.ATTACK);
                    rig.Pose(L8Rig.ATTACK, clip * 0.15f + k * (clip * rig.ImpactFrac - clip * 0.15f), dt);
                    if (k >= 1f)
                    {
                        transform.position = new Vector3(q.x, 0f, q.z);
                        st = St.Fight; stT = 0f; nextPunch = PUNCH_PERIOD;
                        // SLAM: shockwave in front of the squad
                        L5Fx.Puff(transform.position + Vector3.up * 0.08f, 14, 0.9f, 1.4f, L4Art.DirtPuff, 0.8f);
                        Level3Bridge.HurtTeam(LEAP_LOST, new Vector3(lp.x, 0f, lp.z + 0.6f), 0.25f);
                        MobControl.Audio.ZombieSoundManager.Instance?.PlayLand(0.9f);
                        Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.25f);
                    }
                    break;
                }

                case St.Fight:
                {
                    // stays on the squad and claws until it is shot down
                    p.x = Mathf.MoveTowards(p.x, Mathf.Clamp(lp.x, -1.8f, 1.8f), 1.2f * dt);
                    p.z = Mathf.MoveTowards(p.z, lp.z + 1.25f, 2f * dt);
                    transform.position = p;
                    Face(lp, dt);
                    nextPunch -= dt;
                    float clip = rig.Length(L8Rig.ATTACK), hitAt = clip * rig.ImpactFrac;
                    float since = PUNCH_PERIOD - nextPunch;
                    rig.Pose(L8Rig.ATTACK, Mathf.Clamp(since, 0f, clip), dt);
                    if (nextPunch <= PUNCH_PERIOD - hitAt && nextPunch + dt > PUNCH_PERIOD - hitAt)
                    {
                        Level3Bridge.HurtTeam(PUNCH_LOST, new Vector3(lp.x, 0f, lp.z + 0.5f), 0.15f);
                        MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieAttack(lp);
                    }
                    if (nextPunch <= 0f) nextPunch = PUNCH_PERIOD;
                    break;
                }

                case St.Dead:
                    rig.Pose(L8Rig.DEATH, stT, dt);
                    if (transform.position.y > 0f) transform.position = new Vector3(p.x, Mathf.MoveTowards(p.y, 0f, 9f * dt), p.z);
                    if (stT > 2.2f) visual.localPosition += Vector3.down * dt * 1.2f;
                    if (stT > 3.4f) Destroy(gameObject);
                    break;
            }
        }

        private void Face(Vector3 lp, float dt)
        {
            Vector3 look = lp - transform.position; look.y = 0f;
            if (look.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(look), 300f * dt);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  CASTLE GATE (user: the crypt looked bad — a castle front instead). The user's Meshy castle facade
    //  (Resources/Level4/CastleFront) stands at the far end of the road from the start; its archway is barred by a
    //  heavy Meshy door (Resources/Level4/CastleDoor) with an HP number. Shot down, the door bursts into planks and
    //  the Grave Lord walks out of the gateway. Falls back to the old mausoleum if the models are missing.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L4Castle : MonoBehaviour
    {
        private static readonly List<L4Castle> s_all = new List<L4Castle>();
        public static void ClearAll() { s_all.Clear(); }

        // facade size and where its archway is (fractions of the facade, measured on the Meshy model)
        public const float WIDTH = 13f;
        // measured on the model (28 Nov 2026): the arch is ~19 % of the width, ~36 % of the height, and the gatehouse
        // wall it sits in is the very front of the model (the round towers stand a little behind it)
        public static float ArchCenterX = 0f, ArchWidthFrac = 0.19f, ArchHeightFrac = 0.36f, ArchFrontFrac = 0.94f;

        private int hp, maxHp, shownHp = -1;
        private bool armed, broken;
        private Transform door;
        private TextMeshPro hpText;
        private float doorW, doorH, doorZ, wobble;

        public bool IsBroken => broken;
        /// <summary>World Z of the doorway (where the boss steps out).</summary>
        public float DoorZ => transform.position.z + doorZ;

        public static L4Castle Build(Transform parent, Vector3 localPos)
        {
            var go = new GameObject("L4_Castle");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var c = go.AddComponent<L4Castle>();
            c.BuildArt();
            s_all.Add(c);
            return c;
        }

        private void BuildArt()
        {
            // Meshy fronts face +Z: turned round to face the squad (like Level 8's citadel gate)
            var front = L6Art.Place("Level4/CastleFront/CastleFront", transform, Vector3.zero, WIDTH, 180f, true, false);
            float depth;
            if (front != null)
            {
                Bounds b = Bounds(front);
                float h = b.size.y;
                depth = b.size.z;
                doorW = WIDTH * ArchWidthFrac;
                doorH = h * ArchHeightFrac;
                doorZ = transform.InverseTransformPoint(new Vector3(0f, 0f, b.min.z + depth * (1f - ArchFrontFrac))).z - 0.15f;
            }
            else
            {
                // fallback: the old mausoleum (the door is its glowing doorway)
                L4Art.Mausoleum(transform, new Vector3(0f, 0f, 2.6f), 1.55f, 0f, false);
                doorW = 2.2f; doorH = 3.2f; doorZ = 0.5f;
            }
            door = new GameObject("Door").transform;
            door.SetParent(transform, false);
            door.localPosition = new Vector3(ArchCenterX * WIDTH, 0f, doorZ);
            // the door model has its own frame + lintel: a little wider / taller than the opening so it covers it
            var d = L6Art.Place("Level4/CastleDoor/CastleDoor", door, Vector3.zero, doorW * 1.3f, 180f, true, false);
            if (d != null)
            {
                Bounds db = Bounds(d);
                if (db.size.y > 0.01f) d.transform.localScale = new Vector3(1f, doorH * 1.12f / db.size.y, 1f);
            }
            else
            {
                L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cube, door, "Planks", new Vector3(0f, doorH * 0.5f, 0f), new Vector3(doorW, doorH, 0.25f), L4Art.Wood));
                for (int i = 0; i < 3; i++)
                    L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cube, door, "Band", new Vector3(0f, doorH * (0.2f + 0.3f * i), -0.14f), new Vector3(doorW * 1.02f, 0.12f, 0.05f), L4Art.Iron));
            }
            hpText = Level2Arena.Label(door, new Vector3(0f, doorH + 0.6f, -0.3f), new Vector2(2.4f, 0.9f), "", Color.white, new Color32(20, 20, 24, 255));
            hpText.gameObject.AddComponent<L3FaceCamera>();
            hpText.gameObject.SetActive(false);
        }

        private Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.one);
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        /// <summary>The door can be shot from now on (shows its HP).</summary>
        public void Arm(int hitPoints)
        {
            hp = maxHp = Mathf.Max(1, hitPoints);
            armed = true;
            if (hpText != null) { hpText.gameObject.SetActive(true); hpText.text = hp.ToString(); }
        }

        private void OnDestroy() { s_all.Remove(this); }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var c = s_all[i];
                if (c == null || !c.armed || c.broken || c.door == null) continue;
                Vector3 dp = c.door.position;
                if (Mathf.Abs(p.x - dp.x) > c.doorW * 0.5f) continue;
                if (dp.z + 0.6f < p.z || dp.z - 0.6f > p.z + step) continue;
                c.hp -= Mathf.Max(1, damage);
                c.wobble = 1f;
                if (c.hp <= 0) c.Break();
                return true;
            }
            return false;
        }

        private void Break()
        {
            hp = 0;
            broken = true;
            if (hpText != null) hpText.gameObject.SetActive(false);
            Vector3 c = door.position + Vector3.up * doorH * 0.5f;
            for (int i = 0; i < 22; i++)
                L2Debris.Spawn(c + new Vector3(Random.Range(-doorW * 0.4f, doorW * 0.4f), Random.Range(-doorH * 0.4f, doorH * 0.4f), 0f),
                               new Color(0.4f, 0.26f, 0.15f), Random.Range(0.18f, 0.34f), 6.5f);
            L5Fx.Puff(door.position + Vector3.up * 0.2f, 14, doorW * 0.5f, 1.6f, L4Art.DirtPuff, 1.1f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(c);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.35f);
            door.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (door == null || broken) return;
            if (hpText != null && hp != shownHp && armed) { shownHp = hp; hpText.text = hp.ToString(); }
            wobble = Mathf.MoveTowards(wobble, 0f, Time.deltaTime * 6f);
            door.localRotation = Quaternion.Euler(-4f * wobble * Mathf.Sin(Time.time * 60f), 0f, 0f);   // shudders as it is hit
        }
    }
}
