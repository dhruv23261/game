using System.Collections.Generic;
using UnityEngine;
using TMPro;
using MobControl.Combat;
using MobControl.Crowd;

namespace MobControl.Level
{
    /// <summary>
    /// World 2, Level 9 "OCEAN BRIDGE" (content level 10) gameplay pieces, played like the user's ocean-bridge image:
    ///   LEFT   a concrete block with an HP number and THREE monsters on top (J9Altar). Shoot it to 0 and they leap down
    ///          and fight for the squad (J9Guardian: punches, the big one fires shoulder rockets, they wrestle the boss).
    ///   MIDDLE the red army marching down the bridge, later the boss.
    ///   RIGHT  a long column of "+1" tiles rolling in, with "LV+1" gun pickups between them.
    /// Bridge art: Level9Ocean.cs. Routine: Crowd/ZombieRoadWaveSpawner.Level9Jungle.cs. (BuildBridge below = old jungle version, unused.)
    /// </summary>
    public static class Level9Temple
    {
        public const float LANE_X = 3.2f;                        // the "+1" column
        public const float ALTAR_X = -2.8f;                      // the guardian's altar
        public const float ARMY_MIN_X = -1.25f, ARMY_MAX_X = 1.95f;
        public const int ARMY_COLS = 6;                          // wider red lane: 6 abreast (7 overran the squad in 5 s)
        public const float DECK_HALF = 3.35f;

        public static void ClearAll()
        {
            J9Altar.ClearAll();
            J9Guardian.ClearAll();
            J9Rocket.ClearAll();
            J9LevelUp.ClearAll();
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            if (!Level9Jungle.IsActive) return false;
            return J9Altar.TryBulletHit(p, step, damage);
        }

        // ───────────────────────── the bridge ─────────────────────────

        private static Material s_deck, s_water, s_lily, s_gold, s_plate;
        public static Material Gold => s_gold != null ? s_gold : (s_gold = Level2Arena.Lit("M_J9_Gold", new Color(1f, 0.76f, 0.22f), 0.75f, 0.85f));
        private static Material Plate => s_plate != null ? s_plate : (s_plate = Level2Arena.Lit("M_J9_Plate", new Color(0.16f, 0.15f, 0.14f), 0.2f));
        private static Material Water => s_water != null ? s_water : (s_water = Level2Arena.Lit("M_J9_Water", new Color(0.07f, 0.24f, 0.25f), 0.93f, 0.1f));
        private static Material Lily => s_lily != null ? s_lily : (s_lily = Level2Arena.Lit("M_J9_Lily", new Color(0.3f, 0.6f, 0.2f), 0.2f));
        private static Material Deck
        {
            get
            {
                if (s_deck != null) return s_deck;
                s_deck = Level2Arena.Lit("M_J9_Deck", Color.white, 0.12f);
                s_deck.mainTexture = BuildSlabTexture();
                return s_deck;
            }
        }

        /// <summary>Stone bridge from course z <paramref name="z0"/> to <paramref name="z1"/>: slab deck, mossy side walls
        /// with posts, swamp water both sides with lily pads, the temple gate at the far end.</summary>
        public static void BuildBridge(Transform course, float z0, float z1, float gateZ)
        {
            var root = new GameObject("J9_Bridge").transform;
            root.SetParent(course, false);
            float len = z1 - z0, mid = (z0 + z1) * 0.5f;
            var deck = J9Art.Box(root, "Deck", new Vector3(0f, -0.035f, mid), new Vector3(DECK_HALF * 2f, 0.1f, len), Deck, false);
            deck.GetComponent<Renderer>().receiveShadows = true;
            Deck.mainTextureScale = new Vector2(2f, len / 3.35f);
            for (int s = -1; s <= 1; s += 2)
            {
                J9Art.Box(root, "Wall", new Vector3(s * (DECK_HALF + 0.17f), 0.2f, mid), new Vector3(0.34f, 0.5f, len), J9Art.Stone, true);
                J9Art.Box(root, "WallMoss", new Vector3(s * (DECK_HALF + 0.17f), 0.47f, mid), new Vector3(0.38f, 0.07f, len), J9Art.StoneMoss, false);
                // the water: a wide dark swamp right up to the bridge (the jungle trees stand in it)
                J9Art.Box(root, "Water", new Vector3(s * (DECK_HALF + 0.35f + 7f), -0.015f, mid), new Vector3(14f, 0.06f, len + 30f), Water, false);
                J9Art.Box(root, "Footing", new Vector3(s * (DECK_HALF + 0.42f), -0.2f, mid), new Vector3(0.5f, 0.4f, len), J9Art.StoneMoss, false);
                for (float z = z0 + 2f; z < z1; z += 4.5f)
                {
                    J9Art.Box(root, "Post", new Vector3(s * (DECK_HALF + 0.17f), 0.5f, z), new Vector3(0.52f, 1.0f, 0.52f), J9Art.Stone, true);
                    J9Art.Box(root, "PostCap", new Vector3(s * (DECK_HALF + 0.17f), 1.04f, z), new Vector3(0.62f, 0.12f, 0.62f), J9Art.StoneMoss, false);
                }
                for (int i = 0; i < 14; i++)
                {
                    float x = s * (DECK_HALF + 1.1f + ((i * 37) % 23) * 0.27f);
                    float z = z0 + ((i * 53 + (s > 0 ? 11 : 0)) % 97) / 97f * len;
                    float r = 0.35f + 0.12f * (i % 3);
                    J9Art.Prim(PrimitiveType.Cylinder, root, "Lily", new Vector3(x, 0.02f, z), new Vector3(r, 0.01f, r), Lily);
                }
            }
            J9Art.TempleGate(course, new Vector3(0f, 0f, gateZ));
        }

        /// <summary>Big square stone slabs with dark joints and a little moss in the cracks.</summary>
        private static Texture2D BuildSlabTexture()
        {
            const int N = 256;
            var tex = new Texture2D(N, N, TextureFormat.RGB24, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "J9_Slabs" };
            var px = new Color32[N * N];
            var rnd = new System.Random(919);
            float[] tone = new float[4];
            for (int i = 0; i < 4; i++) tone[i] = 0.9f + (float)rnd.NextDouble() * 0.16f;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int cx = x / (N / 2), cy = y / (N / 2);
                    int lx = x % (N / 2), ly = y % (N / 2);
                    float n = Mathf.PerlinNoise(x * 0.05f, y * 0.05f) * 0.5f + Mathf.PerlinNoise(x * 0.21f, y * 0.21f) * 0.25f;
                    float k = tone[cy * 2 + cx] * (0.8f + 0.25f * n);
                    Color c = new Color(0.56f * k, 0.55f * k, 0.48f * k);
                    int edge = Mathf.Min(Mathf.Min(lx, N / 2 - 1 - lx), Mathf.Min(ly, N / 2 - 1 - ly));
                    if (edge < 3) c *= 0.45f;
                    else if (edge < 6)
                    {
                        float moss = Mathf.PerlinNoise(x * 0.12f + 3f, y * 0.12f) ;
                        if (moss > 0.55f) c = Color.Lerp(c, new Color(0.25f, 0.4f, 0.16f), 0.7f);
                        else c *= 0.8f;
                    }
                    px[y * N + x] = c;
                }
            tex.SetPixels32(px);
            tex.Apply(true);
            return tex;
        }

        /// <summary>Gold flakes off the statue / pickups.</summary>
        public static readonly Color GoldBit = new Color(1f, 0.8f, 0.25f, 1f);

        internal static Material PlateMat => Plate;
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  THE PODIUM: a concrete block with an HP number and hazard stripes; three monsters stand on top
    //  (user's ocean-bridge image). Shoot it to 0 and all three leap down and fight for the squad.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class J9Altar : MonoBehaviour
    {
        private static readonly List<J9Altar> s_all = new List<J9Altar>();
        public static void ClearAll() => s_all.Clear();

        /// <summary>The user's Meshy monsters (Models/Generated/Level9) once rigged into these Resources folders
        /// (Walk/Attack/Roar/Death.fbx + Body_Mat0); until then, project stand-ins are used.</summary>
        private struct Monster
        {
            public string folder, label;
            public float height, damageMul, guardX, guardZ;
            public Vector3 pos;
            public bool rockets;
            public Color tint;
        }

        private const float HIT_HALF_W = 1.3f, HIT_DEPTH = 1.3f, TOP_Y = 1.4f;

        private int hp, maxHp, shownHp = -1, chunkStep, stage;
        private int[] stageHp;
        // user (3 Dec): the wall frees ONE ally per HP stage — the small red one first, then the iron one, then the big brute
        private static readonly int[] ReleaseOrder = { 2, 1, 0 };
        private static readonly float[] StageShare = { 0.18f, 0.32f, 0.5f };   // the first ally comes quickly
        private float shownHpF = -1f, pop, flash, sinkT, chipT, jitter;
        private bool broken;
        private Transform art;
        private TextMeshPro hpText;
        private Monster[] monsters;
        private Transform[] statues;
        private L8Rig[] rigs;
        private float guardianDamage;

        public bool Broken => broken;
        public float HpRatio => maxHp > 0 ? Mathf.Max(0, hp) / (float)maxHp : 0f;

        private static readonly Color Chip = new Color(0.72f, 0.73f, 0.77f, 1f);

        private static string Pick(string meshy, string standIn) => Resources.Load<GameObject>(meshy + "/Walk") != null ? meshy : standIn;

        /// <summary><paramref name="punchDamage"/>: what one punch of the biggest monster does to the boss once free.</summary>
        public static J9Altar Build(Transform parent, Vector3 localPos, int hp, float statueHeight, float punchDamage)
        {
            var go = new GameObject("J9_Podium");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var a = go.AddComponent<J9Altar>();
            int total = Mathf.Max(3, hp);
            a.stageHp = new int[3];
            for (int s = 0; s < 3; s++) a.stageHp[s] = Mathf.Max(1, Mathf.RoundToInt(total * StageShare[s]));
            a.maxHp = a.hp = a.stageHp[0];
            a.guardianDamage = punchDamage;
            string big = Pick("Level9/BossBrute", "Level9/JungleTitan");
            a.monsters = new[]
            {
                // big armored brute at the back, grey iron brute in the middle, small red mutant in front (like the image)
                new Monster { folder = big, label = "BRUTE", height = statueHeight, damageMul = 1f, pos = new Vector3(0.2f, TOP_Y, 0.55f),
                              guardX = 0.15f, guardZ = 9.5f, rockets = big == "Level9/JungleTitan", tint = new Color(0.45f, 0.6f, 1f) },
                new Monster { folder = "Level9/BossArmored", label = "IRON", height = statueHeight * 0.78f, damageMul = 0.65f, pos = new Vector3(-0.55f, TOP_Y, -0.05f),
                              guardX = -0.55f, guardZ = 8f, tint = new Color(0.78f, 0.8f, 0.88f) },
                new Monster { folder = Pick("Level9/BossMutantRed", "Level8/Demon"), label = "MUTANT", height = statueHeight * 0.58f, damageMul = 0.5f, pos = new Vector3(0.5f, TOP_Y, -0.65f),
                              guardX = 0.9f, guardZ = 7f, tint = new Color(1f, 0.45f, 0.35f) },
            };
            a.BuildArt();
            s_all.Add(a);
            return a;
        }

        public static void Prewarm(float statueHeight)
        {
            L8Rig.Prewarm(Pick("Level9/BossBrute", "Level9/JungleTitan"), statueHeight);
            L8Rig.Prewarm("Level9/BossArmored", statueHeight * 0.78f);
            L8Rig.Prewarm(Pick("Level9/BossMutantRed", "Level8/Demon"), statueHeight * 0.58f);
        }

        private void BuildArt()
        {
            art = new GameObject("Art").transform;
            art.SetParent(transform, false);
            // the concrete block, two corner pillars with orange lamps, hazard stripes along the bottom
            J9Art.Box(art, "Block", new Vector3(0f, 0.7f, 0f), new Vector3(2.5f, 1.4f, 2.5f), Level9Ocean.Wall, true);
            J9Art.Box(art, "TopLip", new Vector3(0f, 1.42f, 0f), new Vector3(2.6f, 0.06f, 2.6f), Level9Ocean.Lamp, false);
            for (int s = -1; s <= 1; s += 2)
            {
                J9Art.Box(art, "Pillar", new Vector3(s * 1.2f, 0.95f, -1.15f), new Vector3(0.36f, 1.9f, 0.36f), Level9Ocean.Lamp, true);
                J9Art.Box(art, "PillarLamp", new Vector3(s * 1.2f, 1.94f, -1.15f), new Vector3(0.3f, 0.12f, 0.3f), Level9Ocean.LampGlow, false);
                J9Art.Box(art, "PillarFace", new Vector3(s * 1.2f, 1.75f, -1.34f), new Vector3(0.22f, 0.18f, 0.02f), Level9Ocean.LampGlow, false);
            }
            var hz = J9Art.Box(art, "Hazard", new Vector3(0f, 0.2f, -1.26f), new Vector3(2.04f, 0.3f, 0.02f), Level9Ocean.Hazard, false);
            hz.GetComponent<Renderer>().sharedMaterial.mainTextureScale = new Vector2(2f, 1f);
            // the big number on the front, white with a black outline like the image
            hpText = Level2Arena.Label(transform, new Vector3(0f, 0.85f, -1.28f), new Vector2(2.0f, 0.85f), maxHp.ToString(), Color.white, new Color32(15, 15, 15, 255));

            statues = new Transform[monsters.Length];
            rigs = new L8Rig[monsters.Length];
            for (int i = 0; i < monsters.Length; i++)
            {
                var m = monsters[i];
                var st = new GameObject("Monster_" + m.label).transform;
                st.SetParent(transform, false);
                st.localPosition = m.pos;
                st.localRotation = Quaternion.Euler(0f, 180f + (i - 1) * 12f, 0f);   // they face the squad, menacing
                var rig = new L8Rig(st, m.folder, m.height, m.tint);
                rig.Pose(L8Rig.ROAR, rig.Length(L8Rig.ROAR) * (0.3f + 0.1f * i), 10f);
                statues[i] = st;
                rigs[i] = rig;
            }
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var a = s_all[i];
                if (a == null || a.broken) continue;
                Vector3 c = a.transform.position;
                if (Mathf.Abs(p.x - c.x) > HIT_HALF_W) continue;
                if (c.z - HIT_DEPTH > p.z + step || c.z + HIT_DEPTH < p.z) continue;
                BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.5f, 1.2f), c.z - 1.28f));
                a.TakeDamage(Mathf.Max(1, damage));
                return true;
            }
            return false;
        }

        private void OnDestroy()
        {
            s_all.Remove(this);
            if (rigs != null) for (int i = 0; i < rigs.Length; i++) rigs[i]?.Dispose();
        }

        private void TakeDamage(int d)
        {
            if (broken) return;
            hp -= d;
            pop = Mathf.Min(1f, pop + 0.2f);
            flash = Mathf.Min(1f, flash + 0.35f);
            if (chipT <= 0f)
            {
                chipT = 0.08f;
                L5Fx.Grains(transform.position + new Vector3(Random.Range(-1f, 1f), Random.Range(0.3f, 1.3f), -1.3f), 3, 2.4f, Chip, 0.08f);
            }
            int quarter = Mathf.FloorToInt((1f - HpRatio) * 4f);
            if (quarter > chunkStep && hp > 0)
            {
                chunkStep = quarter;
                Vector3 at = transform.position + new Vector3(0f, 1f, -1.2f);
                for (int i = 0; i < 6; i++) L2Debris.Spawn(at + Random.insideUnitSphere * 0.6f, Chip, Random.Range(0.12f, 0.24f), 5f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayLand(0.55f);
                Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.12f);
            }
            if (hp <= 0) ReleaseNext();
        }

        /// <summary>This stage's HP is gone: the next monster bursts out and charges; the number resets for the next one.</summary>
        private void ReleaseNext()
        {
            if (monsters == null || statues == null || rigs == null) { Break(); return; }
            int i = ReleaseOrder[Mathf.Clamp(stage, 0, 2)];
            stage++;
            if (statues[i] != null && rigs[i] != null)
            {
                var m = monsters[i];
                Vector3 at = statues[i].position + Vector3.up * m.height * 0.5f;
                L5Fx.Puff(at, 14, 1.4f, 1.3f, new Color(0.75f, 0.76f, 0.8f, 0.8f), 1.0f);
                for (int k = 0; k < 8; k++) L2Debris.Spawn(transform.position + new Vector3(Random.Range(-1f, 1f), 1.2f, Random.Range(-1f, 1f)), Chip, Random.Range(0.14f, 0.28f), 5f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(at);
                Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.25f);
                statues[i].SetParent(transform.parent, true);
                J9Guardian.Awaken(transform.parent, statues[i], rigs[i], m.height, guardianDamage * m.damageMul,
                                  m.guardX, m.guardZ, m.label, m.rockets, 0f);
                rigs[i] = null;
                statues[i] = null;
            }
            MobControl.UI.ZombieRunnerUIManager.Instance?.ShowMultiplierPop(stage >= 3 ? "LAST ALLY FREED!" : "ALLY FREED! " + stage + "/3");
            if (stage >= 3) { Break(); return; }
            maxHp = hp = stageHp[stage];
            shownHpF = -1f;
            chunkStep = 0;
            pop = 1f;
        }

        private void Break()
        {
            if (monsters == null || statues == null || rigs == null) { broken = true; Destroy(gameObject); return; }   // script reload during Play mode
            hp = 0;
            broken = true;
            if (hpText != null) hpText.gameObject.SetActive(false);
            Vector3 c = transform.position + Vector3.up * 1f;
            L2Explosion.Spawn(c, 2.4f, true);
            for (int i = 0; i < 20; i++)
                L2Debris.Spawn(c + new Vector3(Random.Range(-1f, 1f), Random.Range(0f, 0.6f), Random.Range(-1f, 1f)),
                               i % 4 == 0 ? new Color(0.95f, 0.7f, 0.15f) : Chip, Random.Range(0.18f, 0.35f), 6f);
            L5Fx.Puff(transform.position + Vector3.up * 0.3f, 14, 1.6f, 1.4f, new Color(0.7f, 0.7f, 0.72f, 0.8f), 1.2f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(c);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.4f);
            // any monster still on it (never normally: one leaves per stage) goes too
            for (int i = 0; i < monsters.Length; i++)
            {
                var m = monsters[i];
                if (statues[i] == null || rigs[i] == null) continue;
                statues[i].SetParent(transform.parent, true);
                J9Guardian.Awaken(transform.parent, statues[i], rigs[i], m.height, guardianDamage * m.damageMul,
                                  m.guardX, m.guardZ, m.label, m.rockets, i * 0.35f);
                rigs[i] = null;
                statues[i] = null;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            chipT -= dt;
            if (broken)
            {
                // the block crumbles and sinks through the deck
                sinkT += dt;
                if (art != null) art.localPosition = new Vector3(0f, -Mathf.Min(1.8f, sinkT * sinkT * 0.9f), 0f);
                if (sinkT > 2.2f) Destroy(gameObject);
                return;
            }
            if (shownHpF < 0f) shownHpF = maxHp;
            float gap = shownHpF - hp;
            if (gap > 0f) shownHpF = Mathf.Max(hp, shownHpF - Mathf.Max(gap * 8f, maxHp * 0.25f) * dt);
            int show = Mathf.CeilToInt(shownHpF - 0.001f);
            if (hpText != null && show != shownHp) { shownHp = show; hpText.text = Mathf.Max(0, show).ToString(); }
            pop = Mathf.MoveTowards(pop, 0f, dt * 4f);
            flash = Mathf.MoveTowards(flash, 0f, dt * 5f);
            if (hpText != null) hpText.transform.localScale = Vector3.one * (1f + 0.25f * pop);
            // they get restless as the number drops
            float k = HpRatio;
            jitter = Mathf.MoveTowards(jitter, (1f - k) * (1f - k), dt);
            float j = jitter * 2.2f;
            if (rigs == null || statues == null) return;   // script reload during Play mode
            for (int i = 0; i < rigs.Length; i++)
            {
                if (rigs[i] == null || statues[i] == null) continue;
                rigs[i].Tint(Color.Lerp(Color.white, new Color(1.9f, 1.9f, 1.9f), flash * 0.35f));
                statues[i].localRotation = Quaternion.Euler(Random.Range(-j, j), 180f + (i - 1) * 12f + Random.Range(-j, j), Random.Range(-j, j));
            }
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  THE GUARDIAN: freed from the altar, fights for the squad
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class J9Guardian : MonoBehaviour
    {
        private static readonly List<J9Guardian> s_list = new List<J9Guardian>();
        public static bool Alive
        {
            get { for (int i = 0; i < s_list.Count; i++) if (s_list[i] != null && s_list[i].st != St.Fall) return true; return false; }
        }

        public static void ClearAll()
        {
            for (int i = s_list.Count - 1; i >= 0; i--) if (s_list[i] != null) Destroy(s_list[i].gameObject);
            s_list.Clear();
        }

        private enum St { Wake, Leap, Roar, Fight, Fall, Charge, Exit }
        // user (3 Dec): a freed ally RUNS straight up the red lane killing a whole row, then wraps up and leaves
        private const float CHARGE_SPEED = 6.5f, CHARGE_TIME = 3.6f, CHARGE_REACH = 1.75f, EXIT_TIME = 1.1f;
        private float chargeT, killT, dustT;
        private bool bossHit, splashed;
        private Vector3 exitFrom, exitTo;
        private const float ATTACK_PERIOD = 1.45f, REACH = 2.3f, ROCKET_PERIOD = 2.8f, MAX_HP = 100f;
        private const float BOSS_DRAIN = 100f / 15f;   // wrestling the boss: about 15 s of hold

        private St st;
        private L8Rig rig;
        private Transform body, hud, barFill;
        private float height, stT, walkT, attackT = -1f, rocketT = 1.2f, hp = MAX_HP, punchDamage, moveSpeed;
        private bool hitDone, rockets;
        private float guardX, guardZ;
        private string label;
        private Vector3 leapFrom, leapTo;
        private Quaternion bodyFrom;
        private static Material s_barBack, s_barFill;

        /// <param name="delay">Seconds it stays on the podium before waking (the three jump one after the other).</param>
        public static J9Guardian Awaken(Transform parent, Transform statue, L8Rig rig, float height, float punchDamage,
                                        float guardX, float guardZ, string label, bool rockets, float delay)
        {
            var go = new GameObject("J9_Guardian");
            go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(statue.position.x, 0f, statue.position.z);
            go.transform.rotation = Quaternion.identity;   // faces up the bridge, at the enemy
            var g = go.AddComponent<J9Guardian>();
            s_list.Add(g);
            g.guardX = guardX;
            g.guardZ = guardZ;
            g.label = label;
            g.rockets = rockets;
            g.stT = -delay;
            g.rig = rig;
            g.height = height;
            g.punchDamage = punchDamage;
            g.body = statue;
            statue.SetParent(go.transform, true);
            g.bodyFrom = statue.localRotation;
            g.leapFrom = statue.localPosition;
            g.BuildHud();
            MobControl.Audio.ZombieSoundManager.Instance?.PlayRoar(statue.position, 0.8f);
            return g;
        }

        private void BuildHud()
        {
            if (s_barBack == null) s_barBack = Level2Arena.Unlit("M_J9_GBarBack", new Color(0.03f, 0.06f, 0.12f, 0.85f));
            if (s_barFill == null) s_barFill = Level2Arena.Unlit("M_J9_GBarFill", new Color(0.25f, 0.65f, 1f, 1f));
            hud = new GameObject("Hud").transform;
            hud.SetParent(transform, false);
            hud.localPosition = new Vector3(0f, height + 0.5f, 0f);
            L5Art.NoShadow(Level2Arena.Box(hud, "BarBack", new Vector3(0f, 0f, 0.01f), new Vector3(1.9f, 0.18f, 0.02f), s_barBack));
            var f = Level2Arena.Box(hud, "BarFill", Vector3.zero, new Vector3(1.85f, 0.13f, 0.02f), s_barFill);
            L5Art.NoShadow(f);
            barFill = f.transform;
            Level2Arena.Label(hud, new Vector3(0f, 0.32f, 0f), new Vector2(2.4f, 0.4f), label, new Color(0.6f, 0.85f, 1f), new Color32(0, 20, 60, 255));
            hud.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            rig?.Dispose();
            s_list.Remove(this);
        }

        private static float LeaderZ => Level2Arena.LeaderZ;

        private void Update()
        {
            // a script reload during Play mode drops the (non-serialized) rig: nothing left to animate
            if (rig == null || body == null) { Destroy(gameObject); return; }
            float dt = Time.deltaTime;
            if (!Level2Arena.Running) dt = 0f;
            stT += dt;
            if (hud != null && hud.gameObject.activeSelf)
            {
                Level2Arena.FaceCamera(hud);
                float k = Mathf.Clamp01(hp / MAX_HP);
                barFill.localScale = new Vector3(1.85f * k, 0.13f, 0.02f);
                barFill.localPosition = new Vector3(-1.85f * (1f - k) * 0.5f, 0f, -0.01f);
            }
            switch (st)
            {
                case St.Wake: Wake(dt); break;
                case St.Leap: Leap(dt); break;
                case St.Roar: Roar(dt); break;
                case St.Fight: Fight(dt); break;
                case St.Fall: Fall(dt); break;
                case St.Charge: Charge(dt); break;
                case St.Exit: Exit(dt); break;
            }
        }

        // it shakes free on the crumbling podium
        private void Wake(float dt)
        {
            if (stT < 0f) return;
            float k = Mathf.Clamp01(stT / 0.9f);
            rig.Tint(Color.Lerp(Color.white, new Color(1.8f, 1.8f, 1.8f), Mathf.PingPong(stT * 8f, 1f) * 0.4f));
            float j = 4f * (1f - k);
            body.localRotation = bodyFrom * Quaternion.Euler(Random.Range(-j, j), 0f, Random.Range(-j, j));
            rig.Pose(L8Rig.ROAR, Mathf.Lerp(rig.Length(L8Rig.ROAR) * 0.42f, rig.Length(L8Rig.ROAR) * 0.6f, k), dt);
            if (stT >= 0.9f)
            {
                L5Fx.Grains(body.position + Vector3.up * height * 0.5f, 20, 4f, new Color(0.72f, 0.73f, 0.77f, 1f), 0.12f);
                rig.Tint(Color.white);
                st = St.Leap; stT = 0f;
                leapFrom = body.localPosition;
                float lx = guardX - transform.position.x;
                leapTo = new Vector3(lx, 0f, (LeaderZ + guardZ) - transform.position.z);
            }
        }

        // a big jump off the altar into the army's lane
        private void Leap(float dt)
        {
            const float DUR = 0.75f;
            float k = Mathf.Clamp01(stT / DUR);
            Vector3 p = Vector3.Lerp(leapFrom, leapTo, k);
            p.y += 4f * 2.6f * k * (1f - k);
            body.localPosition = p;
            body.localRotation = Quaternion.Slerp(bodyFrom, Quaternion.identity, Mathf.SmoothStep(0f, 1f, k));
            rig.Pose(L8Rig.ROAR, rig.Length(L8Rig.ROAR) * 0.15f, dt);
            rig.Tint(Color.Lerp(Color.white, new Color(1.8f, 1.8f, 1.8f), (1f - k) * 0.4f));
            if (k >= 1f)
            {
                // land: move the whole object to the landing spot so the HUD follows
                transform.position += new Vector3(leapTo.x, 0f, leapTo.z);
                body.localPosition = Vector3.zero;
                body.localRotation = Quaternion.identity;
                Vector3 at = transform.position;
                HordeCrowd.Instance?.KillInRadius(at + Vector3.forward * 0.8f, 2.6f);
                L5Fx.Puff(at + Vector3.up * 0.2f, 18, 2f, 1.6f, new Color(0.55f, 0.55f, 0.5f, 0.8f), 1.3f);
                L2Explosion.Spawn(at + Vector3.up * 0.3f, 1.8f, true);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayLand(1f);
                Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.5f);
                st = St.Roar; stT = 0f;
                MobControl.Audio.ZombieSoundManager.Instance?.PlayRoar(at, 1f);
            }
        }

        private void Roar(float dt)
        {
            float len = Mathf.Min(rig.Length(L8Rig.ROAR), 0.9f);
            rig.Pose(L8Rig.ROAR, stT, dt);
            if (stT >= len) { st = St.Charge; stT = 0f; }
        }

        // runs straight up the army lane: everything in its path dies, the boss takes one big hit
        private void Charge(float dt)
        {
            chargeT += dt;
            var crowd = HordeCrowd.Instance;
            Vector3 p = transform.position;
            float laneX = (Level9Temple.ARMY_MIN_X + Level9Temple.ARMY_MAX_X) * 0.5f;
            p.x = Mathf.MoveTowards(p.x, laneX, 2f * dt);
            p.z += CHARGE_SPEED * dt;
            transform.position = p;
            transform.rotation = Quaternion.identity;
            walkT += dt * CHARGE_SPEED * rig.Length(L8Rig.WALK) / Mathf.Max(0.3f, rig.StrideM);
            rig.Pose(L8Rig.WALK, walkT, dt);

            killT -= dt;
            dustT -= dt;
            if (killT <= 0f && crowd != null)
            {
                killT = 0.08f;
                int n = crowd.KillInRadius(p + Vector3.forward * 0.9f, CHARGE_REACH);
                if (n > 0 && dustT <= 0f)
                {
                    dustT = 0.25f;
                    L5Fx.Puff(p + Vector3.forward * 1.1f + Vector3.up * 0.3f, 6, 1.1f, 1.1f, new Color(0.6f, 0.6f, 0.62f, 0.7f), 0.6f);
                    MobControl.Audio.ZombieSoundManager.Instance?.PlayLand(0.45f);
                }
            }
            var boss = ZombieRoadWaveSpawner.Level9Boss;
            if (!bossHit && boss != null && !boss.IsDead &&
                Mathf.Abs(boss.transform.position.z - p.z) < 2.2f && Mathf.Abs(boss.transform.position.x - p.x) < 2.6f)
            {
                bossHit = true;
                boss.TakeDamage(Mathf.Max(1, Mathf.RoundToInt(punchDamage * 5f)));
                boss.Hold = Mathf.Max(boss.Hold, 1.5f);
                L2Explosion.Spawn(boss.transform.position + Vector3.up * 1.2f, 1.6f, true);
                Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.35f);
            }
            if (chargeT >= CHARGE_TIME || bossHit || p.z > LeaderZ + 48f)
            {
                st = St.Exit; stT = 0f;
                exitFrom = p;
                exitTo = new Vector3(-(Level9Ocean.DECK_HALF + 3.5f), Level9Ocean.WATER_Y - 1.6f, p.z + 3f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayRoar(p, 0.7f);
            }
        }

        // wraps up: one big jump off the side of the bridge into the sea
        private void Exit(float dt)
        {
            float k = Mathf.Clamp01(stT / EXIT_TIME);
            Vector3 p = Vector3.Lerp(exitFrom, exitTo, k);
            p.y = Mathf.Lerp(exitFrom.y, exitTo.y, k * k) + 4f * 3.2f * k * (1f - k);
            transform.position = p;
            transform.rotation = Quaternion.Euler(20f * k, -70f * Mathf.SmoothStep(0f, 1f, k), 0f);
            rig.Pose(L8Rig.ROAR, rig.Length(L8Rig.ROAR) * 0.2f, dt);
            if (!splashed && p.y < Level9Ocean.WATER_Y + 0.3f && k > 0.5f)
            {
                splashed = true;
                Vector3 w = new Vector3(p.x, Level9Ocean.WATER_Y + 0.1f, p.z);
                L5Fx.Puff(w, 22, 2.2f, 2.6f, new Color(0.85f, 0.93f, 1f, 0.9f), 1.1f);
                L5Fx.Grains(w, 26, 4.2f, new Color(0.7f, 0.85f, 1f, 1f), 0.12f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayLand(0.8f);
            }
            if (k >= 1f) Destroy(gameObject);
        }

        private void Fight(float dt)
        {
            var crowd = HordeCrowd.Instance;
            var boss = ZombieRoadWaveSpawner.Level9Boss;
            bool bossNear = boss != null && !boss.IsDead && boss.transform.position.z - transform.position.z < 14f;
            Vector3 pos = transform.position;

            // where to stand: in front of the boss (wrestling it), otherwise at the guard spot in the army lane
            Vector3 goal = bossNear ? new Vector3(boss.transform.position.x + (guardX - 0.15f) * 1.8f, 0f, boss.transform.position.z - 1.9f)
                                    : new Vector3(guardX, 0f, LeaderZ + guardZ);
            goal.z = Mathf.Max(goal.z, LeaderZ + 4f);
            Vector3 to = goal - pos; to.y = 0f;
            bool busy = attackT >= 0f;
            if (!busy && to.magnitude > 0.25f) transform.position += Vector3.ClampMagnitude(to, 2.6f * dt);
            Vector3 moved = transform.position - pos;
            moveSpeed = Mathf.Lerp(moveSpeed, dt > 0f ? moved.magnitude / dt : 0f, Mathf.Clamp01(dt * 10f));
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.identity, 200f * dt);

            // wrestling: the boss is held in place but hurts the guardian
            bool wrestling = bossNear && Mathf.Abs(boss.transform.position.z - transform.position.z) < 2.9f;
            if (wrestling)
            {
                boss.Hold = Mathf.Max(boss.Hold, 0.25f);
                hp -= BOSS_DRAIN * dt;
            }

            // punches: when a zombie or the boss is within reach
            Vector3 front = transform.position + Vector3.forward * 1.3f;
            if (attackT < 0f)
            {
                bool target = wrestling || (crowd != null && crowd.TryGetNearestHostile(front, REACH, out _));
                if (target) { attackT = 0f; hitDone = false; }
            }
            if (attackT >= 0f)
            {
                attackT += dt;
                float len = rig.Length(L8Rig.ATTACK);
                float speedUp = len / ATTACK_PERIOD;
                rig.Pose(L8Rig.ATTACK, attackT * speedUp, dt);
                if (!hitDone && attackT * speedUp >= len * rig.ImpactFrac)
                {
                    hitDone = true;
                    int n = crowd != null ? crowd.KillInRadius(front, 2.0f) : 0;
                    if (wrestling)
                    {
                        boss.TakeDamage(Mathf.Max(1, Mathf.RoundToInt(punchDamage)));
                        boss.Hold = Mathf.Max(boss.Hold, 1.2f);
                    }
                    if (n > 0 || wrestling)
                    {
                        L5Fx.Puff(front + Vector3.up * 0.2f, 8, 1f, 1.2f, new Color(0.55f, 0.55f, 0.5f, 0.7f), 0.8f);
                        MobControl.Audio.ZombieSoundManager.Instance?.PlayLand(0.7f);
                        Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.15f);
                    }
                }
                if (attackT >= ATTACK_PERIOD) attackT = -1f;
            }
            else
            {
                if (moveSpeed > 0.05f) walkT += dt * Mathf.Min(2f, moveSpeed * rig.Length(L8Rig.WALK) / Mathf.Max(0.3f, rig.StrideM));
                rig.Pose(L8Rig.WALK, walkT, dt);
            }

            // shoulder rockets: a salvo of four at the boss, or the nearest zombies
            rocketT -= dt;
            if (rockets && rocketT <= 0f)
            {
                rocketT = ROCKET_PERIOD;
                Salvo(boss, crowd);
            }

            if (hp <= 0f) { st = St.Fall; stT = 0f; hud.gameObject.SetActive(false); MobControl.UI.ZombieRunnerUIManager.Instance?.ShowMultiplierPop(label + " FELL!"); }
        }

        private void Salvo(L3ZombieBrute boss, HordeCrowd crowd)
        {
            Vector3 muzzle = transform.position + new Vector3(0.55f, height * 0.92f, 0.1f);
            bool bossOk = boss != null && !boss.IsDead && boss.transform.position.z - transform.position.z < 30f;
            for (int i = 0; i < 4; i++)
            {
                Vector3 m = muzzle + new Vector3(i % 2 == 0 ? 0f : -1.1f, 0f, 0f);
                if (bossOk && i < 2)
                {
                    J9Rocket.Fire(m, boss, Vector3.zero, Mathf.Max(1, Mathf.RoundToInt(punchDamage * 0.3f)), i * 0.12f);
                    continue;
                }
                Vector3 seek = transform.position + new Vector3(0f, 0f, 5f + i * 2.5f);
                if (crowd != null && crowd.TryGetNearestHostile(seek, 9f, out Vector3 at))
                    J9Rocket.Fire(m, null, at, 0, i * 0.12f);
            }
        }

        // turned back to stone, it sinks
        private void Fall(float dt)
        {
            rig.Pose(L8Rig.ROAR, Mathf.Min(stT, rig.Length(L8Rig.ROAR) * 0.5f), dt);
            rig.Tint(Color.Lerp(Color.white, new Color(0.45f, 0.45f, 0.45f), Mathf.Clamp01(stT / 0.8f)));
            if (stT > 0.8f) body.localPosition = Vector3.down * height * Mathf.Clamp01((stT - 0.8f) / 1.4f);
            if (stT > 0.8f && stT - Time.deltaTime <= 0.8f)
                L5Fx.Puff(transform.position + Vector3.up * 0.3f, 16, 1.6f, 1.4f, new Color(0.55f, 0.55f, 0.5f, 0.8f), 1.2f);
            if (stT > 2.4f) Destroy(gameObject);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  ROCKET from the guardian's shoulder launcher
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class J9Rocket : MonoBehaviour
    {
        private static readonly List<J9Rocket> s_all = new List<J9Rocket>();
        private static Material s_body, s_trail;
        private static float s_lastBoom;

        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private Vector3 from, to;
        private L3ZombieBrute boss;
        private int bossDamage;
        private float t, delay, dur;

        public static void Fire(Vector3 from, L3ZombieBrute boss, Vector3 to, int bossDamage, float delay)
        {
            if (s_body == null) s_body = Level2Arena.Unlit("M_J9_Rocket", new Color(1f, 0.85f, 0.5f, 1f));
            if (s_trail == null) s_trail = Level2Arena.Unlit("M_J9_RocketTrail", Color.white);
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "J9_Rocket";
            Destroy(go.GetComponent<Collider>());
            go.transform.position = from;
            go.transform.localScale = new Vector3(0.14f, 0.2f, 0.14f);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = s_body;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var tr = go.AddComponent<TrailRenderer>();
            tr.sharedMaterial = s_trail;
            tr.time = 0.3f;
            tr.minVertexDistance = 0.1f;
            tr.widthCurve = new AnimationCurve(new Keyframe(0f, 0.22f), new Keyframe(1f, 0f));
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.9f, 0.5f), 0f), new GradientColorKey(new Color(1f, 0.45f, 0.1f), 0.3f), new GradientColorKey(new Color(0.5f, 0.5f, 0.5f), 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.4f), new GradientAlphaKey(0f, 1f) });
            tr.colorGradient = g;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.enabled = false;
            mr.enabled = false;
            var r = go.AddComponent<J9Rocket>();
            r.from = from;
            r.to = to;
            r.boss = boss;
            r.bossDamage = bossDamage;
            r.delay = delay;
            r.dur = 0.55f + Mathf.Clamp(Vector3.Distance(from, boss != null ? boss.transform.position : to) * 0.025f, 0f, 0.4f);
            s_all.Add(r);
        }

        private void OnDestroy() => s_all.Remove(this);

        private Vector3 Target => boss != null && !boss.IsDead ? boss.transform.position + Vector3.up * 1.6f : to;

        private void Update()
        {
            float dt = Level2Arena.Running ? Time.deltaTime : 0f;
            if (delay > 0f)
            {
                delay -= dt;
                if (delay > 0f) return;
                GetComponent<MeshRenderer>().enabled = true;
                GetComponent<TrailRenderer>().enabled = true;
            }
            t += dt;
            float k = Mathf.Clamp01(t / dur);
            Vector3 end = Target;
            Vector3 p = Vector3.Lerp(from, end, k);
            p.y += 4f * 2.2f * k * (1f - k);
            Vector3 v = p - transform.position;
            if (v.sqrMagnitude > 1e-5f) transform.rotation = Quaternion.LookRotation(v) * Quaternion.Euler(90f, 0f, 0f);
            transform.position = p;
            if (k < 1f) return;

            Vector3 at = new Vector3(end.x, 0.2f, end.z);
            L2Explosion.Spawn(at + Vector3.up * 0.3f, 1.2f, true);
            HordeCrowd.Instance?.KillInRadius(at, 1.3f);
            if (boss != null && !boss.IsDead) boss.TakeDamage(bossDamage);
            if (Time.time - s_lastBoom > 0.25f)
            {
                s_lastBoom = Time.time;
                MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(at);
            }
            Destroy(gameObject);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  "LV+1" gold pickup in the "+1" lane: walk into it for a gun upgrade
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class J9LevelUp : MonoBehaviour
    {
        private static readonly List<J9LevelUp> s_all = new List<J9LevelUp>();
        public static void ClearAll() => s_all.Clear();
        private static Material s_glow, s_ring;

        private int levels;
        private bool taken;
        private float t;
        private Transform label, ring;

        public static J9LevelUp Build(Transform parent, Vector3 localPos, int levels)
        {
            if (s_glow == null) s_glow = Level2Arena.Unlit("M_J9_LvGlow", new Color(1f, 0.75f, 0.2f, 0.55f), true);
            if (s_ring == null) s_ring = Level2Arena.Lit("M_J9_LvRing", new Color(1f, 0.8f, 0.25f), 0.8f, 0.8f);
            var go = new GameObject("J9_LevelUp");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var p = go.AddComponent<J9LevelUp>();
            p.levels = Mathf.Max(1, levels);
            var glow = J9Art.Prim(PrimitiveType.Quad, go.transform, "Glow", new Vector3(0f, 0.04f, 0f), new Vector3(2.1f, 2.1f, 1f), s_glow, Quaternion.Euler(90f, 0f, 0f));
            p.ring = J9Art.Prim(PrimitiveType.Cylinder, go.transform, "Ring", new Vector3(0f, 0.05f, 0f), new Vector3(1.4f, 0.02f, 1.4f), s_ring).transform;
            var lab = Level2Arena.Label(go.transform, new Vector3(0f, 1.0f, 0f), new Vector2(2.2f, 0.8f), "LV+" + p.levels, new Color(1f, 0.86f, 0.3f), new Color32(90, 45, 0, 255));
            p.label = lab.transform;
            s_all.Add(p);
            return p;
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (taken) return;
            t += Time.deltaTime;
            if (label != null)
            {
                Level2Arena.FaceCamera(label);
                label.localPosition = new Vector3(0f, 1.0f + Mathf.Sin(t * 3f) * 0.12f, 0f);
                label.localScale = Vector3.one * (1f + Mathf.Sin(t * 6f) * 0.05f);
            }
            if (ring != null) ring.localRotation = Quaternion.Euler(0f, t * 90f, 0f);
            var leader = PlayerRunnerController.Instance;
            if (leader == null || leader.IsDead) return;
            Vector3 lp = leader.transform.position, p = transform.position;
            float dz = p.z - lp.z;
            if (dz < -3f) { Destroy(gameObject); return; }
            if (dz > 0.7f || dz < -1.2f || Mathf.Abs(p.x - lp.x) > 1.05f) return;
            taken = true;
            for (int i = 0; i < levels; i++) Level2Arena.AddGunLevel();
            L5Fx.Grains(p + Vector3.up * 0.6f, 26, 3.6f, Level9Temple.GoldBit, 0.12f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayGunUpgrade();
            MobControl.UI.ZombieRunnerUIManager.Instance?.ShowMultiplierPop("LV+" + levels + "\n<size=55%>GUN UPGRADE!</size>");
            Destroy(gameObject);
        }
    }
}
