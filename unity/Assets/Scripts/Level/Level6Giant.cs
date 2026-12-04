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
    //  FROST GIANT — Level 6 boss. Drops from the sky, walks in, GROUND SLAM sends a line of ice spikes down
    //  a lane (red strip = get out), ice boulders fall on the squad, at half HP its armour cracks and it
    //  speeds up. Killed → freezes solid and shatters.
    //  Model: Resources/Level6/Giant (Meshy, rigged: Walk.fbx + Slam.fbx). Missing → Level 3 brute in ice skin.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L6Giant : MonoBehaviour
    {
        private enum St { Dropping, Walk, Slam, Enrage, Dead }

        private static L6Giant s_boss;
        public static bool BossAlive => s_boss != null && !s_boss.dead;
        /// <summary>The living boss (rewarded-ad helicopter strike aims its missiles here), or null.</summary>
        public static Transform AliveBossTransform => BossAlive ? s_boss.transform : null;
        public float HpRatio => maxHp > 0 ? hp / (float)maxHp : 0f;

        public static void ClearAll()
        {
            if (s_boss != null) Destroy(s_boss.gameObject);
            s_boss = null;
        }

        // user: a bit taller (was HEIGHT 3.7 / HALF_W 1.2)
        private const float HEIGHT = 4.6f, HALF_W = 1.45f, DROP_HEIGHT = 14f, DROP_TIME = 0.7f;
        private const float ATTACK_PERIOD = 2.2f;

        private static bool s_loaded, s_fallback;
        private static GameObject s_model;
        private static AnimationClip s_walk, s_slam;
        private static Material s_skin, s_barBack, s_barFill;

        private St st = St.Dropping;
        private bool dead, enraged, rigged;
        private int hp, maxHp, shownHp = -1;
        private float stT, flash, popT, walkT, slamW, slamCd = 3f, fallCd = 5f, nextHit, strideM = 2.5f, impactFrac = 0.5f, speed;
        private Transform visual, hud, barFill, slamWarn, hips;
        private TextMeshPro hpText, tagText;
        private Renderer[] rends;
        private MaterialPropertyBlock mpb;
        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private AnimationClipPlayable walkPlay, slamPlay;

        public static L6Giant Spawn(Transform parent, Vector3 worldPos, int hp, float walkSpeed)
        {
            Load();
            ClearAll();
            var go = new GameObject("L6_FrostGiant");
            go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(worldPos.x, 0f, worldPos.z);
            go.transform.rotation = Quaternion.LookRotation(Vector3.back);
            var g = go.AddComponent<L6Giant>();
            s_boss = g;
            g.Init(hp, walkSpeed);
            return g;
        }

        private static void Load()
        {
            if (s_loaded) return;
            s_loaded = true;
            s_model = Resources.Load<GameObject>("Level6/Giant/Walk");
            s_walk = Clip("Level6/Giant/Walk");
            s_slam = Clip("Level6/Giant/Slam");
            Texture2D tex = Resources.Load<Texture2D>("Level6/Giant/Giant_Mat0");
            if (s_model == null || s_walk == null)
            {
                s_fallback = true;
                s_model = Resources.Load<GameObject>("Level3/Brute/Walk");
                s_walk = Clip("Level3/Brute/Walk");
                s_slam = Clip("Level3/Brute/Punch");
                tex = Resources.Load<Texture2D>("Level3/Brute/ZombieBrute");
            }
            s_skin = Level2Arena.Lit("M_L6_Giant", s_fallback ? new Color(0.6f, 0.85f, 1.2f) : Color.white, 0.4f, 0.05f);
            s_skin.mainTexture = tex;
            s_barBack = Level2Arena.Unlit("M_L6_BarBack", new Color(0f, 0f, 0f, 0.75f));
            s_barFill = Level2Arena.Unlit("M_L6_BarFill", new Color(0.25f, 0.82f, 1f, 1f));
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
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = false;
            }
            m.transform.SetParent(visual, false);
            m.transform.localPosition = Vector3.zero;
            m.transform.localRotation = Quaternion.identity;
            if (rigged)
            {
                Bounds wb = MeasureWalk(m, out float standH);
                if (standH > 1e-4f)
                {
                    m.transform.localScale *= HEIGHT / standH;
                    wb = MeasureWalk(m, out standH);
                    Vector3 off = visual.InverseTransformPoint(new Vector3(wb.center.x, wb.min.y, wb.center.z));
                    m.transform.localPosition -= off;
                }
                s_walk.SampleAnimation(m, 0f);
                foreach (var tr in m.GetComponentsInChildren<Transform>(true))
                    if (tr.name.EndsWith("Hips")) { hips = tr; break; }
                float hipsY = hips != null ? hips.position.y - transform.position.y : HEIGHT * 0.45f;
                strideM = 2.2f * Mathf.Max(0.1f, hipsY);
                impactFrac = s_fallback || s_slam == null ? 0.45f : FindImpact(m);
                foreach (var smr in m.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    Bounds eb = smr.localBounds;
                    eb.Expand(eb.size.magnitude * 0.8f);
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

            hud = new GameObject("Hud").transform;
            hud.SetParent(transform, false);
            hud.localPosition = new Vector3(0f, HEIGHT + 0.55f, 0f);
            hpText = Level2Arena.Label(hud, new Vector3(0f, 0.45f, 0f), new Vector2(2.8f, 0.85f), maxHp.ToString(), Color.white, new Color32(0, 50, 110, 255));
            L5Art.NoShadow(Level2Arena.Box(hud, "BarBack", new Vector3(0f, 0f, 0.01f), new Vector3(2.48f, 0.2f, 0.02f), s_barBack));
            var fill = Level2Arena.Box(hud, "BarFill", Vector3.zero, new Vector3(2.4f, 0.14f, 0.02f), s_barFill);
            L5Art.NoShadow(fill);
            barFill = fill.transform;
            tagText = Level2Arena.Label(hud, new Vector3(0f, 1.0f, 0f), new Vector2(2.8f, 0.45f), "FROST GIANT", new Color(0.6f, 0.92f, 1f), new Color32(0, 35, 80, 255));
            hud.gameObject.SetActive(false);

            visual.localPosition = new Vector3(0f, DROP_HEIGHT, 0f);
        }

        private void BuildRig(GameObject m)
        {
            var anim = m.GetComponentInChildren<Animator>(true);
            if (anim == null) anim = m.AddComponent<Animator>();
            anim.applyRootMotion = false;
            anim.runtimeAnimatorController = null;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            graph = PlayableGraph.Create("L6Giant");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, 2);
            walkPlay = AnimationClipPlayable.Create(graph, s_walk);
            slamPlay = AnimationClipPlayable.Create(graph, s_slam != null ? s_slam : s_walk);
            walkPlay.SetApplyFootIK(false); slamPlay.SetApplyFootIK(false);
            graph.Connect(walkPlay, 0, mixer, 0);
            graph.Connect(slamPlay, 0, mixer, 1);
            mixer.SetInputWeight(0, 1f); mixer.SetInputWeight(1, 0f);
            AnimationPlayableOutput.Create(graph, "Anim", anim).SetSourcePlayable(mixer);
            graph.Play();
        }

        /// <summary>When the blow lands: the lowest point of the hands after their highest point.</summary>
        private static float FindImpact(GameObject m)
        {
            Transform hand = null;
            foreach (var tr in m.GetComponentsInChildren<Transform>(true))
                if (tr.name.EndsWith("RightHand")) { hand = tr; break; }
            if (hand == null) return 0.5f;
            const int N = 48;
            float len = s_slam.length, hiY = float.MinValue, loY = float.MaxValue;
            int hiK = 0, loK = N / 2;
            for (int k = 0; k < N; k++)
            {
                s_slam.SampleAnimation(m, len * k / N);
                float y = hand.position.y;
                if (y > hiY) { hiY = y; hiK = k; }
            }
            for (int k = hiK; k < N; k++)
            {
                s_slam.SampleAnimation(m, len * k / N);
                float y = hand.position.y;
                if (y < loY - 0.02f) { loY = y; loK = k; }
            }
            s_walk.SampleAnimation(m, 0f);
            return Mathf.Clamp(loK / (float)N, 0.2f, 0.85f);
        }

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

        private void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
            if (slamWarn != null) Destroy(slamWarn.gameObject);
            if (s_boss == this) s_boss = null;
        }

        // ───────────── damage ─────────────

        private bool Hittable => !dead && st != St.Dropping;

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            var b = s_boss;
            if (b == null || !b.Hittable) return false;
            Vector3 c = b.transform.position;
            if (Mathf.Abs(c.x - p.x) > HALF_W) return false;
            if (c.z + 0.8f < p.z || c.z - 0.8f > p.z + step) return false;
            BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.6f, HEIGHT * 0.8f), c.z - 0.7f));
            b.TakeDamage(Mathf.Max(1, damage));
            return true;
        }

        public static void BlastNear(Vector3 at, float r)
        {
            var b = s_boss;
            if (b == null || !b.Hittable) return;
            Vector3 d = b.transform.position - at; d.y = 0f;
            if (d.magnitude <= r + 1f) b.TakeDamage(Mathf.Max(5, Mathf.CeilToInt(b.maxHp * 0.1f)));
        }

        private void TakeDamage(int d)
        {
            hp = Mathf.Max(0, hp - d);
            flash = 1f;
            if (hp <= 0) Die();
            else if (!enraged && HpRatio <= 0.5f) Enrage();
        }

        private void Enrage()
        {
            enraged = true;
            HideSlamWarn();
            st = St.Enrage;
            stT = 0f;
            speed *= 1.45f;
            Vector3 c = transform.position + Vector3.up * HEIGHT * 0.65f;
            for (int i = 0; i < 14; i++) L2Debris.Spawn(c, L6Art.IceChip, 0.26f, 7f);
            L5Fx.Grains(c, 30, 6f, L6Art.IceChip, 0.16f);
            Level6Frost.Shake(0.4f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
            Level6Frost.Pop("ARMOR CRACKED!\n<size=55%>IT IS FURIOUS</size>");
        }

        private void Die()
        {
            dead = true;
            st = St.Dead;
            stT = 0f;
            HideSlamWarn();
            hud.gameObject.SetActive(false);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieDie(true, transform.position, true);
        }

        // ───────────── update ─────────────

        private void Update()
        {
            float dt = Time.deltaTime;
            if (st == St.Dead) { stT += dt; UpdateDeath(); return; }
            if (!Level2Arena.Running) { Animate(); return; }
            stT += dt;

            if (hp != shownHp && st != St.Dropping)
            {
                shownHp = hp;
                hpText.text = hp.ToString();
                float k = HpRatio;
                barFill.localScale = new Vector3(2.4f * k, 0.14f, 0.02f);
                barFill.localPosition = new Vector3(-2.4f * (1f - k) * 0.5f, 0f, -0.01f);
                popT = 1f;
            }
            Level2Arena.FaceCamera(hud);
            popT = Mathf.MoveTowards(popT, 0f, dt * 4f);
            hpText.transform.localScale = Vector3.one * (1f + 0.15f * popT);
            Tint(dt);

            var leader = PlayerRunnerController.Instance;
            if (leader == null) return;
            Vector3 lp = leader.transform.position;

            switch (st)
            {
                case St.Dropping:
                {
                    float k = Mathf.Clamp01(stT / DROP_TIME);
                    visual.localPosition = new Vector3(0f, DROP_HEIGHT * (1f - k * k), 0f);
                    Animate();
                    if (k >= 1f)
                    {
                        st = St.Walk;
                        stT = 0f;
                        hud.gameObject.SetActive(true);
                        L5Fx.Puff(transform.position, 40, 2.2f, 2.4f, L6Art.SnowPuff, 1.5f);
                        for (int i = 0; i < 10; i++) L2Debris.Spawn(transform.position + Vector3.up * 0.2f, L6Art.IceChip, 0.25f, 8f);
                        Level6Frost.Shake(0.55f);
                        MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(transform.position);
                    }
                    break;
                }
                case St.Walk: UpdateWalk(dt, lp); break;
                case St.Slam: UpdateSlam(dt, lp); break;
                case St.Enrage:
                    Animate();
                    visual.localPosition = new Vector3(Mathf.Sin(stT * 55f) * 0.07f, 0f, 0f);
                    if (stT >= 1.1f) { visual.localPosition = Vector3.zero; st = St.Walk; stT = 0f; }
                    break;
            }
        }

        private void UpdateWalk(float dt, Vector3 lp)
        {
            float stopZ = lp.z + 2.2f;
            Vector3 p = transform.position;
            bool atTeam = p.z <= stopZ + 0.05f;
            if (!atTeam)
            {
                p.z = Mathf.MoveTowards(p.z, stopZ, speed * (p.z - lp.z > 14f ? 1.8f : 1f) * dt);
                walkT += dt * Mathf.Min(2f, speed * Mathf.Max(0.05f, s_walk != null ? s_walk.length : 1f) / strideM);
            }
            p.x = Mathf.MoveTowards(p.x, Mathf.Clamp(lp.x, -1.8f, 1.8f), (atTeam ? 0.9f : 0.45f) * dt);
            transform.position = p;
            slamW = Mathf.MoveTowards(slamW, 0f, dt / 0.25f);
            Animate();

            if (atTeam)
            {
                // too close: it keeps smashing the squad until it dies
                if (nextHit == 0f) nextHit = Time.time + 0.5f;
                else if (Time.time >= nextHit)
                {
                    nextHit = Time.time + (enraged ? ATTACK_PERIOD * 0.75f : ATTACK_PERIOD);
                    StartSlam(lp);
                }
                return;
            }
            nextHit = 0f;

            fallCd -= dt;
            if (fallCd <= 0f)
            {
                fallCd = enraged ? 3.2f : 5f;
                L6IceFall.Spawn(new Vector3(Mathf.Clamp(lp.x, -2.4f, 2.4f), 0f, lp.z), 1.15f, 4);
                if (enraged) L6IceFall.Spawn(new Vector3(lp.x > 0f ? lp.x - 2.5f : lp.x + 2.5f, 0f, lp.z + 3.5f), 1.0f, 3, 0.35f);
            }
            slamCd -= dt;
            float dz = p.z - lp.z;
            if (slamCd <= 0f && dz > 4.5f && dz < 20f) StartSlam(lp);
        }

        private void StartSlam(Vector3 lp)
        {
            st = St.Slam;
            stT = 0f;
            var go = L5Art.Prim(PrimitiveType.Quad, null, "L6_SlamWarn", Vector3.zero, Vector3.one, L6Art.Warn, Quaternion.Euler(90f, 0f, 0f));
            L5Art.NoShadow(go);
            slamWarn = go.transform;
            float len = Mathf.Max(2.5f, transform.position.z - lp.z + 2f);
            slamWarn.position = new Vector3(transform.position.x, 0.05f, transform.position.z - len * 0.5f);
            slamWarn.localScale = new Vector3(2.4f, len, 1f);
        }

        private void HideSlamWarn()
        {
            if (slamWarn != null) { Destroy(slamWarn.gameObject); slamWarn = null; }
        }

        private void UpdateSlam(float dt, Vector3 lp)
        {
            float windup = enraged ? 0.8f : 1.0f;
            slamW = Mathf.MoveTowards(slamW, 1f, dt / 0.2f);
            // play the clip so that its impact frame lands exactly at the end of the warning
            float len = s_slam != null ? s_slam.length : 1f;
            float hitAt = len * impactFrac;
            float time = stT <= windup ? hitAt * Mathf.Clamp01(stT / windup) : hitAt + (stT - windup);
            if (rigged && graph.IsValid()) slamPlay.SetTime(Mathf.Min(time, len * 0.98f));
            Animate();
            if (slamWarn != null)
                slamWarn.localScale = new Vector3(2.4f * (0.85f + 0.15f * Mathf.Abs(Mathf.Sin(stT * 12f))), slamWarn.localScale.y, 1f);

            if (stT >= windup && slamWarn != null)
            {
                float len2 = slamWarn.localScale.y;
                HideSlamWarn();
                Vector3 from = transform.position + Vector3.back * 1.1f;
                L6SpikeWave.Spawn(from, 2.4f, len2 - 1.1f, enraged ? 7 : 5);
                L5Fx.Puff(from, 16, 1.2f, 1.6f, L6Art.SnowPuff, 1.2f);
                Level6Frost.Shake(0.32f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(from);
            }
            if (stT >= windup + 0.55f)
            {
                st = St.Walk;
                stT = 0f;
                slamCd = enraged ? Random.Range(2.8f, 3.6f) : Random.Range(4.2f, 5.4f);
            }
        }

        // ── death: freezes white, shudders, shatters ──
        private bool shattered;
        private void UpdateDeath()
        {
            if (shattered) { if (stT > 1.9f) Destroy(gameObject); return; }
            float k = Mathf.Clamp01(stT / 0.9f);
            mpb.SetColor("_Color", Color.Lerp(Color.white, new Color(1.9f, 2.2f, 2.5f), k));
            for (int i = 0; i < rends.Length; i++) if (rends[i] != null) rends[i].SetPropertyBlock(mpb);
            visual.localPosition = new Vector3(Mathf.Sin(stT * 70f) * 0.09f * k, 0f, 0f);
            if (stT < 1.1f) return;
            shattered = true;
            for (int i = 0; i < 34; i++)
                L2Debris.Spawn(transform.position + new Vector3(Random.Range(-1f, 1f), Random.Range(0.3f, HEIGHT), Random.Range(-0.5f, 0.5f)),
                               i % 3 == 0 ? Color.white : L6Art.IceChip, Random.Range(0.2f, 0.42f), 8f);
            Vector3 c = transform.position + Vector3.up * HEIGHT * 0.5f;
            L5Fx.Grains(c, 60, 8f, L6Art.IceChip, 0.2f);
            L5Fx.Puff(c, 30, 1.8f, 1.6f, L6Art.SnowPuff, 1.6f);
            Level6Frost.Shake(0.5f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(c);
            visual.gameObject.SetActive(false);
        }

        // ── animation / tint ──
        private void Animate()
        {
            if (!rigged || !graph.IsValid()) return;
            float walkLen = Mathf.Max(0.05f, s_walk.length);
            walkPlay.SetTime(walkT % walkLen);
            mixer.SetInputWeight(0, 1f - slamW);
            mixer.SetInputWeight(1, slamW);
            graph.Evaluate(0f);
            // keep the body over its own spot: clips that travel forward must not drift away
            if (hips != null)
            {
                Vector3 h = hips.position;
                h.x = visual.position.x;
                h.z = visual.position.z;
                hips.position = h;
            }
        }

        private void Tint(float dt)
        {
            if (flash <= 0f && !enraged) return;
            flash = Mathf.MoveTowards(flash, 0f, dt * 7f);
            Color baseC = enraged ? Color.Lerp(Color.white, new Color(1.35f, 0.75f, 0.9f), 0.5f + 0.5f * Mathf.Sin(Time.time * 6f)) : Color.white;
            mpb.SetColor("_Color", Color.Lerp(baseC, new Color(1.7f, 1.9f, 2.1f), flash * 0.7f));
            for (int i = 0; i < rends.Length; i++) if (rends[i] != null) rends[i].SetPropertyBlock(mpb);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  ICE SPIKE WAVE — spikes burst out of the ground one after another, racing toward the squad.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L6SpikeWave : MonoBehaviour
    {
        private static readonly List<L6SpikeWave> s_all = new List<L6SpikeWave>();
        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private const float SPEED = 13f, STEP = 0.9f;
        private float halfW, length, front, t;
        private int lost, count;
        private bool hit;
        private readonly List<Transform> rows = new List<Transform>(28);

        public static void Spawn(Vector3 from, float width, float length, int soldiersLost)
        {
            var go = new GameObject("L6_SpikeWave");
            go.transform.position = new Vector3(from.x, 0f, from.z);
            var w = go.AddComponent<L6SpikeWave>();
            w.halfW = width * 0.5f;
            w.length = Mathf.Max(2f, length);
            w.lost = soldiersLost;
            s_all.Add(w);
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (!Level2Arena.Running) return;
            float dt = Time.deltaTime;
            front = Mathf.Min(length, front + SPEED * dt);
            while (count * STEP <= front && count < 28)
            {
                var row = new GameObject("Row").transform;
                row.SetParent(transform, false);
                row.localPosition = new Vector3(0f, 0f, -count * STEP);
                for (int i = -1; i <= 1; i++)
                    L6Art.ConeAt(row, new Vector3(i * halfW * 0.65f + Random.Range(-0.15f, 0.15f), 0f, Random.Range(-0.2f, 0.2f)),
                                 Random.Range(0.45f, 0.65f), Random.Range(0.8f, 1.35f) * (i == 0 ? 1.2f : 1f), L6Art.Spike,
                                 Quaternion.Euler(Random.Range(-18f, 6f), 0f, i * -14f));
                row.localScale = new Vector3(1f, 0.05f, 1f);
                rows.Add(row);
                count++;
                L5Fx.Puff(row.position, 3, halfW * 0.6f, 1f, L6Art.SnowPuff, 0.7f);
            }
            bool sinking = front >= length;
            if (sinking) t += dt;
            for (int i = 0; i < rows.Count; i++)
            {
                float target = sinking && t > 0.45f ? 0f : 1f;
                rows[i].localScale = new Vector3(1f, Mathf.MoveTowards(rows[i].localScale.y, target, dt * (target > 0f ? 9f : 3f)), 1f);
            }

            float lz = Level2Arena.LeaderZ;
            if (!hit && transform.position.z - front <= lz + 0.4f)
            {
                hit = true;
                float x = transform.position.x;
                float ov = Level3Bridge.SquadOverlap(x - halfW, x + halfW);
                if (ov > 0.12f)
                {
                    Level3Bridge.HurtTeam(Mathf.Max(2, Mathf.RoundToInt(lost * Mathf.Clamp01(ov * 1.4f))), new Vector3(x, 0f, lz), 0.3f);
                    Level6Frost.Pop("ICE SPIKES!");
                }
            }
            if (t > 1.0f) Destroy(gameObject);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  FALLING ICE — a red circle marks the spot, then an ice boulder crashes down.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L6IceFall : MonoBehaviour
    {
        private static readonly List<L6IceFall> s_all = new List<L6IceFall>();
        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private const float WARN = 1.05f, FALL = 0.4f;
        private float radius, t;
        private int lost;
        private Transform ring, rock;

        public static void Spawn(Vector3 at, float radius, int soldiersLost, float delay = 0f)
        {
            var go = new GameObject("L6_IceFall");
            go.transform.position = new Vector3(at.x, 0f, at.z);
            var f = go.AddComponent<L6IceFall>();
            f.radius = radius;
            f.lost = soldiersLost;
            f.t = -delay;
            var ring = L5Art.Prim(PrimitiveType.Cylinder, go.transform, "Ring", new Vector3(0f, 0.04f, 0f), new Vector3(radius * 2f, 0.01f, radius * 2f), L6Art.Warn);
            L5Art.NoShadow(ring);
            f.ring = ring.transform;
            f.rock = new GameObject("Rock").transform;
            f.rock.SetParent(go.transform, false);
            L5Art.Prim(PrimitiveType.Cube, f.rock, "Core", Vector3.zero, Vector3.one * radius * 0.95f, L6Art.Ice, Quaternion.Euler(35f, 20f, 45f));
            L5Art.Prim(PrimitiveType.Cube, f.rock, "Shard", new Vector3(0.1f, 0.1f, 0f), Vector3.one * radius * 0.75f, L6Art.Spike, Quaternion.Euler(10f, 60f, 20f));
            f.rock.localPosition = new Vector3(0f, 14f, 0f);
            f.rock.gameObject.SetActive(false);
            s_all.Add(f);
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (!Level2Arena.Running) return;
            float dt = Time.deltaTime;
            t += dt;
            if (t < 0f) return;
            float s = radius * 2f * (0.85f + 0.15f * Mathf.Abs(Mathf.Sin(t * 12f)));
            ring.localScale = new Vector3(s, 0.01f, s);
            if (t < WARN - FALL) return;
            if (!rock.gameObject.activeSelf) rock.gameObject.SetActive(true);
            float k = Mathf.Clamp01((t - (WARN - FALL)) / FALL);
            rock.localPosition = new Vector3(0f, Mathf.Lerp(14f, radius * 0.4f, k * k), 0f);
            rock.Rotate(220f * dt, 140f * dt, 0f);
            if (k < 1f) return;

            Vector3 p = transform.position;
            var leader = PlayerRunnerController.Instance;
            if (leader != null && Mathf.Abs(leader.transform.position.z - p.z) < radius + 0.6f &&
                Level3Bridge.SquadOverlap(p.x - radius, p.x + radius) > 0.15f)
                Level3Bridge.HurtTeam(lost, p, 0.25f);
            L5Fx.Puff(p + Vector3.up * 0.2f, 14, radius, 1.5f, L6Art.SnowPuff, 1f);
            L5Fx.Grains(p + Vector3.up * 0.4f, 20, 6f, L6Art.IceChip, 0.15f);
            for (int i = 0; i < 6; i++) L2Debris.Spawn(p + Vector3.up * 0.4f, L6Art.IceChip, 0.22f, 6f);
            Level6Frost.Shake(0.2f);
            Destroy(gameObject);
        }
    }
}
