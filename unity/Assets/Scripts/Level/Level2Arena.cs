using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using TMPro;
using MobControl.Combat;
using MobControl.Crowd;
using MobControl.UI;

namespace MobControl.Level
{
    /// <summary>
    /// LEVEL 2 (content level 3) — the user's sketch. Level 1 never runs any of this.
    ///
    ///  RUN PHASE: the team walks up the road (the road scrolls). Across the road come gate PAIRS — walk into one:
    ///      "x5 | /25"  →  zombie group  →  "/8 | /2"  →  zombie group  →  "GUN++ | +5"
    ///  STOP LINE: the team stops and the level plays like Level 1 — a concrete divider splits the road ahead:
    ///      one lane: a red EXPLOSIVE DRUM pushed by zombies — shoot it among them and they all die,
    ///                let it reach the team and the blast hits the team;
    ///      other lane: a normal wooden barrel (HP number) shielding zombies — break it or it crashes into the team.
    ///  Last wave brings the Red Devil. Kill it = victory.
    /// Driven by ZombieRoadWaveSpawner.Level2ArenaRoutine.
    /// </summary>
    public static class Level2Arena
    {
        public static bool IsActive { get; private set; }

        // Same road, camera, sky and light as Level 1 (EndlessRoadManager.Level1Look): 6.6 m road, rails at ±3.55
        public const float ROAM_MIN_X = Level1Lanes.ROAM_MIN_X, ROAM_MAX_X = Level1Lanes.ROAM_MAX_X;
        public const float FIELD_MIN_X = -2.95f, FIELD_MAX_X = 2.95f;
        public const float LANE_L_MIN = -2.95f, LANE_L_MAX = -0.45f, LANE_R_MIN = 0.45f, LANE_R_MAX = 2.95f;
        public const float LANE_L_CENTER = -1.7f, LANE_R_CENTER = 1.7f;
        public const float RUN_LATERAL_SPEED = 0.8f;    // run phase: quick side-steps to pick gates
        public const float HOLD_LATERAL_SPEED = 0.45f;  // defence phase: exactly Level 1

        public static readonly Vector3 CAMERA_OFFSET = Level1Lanes.CAMERA_OFFSET;
        public static readonly Vector3 CAMERA_ROTATION = Level1Lanes.CAMERA_ROTATION;
        public const float CAMERA_FOLLOW_X = Level1Lanes.CAMERA_FOLLOW_X;
        public const float CAMERA_FIT_HALF_WIDTH = Level1Lanes.CAMERA_FIT_HALF_WIDTH;
        public const float BASE_FIRE_RATE_SCALE = 0.55f;

        /// <summary>Hold phase (team at the line): the right lane moves — zombie women and "+1" columns.</summary>
        public static bool Marching;
        /// <summary>Left lane army (and its drums) moving — starts a little before the team reaches the line.</summary>
        public static bool ArmyMarching;

        /// <summary>Things in the right lane a "+1" column must not pass (the wooden barrel, the zombie women).</summary>
        public static readonly List<Transform> RightLaneBlockers = new List<Transform>();

        /// <summary>Z of the nearest right-lane blocker in FRONT of <paramref name="z"/> (smaller Z); MinValue if none.</summary>
        public static float RightLaneBlockerZ(float z)
        {
            float best = float.MinValue;
            for (int i = RightLaneBlockers.Count - 1; i >= 0; i--)
            {
                var b = RightLaneBlockers[i];
                if (b == null || !b.gameObject.activeInHierarchy) { RightLaneBlockers.RemoveAt(i); continue; }
                float bz = b.position.z;
                if (bz < z + 0.01f && bz > best) best = bz;
            }
            return L2ZombieWoman.NearestAheadZ(z, best);
        }

        /// <summary>GUN++ gates taken this run: each one = harder-hitting, thicker bullets.</summary>
        public static int GunLevel { get; private set; }
        public static float TrailWidthMul => IsActive ? 1f + 0.35f * GunLevel : 1f;
        public static float BulletDamageMul => IsActive ? 1f + 0.5f * GunLevel : 1f;

        private static Transform s_root;
        public static Transform Root
        {
            get
            {
                if (s_root == null) s_root = new GameObject("Level2_Arena").transform;
                return s_root;
            }
        }

        public static bool Running
        {
            get
            {
                var ui = ZombieRunnerUIManager.Instance;
                var leader = PlayerRunnerController.Instance;
                if (leader == null || leader.IsDead) return false;
                return ui == null || (ui.CurrentState == ZombieRunnerUIManager.ScreenState.Gameplay &&
                                      ui.IsGameActive && !ui.IsModalOpen && !ui.IsWaitingForFirstSwipe);
            }
        }

        /// <summary>
        /// Walk speed for a drum / barrel at world Z: like the horde (HordeCrowd), it jogs in fast while still far up
        /// the road, then walks — so it keeps its place in the army it is part of.
        /// </summary>
        public static float MarchSpeed(float baseSpeed, float worldZ)
        {
            var c = HordeCrowd.Instance;
            if (c == null) return baseSpeed;
            return worldZ - LeaderZ > c.EntryRushZ ? baseSpeed * c.EntryRushMul : baseSpeed;
        }

        public static float LeaderZ => PlayerRunnerController.Instance != null ? PlayerRunnerController.Instance.transform.position.z : 0f;

        public static float RoadSpeed
        {
            get
            {
                var rm = EndlessRoadManager.Instance;
                return rm != null && rm.IsMoving ? rm.RoadSpeed : 0f;
            }
        }

        public static void SetActive(bool on)
        {
            IsActive = on;
            EndlessRoadManager.ArenaMode = on;
            ResetRun();
        }

        public static void ResetRun()
        {
            GunLevel = 0;
            Marching = false;
            ArmyMarching = false;
            RightLaneBlockers.Clear();
            if (s_root != null) Object.Destroy(s_root.gameObject);
            s_root = null;
            L2ExplosiveDrum.ClearRegistry();
            L2ZombieWoman.ClearRegistry();
            if (IsActive) PlayerRunnerController.FireRateScale = BASE_FIRE_RATE_SCALE;
        }

        // ───────────────────────── squad maths (gates) ─────────────────────────

        public static int Squad => PowerStripManager.Instance != null ? PowerStripManager.Instance.TotalSquad :
                                   (PlayerRunnerController.Instance != null ? PlayerRunnerController.Instance.TotalSquadSize : 1);

        /// <summary>Grows / shrinks the squad to <paramref name="target"/> (the leader always stays).</summary>
        public static void SetSquad(int target)
        {
            var psm = PowerStripManager.Instance;
            if (psm == null) return;
            target = Mathf.Max(1, target);
            int now = psm.TotalSquad;
            if (target > now) psm.AddReserve(target - now);
            else if (target < now) psm.AbsorbHits(now - target);
        }

        public static void AddGunLevel()
        {
            GunLevel++;
            var p = PlayerRunnerController.Instance;
            if (p != null) p.UpgradeGunAbility(1.6f);
        }

        // ───────────────────────── bullets / blasts ─────────────────────────

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            if (!IsActive) return false;
            // Level 5 desert targets, Level 4 graveyard targets, & Level 3 sandbag walls first
            return Level10Ruins.TryBulletHit(p, step, damage) || Level9Temple.TryBulletHit(p, step, damage) || Level8Citadel.TryBulletHit(p, step, damage) || Level7Lake.TryBulletHit(p, step, damage) || Level6Frost.TryBulletHit(p, step, damage) || Level5Desert.TryBulletHit(p, step, damage) ||
                   Level4Graveyard.TryBulletHit(p, step, damage) ||
                   L3Sandbags.TryBulletHit(p, step) || L2ExplosiveDrum.TryBulletHit(p, step) || L2ZombieWoman.TryBulletHit(p, step, damage) ||
                   L3ZombieBrute.TryBulletHit(p, step, damage) || L3HpGate.TryBulletHit(p, step, damage);
        }

        /// <summary>
        /// A drum goes off: every zombie inside the blast dies, giants lose a chunk of HP, nearby drums chain —
        /// and if the TEAM is inside the blast it loses soldiers (then leader HP).
        /// </summary>
        public static void Explode(Vector3 at, float radius)
        {
            var c = HordeCrowd.Instance;
            int killed = c != null ? c.KillInRadius(at, radius) : 0;

            for (int i = MobUnit.Active.Count - 1; i >= 0; i--)
            {
                if (i >= MobUnit.Active.Count) continue;
                var mu = MobUnit.Active[i];
                if (mu == null || mu.IsDead || mu.Team != MobTeam.Enemy) continue;
                Vector3 d = mu.transform.position - at; d.y = 0f;
                if (d.magnitude > radius + 1f) continue;
                mu.TakeDamage(Mathf.Max(5, Mathf.CeilToInt(mu.MaxHealth * 0.18f)));
            }

            L2ExplosiveDrum.ChainNear(at, radius * 0.9f);
            L2ZombieWoman.BlastNear(at, radius);
            L3Sandbags.BlastNear(at, radius);   // Level 3: drums rip sandbag walls apart
            L3ZombieBrute.BlastNear(at, radius);
            Level4Graveyard.BlastNear(at, radius);
            Level5Desert.BlastNear(at, radius);
            Level6Frost.BlastNear(at, radius);
            Level7Lake.BlastNear(at, radius);
            Level8Citadel.BlastNear(at, radius);

            // too close to the team: the blast hurts the squad
            var leader = PlayerRunnerController.Instance;
            bool hurtTeam = false;
            if (leader != null && !leader.IsDead)
            {
                Vector3 lp = leader.transform.position;
                float dist = new Vector2(lp.x - at.x, lp.z - at.z).magnitude;
                float reach = radius + 0.8f;
                if (dist < reach)
                {
                    hurtTeam = true;
                    int lost = Mathf.Clamp(Mathf.RoundToInt(10f * (1f - dist / reach)) + 3, 3, 12);
                    int left = lost;
                    if (PowerStripManager.IsActive) left = PowerStripManager.Instance.AbsorbHits(lost);
                    else while (left > 0 && leader.DeductSquadMember()) left--;
                    if (left > 0) leader.TakeDamage(Mathf.Max(left, Mathf.CeilToInt(leader.MaxHealth * 0.4f)));
                    SmashFx.Spawn(new Vector3(lp.x, 0.05f, lp.z + 0.5f), 1.4f, lost);
                    BaseBreachFlash.Pulse(0.6f);
                }
            }

            L2Explosion.Spawn(at, radius, false);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(at);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(hurtTeam ? 0.5f : 0.35f);
            var ui = ZombieRunnerUIManager.Instance;
            if (hurtTeam) ui?.ShowMultiplierPop("TOO CLOSE!");
            else if (killed >= 6) ui?.ShowMultiplierPop(killed >= 25 ? "MEGA BLAST! x" + killed : "BOOM! x" + killed);
        }

        // ───────────────────────── shared art helpers ─────────────────────────

        private static Material s_standardBase;
        private static TMP_FontAsset s_font;
        private static Texture2D s_softDot;

        public static Material Lit(string name, Color c, float gloss = 0.3f, float metal = 0f)
        {
            if (s_standardBase == null)
            {
                var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                s_standardBase = probe.GetComponent<MeshRenderer>().sharedMaterial;
                Object.Destroy(probe);
            }
            var m = s_standardBase != null ? new Material(s_standardBase) : new Material(Shader.Find("Standard"));
            m.name = name;
            m.color = c;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            return m;
        }

        public static Material Unlit(string name, Color c, bool soft = false)
        {
            var m = new Material(Shader.Find("Sprites/Default")) { name = name, color = c };
            if (soft) m.mainTexture = SoftDot;
            return m;
        }

        public static TMP_FontAsset Font
        {
            get
            {
                if (s_font == null)
                {
                    s_font = Resources.Load<TMP_FontAsset>("Fonts & Materials/Fredoka-Bold SDF");
                    if (s_font == null) s_font = TMP_Settings.defaultFontAsset;
                }
                return s_font;
            }
        }

        public static Texture2D SoftDot
        {
            get
            {
                if (s_softDot != null) return s_softDot;
                const int N = 64;
                s_softDot = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "L2_SoftDot" };
                var px = new Color32[N * N];
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                        float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                        a = a * a * (3f - 2f * a);
                        px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                    }
                s_softDot.SetPixels32(px);
                s_softDot.Apply();
                return s_softDot;
            }
        }

        public static GameObject Box(Transform parent, string name, Vector3 localPos, Vector3 scale, Material m, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            return go;
        }

        public static TextMeshPro Label(Transform parent, Vector3 localPos, Vector2 size, string text, Color color, Color32 outline)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var t = go.AddComponent<TextMeshPro>();
            if (Font != null) t.font = Font;
            t.rectTransform.sizeDelta = size;
            t.enableAutoSizing = true;
            t.fontSizeMin = 0.5f;
            t.fontSizeMax = 40f;
            t.fontStyle = FontStyles.Bold;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.color = color;
            t.outlineWidth = 0.3f;
            t.outlineColor = outline;
            t.text = text;
            return t;
        }

        public static void FaceCamera(Transform t)
        {
            var cam = Camera.main;
            if (cam != null && t != null) t.rotation = cam.transform.rotation;
        }
    }

    // ═════════════════════════════════════════════════════════════════════
    //  THE COURSE: everything laid along the road for the run (gates, stop line, divider, wave-1 barrels).
    //  It slides toward the team at the road's speed, so it reads as the team walking up the road.
    // ═════════════════════════════════════════════════════════════════════
    public class L2Course : MonoBehaviour
    {
        public float StopLineZ => transform.position.z + stopLocalZ;
        private float stopLocalZ;

        private static Material s_concrete, s_concreteDark, s_yellow, s_line;

        public static L2Course Build(float stopZ)
        {
            var go = new GameObject("L2_Course");
            go.transform.SetParent(Level2Arena.Root, false);
            go.transform.position = new Vector3(0f, 0f, Level2Arena.LeaderZ);
            var c = go.AddComponent<L2Course>();
            c.stopLocalZ = stopZ;
            c.BuildStopLineAndDivider();
            return c;
        }

        private void Update()
        {
            if (!Level2Arena.Running) return;
            transform.position += Vector3.back * Level2Arena.RoadSpeed * Time.deltaTime;
        }

        private void BuildStopLineAndDivider()
        {
            if (s_concrete == null)
            {
                s_concrete = Level2Arena.Lit("M_L2_Concrete", new Color(0.74f, 0.73f, 0.7f), 0.12f);
                s_concreteDark = Level2Arena.Lit("M_L2_ConcreteSeam", new Color(0.35f, 0.35f, 0.34f), 0.05f);
                s_yellow = Level2Arena.Lit("M_L2_SafetyYellow", new Color(1f, 0.78f, 0.08f), 0.35f);
                s_line = Level2Arena.Unlit("M_L2_StopLine", new Color(1f, 1f, 1f, 0.92f));
            }

            // dotted stop line across the road
            var line = new GameObject("StopLine").transform;
            line.SetParent(transform, false);
            line.localPosition = new Vector3(0f, 0.02f, stopLocalZ);
            for (float x = -3.0f; x <= 3.01f; x += 0.75f)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(q.GetComponent<Collider>());
                q.transform.SetParent(line, false);
                q.transform.localPosition = new Vector3(x, 0f, 0f);
                q.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                q.transform.localScale = new Vector3(0.42f, 0.16f, 1f);
                var r = q.GetComponent<MeshRenderer>();
                r.sharedMaterial = s_line;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            // Level 1's own centre barricade (same model), starting Level 1's distance in front of the stop line
            var div = new GameObject("Divider").transform;
            div.SetParent(transform, false);
            div.localPosition = new Vector3(0f, 0f, stopLocalZ + Level1Lanes.DIVIDER_START_Z);
            Level1Lanes.BuildRail(div, 140f);
            Level2Arena.Box(div, "EndBlock", new Vector3(0f, 0.55f, -0.25f), new Vector3(0.5f, 1.1f, 0.5f), s_concrete);
            Level2Arena.Box(div, "EndStripe1", new Vector3(0f, 0.75f, -0.51f), new Vector3(0.5f, 0.16f, 0.02f), s_yellow);
            Level2Arena.Box(div, "EndStripe2", new Vector3(0f, 0.35f, -0.51f), new Vector3(0.5f, 0.16f, 0.02f), s_yellow);
        }
    }

    // ═════════════════════════════════════════════════════════════════════
    //  GATE PAIR: two banner gates side by side across the whole road; walking into one applies its maths.
    // ═════════════════════════════════════════════════════════════════════
    public enum L2GateOp { Add, Mul, Div, Gun, Sub }

    public class L2MathGatePair : MonoBehaviour
    {
        private struct Side { public L2GateOp op; public int n; public PlusGateVisuals.Parts parts; }
        private Side left, right;
        private bool chosen;
        private float animT;
        private PlusGateVisuals.Parts pick, other;
        private MaterialPropertyBlock mpb;
        private const float GATE_X = 1.5f;     // two gates fill the 6.6 m road edge to edge
        private const float SCALE = 1.4f;

        public static L2MathGatePair Build(Transform course, float localZ, L2GateOp lOp, int lN, L2GateOp rOp, int rN)
        {
            var go = new GameObject("L2_GatePair");
            go.transform.SetParent(course, false);
            go.transform.localPosition = new Vector3(0f, 0f, localZ);
            var p = go.AddComponent<L2MathGatePair>();
            p.mpb = new MaterialPropertyBlock();
            p.left = p.Make(-GATE_X, lOp, lN);
            p.right = p.Make(GATE_X, rOp, rN);
            return p;
        }

        private static bool IsGood(L2GateOp op) => op != L2GateOp.Div && op != L2GateOp.Sub;

        private static string Text(L2GateOp op, int n)
        {
            switch (op)
            {
                case L2GateOp.Mul: return "x" + n;
                case L2GateOp.Div: return "/" + n;
                case L2GateOp.Sub: return "-" + n;
                case L2GateOp.Gun: return "GUN++";
                default: return "+" + n;
            }
        }

        private Side Make(float x, L2GateOp op, int n)
        {
            // golden banner for good gates, red for dividing/subtracting ones (PlusGateVisuals picks the art by the value's sign)
            var parts = PlusGateVisuals.Build(transform, new Vector3(x, 0f, 0f), IsGood(op) ? 5 : -1, 2.05f);
            parts.root.localScale = Vector3.one * SCALE;
            parts.label.text = Text(op, n);
            // strong, saturated colours (user: the pale gates read washed out): blue = more soldiers, red = fewer,
            // green = gun upgrade; nearly opaque so the road doesn't grey them
            bool isBad = op == L2GateOp.Div || op == L2GateOp.Sub;
            if (parts.panel != null)
            {
                if (isBad)
                    parts.panel.sharedMaterial = PlusGateVisuals.CustomPanel("M_L2Gate_Red", new Color(1f, 0.28f, 0.24f), new Color(0.7f, 0.0f, 0.04f), new Color(1f, 0.92f, 0.9f), true);
                else if (op == L2GateOp.Gun)
                    parts.panel.sharedMaterial = PlusGateVisuals.CustomPanel("M_L2Gate_Green", new Color(0.45f, 1f, 0.35f), new Color(0.02f, 0.6f, 0.14f), new Color(0.93f, 1f, 0.9f), true);
                else
                    parts.panel.sharedMaterial = PlusGateVisuals.CustomPanel("M_L2Gate_Blue", new Color(0.3f, 0.7f, 1f), new Color(0.02f, 0.28f, 0.95f), new Color(0.95f, 0.98f, 1f), true);
            }
            if (parts.label != null)
                parts.label.outlineColor = isBad ? new Color32(80, 0, 0, 255) : op == L2GateOp.Gun ? new Color32(0, 60, 10, 255) : new Color32(5, 25, 90, 255);
            return new Side { op = op, n = n, parts = parts };
        }

        private void Update()
        {
            var leader = PlayerRunnerController.Instance;
            if (leader == null) return;
            if (!chosen)
            {
                if (transform.position.z - leader.transform.position.z > 0.5f) return;
                chosen = true;
                bool goLeft = leader.transform.position.x < 0f;
                Side s = goLeft ? left : right;
                pick = s.parts;
                other = (goLeft ? right : left).parts;
                Apply(s.op, s.n);
            }
            animT += Time.deltaTime / 0.4f;
            float k = Mathf.Clamp01(animT);
            if (pick != null && pick.pivot != null)
                pick.pivot.localRotation = Quaternion.Euler(Mathf.Lerp(PlusGateVisuals.LEAN_DEG, 88f, 1f - (1f - k) * (1f - k)), 0f, 0f);
            if (pick != null) PlusGateVisuals.SetPanelAlpha(pick.panel, mpb, 1f - k);
            if (other != null) PlusGateVisuals.SetPanelAlpha(other.panel, mpb, 1f - k * 0.7f);
            if (pick != null && pick.label != null) pick.label.transform.localScale = Vector3.one * (1f + k * 0.6f);
            if (k >= 1f) enabled = false;
        }

        private static void Apply(L2GateOp op, int n)
        {
            int now = Level2Arena.Squad;
            var ui = ZombieRunnerUIManager.Instance;
            var cam = Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>();
            switch (op)
            {
                case L2GateOp.Add: Level2Arena.SetSquad(now + n); break;
                case L2GateOp.Mul: Level2Arena.SetSquad(now * n); break;
                case L2GateOp.Div: Level2Arena.SetSquad(Mathf.CeilToInt(now / (float)n)); break;
                case L2GateOp.Sub: Level2Arena.SetSquad(Mathf.Max(1, now - n)); break;
                case L2GateOp.Gun: Level2Arena.AddGunLevel(); break;
            }
            if (op == L2GateOp.Div)
            {
                MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieAttack(PlayerRunnerController.Instance.transform.position);
                cam?.TriggerShake(0.15f);
                BaseBreachFlash.Pulse(0.35f);
            }
            else MobControl.Audio.ZombieSoundManager.Instance?.PlayGatePass();
            ui?.ShowMultiplierPop(op == L2GateOp.Gun ? "GUN UPGRADE!" : Text(op, n) + "  →  " + Level2Arena.Squad);
        }
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Carrier that slides its children (a "+1" gate column) toward the team once the hold phase starts.
    // ═════════════════════════════════════════════════════════════════════
    public class L2Drift : MonoBehaviour
    {
        public float speed = 2.4f;

        public static L2Drift Create(Transform parent, float worldZ, float speed)
        {
            var go = new GameObject("L2_PlusColumn");
            go.transform.SetParent(parent != null ? parent : Level2Arena.Root, true);
            go.transform.position = new Vector3(0f, 0f, worldZ);
            var d = go.AddComponent<L2Drift>();
            d.speed = speed;
            return d;
        }

        private void Update()
        {
            if (!Level2Arena.Marching || !Level2Arena.Running) return;
            float z = transform.position.z;
            float next = z - speed * Time.deltaTime;
            // never slides through the wooden barrel or a zombie woman in front of it: it queues up behind them
            float block = Level2Arena.RightLaneBlockerZ(z);
            if (block > float.MinValue) next = Mathf.Max(next, Mathf.Min(z, block + BLOCK_GAP));
            transform.position = new Vector3(transform.position.x, transform.position.y, next);
            if (next < Level2Arena.LeaderZ - 25f) Destroy(gameObject);   // its last tile is long past
        }

        private const float BLOCK_GAP = 1.6f;
    }

    // ═════════════════════════════════════════════════════════════════════
    //  ZOMBIE WOMAN (right lane): the user's Meshy model (polka-dot dress), decimated + posed arms-forward
    //  (Resources/Level2/ZombieWoman). A slow heavy waddle at the team with a big HP number; at the team she
    //  slams the squad until she is shot down.
    // ═════════════════════════════════════════════════════════════════════
    public class L2ZombieWoman : MonoBehaviour
    {
        private static readonly List<L2ZombieWoman> s_all = new List<L2ZombieWoman>();
        public static void ClearRegistry() => s_all.Clear();
        public static int AliveCount { get { int n = 0; foreach (var w in s_all) if (w != null && !w.dead) n++; return n; } }
        public bool IsDead => dead;

        /// <summary>Largest Z of a living woman in front of <paramref name="z"/>, or <paramref name="best"/> if none is nearer.</summary>
        public static float NearestAheadZ(float z, float best)
        {
            for (int i = 0; i < s_all.Count; i++)
            {
                var w = s_all[i];
                if (w == null || w.dead) continue;
                float wz = w.transform.position.z;
                if (wz < z + 0.01f && wz > best) best = wz;
            }
            return best;
        }

        private const float HALF_W = 0.95f;   // she is bigger now (2.7x hero)
        private static readonly int ID_COLOR = Shader.PropertyToID("_Color");
        private float appliedFlash;
        private const int SLAM = 3;            // soldiers lost per slam
        private float speed, height, t, flash, punch, nextSlam, deathT = -1f;
        private Vector2 slot;                  // her own spot in front of the player (two women never stack on one spot)
        // death: recoil -> knees buckle -> topples backwards & sideways -> bounces on the road (dust) -> sinks
        private float deathSide = 1f;
        private bool deathLanded;
        private Vector3 deathKnock;
        private int hp, maxHp, shownHp = -1;
        private bool dead;
        private Transform visual, hud, barFill;
        private TextMeshPro hpText;
        private Renderer[] rends;
        private MaterialPropertyBlock mpb;

        private static GameObject s_model, s_rigModel;
        private static AnimationClip s_walkClip, s_slamClip, s_deathClip;
        private static Material s_mat, s_barBack, s_barFill, s_dust;
        private static bool s_loaded;

        // Mixamo rig (Resources/Level2/ZombieWoman/Rig: Walk.fbx = skinned mesh + Walking in place,
        // Slam.fbx = Hell Slammer, animation only). Falls back to the static OBJ + procedural waddle.
        private const float SLAM_PERIOD = 1.3f, SLAM_HIT_FRAC = 0.45f;
        private bool rigged;
        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private AnimationClipPlayable walkPlay, slamPlay, deathPlay;
        private float walkT, slamW, moveSpeed, strideM;
        private const float HOME_Z = 8f;     // this close (z) she leaves her lane line and goes for the player
        private const float REACH = 1.35f;   // she stops this far in front of the player to slam
        // Mixamo "Walking" (not in place) moves the hips 208 units per cycle with the hips 97 units up
        private const float WALK_STRIDE_PER_HIPS = 208f / 97f;

        /// <summary>User: the women came in from far back each in a different way — they used the army's 2.6x jog beyond
        /// 34 m (feet sliding, then a sudden slow-down). Now one smooth pace: a longer stride far away (max 1.5x) that
        /// eases down to her walk as she nears the team, the same for every woman.</summary>
        private float WalkInSpeed(float gap) => speed * Mathf.Lerp(1f, 1.5f, Mathf.InverseLerp(12f, 36f, gap));

        /// <summary>Turns her (she faces -Z at identity) toward <paramref name="dir"/>.</summary>
        private void FaceDir(Vector3 dir, float dt)
        {
            Quaternion want = Quaternion.LookRotation(-dir.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, 180f * dt);
        }

        public static L2ZombieWoman Spawn(Transform parent, Vector3 worldPos, int hp, float walkSpeed, float heightM)
            => Spawn(parent, worldPos, hp, walkSpeed, heightM, Vector2.zero);

        /// <param name="slotOffset">x/z offset of the spot she takes in front of the player (for women coming as a pair)</param>
        public static L2ZombieWoman Spawn(Transform parent, Vector3 worldPos, int hp, float walkSpeed, float heightM, Vector2 slotOffset)
        {
            LoadAssets();
            var go = new GameObject("L2_ZombieWoman");
            go.transform.SetParent(parent != null ? parent : Level2Arena.Root, true);
            go.transform.position = new Vector3(worldPos.x, 0f, worldPos.z);
            var w = go.AddComponent<L2ZombieWoman>();
            w.slot = slotOffset;
            w.Init(hp, walkSpeed, heightM);
            return w;
        }

        private static void LoadAssets()
        {
            if (s_loaded) return;
            s_loaded = true;
            s_model = Resources.Load<GameObject>("Level2/ZombieWoman/ZombieWoman");
            s_rigModel = Resources.Load<GameObject>("Level2/ZombieWoman/Rig/Walk");
            s_walkClip = FirstClip("Level2/ZombieWoman/Rig/Walk");
            s_slamClip = FirstClip("Level2/ZombieWoman/Rig/Slam");
            s_deathClip = FirstClip("Level2/ZombieWoman/Rig/Death");   // user's Mixamo "Zombie Death"
            var albedo = Resources.Load<Texture2D>("Level2/ZombieWoman/ZombieWoman");
            var normal = Resources.Load<Texture2D>("Level2/ZombieWoman/ZombieWoman_Normal");
            s_mat = Level2Arena.Lit("M_L2_ZombieWoman", Color.white, 0.22f, 0f);
            if (albedo != null) s_mat.mainTexture = albedo;
            if (normal != null && s_mat.HasProperty("_BumpMap"))
            {
                s_mat.SetTexture("_BumpMap", normal);
                s_mat.SetFloat("_BumpScale", 1f);
                s_mat.EnableKeyword("_NORMALMAP");
            }
            s_barBack = Level2Arena.Unlit("M_L2_WomanBarBack", new Color(0.1f, 0.03f, 0.03f, 0.85f));
            s_barFill = Level2Arena.Unlit("M_L2_WomanBarFill", new Color(1f, 0.18f, 0.12f, 1f));
        }

        private static AnimationClip FirstClip(string path)
        {
            foreach (var c in Resources.LoadAll<AnimationClip>(path))
                if (c != null && !c.name.StartsWith("__preview__")) return c;
            return null;
        }

        private void Init(int hitPoints, float walkSpeed, float heightM)
        {
            maxHp = hp = Mathf.Max(1, hitPoints);
            speed = walkSpeed;
            height = heightM;
            mpb = new MaterialPropertyBlock();
            t = Random.Range(0f, 5f);

            visual = new GameObject("Body").transform;
            visual.SetParent(transform, false);
            rigged = s_rigModel != null && s_walkClip != null;
            GameObject m = rigged ? Instantiate(s_rigModel)
                         : s_model != null ? Instantiate(s_model) : GameObject.CreatePrimitive(PrimitiveType.Capsule);
            m.name = "ZombieWomanModel";
            foreach (var c in m.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (var r in m.GetComponentsInChildren<Renderer>(true))
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = s_mat;
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            m.transform.SetParent(visual, false);
            m.transform.localPosition = Vector3.zero;
            m.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // the model faces +Z: turn her toward the team
            if (rigged)
            {
                // rig: measure the REAL skinned mesh in the walk pose (not the import box) → feet exactly on the road
                Bounds wb = MeasureWalk(m, out float standH);
                if (standH > 1e-3f)
                {
                    m.transform.localScale *= height / standH;
                    wb = MeasureWalk(m, out standH);
                    Vector3 off = visual.InverseTransformPoint(new Vector3(wb.center.x, wb.min.y, wb.center.z));
                    m.transform.localPosition -= off;
                }
                // real stride on the road = 208/97 × her hips height (walk frame 0), measured at her final size
                s_walkClip.SampleAnimation(m, 0f);
                Transform hips = null;
                foreach (var tr in m.GetComponentsInChildren<Transform>(true))
                    if (tr.name.EndsWith("Hips")) { hips = tr; break; }
                float hipsY = hips != null ? hips.position.y - transform.position.y : height * 0.5f;
                strideM = WALK_STRIDE_PER_HIPS * Mathf.Max(0.1f, hipsY);
                foreach (var smr in m.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    Bounds eb = smr.localBounds;   // culling box only (after measuring): the slam swings the arms out
                    eb.Expand(eb.size.magnitude * 0.5f);
                    smr.localBounds = eb;
                    smr.updateWhenOffscreen = false;
                    smr.quality = SkinQuality.Bone2;   // phones: 2 bone weights per vertex is plenty for a 22k-tri zombie
                }
            }
            else
            {
                // static OBJ: 180 units tall, feet on 0
                Bounds b = Measure(m);
                if (b.size.y > 1e-3f)
                {
                    m.transform.localScale *= height / b.size.y;
                    b = Measure(m);
                    Vector3 off = visual.InverseTransformPoint(new Vector3(b.center.x, b.min.y, b.center.z));
                    m.transform.localPosition -= off;
                }
            }
            rends = m.GetComponentsInChildren<Renderer>(true);
            if (rigged) BuildRig(m);

            // big HP number + bar over her head
            hud = new GameObject("Hud").transform;
            hud.SetParent(transform, false);
            hud.localPosition = new Vector3(0f, height + 0.55f, 0f);
            hpText = Level2Arena.Label(hud, new Vector3(0f, 0.38f, 0f), new Vector2(2.2f, 0.7f), maxHp.ToString(), Color.white, new Color32(110, 0, 0, 255));
            Level2Arena.Box(hud, "BarBack", new Vector3(0f, 0f, 0.01f), new Vector3(1.6f, 0.16f, 0.02f), s_barBack).GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            barFill = Level2Arena.Box(hud, "BarFill", Vector3.zero, new Vector3(1.55f, 0.11f, 0.02f), s_barFill).transform;
            barFill.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // grows in where she appears (no pop-in)
            visual.localScale = Vector3.one * 0.01f;
        }

        /// <summary>Walk loop + Hell Slammer through a manual PlayableGraph (times set from Update, no controller asset).</summary>
        private void BuildRig(GameObject m)
        {
            var anim = m.GetComponentInChildren<Animator>(true);
            if (anim == null) anim = m.AddComponent<Animator>();
            anim.applyRootMotion = false;
            anim.runtimeAnimatorController = null;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            graph = PlayableGraph.Create("L2ZombieWoman");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, 3);
            walkPlay = AnimationClipPlayable.Create(graph, s_walkClip);
            slamPlay = AnimationClipPlayable.Create(graph, s_slamClip != null ? s_slamClip : s_walkClip);
            walkPlay.SetApplyFootIK(false);
            slamPlay.SetApplyFootIK(false);
            graph.Connect(walkPlay, 0, mixer, 0);
            graph.Connect(slamPlay, 0, mixer, 1);
            deathPlay = AnimationClipPlayable.Create(graph, s_deathClip != null ? s_deathClip : s_walkClip);
            deathPlay.SetApplyFootIK(false);
            graph.Connect(deathPlay, 0, mixer, 2);
            mixer.SetInputWeight(0, 1f);
            mixer.SetInputWeight(1, 0f);
            mixer.SetInputWeight(2, 0f);
            AnimationPlayableOutput.Create(graph, "Anim", anim).SetSourcePlayable(mixer);
            walkT = Random.Range(0f, s_walkClip.length);
            graph.Play();
        }

        private void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }

        /// <summary>Walk while marching; at the team the slam clip is timed so its impact lands on the damage tick.</summary>
        private void AnimateRig(float dt, float moveSpeed, bool atTeam)
        {
            if (!graph.IsValid()) return;
            float walkLen = Mathf.Max(0.05f, s_walkClip.length);
            // one walk cycle per stride actually covered on the road (feet stay planted, no moonwalk)
            if (!atTeam && strideM > 0.01f) walkT += dt * Mathf.Min(2.4f, moveSpeed * walkLen / strideM);
            walkPlay.SetTime(walkT % walkLen);

            float target = 0f, slamTime = 0f;
            if (atTeam && s_slamClip != null && nextSlam > 0f)
            {
                float len = Mathf.Max(0.05f, s_slamClip.length);
                float hit = len * SLAM_HIT_FRAC;
                float since = SLAM_PERIOD - (nextSlam - Time.time);   // 0..period since the last damage tick
                float windupAt = SLAM_PERIOD - hit;                     // wind-up starts here → impact frame == tick
                if (since >= windupAt) { slamTime = since - windupAt; target = 1f; }
                else if (since < len - hit && slamW > 0.01f) { slamTime = hit + since; target = 1f; }   // follow-through
                else { slamTime = (float)slamPlay.GetTime(); target = 0f; }   // short breath: fade to the walk pose
            }
            slamPlay.SetTime(slamTime);
            slamW = Mathf.MoveTowards(slamW, target, dt / 0.2f);
            mixer.SetInputWeight(0, 1f - slamW);
            mixer.SetInputWeight(1, slamW);
            graph.Evaluate(0f);
        }

        /// <summary>
        /// World bounds of the baked skinned mesh over the walk cycle (the lowest foot of any step = the ground).
        /// <paramref name="standH"/> = her height in the first walk frame.
        /// </summary>
        private static Bounds MeasureWalk(GameObject m, out float standH)
        {
            standH = 0f;
            var smrs = m.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var baked = new Mesh();
            bool any = false;
            Bounds all = default;
            float len = Mathf.Max(0.05f, s_walkClip.length);
            for (int k = 0; k < 6; k++)
            {
                s_walkClip.SampleAnimation(m, len * k / 6f);
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var smr in smrs)
                {
                    smr.BakeMesh(baked, true);   // includes the renderer's scale → place with position/rotation only
                    Matrix4x4 w = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
                    var vs = baked.vertices;
                    for (int i = 0; i < vs.Length; i += 3)
                    {
                        Vector3 p = w.MultiplyPoint3x4(vs[i]);
                        if (!any) { all = new Bounds(p, Vector3.zero); any = true; } else all.Encapsulate(p);
                        if (p.y < lo) lo = p.y;
                        if (p.y > hi) hi = p.y;
                    }
                }
                if (k == 0 && hi > lo) standH = hi - lo;
            }
            Destroy(baked);
            if (!any) return Measure(m);
            return all;
        }

        private static Bounds Measure(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        private void OnEnable() { if (!s_all.Contains(this)) s_all.Add(this); }
        private void OnDisable() { s_all.Remove(this); }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var w = s_all[i];
                if (w == null || w.dead) continue;
                Vector3 c = w.transform.position;
                if (Mathf.Abs(c.x - p.x) > HALF_W) continue;
                if (c.z + 0.5f < p.z || c.z - 0.5f > p.z + step) continue;
                w.TakeDamage(damage);
                return true;
            }
            return false;
        }

        /// <summary>Drum blasts: every woman in range loses a share of her HP.</summary>
        public static void BlastNear(Vector3 at, float r)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var w = s_all[i];
                if (w == null || w.dead) continue;
                Vector3 d = w.transform.position - at; d.y = 0f;
                if (d.magnitude <= r + 0.8f) w.TakeDamage(Mathf.Max(5, Mathf.CeilToInt(w.maxHp * 0.2f)));
            }
        }

        public void TakeDamage(int d)
        {
            if (dead || d <= 0) return;
            hp -= d;
            flash = 1f;
            punch = Mathf.Min(1f, punch + 0.3f);
            if (hp <= 0) Die();
        }

        private void Die()
        {
            dead = true;
            hp = 0;
            deathT = 0f;
            deathSide = Random.value < 0.5f ? -1f : 1f;
            deathLanded = false;
            flash = 1f;
            // knocked back (away from the team) by the killing volley
            deathKnock = transform.forward * 0.7f;   // she faces -forward, so +forward is behind her
            if (hud != null) hud.gameObject.SetActive(false);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieDie(true, transform.position, false);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.12f);
        }

        private const float D_RECOIL = 0.22f, D_BUCKLE = 0.62f, D_FALL = 1.08f, D_SINK = 2.3f, D_END = 3.2f;

        /// <summary>
        /// Death (user: she used to just fall forward): the killing volley rocks her back a step, her knees give and
        /// she slumps, then she topples over BACKWARDS twisting to one side, slams on the road with a bounce and a
        /// dust burst, lies still a moment and sinks away. Pivot = her feet (the visual's origin).
        /// </summary>
        private void UpdateDeath(float dt)
        {
            if (rigged && s_deathClip != null && graph.IsValid()) { UpdateDeathClip(dt); return; }
            float prev = deathT;
            deathT += dt;
            float d = deathT, s = deathSide;
            float pitch, roll, yaw, drop;   // pitch + = backwards (top toward +Z, away from the team)

            // knock-back slide during the recoil
            if (prev < D_RECOIL)
            {
                float a = Ease(prev / D_RECOIL), b = Ease(Mathf.Min(1f, d / D_RECOIL));
                transform.position += deathKnock * (b - a);
            }

            if (d < D_RECOIL)
            {
                float k = Ease(d / D_RECOIL);
                pitch = 16f * k; roll = 5f * s * k; yaw = 0f; drop = 0f;
            }
            else if (d < D_BUCKLE)
            {
                // knees buckle: she drops and slumps forward a little, swaying
                float k = Ease((d - D_RECOIL) / (D_BUCKLE - D_RECOIL));
                pitch = Mathf.Lerp(16f, -9f, k);
                roll = Mathf.Lerp(5f, 9f, k) * s + Mathf.Sin(k * Mathf.PI * 2f) * 3f;
                yaw = 10f * s * k;
                drop = 0.13f * k;
            }
            else if (d < D_FALL)
            {
                // the topple: slow at first, then gravity takes her (ease-in)
                float k = (d - D_BUCKLE) / (D_FALL - D_BUCKLE);
                k *= k;
                pitch = Mathf.Lerp(-9f, 86f, k);
                roll = Mathf.Lerp(9f, 24f, k) * s;
                yaw = Mathf.Lerp(10f, 32f, k) * s;
                drop = Mathf.Lerp(0.13f, -0.05f, k);   // back up onto the road surface as she lies down
            }
            else
            {
                if (!deathLanded)
                {
                    deathLanded = true;
                    LandingDust();
                }
                // bounce off the road, then settle
                float k = d - D_FALL;
                float bounce = Mathf.Exp(-k * 7f) * Mathf.Sin(k * 22f) * 9f;
                pitch = 86f - Mathf.Abs(bounce);
                roll = 24f * s; yaw = 32f * s;
                drop = -0.05f;
                if (d > D_SINK) drop += 0.55f * Ease((d - D_SINK) / (D_END - D_SINK));   // sinks into the road
            }
            visual.localRotation = Quaternion.Euler(pitch, yaw, roll);
            visual.localPosition = new Vector3(0f, -drop * height, 0f);

            // tint: white hit flash, then a dull grey corpse
            flash = Mathf.MoveTowards(flash, 0f, dt * 5f);
            float grey = Mathf.Clamp01((d - D_FALL) / 0.8f) * 0.45f;
            Color c = Color.Lerp(Color.white, new Color(0.55f, 0.5f, 0.5f, 1f), grey);
            c = Color.Lerp(c, new Color(2.2f, 1.8f, 1.8f, 1f), flash);
            mpb.Clear();
            mpb.SetColor(ID_COLOR, c);
            for (int i = 0; i < rends.Length; i++) if (rends[i] != null) rends[i].SetPropertyBlock(mpb);

            if (d > D_END) Destroy(gameObject);
        }

        /// <summary>Mixamo "Zombie Death": blends in from the walk/slam pose, dust when she hits the road, then sinks.</summary>
        private void UpdateDeathClip(float dt)
        {
            deathT += dt;
            float len = Mathf.Max(0.3f, s_deathClip.length);
            float w = Mathf.Clamp01(deathT / 0.15f);
            mixer.SetInputWeight(0, (1f - w) * (1f - slamW));
            mixer.SetInputWeight(1, (1f - w) * slamW);
            mixer.SetInputWeight(2, w);
            deathPlay.SetTime(Mathf.Min(deathT, len - 0.01f));
            graph.Evaluate(0f);
            if (!deathLanded && deathT >= len * 0.6f) { deathLanded = true; LandingDust(); }
            float sinkAt = len + 0.6f;
            visual.localPosition = new Vector3(0f, deathT > sinkAt ? -0.55f * height * Ease((deathT - sinkAt) / 1f) : 0f, 0f);
            flash = Mathf.MoveTowards(flash, 0f, dt * 5f);
            float grey = Mathf.Clamp01((deathT - len * 0.6f) / 0.8f) * 0.45f;
            Color c = Color.Lerp(Color.white, new Color(0.55f, 0.5f, 0.5f, 1f), grey);
            c = Color.Lerp(c, new Color(2.2f, 1.8f, 1.8f, 1f), flash);
            mpb.Clear();
            mpb.SetColor(ID_COLOR, c);
            for (int i = 0; i < rends.Length; i++) if (rends[i] != null) rends[i].SetPropertyBlock(mpb);
            if (deathT > sinkAt + 1.1f) Destroy(gameObject);
        }

        private static float Ease(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        /// <summary>She hits the road: dust burst along where her body lands + concrete chips + a heavy shake.</summary>
        private void LandingDust()
        {
            // her body lies along her (twisted) back direction from the feet
            Vector3 along = visual.TransformDirection(Vector3.up); along.y = 0f;
            if (along.sqrMagnitude < 1e-4f) along = transform.forward;
            along.Normalize();
            Vector3 mid = transform.position + along * height * 0.5f;
            mid.y = 0.1f;

            var go = new GameObject("L2_WomanDust");
            go.transform.position = mid;
            go.transform.rotation = Quaternion.LookRotation(along, Vector3.up);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.2f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.4f, 0.95f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.8f, 0.72f, 0.6f, 0.85f), new Color(0.55f, 0.5f, 0.45f, 0.65f));
            main.gravityModifier = 0.35f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 0; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 34) });
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(height * 0.35f, 0.1f, height * 0.9f);
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sz = ps.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f));
            if (s_dust == null) s_dust = new Material(Shader.Find("Sprites/Default")) { name = "M_L2_WomanDust", color = Color.white };
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = s_dust;
            ps.Play();
            Destroy(go, 2f);

            for (int i = 0; i < 6; i++)
                L2Debris.Spawn(mid + along * (Random.Range(-0.4f, 0.4f) * height), new Color(0.42f, 0.4f, 0.38f), 0.09f, 4.5f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieAttack(mid);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.3f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dead) { UpdateDeath(dt); return; }

            if (visual.localScale.x < 0.999f)
                visual.localScale = Vector3.one * Mathf.MoveTowards(visual.localScale.x, 1f, dt / 0.6f);

            if (hpText != null && hp != shownHp)
            {
                shownHp = hp;
                hpText.text = hp.ToString();
                float k = hp / (float)maxHp;
                barFill.localScale = new Vector3(1.55f * k, 0.11f, 0.02f);
                barFill.localPosition = new Vector3(-1.55f * (1f - k) * 0.5f, 0f, -0.01f);
            }
            Level2Arena.FaceCamera(hud);
            punch = Mathf.MoveTowards(punch, 0f, dt * 4f);
            if (hpText != null) hpText.transform.localScale = Vector3.one * (1f + 0.18f * punch);

            // hit flash
            flash = Mathf.MoveTowards(flash, 0f, dt * 6f);
            if (flash > 0f || appliedFlash > 0f)   // only while a hit flash is fading
            {
                mpb.Clear();
                mpb.SetColor(ID_COLOR, Color.Lerp(Color.white, new Color(2f, 1.6f, 1.6f, 1f), flash));
                for (int i = 0; i < rends.Length; i++) if (rends[i] != null) rends[i].SetPropertyBlock(mpb);
                appliedFlash = flash;
            }

            bool moving = Level2Arena.Marching && Level2Arena.Running;
            var leader = PlayerRunnerController.Instance;
            Vector3 pos = transform.position;
            Vector3 lp = leader != null ? leader.transform.position : pos + Vector3.back * 99f;
            float gap = pos.z - lp.z;

            // movement: straight down her lane; in the open space in front of the team she turns and walks right up
            // to the PLAYER (wherever he stands) and slams him there
            bool atTeam = false;
            if (leader != null && gap <= HOME_Z)
            {
                Vector3 spot = new Vector3(Mathf.Clamp(lp.x + slot.x, -2.7f, 2.7f), 0f, lp.z + REACH + slot.y);   // just in front of him (own slot)
                Vector3 to = spot - new Vector3(pos.x, 0f, pos.z);
                atTeam = to.magnitude <= 0.35f;
                if (moving && !atTeam)
                {
                    float sp = WalkInSpeed(gap) * (gap < 4f ? 1.25f : 1f);
                    transform.position += Vector3.ClampMagnitude(to, sp * dt);
                }
                Vector3 look = lp - transform.position; look.y = 0f;
                if (look.sqrMagnitude > 0.01f) FaceDir(look, dt);
            }
            else if (moving)
            {
                transform.position += Vector3.back * WalkInSpeed(gap) * dt;
                FaceDir(Vector3.back, dt);
            }
            // how fast she really moved this frame (drives the walk cycle → no feet sliding / walking on the spot)
            Vector3 dp = transform.position - pos; dp.y = 0f;
            moveSpeed = Mathf.Lerp(moveSpeed, dt > 0f ? dp.magnitude / dt : 0f, Mathf.Clamp01(dt * 10f));

            if (rigged)
            {
                // real Mixamo walk + Hell Slammer (the rig does the body motion)
                AnimateRig(dt, moveSpeed, atTeam);
            }
            else
            {
                // heavy waddle: rocks side to side, bobs on each step, leans in
                if (moving) t += dt * (atTeam ? 0.6f : 1f);
                float step = t * 3.2f;
                float roll = Mathf.Sin(step) * 7f, bob = Mathf.Abs(Mathf.Sin(step)) * 0.06f * height;
                float slam = atTeam ? Mathf.Clamp01(1f - (nextSlam - Time.time) / 1.3f) : 0f;
                visual.localPosition = new Vector3(0f, bob, 0f);
                visual.localRotation = Quaternion.Euler(6f + slam * slam * 22f, Mathf.Sin(step * 0.5f) * 5f, roll);
            }

            if (!moving || !atTeam) return;
            // at the player: slams the squad every 1.3 s
            if (Time.time < nextSlam) return;
            if (nextSlam == 0f) { nextSlam = Time.time + 0.6f; return; }
            nextSlam = Time.time + SLAM_PERIOD;
            int left = SLAM;
            if (PowerStripManager.IsActive) left = PowerStripManager.Instance.AbsorbHits(SLAM);
            else while (left > 0 && leader.DeductSquadMember()) left--;
            if (left > 0) leader.TakeDamage(Mathf.Max(left, Mathf.CeilToInt(leader.MaxHealth * 0.3f)));
            Vector3 at = new Vector3(lp.x, 0.05f, lp.z + 0.5f);   // the smash lands ON the player
            SmashFx.Spawn(at, 1.3f, SLAM);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieAttack(at);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.25f);
            BaseBreachFlash.Pulse(0.4f);
        }
    }

    // ═════════════════════════════════════════════════════════════════════
    //  RED EXPLOSIVE DRUM — a detailed 200 L oil drum built in code (lathe mesh: rolled rims, two ribs, recessed
    //  lids with bungs; painted texture with wear, hazard bands and warning signs). Pushed toward the team by its
    //  zombies; 3 bullets set it off. Reaching the team = it blows up on the team.
    // ═════════════════════════════════════════════════════════════════════
    public class L2ExplosiveDrum : MonoBehaviour
    {
        private static readonly List<L2ExplosiveDrum> s_all = new List<L2ExplosiveDrum>();
        public static void ClearRegistry() => s_all.Clear();
        public static int Count => s_all.Count;

        private const float H = 1.12f, R = 0.37f;
        private static readonly int ID_COLOR = Shader.PropertyToID("_Color");
        private float appliedFlash;
        public float speed = 2.2f;
        private int hits = 3;
        private float blast = 3.4f;
        private bool exploded;
        private float flash, chainAt = -1f, t, wobble;
        private Transform body, ring;
        private Renderer bodyR, ringR;
        private TextMeshPro hpText;
        private MaterialPropertyBlock mpb;

        private static Mesh s_mesh;
        private static Material s_paint, s_ring;

        public static L2ExplosiveDrum Spawn(Transform parent, Vector3 worldPos, float marchSpeed, int bullets = 3, float blastRadius = 3.4f)
        {
            var go = new GameObject("L2_ExplosiveDrum");
            go.transform.SetParent(parent != null ? parent : Level2Arena.Root, true);
            go.transform.position = new Vector3(worldPos.x, 0f, worldPos.z);
            var d = go.AddComponent<L2ExplosiveDrum>();
            d.speed = marchSpeed;
            d.hits = Mathf.Max(1, bullets);
            d.blast = blastRadius;
            d.Init();
            return d;
        }

        private void Init()
        {
            EnsureAssets();
            mpb = new MaterialPropertyBlock();
            wobble = Random.Range(0f, 6f);

            body = new GameObject("Drum").transform;
            body.SetParent(transform, false);
            body.localRotation = Quaternion.Euler(0f, Random.Range(-25f, 25f), 0f);   // signs face the camera, a little varied
            body.gameObject.AddComponent<MeshFilter>().sharedMesh = s_mesh;
            bodyR = body.gameObject.AddComponent<MeshRenderer>();
            bodyR.sharedMaterial = s_paint;
            bodyR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

            var r = GameObject.CreatePrimitive(PrimitiveType.Quad);
            r.name = "DangerGlow";
            Destroy(r.GetComponent<Collider>());
            ring = r.transform;
            ring.SetParent(transform, false);
            ring.localPosition = new Vector3(0f, 0.03f, 0f);
            ring.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ringR = r.GetComponent<MeshRenderer>();
            ringR.sharedMaterial = s_ring;
            ringR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            hpText = Level2Arena.Label(transform, new Vector3(0f, H + 0.42f, 0f), new Vector2(1.1f, 0.5f), hits.ToString(),
                                       new Color(1f, 0.9f, 0.25f), new Color32(90, 10, 0, 255));
        }

        private static void EnsureAssets()
        {
            if (s_mesh != null) return;
            s_mesh = BuildDrumMesh();
            s_paint = Level2Arena.Lit("M_L2_RedDrum", Color.white, 0.62f, 0.35f);
            s_paint.mainTexture = BuildPaintTexture();
            s_ring = Level2Arena.Unlit("M_L2_DangerGlow", new Color(1f, 0.15f, 0.08f, 0.45f), true);
        }

        // ── lathe mesh ──
        private static Mesh BuildDrumMesh()
        {
            const int SEG = 40;
            const float rim = 0.014f, rib = 0.017f, inset = 0.035f;
            float r1 = H * 0.33f, r2 = H * 0.67f;
            // profile (radius, height) from the bottom centre round the outside to the top centre
            var prof = new List<Vector2>
            {
                new Vector2(0f, inset), new Vector2(R - 0.03f, inset),
                new Vector2(R - 0.03f, 0.004f), new Vector2(R + rim, 0.004f), new Vector2(R + rim, 0.03f), new Vector2(R, 0.045f),
                new Vector2(R, r1 - 0.035f), new Vector2(R + rib, r1 - 0.012f), new Vector2(R + rib, r1 + 0.012f), new Vector2(R, r1 + 0.035f),
                new Vector2(R, r2 - 0.035f), new Vector2(R + rib, r2 - 0.012f), new Vector2(R + rib, r2 + 0.012f), new Vector2(R, r2 + 0.035f),
                new Vector2(R, H - 0.045f), new Vector2(R + rim, H - 0.03f), new Vector2(R + rim, H), new Vector2(R - 0.03f, H),
                new Vector2(R - 0.03f, H - inset), new Vector2(0f, H - inset),
            };
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int b = 0; b < prof.Count - 1; b++)
            {
                Vector2 a = prof[b], c = prof[b + 1];
                Vector2 dir = (c - a).normalized;
                Vector2 pn = new Vector2(dir.y, -dir.x);     // outward normal in the profile plane
                int baseIdx = v.Count;
                bool cap = Mathf.Abs(a.y - c.y) < 1e-4f && (a.x < 0.01f || c.x < 0.01f);
                for (int s = 0; s <= SEG; s++)
                {
                    float ang = s / (float)SEG * Mathf.PI * 2f;
                    float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                    for (int e = 0; e < 2; e++)
                    {
                        Vector2 p = e == 0 ? a : c;
                        v.Add(new Vector3(p.x * cs, p.y, p.x * sn));
                        n.Add(new Vector3(pn.x * cs, pn.y, pn.x * sn).normalized);
                        if (cap) uv.Add(new Vector2(0.5f + cs * p.x / R * 0.06f, (p.y > H * 0.5f ? 0.985f : 0.015f) + sn * p.x / R * 0.012f));
                        else uv.Add(new Vector2(s / (float)SEG, Mathf.Clamp01(p.y / H)));
                    }
                }
                for (int s = 0; s < SEG; s++)
                {
                    int i0 = baseIdx + s * 2, i1 = i0 + 1, i2 = i0 + 2, i3 = i0 + 3;
                    tri.Add(i0); tri.Add(i1); tri.Add(i3);
                    tri.Add(i0); tri.Add(i3); tri.Add(i2);
                }
            }
            // two bung caps on the top lid
            AddCylinder(v, n, uv, tri, new Vector3(0.18f, H - inset, 0.06f), 0.045f, 0.03f);
            AddCylinder(v, n, uv, tri, new Vector3(-0.2f, H - inset, -0.05f), 0.03f, 0.025f);

            var m = new Mesh { name = "L2_DrumMesh" };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }

        private static void AddCylinder(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> tri, Vector3 at, float r, float h)
        {
            const int S = 12;
            int b = v.Count;
            for (int s = 0; s <= S; s++)
            {
                float a = s / (float)S * Mathf.PI * 2f, cs = Mathf.Cos(a), sn = Mathf.Sin(a);
                v.Add(at + new Vector3(cs * r, 0f, sn * r)); n.Add(new Vector3(cs, 0f, sn)); uv.Add(new Vector2(0.5f, 0.99f));
                v.Add(at + new Vector3(cs * r, h, sn * r)); n.Add(new Vector3(cs, 0f, sn)); uv.Add(new Vector2(0.5f, 0.99f));
            }
            for (int s = 0; s < S; s++) { int i = b + s * 2; tri.Add(i); tri.Add(i + 1); tri.Add(i + 3); tri.Add(i); tri.Add(i + 3); tri.Add(i + 2); }
            int c = v.Count;
            v.Add(at + Vector3.up * h); n.Add(Vector3.up); uv.Add(new Vector2(0.5f, 0.99f));
            for (int s = 0; s <= S; s++)
            {
                float a = s / (float)S * Mathf.PI * 2f;
                v.Add(at + new Vector3(Mathf.Cos(a) * r, h, Mathf.Sin(a) * r)); n.Add(Vector3.up); uv.Add(new Vector2(0.5f, 0.99f));
            }
            for (int s = 0; s < S; s++) { tri.Add(c); tri.Add(c + s + 2); tri.Add(c + s + 1); }
        }

        // ── painted texture: glossy red with wear, black/yellow hazard bands near the rims, two warning signs ──
        private static Texture2D BuildPaintTexture()
        {
            const int W = 1024, Hh = 512;
            var tex = new Texture2D(W, Hh, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, name = "L2_DrumPaint" };
            var px = new Color32[W * Hh];
            var rnd = new System.Random(7);
            // scratches: short light/dark streaks
            var scratch = new float[W * Hh];
            for (int k = 0; k < 260; k++)
            {
                int x0 = rnd.Next(W), y0 = rnd.Next(Hh), len = 6 + rnd.Next(40);
                float ang = (float)rnd.NextDouble() * Mathf.PI, val = rnd.NextDouble() < 0.6 ? 1f : -1f;
                for (int s = 0; s < len; s++)
                {
                    int x = (x0 + (int)(Mathf.Cos(ang) * s) + W) % W, y = y0 + (int)(Mathf.Sin(ang) * s);
                    if (y >= 0 && y < Hh) scratch[y * W + x] = val;
                }
            }
            Color red = new Color(0.78f, 0.07f, 0.05f), redDark = new Color(0.5f, 0.04f, 0.03f);
            Color yellow = new Color(1f, 0.76f, 0.05f), black = new Color(0.07f, 0.07f, 0.07f);
            for (int y = 0; y < Hh; y++)
            {
                float v = y / (float)(Hh - 1);
                for (int x = 0; x < W; x++)
                {
                    float u = x / (float)W;
                    // base paint: subtle cloudy variation + darker toward the lids (grime)
                    float noise = 0.5f + 0.25f * Mathf.Sin(u * 37f + Mathf.Sin(v * 9f) * 2f) * Mathf.Sin(v * 23f + u * 11f)
                                  + 0.12f * Mathf.Sin(u * 151f + v * 97f);
                    Color c = Color.Lerp(redDark, red, Mathf.Clamp01(0.55f + noise * 0.45f));
                    float grime = Mathf.Clamp01(1f - Mathf.Min(v, 1f - v) / 0.12f);
                    c = Color.Lerp(c, new Color(0.22f, 0.08f, 0.05f), grime * 0.55f);

                    // hazard bands (diagonal black / yellow) between the rims and the ribs
                    bool band = (v > 0.11f && v < 0.19f) || (v > 0.81f && v < 0.89f);
                    if (band)
                    {
                        float d = (u * W + v * Hh) / 26f;
                        c = (Mathf.FloorToInt(d) & 1) == 0 ? yellow : black;
                    }

                    // warning signs (front + back): yellow triangle, black border, black "!"
                    for (int sgn = 0; sgn < 2; sgn++)
                    {
                        float cu = sgn == 0 ? 0.75f : 0.25f;
                        float du = Mathf.DeltaAngle(u * 360f, cu * 360f) / 360f;   // wrap-safe
                        Vector2 p = new Vector2(-du * W, (v - 0.5f) * Hh);
                        if (Mathf.Abs(p.x) > 90f || Mathf.Abs(p.y) > 90f) continue;
                        float tri = SdTriangle(new Vector2(p.x, p.y + 8f), 62f);
                        if (tri < 0f)
                        {
                            c = tri > -9f ? black : yellow;
                            float bar = SdBox(new Vector2(p.x, p.y - 2f), new Vector2(6f, 22f));
                            float dot = new Vector2(p.x, p.y + 30f).magnitude - 7f;
                            if (bar < 0f || dot < 0f) c = black;
                        }
                        else if (tri < 1.5f) c = Color.Lerp(black, c, tri / 1.5f);
                    }

                    // wear
                    float sc = scratch[y * W + x];
                    if (sc > 0f) c = Color.Lerp(c, new Color(0.62f, 0.6f, 0.58f), 0.55f);       // bare metal
                    else if (sc < 0f) c *= 0.7f;
                    c.a = 1f;
                    px[y * W + x] = c;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        private static float SdTriangle(Vector2 p, float r)
        {
            const float k = 1.7320508f;
            p.x = Mathf.Abs(p.x) - r;
            p.y = -p.y + r / k;
            if (p.x + k * p.y > 0f) p = new Vector2(p.x - k * p.y, -k * p.x - p.y) / 2f;
            p.x -= Mathf.Clamp(p.x, -2f * r, 0f);
            return -p.magnitude * Mathf.Sign(p.y);
        }

        private static float SdBox(Vector2 p, Vector2 b)
        {
            Vector2 d = new Vector2(Mathf.Abs(p.x) - b.x, Mathf.Abs(p.y) - b.y);
            return new Vector2(Mathf.Max(d.x, 0f), Mathf.Max(d.y, 0f)).magnitude + Mathf.Min(Mathf.Max(d.x, d.y), 0f);
        }

        // ── runtime ──
        private void OnEnable() { if (!s_all.Contains(this)) s_all.Add(this); }
        private void OnDisable() { s_all.Remove(this); }

        public static bool TryBulletHit(Vector3 p, float step)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var d = s_all[i];
                if (d == null || d.exploded) continue;
                Vector3 c = d.transform.position;
                if (Mathf.Abs(c.x - p.x) > R + 0.15f) continue;
                if (c.z < p.z - R || c.z > p.z + step + R) continue;
                d.Hit();
                return true;
            }
            return false;
        }

        public static void ChainNear(Vector3 at, float r)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var d = s_all[i];
                if (d == null || d.exploded) continue;
                Vector3 o = d.transform.position - at; o.y = 0f;
                if (o.magnitude <= r && d.chainAt < 0f) d.chainAt = Time.time + 0.18f;
            }
        }

        private void Hit()
        {
            hits--;
            flash = 1f;
            if (hpText != null) hpText.text = Mathf.Max(0, hits).ToString();
            if (hits <= 0) Explode();
        }

        private void Explode()
        {
            if (exploded) return;
            exploded = true;
            s_all.Remove(this);
            Level2Arena.Explode(transform.position + Vector3.up * 0.5f, blast);
            Destroy(gameObject);
        }

        private void Update()
        {
            t += Time.deltaTime;
            if (chainAt >= 0f && Time.time >= chainAt) { Explode(); return; }

            // pushed along by the zombies behind it: small rocking wobble while it moves
            bool moving = Level2Arena.ArmyMarching && Level2Arena.Running;
            if (moving)
            {
                transform.position += Vector3.back * Level2Arena.MarchSpeed(speed, transform.position.z) * Time.deltaTime;
                var leader = PlayerRunnerController.Instance;
                if (transform.position.z - leader.transform.position.z < 1.4f) { Explode(); return; }   // reached the team
            }
            float rock = moving ? Mathf.Sin(t * 7f + wobble) * 4f : 0f;
            if (body != null) body.localRotation = Quaternion.Euler(rock, body.localEulerAngles.y, rock * 0.5f);

            float pulse = 0.5f + 0.5f * Mathf.Sin(t * 6f);
            mpb.Clear();
            mpb.SetColor(ID_COLOR, new Color(1f, 0.15f, 0.08f, 0.22f + 0.35f * pulse));
            ringR.SetPropertyBlock(mpb);
            ring.localScale = Vector3.one * (1.5f + 0.25f * pulse);
            if (hpText != null) Level2Arena.FaceCamera(hpText.transform);

            // hit: flashes white and squashes
            flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime * 7f);
            if (flash > 0f || appliedFlash > 0f)   // only while a hit flash is fading (not every frame)
            {
                if (body != null) body.localScale = new Vector3(1f + flash * 0.1f, 1f - flash * 0.07f, 1f + flash * 0.1f);
                mpb.Clear();
                mpb.SetColor(ID_COLOR, Color.Lerp(Color.white, new Color(2.2f, 2.2f, 2.2f, 1f), flash));
                bodyR.SetPropertyBlock(mpb);
                appliedFlash = flash;
            }
        }
    }

    // ═════════════════════════════════════════════════════════════════════
    //  EXPLOSION FX (fireball + fire burst + smoke + flying scraps)
    // ═════════════════════════════════════════════════════════════════════
    public class L2Explosion : MonoBehaviour
    {
        private static Material s_ball, s_fire, s_smoke;
        private Transform ball;
        private Renderer ballR;
        private MaterialPropertyBlock mpb;
        private float t, radius, life;
        private bool small;

        // finished effects are kept and replayed: building particle systems mid-fight caused hitches
        private static readonly Stack<L2Explosion> s_poolSmall = new Stack<L2Explosion>(), s_poolBig = new Stack<L2Explosion>();
        private ParticleSystem[] systems;

        public static void Spawn(Vector3 at, float radius, bool small)
        {
            var pool = small ? s_poolSmall : s_poolBig;
            while (pool.Count > 0)
            {
                var old = pool.Pop();
                if (old == null) continue;
                old.Replay(at, radius);
                return;
            }
            var go = new GameObject(small ? "L2_Puff" : "L2_Explosion");
            go.transform.position = at;
            Object.DontDestroyOnLoad(go);
            go.AddComponent<L2Explosion>().Init(radius, small);
        }

        private void Replay(Vector3 at, float r)
        {
            transform.position = at;
            radius = r;
            t = 0f;
            gameObject.SetActive(true);
            ball.gameObject.SetActive(true);
            ball.localScale = Vector3.one * 0.3f;
            for (int i = 0; i < systems.Length; i++) { systems[i].Clear(); systems[i].Play(false); }
            if (!small) for (int i = 0; i < 7; i++) L2Debris.Spawn(at, new Color(0.7f, 0.1f, 0.07f), 0.12f, 8f);
        }

        private void Init(float r, bool isSmall)
        {
            radius = r;
            small = isSmall;
            life = small ? 0.3f : 0.55f;
            if (s_ball == null)
            {
                s_ball = Level2Arena.Unlit("M_L2_Fireball", Color.white, true);
                s_fire = Level2Arena.Unlit("M_L2_Fire", Color.white, true);
                s_smoke = Level2Arena.Unlit("M_L2_Smoke", Color.white, true);
            }
            mpb = new MaterialPropertyBlock();

            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "Fireball";
            Destroy(q.GetComponent<Collider>());
            ball = q.transform;
            ball.SetParent(transform, false);
            ballR = q.GetComponent<MeshRenderer>();
            ballR.sharedMaterial = s_ball;
            ballR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            Burst(gameObject, s_fire, small ? 6 : 44, small ? 0.25f : 0.55f, small ? 3f : 9f, small ? 0.3f : 0.85f,
                  new Color(1f, 0.85f, 0.3f), new Color(1f, 0.35f, 0.05f), 0.2f);
            if (!small)
            {
                var smoke = new GameObject("Smoke");
                smoke.transform.SetParent(transform, false);
                Burst(smoke, s_smoke, 20, 1.1f, 2.5f, 1.5f, new Color(0.3f, 0.28f, 0.26f, 0.7f), new Color(0.15f, 0.14f, 0.13f, 0.5f), -0.15f);
                for (int i = 0; i < 7; i++) L2Debris.Spawn(transform.position, new Color(0.7f, 0.1f, 0.07f), 0.12f, 8f);
            }
            systems = GetComponentsInChildren<ParticleSystem>(true);
        }

        private static void Burst(GameObject host, Material mat, int count, float lifeTime, float speed, float size, Color a, Color b, float gravity)
        {
            var ps = host.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.2f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeTime * 0.6f, lifeTime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size * 1.3f);
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission;
            em.rateOverTime = 0;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.3f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 1.4f)));
            host.GetComponent<ParticleSystemRenderer>().sharedMaterial = mat;
            ps.Play();
        }

        private void Update()
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / life);
            if (t >= (small ? 0.8f : 2.3f))
            {
                gameObject.SetActive(false);
                (small ? s_poolSmall : s_poolBig).Push(this);
                return;
            }
            if (ball == null || !ball.gameObject.activeSelf) return;
            Level2Arena.FaceCamera(ball);
            ball.localScale = Vector3.one * Mathf.Lerp(0.3f, radius * (small ? 1.6f : 2.2f), 1f - (1f - k) * (1f - k));
            Color c = Color.Lerp(new Color(1f, 0.95f, 0.6f), new Color(1f, 0.3f, 0.02f), k);
            c.a = 1f - k * k;
            mpb.SetColor("_Color", c);
            ballR.SetPropertyBlock(mpb);
            if (k >= 1f) ball.gameObject.SetActive(false);
        }
    }

    /// <summary>A scrap that flies out, falls, bounces once and fades (no physics engine needed).</summary>
    public class L2Debris : MonoBehaviour
    {
        private const int MAX = 48;      // never more scraps than this on screen: the oldest is reused
        private Vector3 vel, spin;
        private float t;
        private Renderer rend;
        private static Material s_mat;
        private static MaterialPropertyBlock s_mpb;
        private static readonly L2Debris[] s_ring = new L2Debris[MAX];
        private static int s_next;

        public static void Spawn(Vector3 at, Color c, float size, float force)
        {
            if (s_mat == null) s_mat = Level2Arena.Lit("M_L2_Debris", Color.white, 0.4f, 0.3f);
            if (s_mpb == null) s_mpb = new MaterialPropertyBlock();
            var d = s_ring[s_next];
            if (d == null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "L2_Debris";
                Destroy(go.GetComponent<Collider>());
                DontDestroyOnLoad(go);
                d = go.AddComponent<L2Debris>();
                d.rend = go.GetComponent<MeshRenderer>();
                d.rend.sharedMaterial = s_mat;
                d.rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                s_ring[s_next] = d;
            }
            s_next = (s_next + 1) % MAX;
            var tr = d.transform;
            tr.position = at + Random.insideUnitSphere * 0.3f;
            tr.localScale = new Vector3(size * Random.Range(1f, 3f), size * 0.4f, size * Random.Range(0.8f, 1.6f));
            tr.rotation = Random.rotation;
            s_mpb.SetColor("_Color", c);
            d.rend.SetPropertyBlock(s_mpb);
            Vector3 dir = Random.onUnitSphere; dir.y = Mathf.Abs(dir.y) + 0.6f;
            d.vel = dir.normalized * force * Random.Range(0.5f, 1f);
            d.spin = Random.insideUnitSphere * 720f;
            d.t = 0f;
            d.gameObject.SetActive(true);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            t += dt;
            vel += Vector3.down * 18f * dt;
            Vector3 p = transform.position + vel * dt;
            if (p.y < 0.05f) { p.y = 0.05f; vel = new Vector3(vel.x * 0.4f, -vel.y * 0.3f, vel.z * 0.4f); spin *= 0.5f; }
            transform.position = p;
            transform.Rotate(spin * dt, Space.World);
            if (t > 1.6f) transform.localScale *= 1f - Mathf.Clamp01(dt * 4f);
            if (t > 2.2f) gameObject.SetActive(false);
        }
    }
}
