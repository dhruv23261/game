using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using TMPro;
using MobControl.Combat;

namespace MobControl.Level
{
    // ═════════════════════════════════════════════════════════════════════
    //  LEVEL 3 FINALE (user's reference ads "BREAK THE HORDE / BLAST THE BOSS"):
    //    L3GateBlocks  — two dark armored blocks (user's Meshy "L3_GateBlock", Resources/Level3/Gate) framing the
    //                    channel the red horde pours out of, hazard stripes on top, the horde count on the gate.
    //    L3ZombieBrute — the giant zombie boss (user's Meshy "L3_ZombieBrute" rigged in Mixamo: Walking, Mutant Punch,
    //                    Zombie Death; Resources/Level3/Brute). Walks out of the gate, punches the squad, big blast on death.
    // ═════════════════════════════════════════════════════════════════════
    public static class L3GateBlocks
    {
        private static Material s_metal, s_hazard;
        public const float WALL_LEN = 9f, BLOCK_H = 1.35f, BLOCK_W = 0.8f;

        public static Material Metal { get { Ensure(); return s_metal; } }
        public static Material Hazard { get { Ensure(); return s_hazard; } }

        private static void Ensure()
        {
            if (s_metal != null) return;
            s_metal = Level2Arena.Lit("M_L3_GateMetal", Color.white, 0.4f, 0.55f);
            var tex = Resources.Load<Texture2D>("Level3/Gate/GateBlock_Mat0");
            if (tex != null) s_metal.mainTexture = tex; else s_metal.color = new Color(0.22f, 0.23f, 0.25f);
            s_hazard = Level2Arena.Lit("M_L3_Hazard", Color.white, 0.35f, 0.1f);
            s_hazard.mainTexture = HazardTexture();
        }

        /// <summary>One armored block (user's Meshy model, 2.0 x 0.8 x 1.2 units, long on X) of the given size,
        /// standing on the road at <paramref name="localPos"/>. <paramref name="lengthOnX"/>: long side across the road
        /// (a gate) instead of along it (a wall).</summary>
        public static Transform MakeBlock(Transform parent, Vector3 localPos, float length, float h, float w, bool lengthOnX, Material metal)
        {
            var src = Resources.Load<GameObject>("Level3/Gate/GateBlock");
            Transform t;
            if (src != null)
            {
                float u = L3Units.Fix("Level3/Gate/GateBlock", 2.0f);
                var b = Object.Instantiate(src);
                foreach (var c in b.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
                foreach (var r in b.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = new Material[r.sharedMaterials.Length];
                    for (int i = 0; i < mats.Length; i++) mats[i] = metal;
                    r.sharedMaterials = mats;
                }
                var holder = new GameObject("Block").transform;
                holder.SetParent(parent, false);
                holder.localPosition = localPos;
                b.transform.SetParent(holder, false);
                b.transform.localRotation = lengthOnX ? Quaternion.identity : Quaternion.Euler(0f, 90f, 0f);
                b.transform.localScale = new Vector3(length / 2.0f, h / 0.8f, w / 1.2f) * u;
                b.transform.localPosition = new Vector3(0f, h * 0.5f, 0f);
                t = holder;
            }
            else
            {
                var holder = new GameObject("Block").transform;
                holder.SetParent(parent, false);
                holder.localPosition = localPos;
                Level2Arena.Box(holder, "Box", new Vector3(0f, h * 0.5f, 0f), lengthOnX ? new Vector3(length, h, w) : new Vector3(w, h, length), metal);
                t = holder;
            }
            return t;
        }

        /// <summary>The two long armored walls that frame the horde's channel (half-width <paramref name="channelHalf"/>),
        /// starting at world <paramref name="worldZ"/> and running WALL_LEN up the road, with a red runway between them.</summary>
        public static Transform Build(Transform parent, float worldZ, float channelHalf, float totalLength = WALL_LEN)
        {
            Ensure();
            var root = new GameObject("L3_HordeGate").transform;
            root.SetParent(parent, true);
            root.position = new Vector3(0f, 0f, worldZ);
            foreach (float s in new[] { -1f, 1f })
            {
                float x = s * (channelHalf + BLOCK_W * 0.5f);
                for (int k = 0; k < 2; k++)
                {
                    float z = (k + 0.5f) * WALL_LEN * 0.5f;
                    MakeBlock(root, new Vector3(x, 0f, z), WALL_LEN * 0.5f, BLOCK_H, BLOCK_W, false, s_metal);
                    Level2Arena.Box(root, "Hazard", new Vector3(x, BLOCK_H + 0.03f, z), new Vector3(BLOCK_W * 0.5f, 0.06f, WALL_LEN * 0.49f), s_hazard);
                }
                // user: the walls run all the way up the road to the far end. Past the near blocks they are plain boxes
                // in the same metal (the Meshy block is 15k tris each — dozens of them would be too heavy on phones)
                const float SEG = 12f;
                for (float z0 = WALL_LEN; z0 < totalLength - 0.01f; z0 += SEG)
                {
                    float len = Mathf.Min(SEG, totalLength - z0);
                    float zc = z0 + len * 0.5f;
                    Level2Arena.Box(root, "WallFar", new Vector3(x, BLOCK_H * 0.5f, zc), new Vector3(BLOCK_W, BLOCK_H, len), s_metal);
                    Level2Arena.Box(root, "Hazard", new Vector3(x, BLOCK_H + 0.03f, zc), new Vector3(BLOCK_W * 0.5f, 0.06f, len * 0.98f), s_hazard);
                }
            }
            // (no red runway between the walls — user: plain road)
            return root;
        }

        private static Texture2D HazardTexture()
        {
            const int N = 64;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "L3_Hazard", wrapMode = TextureWrapMode.Repeat };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                    px[y * N + x] = ((x + y) / 16) % 2 == 0 ? new Color32(250, 200, 20, 255) : new Color32(25, 25, 25, 255);
            t.SetPixels32(px);
            t.Apply();
            return t;
        }
    }

/// <summary>Keeps a label turned to the camera.</summary>
    public class L3FaceCamera : MonoBehaviour
    {
        private void LateUpdate() => Level2Arena.FaceCamera(transform);
    }

    public class L3ZombieBrute : MonoBehaviour
    {
        private static readonly List<L3ZombieBrute> s_all = new List<L3ZombieBrute>();
        public static void ClearRegistry() => s_all.Clear();

        public bool IsDead => dead;
        public float HpRatio => maxHp > 0 ? hp / (float)maxHp : 0f;
        /// <summary>Level 9: seconds the brute is held in place (the guardian is wrestling it). It does not walk meanwhile.</summary>
        public float Hold;
        public float MinSpotX = -2.4f, MaxSpotX = 2.4f;
        /// <summary>Level 9 walk-in path (NaN = off): straight down the road at <see cref="PathX"/> while more than
        /// <see cref="PathFarZ"/> m ahead of the squad, at <see cref="PathSqueezeX"/> down to <see cref="PathNearZ"/>
        /// (round the block), then straight for the squad as usual.</summary>
        public float PathX = float.NaN, PathSqueezeX, PathFarZ = 14f, PathNearZ = 5.5f;
        /// <summary>Stride multiplier while still far (more than 12 m) up the road.</summary>
        public float FarSpeedMul = 1.45f;
        /// <summary>Its own spot in front of the squad (x side, z back) so a group of brutes stands side by side.</summary>
        public Vector2 SpotOffset;
        /// <summary>False for a mid-level brute (Level 4 ghoul): its death gets a big boom, not the "level done" sting.</summary>
        public bool FinalBoss = true;

        private const float HALF_W = 1.15f;
        private const float REACH = 2.0f;                       // stops this far in front of the player
        private const float PUNCH_PERIOD = 1.7f, PUNCH_HIT_FRAC = 0.45f;
        private const int PUNCH_LOST = 7;                      // the final boss hits HARD (user)
        private const float WALK_STRIDE_PER_HIPS = 171f / 77f;  // the user's Mixamo walk: hips travel 171 per cycle at 77 high
        private static readonly int ID_COLOR = Shader.PropertyToID("_Color");

        private static GameObject s_model;
        private static AnimationClip s_walk, s_punch, s_death;
        private AnimationClip myWalk, myPunch, myDeath;   // this instance's clips (two bosses of different models can be alive at once)
        private static Material s_mat, s_barBack, s_barFill;
        private static bool s_loaded;
        public const string DEFAULT_FOLDER = "Level3/Brute";
        /// <summary>Model folder for the NEXT spawn (Walk.fbx + Punch|Attack + Death, ZombieBrute|Body_Mat0 texture).
        /// Level 9 sets its green mutant here; every other level uses the default.</summary>
        public static string ModelFolder = DEFAULT_FOLDER;
        private static string s_loadedFolder;

        private float speed, height, flash, punchPop, nextPunch, deathT, walkT, punchW, moveSpeed, strideM, appliedFlash;
        private Color skinTint = Color.white;
        private bool skinTintDirty;
        private int hp, maxHp, shownHp = -1;
        private float shownHpF = -1f, hudHideT = -1f;   // displayed HP counts down smoothly toward hp
        private bool dead, blasted;
        private Transform visual, hud, barFill;
        private TextMeshPro hpText;
        private Renderer[] rends;
        private MaterialPropertyBlock mpb;
        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private AnimationClipPlayable walkPlay, punchPlay, deathPlay;

        public static L3ZombieBrute Spawn(Transform parent, Vector3 worldPos, int hp, float walkSpeed, float heightM)
        {
            Load();
            var go = new GameObject("L3_ZombieBrute");
            go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(worldPos.x, 0f, worldPos.z);
            go.transform.rotation = Quaternion.LookRotation(Vector3.back);
            var b = go.AddComponent<L3ZombieBrute>();
            b.Init(hp, walkSpeed, heightM);
            return b;
        }

        private static void Load()
        {
            string folder = string.IsNullOrEmpty(ModelFolder) ? DEFAULT_FOLDER : ModelFolder;
            if (s_loaded && s_loadedFolder == folder) return;
            s_loaded = true;
            s_loadedFolder = folder;
            s_model = Resources.Load<GameObject>(folder + "/Walk");
            s_walk = Clip(folder + "/Walk");
            if (s_model == null || s_walk == null) { folder = DEFAULT_FOLDER; s_model = Resources.Load<GameObject>(folder + "/Walk"); s_walk = Clip(folder + "/Walk"); }
            s_punch = Clip(folder + "/Punch") ?? Clip(folder + "/Attack");
            s_death = Clip(folder + "/Death");
            s_mat = Level2Arena.Lit("M_L3_ZombieBrute", Color.white, 0.25f, 0f);
            var tex = Resources.Load<Texture2D>(folder + "/ZombieBrute") ?? Resources.Load<Texture2D>(folder + "/Body_Mat0");
            if (tex != null) s_mat.mainTexture = tex; else s_mat.color = new Color(0.85f, 0.4f, 0.3f);
            s_barBack = Level2Arena.Unlit("M_L3_BruteBarBack", new Color(0.1f, 0.03f, 0.03f, 0.85f));
            s_barFill = Level2Arena.Unlit("M_L3_BruteBarFill", new Color(1f, 0.18f, 0.12f, 1f));
        }

        private static AnimationClip Clip(string path)
        {
            foreach (var c in Resources.LoadAll<AnimationClip>(path))
                if (c != null && !c.name.StartsWith("__preview__")) return c;
            return null;
        }

        private void OnEnable() { if (!s_all.Contains(this)) s_all.Add(this); }
        private void OnDisable() { s_all.Remove(this); }
        private void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }

        private void Init(int hitPoints, float walkSpeed, float heightM)
        {
            maxHp = hp = Mathf.Max(1, hitPoints);
            myWalk = s_walk; myPunch = s_punch; myDeath = s_death;   // its own clips: another boss may load a different model folder later
            speed = walkSpeed;
            height = heightM;
            mpb = new MaterialPropertyBlock();
            visual = new GameObject("Body").transform;
            visual.SetParent(transform, false);
            GameObject m;
            bool rigged = s_model != null && s_walk != null;
            if (rigged) m = Instantiate(s_model);
            else
            {
                m = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Destroy(m.GetComponent<Collider>());
            }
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
            // Mixamo characters face +Z: turn it toward the team (-Z of this object is "forward" for the walk)
            m.transform.localRotation = Quaternion.identity;
            if (rigged)
            {
                Bounds wb = MeasureWalk(m, out float standH);
                if (standH > 1e-4f)
                {
                    m.transform.localScale *= height / standH;
                    wb = MeasureWalk(m, out standH);
                    Vector3 off = visual.InverseTransformPoint(new Vector3(wb.center.x, wb.min.y, wb.center.z));
                    m.transform.localPosition -= off;
                }
                s_walk.SampleAnimation(m, 0f);
                Transform hips = null;
                foreach (var tr in m.GetComponentsInChildren<Transform>(true))
                    if (tr.name.EndsWith("Hips")) { hips = tr; break; }
                float hipsY = hips != null ? hips.position.y - transform.position.y : height * 0.45f;
                strideM = WALK_STRIDE_PER_HIPS * Mathf.Max(0.1f, hipsY);
                foreach (var smr in m.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    Bounds eb = smr.localBounds;
                    eb.Expand(eb.size.magnitude * 0.6f);   // punches and the death fall swing far out
                    smr.localBounds = eb;
                    smr.quality = SkinQuality.Bone2;   // phones: cheaper skinning
                }
                BuildRig(m);
            }
            else
            {
                m.transform.localScale = new Vector3(height * 0.45f, height * 0.5f, height * 0.45f);
                m.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
            }
            rends = m.GetComponentsInChildren<Renderer>(true);

            hud = new GameObject("Hud").transform;
            hud.SetParent(transform, false);
            hud.localPosition = new Vector3(0f, height + 0.6f, 0f);
            hpText = Level2Arena.Label(hud, new Vector3(0f, 0.42f, 0f), new Vector2(2.6f, 0.8f), maxHp.ToString(), Color.white, new Color32(110, 0, 0, 255));
            Level2Arena.Box(hud, "BarBack", new Vector3(0f, 0f, 0.01f), new Vector3(2.0f, 0.18f, 0.02f), s_barBack).GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            barFill = Level2Arena.Box(hud, "BarFill", Vector3.zero, new Vector3(1.95f, 0.13f, 0.02f), s_barFill).transform;
            barFill.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            visual.localScale = Vector3.one * 0.01f;   // grows in at the gate
        }

        private void BuildRig(GameObject m)
        {
            var anim = m.GetComponentInChildren<Animator>(true);
            if (anim == null) anim = m.AddComponent<Animator>();
            anim.applyRootMotion = false;
            anim.runtimeAnimatorController = null;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            graph = PlayableGraph.Create("L3ZombieBrute");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, 3);
            walkPlay = AnimationClipPlayable.Create(graph, s_walk);
            punchPlay = AnimationClipPlayable.Create(graph, s_punch != null ? s_punch : s_walk);
            deathPlay = AnimationClipPlayable.Create(graph, s_death != null ? s_death : s_walk);
            walkPlay.SetApplyFootIK(false); punchPlay.SetApplyFootIK(false); deathPlay.SetApplyFootIK(false);
            graph.Connect(walkPlay, 0, mixer, 0);
            graph.Connect(punchPlay, 0, mixer, 1);
            graph.Connect(deathPlay, 0, mixer, 2);
            mixer.SetInputWeight(0, 1f); mixer.SetInputWeight(1, 0f); mixer.SetInputWeight(2, 0f);
            AnimationPlayableOutput.Create(graph, "Anim", anim).SetSourcePlayable(mixer);
            graph.Play();
        }

        /// <summary>Bounds of the baked skinned mesh over the walk cycle; <paramref name="standH"/> = height at frame 0.</summary>
        private static Bounds MeasureWalk(GameObject m, out float standH)
        {
            standH = 0f;
            var smrs = m.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var baked = new Mesh();
            bool any = false;
            Bounds all = default;
            float len = Mathf.Max(0.05f, s_walk.length);
            for (int k = 0; k < 6; k++)
            {
                s_walk.SampleAnimation(m, len * k / 6f);
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var smr in smrs)
                {
                    smr.BakeMesh(baked, true);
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
            return all;
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var b = s_all[i];
                if (b == null || b.dead) continue;
                Vector3 c = b.transform.position;
                if (Mathf.Abs(c.x - p.x) > HALF_W) continue;
                if (c.z + 0.6f < p.z || c.z - 0.6f > p.z + step) continue;
                b.TakeDamage(damage);
                return true;
            }
            return false;
        }

        public static void BlastNear(Vector3 at, float r)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var b = s_all[i];
                if (b == null || b.dead) continue;
                Vector3 d = b.transform.position - at; d.y = 0f;
                if (d.magnitude <= r + 1f) b.TakeDamage(Mathf.Max(5, Mathf.CeilToInt(b.maxHp * 0.12f)));
            }
        }

        /// <summary>Level 9: the brute waits at the back of the army with its HP bar hidden until it is released.</summary>
        public void SetHudVisible(bool on) { if (hud != null) hud.gameObject.SetActive(on); }

        public void SetSkinTint(Color tint)
        {
            skinTint = tint;
            skinTintDirty = true;
            appliedFlash = -1f;
        }

        /// <summary>Level 9: full HP set when it starts walking (the squad has grown by then).</summary>
        public void ResetHp(int hitPoints)
        {
            if (dead) return;
            maxHp = hp = Mathf.Max(1, hitPoints);
            shownHpF = -1f;
            shownHp = -1;
            SetHudVisible(true);
        }

        public void TakeDamage(int d)
        {
            if (dead || d <= 0) return;
            hp -= d;
            flash = 1f;
            punchPop = Mathf.Min(1f, punchPop + 0.3f);
            if (hp <= 0) { hp = 0; dead = true; deathT = 0f; }   // the HUD counts down to 0, then hides (UpdateHud)
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (visual.localScale.x < 0.999f) visual.localScale = Vector3.one * Mathf.MoveTowards(visual.localScale.x, 1f, dt / 0.7f);
            UpdateHud(dt);
            if (dead) { UpdateDeath(dt); return; }
            Level2Arena.FaceCamera(hud);
            punchPop = Mathf.MoveTowards(punchPop, 0f, dt * 4f);
            if (hpText != null) hpText.transform.localScale = Vector3.one * (1f + 0.18f * punchPop);
            Tint(dt, 0f);

            var leader = PlayerRunnerController.Instance;
            Vector3 pos = transform.position;
            bool moving = Level2Arena.Running;
            if (Hold > 0f) { Hold -= dt; moving = false; }
            bool atTeam = false;
            if (leader != null)
            {
                Vector3 lp = leader.transform.position;
                Vector3 spot = new Vector3(Mathf.Clamp(lp.x + SpotOffset.x, MinSpotX, MaxSpotX), 0f, lp.z + REACH + SpotOffset.y);
                Vector3 to = spot - new Vector3(pos.x, 0f, pos.z);
                atTeam = to.magnitude <= 0.4f;
                // a steady walk; a longer stride while still far up the road so the walk-in does not drag
                float sp = pos.z - lp.z > 12f ? speed * FarSpeedMul : speed;
                Vector3 look = lp - transform.position; look.y = 0f;
                float dzp = pos.z - lp.z;
                if (!float.IsNaN(PathX) && dzp > PathNearZ)
                {
                    // on its walk-in path: down the road, easing sideways to the path's X (faces where it walks)
                    float tx = dzp > PathFarZ ? PathX : PathSqueezeX;
                    to = new Vector3(Mathf.Clamp((tx - pos.x) * 1.5f, -1.1f, 1.1f), 0f, -1f).normalized * 50f;
                    atTeam = false;
                    look = to;
                }
                if (moving && !atTeam) transform.position += Vector3.ClampMagnitude(to, sp * dt);
                if (look.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(look), 160f * dt);
                Vector3 dp = transform.position - pos; dp.y = 0f;
                moveSpeed = Mathf.Lerp(moveSpeed, dt > 0f ? dp.magnitude / dt : 0f, Mathf.Clamp01(dt * 10f));
                if (moving && atTeam) PunchTick(leader, lp);
                else nextPunch = 0f;
            }
            Animate(dt, atTeam);
        }

        /// <summary>HP number + bar: count down smoothly (user: the number jumped unevenly and the bar vanished
        /// before it reached 0). Fast enough to keep up with heavy fire, never more than ~0.25 s behind.</summary>
        private void UpdateHud(float dt)
        {
            if (hud == null || !hud.gameObject.activeSelf) return;
            if (shownHpF < 0f) shownHpF = maxHp;
            float gap = shownHpF - hp;
            if (gap > 0f) shownHpF = Mathf.Max(hp, shownHpF - Mathf.Max(gap * 8f, maxHp * 0.25f) * dt);
            else shownHpF = hp;
            int show = Mathf.CeilToInt(shownHpF - 0.001f);
            if (hpText != null && show != shownHp)
            {
                shownHp = show;
                hpText.text = show.ToString();
                float k = Mathf.Clamp01(shownHpF / maxHp);
                barFill.localScale = new Vector3(1.95f * k, 0.13f, 0.02f);
                barFill.localPosition = new Vector3(-1.95f * (1f - k) * 0.5f, 0f, -0.01f);
            }
            if (dead)
            {
                Level2Arena.FaceCamera(hud);
                if (show <= 0)
                {
                    if (hudHideT < 0f) hudHideT = 0.35f;   // "0" reads for a moment, then the HUD goes
                    hudHideT -= dt;
                    if (hudHideT <= 0f) hud.gameObject.SetActive(false);
                }
            }
        }

        private void PunchTick(PlayerRunnerController leader, Vector3 lp)
        {
            if (nextPunch == 0f) { nextPunch = Time.time + 0.7f; return; }
            if (Time.time < nextPunch) return;
            nextPunch = Time.time + PUNCH_PERIOD;
            Level3Bridge.HurtTeam(PUNCH_LOST, new Vector3(lp.x, 0f, lp.z + 0.6f), 0.3f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieAttack(lp);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.28f);
        }

        private void Animate(float dt, bool atTeam)
        {
            if (!graph.IsValid()) return;
            float walkLen = Mathf.Max(0.05f, myWalk.length);
            if (!atTeam && strideM > 0.01f) walkT += dt * Mathf.Min(2f, moveSpeed * walkLen / strideM);
            walkPlay.SetTime(walkT % walkLen);
            float target = 0f, pt = 0f;
            if (atTeam && myPunch != null && nextPunch > 0f)
            {
                float len = Mathf.Max(0.05f, myPunch.length);
                float hit = len * PUNCH_HIT_FRAC;
                float since = PUNCH_PERIOD - (nextPunch - Time.time);
                float windupAt = PUNCH_PERIOD - hit;
                if (since >= windupAt) { pt = since - windupAt; target = 1f; }
                else if (since < len - hit && punchW > 0.01f) { pt = hit + since; target = 1f; }
                else pt = (float)punchPlay.GetTime();
            }
            punchPlay.SetTime(pt);
            punchW = Mathf.MoveTowards(punchW, target, dt / 0.2f);
            mixer.SetInputWeight(0, 1f - punchW);
            mixer.SetInputWeight(1, punchW);
            mixer.SetInputWeight(2, 0f);
            graph.Evaluate(0f);
        }

        /// <summary>"BLAST THE BOSS": a big fireball on the killing hit, the Mixamo death fall, dust, then it sinks.</summary>
        private void UpdateDeath(float dt)
        {
            deathT += dt;
            if (!blasted)
            {
                blasted = true;
                Vector3 c = transform.position + Vector3.up * height * 0.5f;
                L2Explosion.Spawn(c, 3.2f, false);
                L2Explosion.Spawn(c + new Vector3(0.6f, 0.4f, -0.3f), 2.2f, false);
                // user: a proper "it's over" sound when the final boss dies (boom + body drop + bright sting)
                if (FinalBoss) MobControl.Audio.ZombieSoundManager.Instance?.PlayBossDown();
                else
                {
                    MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(c);
                    MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieDie(true, transform.position, false);
                }
                Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.6f);
                MobControl.Crowd.HordeCrowd.Instance?.KillInRadius(transform.position, 3f);
                flash = 1f;
            }
            float len = myDeath != null ? Mathf.Max(0.3f, myDeath.length) : 1.2f;
            if (graph.IsValid() && myDeath != null)
            {
                float w = Mathf.Clamp01(deathT / 0.15f);
                mixer.SetInputWeight(0, (1f - w) * (1f - punchW));
                mixer.SetInputWeight(1, (1f - w) * punchW);
                mixer.SetInputWeight(2, w);
                deathPlay.SetTime(Mathf.Min(deathT, len - 0.01f));
                graph.Evaluate(0f);
            }
            else visual.localRotation = Quaternion.Euler(Mathf.Min(1f, deathT / 0.8f) * 85f, 0f, 0f);
            if (deathT >= len * 0.6f && deathT - dt < len * 0.6f)
                L3Art.Dust(transform.position + transform.forward * height * 0.4f, new Vector3(height * 0.5f, 0.1f, height * 0.5f), 34, L3Art.SandA, L3Art.SandB, 4f);
            float sinkAt = len + 0.8f;
            if (deathT > sinkAt) visual.localPosition = Vector3.down * height * 0.5f * Mathf.Clamp01((deathT - sinkAt) / 1.2f);
            Tint(dt, Mathf.Clamp01((deathT - len * 0.6f) / 0.8f) * 0.45f);
            if (deathT > sinkAt + 1.3f) Destroy(gameObject);
        }

        private void Tint(float dt, float grey)
        {
            flash = Mathf.MoveTowards(flash, 0f, dt * 6f);
            if (!skinTintDirty && flash <= 0f && appliedFlash <= 0f && grey <= 0f) return;
            skinTintDirty = false;
            appliedFlash = flash;
            Color c = Color.Lerp(skinTint, new Color(0.55f, 0.5f, 0.5f, 1f), grey);
            c = Color.Lerp(c, new Color(2.2f, 1.9f, 1.85f, 1f), flash);
            mpb.Clear();
            mpb.SetColor(ID_COLOR, c);
            for (int i = 0; i < rends.Length; i++) if (rends[i] != null) rends[i].SetPropertyBlock(mpb);
        }
    }
}

namespace MobControl.Level
{
    // ═════════════════════════════════════════════════════════════════════
    //  HP GATE (user's ad ref: the "504" block): an armored block across the right lane with an HP number. Shoot it
    //  down and it swings open to the left on a hinge, letting the golden "+99" tiles parked behind it roll to the team.
    // ═════════════════════════════════════════════════════════════════════
    public class L3HpGate : MonoBehaviour
    {
        private static readonly List<L3HpGate> s_all = new List<L3HpGate>();
        public static void ClearRegistry() => s_all.Clear();

        public bool IsOpen => open;
        private float x0, x1;
        private int hp, maxHp, shownHp = -1;
        private bool open;
        private float openT, flash, pop;
        private bool flashOn;
        private Transform hinge, block;
        private TextMeshPro hpText;
        private Renderer[] rends;
        private MaterialPropertyBlock mpb;
        private static readonly int ID_COLOR = Shader.PropertyToID("_Color");
        private const float DEPTH = 1.0f, H = 1.35f;

        /// <summary>Gate across [x0, x1] at world z; the hinge is on its LEFT end, so it swings open to the left.</summary>
        public static L3HpGate Build(Transform parent, float worldZ, float x0, float x1, int hp, Material metal, Material hazard)
        {
            var go = new GameObject("L3_HpGate");
            go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(0f, 0f, worldZ);
            var g = go.AddComponent<L3HpGate>();
            g.x0 = x0; g.x1 = x1;
            g.maxHp = g.hp = Mathf.Max(1, hp);
            g.mpb = new MaterialPropertyBlock();
            g.hinge = new GameObject("Hinge").transform;
            g.hinge.SetParent(go.transform, false);
            g.hinge.localPosition = new Vector3(x0, 0f, 0f);
            float w = x1 - x0;
            g.block = L3GateBlocks.MakeBlock(g.hinge, new Vector3(w * 0.5f, 0f, 0f), w, H, DEPTH, true, metal);
            Level2Arena.Box(g.block, "Hazard", new Vector3(0f, H + 0.03f, -DEPTH * 0.3f), new Vector3(w * 0.98f, 0.06f, DEPTH * 0.35f), hazard);
            g.rends = g.block.GetComponentsInChildren<Renderer>(true);
            g.hpText = Level2Arena.Label(go.transform, new Vector3((x0 + x1) * 0.5f, H + 0.7f, 0f), new Vector2(2.2f, 0.85f), g.maxHp.ToString(),
                                         Color.white, new Color32(20, 20, 24, 255));
            g.hpText.gameObject.AddComponent<L3FaceCamera>();
            return g;
        }

        private void OnEnable() { if (!s_all.Contains(this)) s_all.Add(this); }
        private void OnDisable() { s_all.Remove(this); }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var g = s_all[i];
                if (g == null || g.open) continue;
                if (p.x < g.x0 || p.x > g.x1) continue;
                float z = g.transform.position.z;
                if (z + DEPTH * 0.5f < p.z || z - DEPTH * 0.5f > p.z + step) continue;
                g.hp -= Mathf.Max(1, damage);
                g.flash = 1f;
                g.pop = Mathf.Min(1f, g.pop + 0.3f);
                if (g.hp <= 0) g.Open();
                return true;
            }
            return false;
        }

        private void Open()
        {
            hp = 0;
            open = true;
            openT = 0f;
            if (hpText != null) hpText.gameObject.SetActive(false);
            Vector3 c = new Vector3((x0 + x1) * 0.5f, 0.6f, transform.position.z);
            L3Art.Dust(c, new Vector3(x1 - x0, 0.3f, 0.8f), 22, new Color(0.7f, 0.7f, 0.7f, 0.8f), new Color(0.45f, 0.45f, 0.45f, 0.6f), 3f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(c);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.2f);
            MobControl.UI.ZombieRunnerUIManager.Instance?.ShowMultiplierPop("GATE OPEN!");
        }

        private void Update()
        {
            if (open)
            {
                // swings open to the left on its hinge: the free (right) end comes round toward the team
                openT += Time.deltaTime;
                float k = Mathf.Clamp01(openT / 0.7f);
                k = 1f - (1f - k) * (1f - k);
                float bounce = openT > 0.7f ? Mathf.Exp(-(openT - 0.7f) * 6f) * Mathf.Sin((openT - 0.7f) * 18f) * 6f : 0f;
                hinge.localRotation = Quaternion.Euler(0f, 95f * k + bounce, 0f);
            }
            else if (hpText != null && hp != shownHp) { shownHp = hp; hpText.text = hp.ToString(); }
            pop = Mathf.MoveTowards(pop, 0f, Time.deltaTime * 4f);
            if (hpText != null) hpText.transform.localScale = Vector3.one * (1f + 0.2f * pop);
            if (flash <= 0f && !flashOn) return;   // phones: no property-block writes unless a hit flash is fading
            flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime * 7f);
            flashOn = flash > 0f;
            mpb.Clear();
            mpb.SetColor(ID_COLOR, Color.Lerp(Color.white, new Color(2f, 1.7f, 1.5f, 1f), flash));
            for (int i = 0; i < rends.Length; i++) if (rends[i] != null) rends[i].SetPropertyBlock(mpb);
        }
    }
}

namespace MobControl.Level
{
    /// <summary>Scales an object in from nothing after a delay (no pop-in for lane tiles).</summary>
    public class L3GrowIn : MonoBehaviour
    {
        private Vector3 full;
        private float delay, t;
        private const float DUR = 0.45f;

        /// <summary>Every child of <paramref name="parent"/> grows in; children nearer than <paramref name="farWorldZ"/>
        /// wait <paramref name="perMeter"/> s per metre, so the far end appears first and it fills in toward the team.</summary>
        public static void AddToChildren(Transform parent, float farWorldZ, float perMeter)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                var c = parent.GetChild(i);
                var g = c.gameObject.AddComponent<L3GrowIn>();
                g.full = c.localScale;
                g.delay = Mathf.Max(0f, farWorldZ - c.position.z) * perMeter;
                c.localScale = Vector3.zero;
            }
        }

        private void Update()
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01((t - delay) / DUR);
            float e = 1f + 2.2f * Mathf.Pow(k - 1f, 3f) + 1.2f * Mathf.Pow(k - 1f, 2f);   // ease-out with a small overshoot
            transform.localScale = full * (k <= 0f ? 0f : e);
            if (k >= 1f) { transform.localScale = full; Destroy(this); }
        }
    }
}
