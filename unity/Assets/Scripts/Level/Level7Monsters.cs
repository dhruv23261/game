using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Playables;
using UnityEngine.Animations;
using TMPro;
using MobControl.Combat;
using MobControl.UI;

namespace MobControl.Level
{
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  Level 7 monsters: SNOW WOLF, YETI, the FROST BREATH and the shared HP bar. The boss: Level7Boss.cs.
    //  Models: Resources/Level7/... (Meshy). Every one has a code-built fallback if the file is missing.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L7Hud
    {
        private static Material s_back, s_fill;
        private readonly Transform root, fill;
        private readonly TextMeshPro text;
        private readonly float width;
        private int shown = -1;
        private float pop;

        public L7Hud(Transform parent, float y, float width, string title)
        {
            if (s_back == null)
            {
                s_back = Level2Arena.Unlit("M_L7_BarBack", new Color(0f, 0f, 0f, 0.75f));
                s_fill = Level2Arena.Unlit("M_L7_BarFill", new Color(0.3f, 1f, 0.8f, 1f));
            }
            this.width = width;
            root = new GameObject("Hud").transform;
            root.SetParent(parent, false);
            root.localPosition = new Vector3(0f, y, 0f);
            text = Level2Arena.Label(root, new Vector3(0f, 0.43f, 0f), new Vector2(width + 0.4f, 0.75f), "", Color.white, new Color32(0, 50, 70, 255));
            L5Art.NoShadow(Level2Arena.Box(root, "BarBack", new Vector3(0f, 0f, 0.01f), new Vector3(width + 0.08f, 0.18f, 0.02f), s_back));
            var f = Level2Arena.Box(root, "BarFill", Vector3.zero, new Vector3(width, 0.12f, 0.02f), s_fill);
            L5Art.NoShadow(f);
            fill = f.transform;
            if (title != null)
                Level2Arena.Label(root, new Vector3(0f, 0.95f, 0f), new Vector2(3f, 0.45f), title, new Color(0.55f, 1f, 0.9f), new Color32(0, 35, 60, 255));
        }

        public void Show(bool on) => root.gameObject.SetActive(on);
        /// <summary>Slides the bar along Z (toward the squad when negative) so a tall monster does not cover it.</summary>
        public void Offset(float z) { var p = root.localPosition; p.z = z; root.localPosition = p; }

        public void Update(int hp, int max, float dt)
        {
            if (hp != shown)
            {
                shown = hp;
                text.text = hp.ToString();
                float k = Mathf.Clamp01(hp / (float)max);
                fill.localScale = new Vector3(width * k, 0.12f, 0.02f);
                fill.localPosition = new Vector3(-width * (1f - k) * 0.5f, 0f, -0.01f);
                pop = 1f;
            }
            pop = Mathf.MoveTowards(pop, 0f, dt * 4f);
            text.transform.localScale = Vector3.one * (1f + 0.15f * pop);
            Level2Arena.FaceCamera(root);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  SNOW WOLF — fast. Charges in with a bounding run and bites soldiers off. Shoot it first.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L7Wolf : MonoBehaviour
    {
        private const float HALF_W = 0.5f;
        private static readonly List<L7Wolf> s_all = new List<L7Wolf>();
        public static int AliveCount => s_all.Count;

        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private int hp;
        private float speed, t, flash;
        private bool dead;
        private Transform body;
        private Renderer[] rends;
        private MaterialPropertyBlock mpb;

        /// <summary>A wolf at an absolute spot up the road (it moves on its own, not with the course).</summary>
        public static void Spawn(Vector3 worldPos, int hp, float speed)
        {
            var go = new GameObject("L7_Wolf");
            go.transform.position = new Vector3(worldPos.x, 0f, worldPos.z);
            var w = go.AddComponent<L7Wolf>();
            w.hp = Mathf.Max(2, hp);
            w.speed = speed;
            w.t = Random.value * 5f;
            w.mpb = new MaterialPropertyBlock();
            w.body = new GameObject("Body").transform;
            w.body.SetParent(go.transform, false);
            // Level 8 sends the same hunter in another skin: the hellhound
            string model = Level8Citadel.IsActive ? "Level8/Hellhound/Hellhound" : "Level7/IceWolf/IceWolf";
            if (L6Art.Place(model, w.body, Vector3.zero, 1.7f, 180f, true, true) == null) Fallback(w.body);
            w.rends = w.body.GetComponentsInChildren<Renderer>(true);
            L5Fx.Puff(go.transform.position + Vector3.up * 0.3f, 5, 0.5f, 1.2f, L6Art.SnowPuff, 0.8f);
            s_all.Add(w);
        }

        /// <summary>A pack of <paramref name="n"/> spread across the road, staggered in depth.</summary>
        public static void Pack(int n, float aheadZ, int hp, float speed)
        {
            float lz = Level2Arena.LeaderZ;
            for (int i = 0; i < n; i++)
            {
                float x = n == 1 ? 0f : Mathf.Lerp(-2.3f, 2.3f, i / (float)(n - 1)) + Random.Range(-0.2f, 0.2f);
                Spawn(new Vector3(x, 0f, lz + aheadZ + (i % 2) * 2.2f), hp, speed);
            }
        }

        private static void Fallback(Transform b)
        {
            L5Art.Prim(PrimitiveType.Capsule, b, "Torso", new Vector3(0f, 0.62f, 0f), new Vector3(0.55f, 0.6f, 0.55f), L6Art.SnowBright, Quaternion.Euler(90f, 0f, 0f));
            L5Art.Prim(PrimitiveType.Cube, b, "Head", new Vector3(0f, 0.92f, -0.72f), new Vector3(0.45f, 0.4f, 0.42f), L6Art.SnowBright);
            L5Art.Prim(PrimitiveType.Cube, b, "Snout", new Vector3(0f, 0.84f, -1.0f), new Vector3(0.22f, 0.18f, 0.28f), L6Art.Rock);
            for (int s = -1; s <= 1; s += 2)
            {
                L6Art.ConeAt(b, new Vector3(s * 0.15f, 1.08f, -0.66f), 0.17f, 0.3f, L6Art.Spike);
                L5Art.Prim(PrimitiveType.Sphere, b, "Eye", new Vector3(s * 0.11f, 0.97f, -0.94f), Vector3.one * 0.09f, Level7Lake.Lamp);
                L5Art.Prim(PrimitiveType.Capsule, b, "FrontLeg", new Vector3(s * 0.2f, 0.28f, -0.38f), new Vector3(0.16f, 0.28f, 0.16f), L6Art.Rock);
                L5Art.Prim(PrimitiveType.Capsule, b, "BackLeg", new Vector3(s * 0.2f, 0.28f, 0.42f), new Vector3(0.16f, 0.28f, 0.16f), L6Art.Rock);
            }
            for (int i = 0; i < 3; i++) L6Art.ConeAt(b, new Vector3(0f, 0.85f, -0.2f + i * 0.28f), 0.2f, 0.4f, L6Art.Spike, Quaternion.Euler(30f, 0f, 0f));
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var w = s_all[i];
                if (w == null || w.dead) continue;
                Vector3 c = w.transform.position;
                if (Mathf.Abs(c.x - p.x) > HALF_W) continue;
                if (c.z + 0.7f < p.z || c.z - 0.7f > p.z + step) continue;
                if (c.z - Level2Arena.LeaderZ > 28f) continue;
                BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.3f, 1.1f), c.z - 0.6f));
                w.hp -= Mathf.Max(1, damage);
                w.flash = 1f;
                if (w.hp <= 0) w.Die();
                return true;
            }
            return false;
        }

        public static void KillNear(Vector3 at, float r)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var w = s_all[i];
                if (w == null || w.dead) continue;
                Vector3 d = w.transform.position - at; d.y = 0f;
                if (d.magnitude <= r) w.Die();
            }
        }

        private void Die()
        {
            dead = true;
            Vector3 c = transform.position + Vector3.up * 0.6f;
            L5Fx.Grains(c, 14, 4.5f, L6Art.IceChip, 0.13f);
            L5Fx.Puff(c, 6, 0.4f, 1.2f, L6Art.SnowPuff, 0.8f);
            for (int i = 0; i < 3; i++) L2Debris.Spawn(c, L6Art.IceChip, 0.16f, 5f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieDie(false, c, true);
            s_all.Remove(this);
            Destroy(gameObject);
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (dead || !Level2Arena.Running) return;
            float dt = Time.deltaTime;
            t += dt;
            var leader = PlayerRunnerController.Instance;
            if (leader == null) return;
            Vector3 lp = leader.transform.position, p = transform.position;
            float dz = p.z - lp.z;
            p.z -= (speed + Level2Arena.RoadSpeed * 0.35f) * dt;
            if (dz < 11f && dz > 2.5f) p.x = Mathf.MoveTowards(p.x, lp.x, 0.9f * dt);   // it picks you out, then commits
            transform.position = p;

            float gallop = t * 11f;
            body.localPosition = new Vector3(0f, Mathf.Abs(Mathf.Sin(gallop)) * 0.34f + (dz < 2.4f && dz > 0f ? Mathf.Sin(dz / 2.4f * Mathf.PI) * 0.7f : 0f), 0f);
            body.localRotation = Quaternion.Euler(Mathf.Cos(gallop) * 13f, 0f, Mathf.Sin(gallop * 0.5f) * 4f);
            if (flash > 0f)
            {
                flash = Mathf.MoveTowards(flash, 0f, dt * 8f);
                mpb.SetColor("_Color", Color.Lerp(Color.white, new Color(1.9f, 1.4f, 1.4f), flash));
                for (int i = 0; i < rends.Length; i++) if (rends[i] != null) rends[i].SetPropertyBlock(mpb);
            }

            if (dz <= 0.5f && dz >= -0.8f && Level3Bridge.SquadOverlap(p.x - HALF_W, p.x + HALF_W) > 0.08f)
            {
                Level3Bridge.HurtTeam(3, new Vector3(p.x, 0f, lp.z), 0.2f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieAttack(lp);
                Die();
            }
            else if (dz < -4f) { dead = true; Destroy(gameObject); }
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  YETI — rigged brute that walks in, lobs snowballs from range and punches at close quarters.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L7Yeti : MonoBehaviour
    {
        private const float HEIGHT = 2.8f, HALF_W = 0.85f, PUNCH_PERIOD = 1.8f;
        private static readonly List<L7Yeti> s_all = new List<L7Yeti>();
        public static int AliveCount { get { int n = 0; for (int i = 0; i < s_all.Count; i++) if (s_all[i] != null && !s_all[i].dead) n++; return n; } }

        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private static bool s_loaded, s_fallback;
        private static GameObject s_model;
        private static AnimationClip s_walk, s_attack, s_death;
        private static Material s_skin;

        private int hp, maxHp;
        private bool dead, rigged;
        private float speed, walkT, attackW, nextPunch, throwCd, flash, deadT, strideM = 2f;
        private Transform visual, hips;
        private L7Hud hud;
        private Renderer[] rends;
        private MaterialPropertyBlock mpb;
        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private AnimationClipPlayable walkPlay, attackPlay, deathPlay;

        private static bool s_fitDone;
        private static Vector3 s_fitScale, s_fitPos;

        /// <summary>Loads + measures the yeti while the level opens, so its first appearance doesn't hitch.</summary>
        public static void Prewarm()
        {
            var go = new GameObject("L7_YetiPrewarm");
            go.transform.position = new Vector3(0f, -200f, 0f);
            go.transform.rotation = Quaternion.LookRotation(Vector3.back);   // same as a spawned one
            Load();
            go.AddComponent<L7Yeti>().Init(1, 0f);
            Destroy(go);
        }

        public static void Spawn(Transform parent, Vector3 worldPos, int hp, float walkSpeed, float throwDelay)
        {
            Load();
            var go = new GameObject("L7_Yeti");
            go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(worldPos.x, 0f, worldPos.z);
            go.transform.rotation = Quaternion.LookRotation(Vector3.back);
            var y = go.AddComponent<L7Yeti>();
            y.Init(hp, walkSpeed);
            y.throwCd = throwDelay;
            s_all.Add(y);
        }

        private static void Load()
        {
            if (s_loaded) return;
            s_loaded = true;
            s_model = Resources.Load<GameObject>("Level7/Yeti/Walk");
            s_walk = Clip("Level7/Yeti/Walk");
            s_attack = Clip("Level7/Yeti/Attack");
            Texture2D tex = Resources.Load<Texture2D>("Level7/Yeti/Yeti_Mat0");
            if (s_model == null || s_walk == null)
            {
                s_fallback = true;
                s_model = Resources.Load<GameObject>("Level3/Brute/Walk");
                s_walk = Clip("Level3/Brute/Walk");
                s_attack = Clip("Level3/Brute/Punch");
                s_death = Clip("Level3/Brute/Death");
                tex = Resources.Load<Texture2D>("Level3/Brute/ZombieBrute");
            }
            s_skin = Level2Arena.Lit("M_L7_Yeti", s_fallback ? new Color(1.5f, 1.6f, 1.75f) : Color.white, 0.12f);
            s_skin.mainTexture = tex;
        }

        private static AnimationClip Clip(string path)
        {
            foreach (var c in Resources.LoadAll<AnimationClip>(path))
                if (c != null && !c.name.StartsWith("__preview__")) return c;
            return null;
        }

        private void Init(int hitPoints, float walkSpeed)
        {
            maxHp = hp = Mathf.Max(1, hitPoints);
            speed = walkSpeed;
            mpb = new MaterialPropertyBlock();
            visual = new GameObject("Body").transform;
            visual.SetParent(transform, false);
            rigged = s_model != null && s_walk != null;
            GameObject m;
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
                for (int i = 0; i < mats.Length; i++) mats[i] = s_skin;
                r.sharedMaterials = mats;
                r.receiveShadows = false;
            }
            m.transform.SetParent(visual, false);
            m.transform.localPosition = Vector3.zero;
            m.transform.localRotation = Quaternion.identity;
            if (rigged)
            {
                // measuring bakes the skinned mesh 12 times: do it once per run and reuse it (3 yetis spawning in
                // the same frame used to stall the game)
                if (s_fitDone)
                {
                    m.transform.localScale = s_fitScale;
                    m.transform.localPosition = s_fitPos;
                }
                else
                {
                    Bounds wb = Measure(m, out float standH);
                    if (standH > 1e-4f)
                    {
                        m.transform.localScale *= HEIGHT / standH;
                        wb = Measure(m, out standH);
                        m.transform.localPosition -= visual.InverseTransformPoint(new Vector3(wb.center.x, wb.min.y, wb.center.z));
                    }
                    s_fitDone = true;
                    s_fitScale = m.transform.localScale;
                    s_fitPos = m.transform.localPosition;
                }
                s_walk.SampleAnimation(m, 0f);
                foreach (var tr in m.GetComponentsInChildren<Transform>(true))
                    if (tr.name.EndsWith("Hips")) { hips = tr; break; }
                strideM = 2.2f * Mathf.Max(0.1f, hips != null ? hips.position.y - transform.position.y : HEIGHT * 0.45f);
                foreach (var smr in m.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    Bounds eb = smr.localBounds;
                    eb.Expand(eb.size.magnitude * 0.7f);
                    smr.localBounds = eb;
                    smr.quality = SkinQuality.Bone2;
                }
                BuildRig(m);
            }
            else
            {
                m.transform.localScale = new Vector3(HEIGHT * 0.45f, HEIGHT * 0.5f, HEIGHT * 0.45f);
                m.transform.localPosition = new Vector3(0f, HEIGHT * 0.5f, 0f);
            }
            rends = m.GetComponentsInChildren<Renderer>(true);
            hud = new L7Hud(transform, HEIGHT + 0.4f, 1.6f, "YETI");
        }

        private static Bounds Measure(GameObject m, out float standH)
        {
            standH = 0f;
            var baked = new Mesh();
            bool any = false;
            Bounds all = default;
            float len = Mathf.Max(0.05f, s_walk.length);
            var smrs = m.GetComponentsInChildren<SkinnedMeshRenderer>(true);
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

        private void BuildRig(GameObject m)
        {
            var anim = m.GetComponentInChildren<Animator>(true);
            if (anim == null) anim = m.AddComponent<Animator>();
            anim.applyRootMotion = false;
            anim.runtimeAnimatorController = null;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            graph = PlayableGraph.Create("L7Yeti");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, 3);
            walkPlay = AnimationClipPlayable.Create(graph, s_walk);
            attackPlay = AnimationClipPlayable.Create(graph, s_attack != null ? s_attack : s_walk);
            deathPlay = AnimationClipPlayable.Create(graph, s_death != null ? s_death : s_walk);
            walkPlay.SetApplyFootIK(false); attackPlay.SetApplyFootIK(false); deathPlay.SetApplyFootIK(false);
            graph.Connect(walkPlay, 0, mixer, 0);
            graph.Connect(attackPlay, 0, mixer, 1);
            graph.Connect(deathPlay, 0, mixer, 2);
            mixer.SetInputWeight(0, 1f);
            AnimationPlayableOutput.Create(graph, "Anim", anim).SetSourcePlayable(mixer);
            graph.Play();
        }

        private void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
            s_all.Remove(this);
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var y = s_all[i];
                if (y == null || y.dead) continue;
                Vector3 c = y.transform.position;
                if (Mathf.Abs(c.x - p.x) > HALF_W) continue;
                if (c.z + 0.6f < p.z || c.z - 0.6f > p.z + step) continue;
                if (c.z - Level2Arena.LeaderZ > 28f) continue;
                BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.5f, HEIGHT * 0.8f), c.z - 0.55f));
                y.Damage(Mathf.Max(1, damage));
                return true;
            }
            return false;
        }

        public static void BlastNear(Vector3 at, float r)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var y = s_all[i];
                if (y == null || y.dead) continue;
                Vector3 d = y.transform.position - at; d.y = 0f;
                if (d.magnitude <= r + 0.8f) y.Damage(Mathf.Max(5, Mathf.CeilToInt(y.maxHp * 0.3f)));
            }
        }

        private void Damage(int d)
        {
            hp = Mathf.Max(0, hp - d);
            flash = 1f;
            if (hp > 0) return;
            dead = true;
            hud.Show(false);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieDie(true, transform.position, true);
            L5Fx.Puff(transform.position + Vector3.up, 12, 0.8f, 1.5f, L6Art.SnowPuff, 1.2f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            // scripts recompiled while playing (editor only) leave this object without its runtime parts
            if (hud == null) { Destroy(gameObject); return; }
            if (dead) { UpdateDeath(dt); return; }
            hud.Update(hp, maxHp, dt);
            if (!Level2Arena.Running) { Animate(); return; }
            var leader = PlayerRunnerController.Instance;
            if (leader == null) return;
            Vector3 lp = leader.transform.position, p = transform.position;
            bool atTeam = p.z <= lp.z + 1.9f;
            if (!atTeam)
            {
                p.z = Mathf.MoveTowards(p.z, lp.z + 1.85f, speed * (p.z - lp.z > 15f ? 1.8f : 1f) * dt);
                walkT += dt * Mathf.Min(2f, speed * Mathf.Max(0.05f, s_walk != null ? s_walk.length : 1f) / strideM);
            }
            p.x = Mathf.MoveTowards(p.x, Mathf.Clamp(lp.x, -2.1f, 2.1f), (atTeam ? 0.8f : 0.3f) * dt);
            transform.position = p;

            float target = 0f;
            if (atTeam)
            {
                float len = s_attack != null ? s_attack.length : 1f;
                float hitAt = Mathf.Min(len * 0.45f, 0.9f);
                if (nextPunch == 0f) nextPunch = Time.time + hitAt;
                float until = nextPunch - Time.time;
                if (rigged && graph.IsValid()) attackPlay.SetTime(Mathf.Clamp(until >= 0f ? hitAt - until : hitAt - until, 0f, len));
                target = 1f;
                if (until <= 0f)
                {
                    Level3Bridge.HurtTeam(5, new Vector3(lp.x, 0f, lp.z + 0.5f), 0.25f);
                    MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieAttack(lp);
                    Level6Frost.Shake(0.22f);
                    nextPunch = Time.time + PUNCH_PERIOD;
                }
                else if (until > hitAt) target = 0.2f;
            }
            else
            {
                nextPunch = 0f;
                throwCd -= dt;
                float dz = p.z - lp.z;
                if (throwCd <= 0f && dz > 9f && dz < 24f)
                {
                    throwCd = Random.Range(5f, 6.5f);
                    // the snowball rides in the same space as the yeti
                    Vector3 from = transform.parent != null ? transform.parent.InverseTransformPoint(p + Vector3.back * 1.6f) : p + Vector3.back * 1.6f;
                    L6Snowball.Spawn(transform.parent, from, Mathf.Max(8, maxHp / 7), 4.4f, false);
                    L5Fx.Puff(p + new Vector3(0f, 1.4f, -0.8f), 8, 0.5f, 1.4f, L6Art.SnowPuff, 0.9f);
                }
            }
            attackW = Mathf.MoveTowards(attackW, target, dt / 0.2f);
            Animate();

            if (flash > 0f)
            {
                flash = Mathf.MoveTowards(flash, 0f, dt * 7f);
                mpb.SetColor("_Color", Color.Lerp(s_skin.color, new Color(2f, 1.7f, 1.7f), flash * 0.7f));
                for (int i = 0; i < rends.Length; i++) if (rends[i] != null) rends[i].SetPropertyBlock(mpb);
            }
        }

        private void Animate()
        {
            if (!rigged || !graph.IsValid()) return;
            walkPlay.SetTime(walkT % Mathf.Max(0.05f, s_walk.length));
            mixer.SetInputWeight(0, 1f - attackW);
            mixer.SetInputWeight(1, attackW);
            mixer.SetInputWeight(2, 0f);
            graph.Evaluate(0f);
            if (hips != null)
            {
                Vector3 h = hips.position;
                h.x = visual.position.x;
                h.z = visual.position.z;
                hips.position = h;
            }
        }

        /// <summary>Topples backward (death clip on the fallback rig), then sinks into the snow.</summary>
        private void UpdateDeath(float dt)
        {
            deadT += dt;
            if (s_death != null && rigged && graph.IsValid())
            {
                float k = Mathf.Clamp01(deadT / 0.2f);
                mixer.SetInputWeight(0, (1f - k) * (1f - attackW));
                mixer.SetInputWeight(1, (1f - k) * attackW);
                mixer.SetInputWeight(2, k);
                deathPlay.SetTime(Mathf.Min(deadT, s_death.length * 0.9f));
                graph.Evaluate(0f);
            }
            else
            {
                float k = Mathf.Clamp01(deadT / 0.7f);
                visual.localRotation = Quaternion.Euler(-88f * k * k, 0f, 0f);   // falls away from the squad
            }
            if (deadT > 1.3f) visual.localPosition += Vector3.down * (1.3f * dt);
            if (deadT > 2.4f) Destroy(gameObject);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  FROST BREATH — a stream of ice from the mouth to the strip; whoever stands there freezes.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L7FrostBreath : MonoBehaviour
    {
        private static readonly List<L7FrostBreath> s_all = new List<L7FrostBreath>();
        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private Vector3 from, to;
        private float width, t;
        private int lost;
        private bool hit;

        public static void Spawn(Vector3 from, Vector3 to, float width, int soldiersLost)
        {
            var b = new GameObject("L7_FrostBreath").AddComponent<L7FrostBreath>();
            b.from = from; b.to = to; b.width = width; b.lost = soldiersLost;
            s_all.Add(b);
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (!Level2Arena.Running) return;
            t += Time.deltaTime;
            Vector3 d = (to - from);
            float len = d.magnitude;
            d /= Mathf.Max(0.01f, len);
            if (t < 0.6f)
                for (int i = 0; i < 4; i++)
                {
                    Vector3 v = d * len * 2.6f + new Vector3(Random.Range(-1f, 1f) * width * 0.9f, Random.Range(-0.5f, 0.8f), 0f);
                    L5Fx.Emit(from, v, Random.Range(0.5f, 0.95f), 0.55f, i % 2 == 0 ? new Color(0.75f, 0.93f, 1f, 0.85f) : new Color(1f, 1f, 1f, 0.75f));
                }
            if (!hit && t >= 0.25f)
            {
                hit = true;
                float x = to.x, h = width * 0.5f;
                float ov = Level3Bridge.SquadOverlap(x - h, x + h);
                if (ov > 0.15f)
                {
                    Level3Bridge.HurtTeam(Mathf.Max(2, Mathf.RoundToInt(lost * Mathf.Clamp01(ov * 1.5f))), new Vector3(x, 0f, Level2Arena.LeaderZ), 0.25f);
                    Level6Frost.Pop("FROZEN!");
                }
                for (int i = 0; i < 5; i++)
                    L6Art.ConeAt(transform, new Vector3(x + Random.Range(-h, h), 0f, to.z + Random.Range(-0.6f, 1.6f)), 0.35f, Random.Range(0.5f, 0.9f), L6Art.Spike,
                                 Quaternion.Euler(Random.Range(-15f, 15f), 0f, Random.Range(-15f, 15f)));
            }
            if (t > 1.5f) Destroy(gameObject);
        }
    }
}
