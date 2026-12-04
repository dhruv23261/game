using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Playables;
using UnityEngine.Animations;
using TMPro;
using MobControl.Combat;

namespace MobControl.Level
{
    /// <summary>One rigged monster body: Walk / Attack / Roar / Death clips on a hand-driven mixer.
    /// Files: Resources/&lt;folder&gt;/Walk, Attack, Roar, Death (.fbx) + Body_Mat0.jpg. Missing → Level 3 brute, tinted.</summary>
    public class L8Rig
    {
        public const int WALK = 0, ATTACK = 1, ROAR = 2, DEATH = 3;

        private readonly AnimationClip[] clips = new AnimationClip[4];
        private readonly AnimationClipPlayable[] plays = new AnimationClipPlayable[4];
        private readonly float[] weights = new float[4];
        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private readonly Transform visual;
        private Transform hips;
        private readonly Renderer[] rends;
        private readonly Material skin;
        private readonly MaterialPropertyBlock mpb = new MaterialPropertyBlock();

        public float StrideM { get; private set; } = 2.5f;

        // fitting a model (scale, offset, impact moment) means baking its mesh: done once per model
        private struct Fit { public Vector3 scale, pos; public float stride, impact; }
        private static readonly System.Collections.Generic.Dictionary<string, Fit> s_fits = new System.Collections.Generic.Dictionary<string, Fit>();

        /// <summary>Loads and measures a model ahead of time (at level start).</summary>
        public static void Prewarm(string folder, float height)
        {
            var holder = new GameObject("L8_Prewarm");
            holder.transform.position = new Vector3(0f, -200f, 0f);
            var rig = new L8Rig(holder.transform, folder, height, Color.white);
            rig.Dispose();
            Object.Destroy(holder);
        }
        /// <summary>Share (0..1) of the attack clip at which the blow lands.</summary>
        public float ImpactFrac { get; private set; } = 0.45f;
        public float Length(int i) => clips[i] != null ? Mathf.Max(0.05f, clips[i].length) : 1f;

        public L8Rig(Transform visual, string folder, float height, Color fallbackTint)
        {
            this.visual = visual;
            var model = Resources.Load<GameObject>(folder + "/Walk");
            string[] names = { "Walk", "Attack", "Roar", "Death" };
            for (int i = 0; i < 4; i++) clips[i] = Clip(folder + "/" + names[i]);
            var tex = Resources.Load<Texture2D>(folder + "/Body_Mat0");
            bool fallback = model == null || clips[WALK] == null;
            if (fallback)
            {
                model = Resources.Load<GameObject>("Level3/Brute/Walk");
                clips[WALK] = Clip("Level3/Brute/Walk");
                clips[ATTACK] = Clip("Level3/Brute/Punch");
                clips[ROAR] = clips[ATTACK];
                clips[DEATH] = Clip("Level3/Brute/Death");
                tex = Resources.Load<Texture2D>("Level3/Brute/ZombieBrute");
            }
            for (int i = 1; i < 4; i++) if (clips[i] == null) clips[i] = clips[WALK];
            skin = Level2Arena.Lit("M_L8_Boss", fallback ? fallbackTint : Color.white, 0.3f, 0.1f);
            skin.mainTexture = tex;

            GameObject m;
            if (model != null) m = Object.Instantiate(model);
            else
            {
                m = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Object.Destroy(m.GetComponent<Collider>());
            }
            foreach (var c in m.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            foreach (var r in m.GetComponentsInChildren<Renderer>(true))
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = skin;
                r.sharedMaterials = mats;
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = false;
            }
            m.transform.SetParent(visual, false);
            m.transform.localPosition = Vector3.zero;
            m.transform.localRotation = Quaternion.identity;
            rends = m.GetComponentsInChildren<Renderer>(true);
            if (model == null || clips[WALK] == null)
            {
                m.transform.localScale = new Vector3(height * 0.45f, height * 0.5f, height * 0.45f);
                m.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
                return;
            }

            string key = folder + "@" + height.ToString("F2");
            clips[WALK].SampleAnimation(m, 0f);
            foreach (var tr in m.GetComponentsInChildren<Transform>(true))
                if (tr.name.EndsWith("Hips")) { hips = tr; break; }
            if (s_fits.TryGetValue(key, out Fit fit))
            {
                m.transform.localScale = fit.scale;
                m.transform.localPosition = fit.pos;
                StrideM = fit.stride;
                ImpactFrac = fit.impact;
            }
            else
            {
                Measure(m, out float standH);
                if (standH > 1e-4f)
                {
                    m.transform.localScale *= height / standH;
                    Bounds wb = Measure(m, out standH);
                    m.transform.localPosition -= visual.InverseTransformPoint(new Vector3(wb.center.x, wb.min.y, wb.center.z));
                }
                if (!fallback) ImpactFrac = FindImpact(m);
                clips[WALK].SampleAnimation(m, 0f);
                StrideM = 2.2f * Mathf.Max(0.1f, hips != null ? hips.position.y - visual.position.y : height * 0.45f);
                s_fits[key] = new Fit { scale = m.transform.localScale, pos = m.transform.localPosition, stride = StrideM, impact = ImpactFrac };
            }
            foreach (var smr in m.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Bounds eb = smr.localBounds;
                eb.Expand(eb.size.magnitude * 0.9f);
                smr.localBounds = eb;
                smr.quality = SkinQuality.Bone2;
            }

            var anim = m.GetComponentInChildren<Animator>(true);
            if (anim == null) anim = m.AddComponent<Animator>();
            anim.applyRootMotion = false;
            anim.runtimeAnimatorController = null;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            graph = PlayableGraph.Create("L8Boss");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, 4);
            for (int i = 0; i < 4; i++)
            {
                plays[i] = AnimationClipPlayable.Create(graph, clips[i]);
                plays[i].SetApplyFootIK(false);
                graph.Connect(plays[i], 0, mixer, i);
            }
            weights[WALK] = 1f;
            mixer.SetInputWeight(0, 1f);
            AnimationPlayableOutput.Create(graph, "Anim", anim).SetSourcePlayable(mixer);
            graph.Play();
        }

        private static AnimationClip Clip(string path)
        {
            foreach (var c in Resources.LoadAll<AnimationClip>(path))
                if (c != null && !c.name.StartsWith("__preview__")) return c;
            return null;
        }

        /// <summary>The lowest point of the right hand after its highest point.</summary>
        private float FindImpact(GameObject m)
        {
            Transform hand = null;
            foreach (var tr in m.GetComponentsInChildren<Transform>(true))
                if (tr.name.EndsWith("RightHand")) { hand = tr; break; }
            if (hand == null) return 0.45f;
            const int N = 48;
            float len = Length(ATTACK), hiY = float.MinValue, loY = float.MaxValue;
            int hiK = 0, loK = N / 2;
            for (int k = 0; k < N; k++)
            {
                clips[ATTACK].SampleAnimation(m, len * k / N);
                if (hand.position.y > hiY) { hiY = hand.position.y; hiK = k; }
            }
            for (int k = hiK; k < N; k++)
            {
                clips[ATTACK].SampleAnimation(m, len * k / N);
                if (hand.position.y < loY - 0.02f) { loY = hand.position.y; loK = k; }
            }
            return Mathf.Clamp(loK / (float)N, 0.2f, 0.85f);
        }

        private Bounds Measure(GameObject m, out float standH)
        {
            standH = 0f;
            var baked = new Mesh();
            bool any = false;
            Bounds all = default;
            var smrs = m.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int k = 0; k < 6; k++)
            {
                clips[WALK].SampleAnimation(m, Length(WALK) * k / 6f);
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
            Object.Destroy(baked);
            return all;
        }

        /// <summary>Show <paramref name="clip"/> at <paramref name="time"/>, cross-fading from whatever played before.</summary>
        public void Pose(int clip, float time, float dt)
        {
            if (!graph.IsValid()) return;
            plays[clip].SetTime(clip == WALK ? time % Length(WALK) : Mathf.Min(time, Length(clip) * 0.97f));
            float total = 0f;
            for (int i = 0; i < 4; i++)
            {
                weights[i] = Mathf.MoveTowards(weights[i], i == clip ? 1f : 0f, dt / 0.2f);
                total += weights[i];
            }
            for (int i = 0; i < 4; i++) mixer.SetInputWeight(i, total > 0f ? weights[i] / total : (i == clip ? 1f : 0f));
            graph.Evaluate(0f);
            if (hips != null)
            {
                Vector3 h = hips.position;
                h.x = visual.position.x;
                h.z = visual.position.z;
                hips.position = h;
            }
        }

        /// <summary>No shadow pass for this model (intro silhouettes: huge, dark, and shadows add nothing).</summary>
        public void NoShadows()
        {
            for (int i = 0; i < rends.Length; i++) if (rends[i] != null) rends[i].shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>Level 9 guardian statue: <paramref name="gold"/> 1 = solid gold (metallic tint), 0 = its own skin.</summary>
        public void Gilded(float gold, float flash)
        {
            gold = Mathf.Clamp01(gold);
            Color c = Color.Lerp(Color.white, new Color(1.65f, 1.2f, 0.36f, 1f), gold);
            c = Color.Lerp(c, new Color(2.2f, 2f, 1.6f, 1f), Mathf.Clamp01(flash));
            mpb.Clear();
            mpb.SetColor("_Color", c);
            mpb.SetFloat("_Metallic", Mathf.Lerp(0.1f, 0.85f, gold));
            mpb.SetFloat("_Glossiness", Mathf.Lerp(0.3f, 0.78f, gold));
            for (int i = 0; i < rends.Length; i++) if (rends[i] != null) rends[i].SetPropertyBlock(mpb);
        }

        public void Tint(Color c)
        {
            mpb.SetColor("_Color", skin.color * c);
            for (int i = 0; i < rends.Length; i++) if (rends[i] != null) rends[i].SetPropertyBlock(mpb);
        }

        public void Dispose()
        {
            if (graph.IsValid()) graph.Destroy();
            if (skin != null) Object.Destroy(skin);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  THE OVERLORD
    //  Form 1 (armoured warlord): soul-totem shield → slam rift, void meteors, thrown drums, hounds.
    //  Killed, he does not stay down: Form 2 (the demon) — judgement lanes, twin rifts, meteor storms, and the
    //  shield again at half HP. He creeps closer all the time; breaking his shield throws him back and stuns him.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L8Overlord : MonoBehaviour
    {
        private enum St { Arrive, Idle, Attack, Smash, Stunned, Fall, Rise, Dead }
        private const int RIFT = 0, METEORS = 1, DRUMS = 2, HOUNDS = 3, JUDGE = 4;

        private static L8Overlord s_boss;
        public static bool BossAlive => s_boss != null && s_boss.st != St.Dead;
        /// <summary>The living boss (rewarded-ad helicopter strike aims its missiles here), or null.</summary>
        public static Transform AliveBossTransform => BossAlive ? s_boss.transform : null;
        /// <summary>0 → 1 over both forms (drives the level progress bar).</summary>
        public static float Progress => s_boss == null ? 1f : (s_boss.form == 0 ? (1f - s_boss.Ratio) * 0.45f : 0.45f + (1f - s_boss.Ratio) * 0.55f);

        public static void ClearAll()
        {
            if (s_boss != null) Destroy(s_boss.gameObject);
            s_boss = null;
        }

        private static readonly int[] PATTERN_1 = { RIFT, METEORS, DRUMS, RIFT, HOUNDS, METEORS };
        private static readonly int[] PATTERN_2 = { JUDGE, METEORS, RIFT, JUDGE, DRUMS, HOUNDS };

        private St st = St.Arrive;
        private int form, hp, maxHp, hp2, shownHp = -1, attack, step, houndHp, totemHp;
        private bool released, shieldUsed;
        private float height, halfW, stT, walkT, flash, popT, attackCd = 1.5f, speed;
        private Transform visual, hud, barFill, shield, warnA, warnB;
        private TextMeshPro hpText, tagText;
        private L8Rig rig;

        private float Ratio => maxHp > 0 ? hp / (float)maxHp : 0f;

        public static L8Overlord Spawn(Transform parent, Vector3 worldPos, int hpForm1, int hpForm2, int houndHp, int totemHp)
        {
            ClearAll();
            var go = new GameObject("L8_Overlord");
            go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(worldPos.x, 0f, worldPos.z);
            go.transform.rotation = Quaternion.LookRotation(Vector3.back);
            var b = go.AddComponent<L8Overlord>();
            s_boss = b;
            b.maxHp = b.hp = Mathf.Max(1, hpForm1);
            b.hp2 = Mathf.Max(1, hpForm2);
            b.houndHp = houndHp;
            b.totemHp = totemHp;
            b.BuildHud();
            b.BuildForm(0);
            b.visual.localPosition = new Vector3(0f, 16f, 0f);
            return b;
        }

        private void BuildForm(int f)
        {
            form = f;
            height = f == 0 ? 4.2f : 5.4f;
            halfW = f == 0 ? 1.35f : 1.75f;
            speed = f == 0 ? 0.38f : 0.55f;
            if (rig != null) rig.Dispose();
            if (visual != null) Destroy(visual.gameObject);
            visual = new GameObject("Body").transform;
            visual.SetParent(transform, false);
            rig = new L8Rig(visual, f == 0 ? "Level8/Overlord" : "Level8/Demon", height, f == 0 ? new Color(0.65f, 0.5f, 0.85f) : new Color(1.1f, 0.3f, 0.55f));
            // the bar floats in front of the chest-to-head, where the camera can always see it
            hud.localPosition = new Vector3(0f, Mathf.Min(height + 0.45f, 5.1f), f == 0 ? -0.8f : -2.2f);
            tagText.text = f == 0 ? "THE OVERLORD" : "DEMON OVERLORD";
            shownHp = -1;
        }

        private void BuildHud()
        {
            hud = new GameObject("Hud").transform;
            hud.SetParent(transform, false);
            hpText = Level2Arena.Label(hud, new Vector3(0f, 0.45f, 0f), new Vector2(3.2f, 0.85f), "", Color.white, new Color32(90, 0, 60, 255));
            L5Art.NoShadow(Level2Arena.Box(hud, "BarBack", new Vector3(0f, 0f, 0.01f), new Vector3(3.1f, 0.24f, 0.02f), Level8Citadel.BarBack));
            var fill = Level2Arena.Box(hud, "BarFill", Vector3.zero, new Vector3(3f, 0.17f, 0.02f), Level8Citadel.BarFill);
            L5Art.NoShadow(fill);
            barFill = fill.transform;
            tagText = Level2Arena.Label(hud, new Vector3(0f, 1.0f, 0f), new Vector2(3.6f, 0.5f), "", new Color(1f, 0.55f, 0.85f), new Color32(60, 0, 45, 255));
            hud.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (rig != null) rig.Dispose();
            HideWarns();
            if (shield != null) Destroy(shield.gameObject);
            if (s_boss == this) s_boss = null;
        }

        // ───────────── damage ─────────────

        private bool Hittable => st == St.Idle || st == St.Attack || st == St.Smash || st == St.Stunned;

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            var b = s_boss;
            if (b == null || !b.Hittable) return false;
            Vector3 c = b.transform.position;
            float reach = b.shield != null ? b.halfW + 0.5f : b.halfW;
            if (Mathf.Abs(c.x - p.x) > reach) return false;
            if (c.z + 1f < p.z || c.z - 1f > p.z + step) return false;
            BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.6f, b.height * 0.7f), c.z - 0.9f));
            if (b.shield != null) return true;   // the shield eats it
            b.Damage(Mathf.Max(1, b.st == St.Stunned ? Mathf.CeilToInt(damage * 1.5f) : damage));
            return true;
        }

        public static void BlastNear(Vector3 at, float r)
        {
            var b = s_boss;
            if (b == null || !b.Hittable || b.shield != null) return;
            Vector3 d = b.transform.position - at; d.y = 0f;
            if (d.magnitude <= r + 1.2f) b.Damage(Mathf.Max(5, Mathf.CeilToInt(b.maxHp * 0.06f)));
        }

        private void Damage(int d)
        {
            hp = Mathf.Max(0, hp - d);
            flash = 1f;
            if (hp <= 0)
            {
                HideWarns();
                hud.gameObject.SetActive(false);
                st = form == 0 ? St.Fall : St.Dead;
                stT = 0f;
                MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieDie(true, transform.position, true);
                Level8Citadel.Shake(0.5f);
            }
            else if (form == 1 && !shieldUsed && Ratio <= 0.5f)
            {
                shieldUsed = true;
                RaiseShield();
            }
        }

        // ───────────── shield ─────────────

        private void RaiseShield()
        {
            HideWarns();
            st = St.Idle;
            stT = 0f;
            attackCd = 2f;
            var s = L5Art.Prim(PrimitiveType.Sphere, transform, "Shield", new Vector3(0f, height * 0.5f, 0f), Vector3.one * (height * 1.15f), Level8Citadel.Shield);
            L5Art.NoShadow(s);
            shield = s.transform;
            float lz = Level2Arena.LeaderZ;
            L8Totem.Spawn(new Vector3(-2.35f, 0f, lz + 9f), totemHp, transform);
            L8Totem.Spawn(new Vector3(2.35f, 0f, lz + 11f), totemHp, transform);
            Level8Citadel.Pop("SOUL SHIELD!\n<size=55%>BREAK BOTH TOTEMS</size>");
            MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
        }

        private void BreakShield()
        {
            Destroy(shield.gameObject);
            shield = null;
            HideWarns();
            st = St.Stunned;
            stT = 0f;
            Vector3 c = transform.position + Vector3.up * height * 0.5f;
            L5Fx.Grains(c, 50, 9f, Level8Citadel.Void, 0.2f);
            L2Explosion.Spawn(c, 3f, false);
            Level8Citadel.Shake(0.45f);
            Level8Citadel.Pop("SHIELD DOWN!\n<size=55%>HIT HIM NOW</size>");
        }

        // ───────────── update ─────────────

        private void Update()
        {
            // rig / hud are plain (non-serialized) refs: a script recompile during Play mode, or a Spawn that failed
            // half way, leaves them null — sit still instead of throwing every frame
            if (rig == null || hud == null) return;
            float dt = Time.deltaTime;
            if (!Level2Arena.Running) { rig.Pose(L8Rig.WALK, walkT, 0f); return; }
            stT += dt;

            if (hud.gameObject.activeSelf)
            {
                if (hp != shownHp)
                {
                    shownHp = hp;
                    hpText.text = hp.ToString();
                    barFill.localScale = new Vector3(3f * Ratio, 0.17f, 0.02f);
                    barFill.localPosition = new Vector3(-3f * (1f - Ratio) * 0.5f, 0f, -0.01f);
                    popT = 1f;
                }
                Level2Arena.FaceCamera(hud);
                popT = Mathf.MoveTowards(popT, 0f, dt * 4f);
                hpText.transform.localScale = Vector3.one * (1f + 0.15f * popT);
            }
            flash = Mathf.MoveTowards(flash, 0f, dt * 7f);
            Color tint = form == 1 ? Color.Lerp(Color.white, new Color(1.35f, 0.75f, 1.1f), 0.5f + 0.5f * Mathf.Sin(Time.time * 5f)) : Color.white;
            rig.Tint(Color.Lerp(tint, new Color(2.1f, 1.7f, 2.2f), flash * 0.6f));

            if (shield != null)
            {
                float s = height * (1.15f + 0.04f * Mathf.Sin(Time.time * 6f));
                shield.localScale = Vector3.one * s;
                if (L8Totem.AliveCount == 0) BreakShield();
            }

            var leader = PlayerRunnerController.Instance;
            if (leader == null) return;
            Vector3 lp = leader.transform.position;

            switch (st)
            {
                case St.Arrive: UpdateArrive(dt); break;
                case St.Idle: UpdateIdle(dt, lp); break;
                case St.Attack: UpdateAttack(dt, lp); break;
                case St.Smash: UpdateSmash(dt, lp); break;
                case St.Stunned:
                {
                    // thrown back down the road, reeling
                    Vector3 p = transform.position;
                    p.z = Mathf.MoveTowards(p.z, lp.z + 14f, 6f * dt);
                    transform.position = p;
                    visual.localPosition = new Vector3(Mathf.Sin(stT * 34f) * 0.07f, 0f, 0f);
                    rig.Pose(L8Rig.ROAR, rig.Length(L8Rig.ROAR) * 0.15f + Mathf.PingPong(stT * 0.3f, 0.25f), dt);
                    if (stT >= 3.6f) { visual.localPosition = Vector3.zero; st = St.Idle; stT = 0f; attackCd = 0.8f; }
                    break;
                }
                case St.Fall: UpdateFall(dt); break;
                case St.Rise: UpdateRise(dt, lp); break;
                case St.Dead: UpdateDead(dt); break;
            }
        }

        private void UpdateArrive(float dt)
        {
            float k = Mathf.Clamp01(stT / 0.8f);
            if (visual.localPosition.y > 0f || k < 1f) visual.localPosition = new Vector3(0f, 16f * (1f - k * k), 0f);
            if (k >= 1f && !released)
            {
                released = true;
                Impact(2.6f);
            }
            rig.Pose(k < 1f ? L8Rig.WALK : L8Rig.ROAR, Mathf.Max(0f, stT - 0.8f), dt);
            if (stT >= 0.8f + Mathf.Min(2.2f, rig.Length(L8Rig.ROAR)))
            {
                hud.gameObject.SetActive(true);
                st = St.Idle;
                stT = 0f;
                released = false;
                RaiseShield();
            }
        }

        private void Impact(float radius)
        {
            Vector3 p = transform.position;
            L5Fx.Puff(p, 44, radius, 2.6f, Level8Citadel.Smoke, 1.7f);
            L5Fx.Grains(p + Vector3.up * 0.3f, 36, 9f, Level8Citadel.Void, 0.2f);
            for (int i = 0; i < 12; i++) L2Debris.Spawn(p + Vector3.up * 0.2f, new Color(0.25f, 0.18f, 0.3f), 0.3f, 8f);
            MobControl.Crowd.HordeCrowd.Instance?.KillInRadius(p, radius);
            Level8Citadel.Shake(0.6f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(p);
        }

        private void UpdateIdle(float dt, Vector3 lp)
        {
            Vector3 p = transform.position;
            float minZ = lp.z + 3.2f;
            if (p.z > minZ)
            {
                p.z = Mathf.MoveTowards(p.z, minZ, speed * (p.z - lp.z > 16f ? 4f : 1f) * dt);
                walkT += dt * Mathf.Min(1.6f, Mathf.Max(0.7f, speed * rig.Length(L8Rig.WALK) / rig.StrideM));
            }
            p.x = Mathf.MoveTowards(p.x, Mathf.Clamp(lp.x * 0.7f, -1.6f, 1.6f), 0.5f * dt);
            transform.position = p;
            rig.Pose(L8Rig.WALK, walkT, dt);

            attackCd -= dt;
            if (attackCd > 0f) return;
            if (p.z - lp.z <= 3.6f) { st = St.Smash; stT = 0f; released = false; return; }
            int[] pattern = form == 0 ? PATTERN_1 : PATTERN_2;
            attack = pattern[step++ % pattern.Length];
            st = St.Attack;
            stT = 0f;
            released = false;
            if (attack == RIFT)
            {
                float x = Mathf.Clamp(lp.x, -2.2f, 2.2f);
                warnA = Strip(x, lp.z);
                if (form == 1) warnB = Strip(x > 0f ? x - 2.3f : x + 2.3f, lp.z);
            }
        }

        private float Windup => form == 0 ? 1.1f : 0.9f;

        private void UpdateAttack(float dt, Vector3 lp)
        {
            // slam attacks drive the attack clip so the blow lands as the warning ends; the rest use the roar
            bool slam = attack == RIFT || attack == DRUMS;
            int clip = slam ? L8Rig.ATTACK : L8Rig.ROAR;
            float hitAt = rig.Length(clip) * (slam ? rig.ImpactFrac : 0.35f);
            float time = stT <= Windup ? hitAt * Mathf.Clamp01(stT / Windup) : hitAt + (stT - Windup);
            rig.Pose(clip, time, dt);
            if (warnA != null) Pulse(warnA);
            if (warnB != null) Pulse(warnB);

            if (!released && stT >= Windup)
            {
                released = true;
                Release(lp);
            }
            if (stT >= Windup + 0.9f)
            {
                st = St.Idle;
                stT = 0f;
                attackCd = (form == 0 ? Random.Range(1.8f, 2.4f) : Random.Range(1.2f, 1.7f)) + (attack == JUDGE ? 2.2f : 0f);
            }
        }

        private void Release(Vector3 lp)
        {
            Vector3 p = transform.position;
            switch (attack)
            {
                case RIFT:
                    if (warnA != null) Rift(warnA.position.x, lp.z, form == 0 ? 7 : 9);
                    if (warnB != null) Rift(warnB.position.x, lp.z, form == 0 ? 7 : 9);
                    HideWarns();
                    Level8Citadel.Shake(0.4f);
                    MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(p);
                    break;
                case METEORS:
                {
                    int n = form == 0 ? 3 : 6;
                    for (int i = 0; i < n; i++)
                    {
                        // aimed at where you are, then scattered around it
                        float x = i % 2 == 0 ? Mathf.Clamp(lp.x + Random.Range(-0.4f, 0.4f), -2.4f, 2.4f) : Random.Range(-2.4f, 2.4f);
                        L8Meteor.Spawn(new Vector3(x, 0f, lp.z + (i % 2 == 0 ? 0f : Random.Range(2f, 7f))), 1.05f, form == 0 ? 5 : 6, i * 0.38f);
                    }
                    Level8Citadel.Pop("VOID METEORS!");
                    break;
                }
                case DRUMS:
                {
                    // he flings explosive drums down the road: shoot them while they are still far (they hurt his own army too)
                    int n = form == 0 ? 2 : 3;
                    for (int i = 0; i < n; i++)
                    {
                        float x = n == 2 ? (i == 0 ? -1.7f : 1.7f) : (i - 1) * 2.1f;
                        L2ExplosiveDrum.Spawn(transform.parent, new Vector3(x, 0f, Mathf.Max(lp.z + 12f, p.z - 2f) + i * 0.8f), form == 0 ? 3.2f : 3.8f, 4, 2.8f);
                    }
                    Level8Citadel.Pop("DRUMS!\n<size=55%>SHOOT THEM EARLY</size>");
                    break;
                }
                case HOUNDS:
                    L7Wolf.Pack(form == 0 ? 3 : 4, Mathf.Max(12f, p.z - lp.z), houndHp, form == 0 ? 4.6f : 5.4f);
                    Level8Citadel.Pop("HELLHOUNDS!");
                    break;
                case JUDGE:
                {
                    int first = Random.Range(0, 3), second = (first + 1 + Random.Range(0, 2)) % 3;
                    L8Judgement.Spawn(first, 9, 0f);
                    L8Judgement.Spawn(second, 9, 1.85f);
                    Level8Citadel.Pop("JUDGEMENT!\n<size=55%>STAND ON GREEN</size>");
                    break;
                }
            }
        }

        private void Rift(float x, float lz, int lost)
        {
            Vector3 from = new Vector3(x, 0f, transform.position.z - (form == 0 ? 1.4f : 2.2f));
            L8Rift.Spawn(from, 2.1f, Mathf.Max(3f, from.z - lz + 1.5f), lost);
        }

        /// <summary>He is on top of the squad: smash after smash until he dies or is thrown back.</summary>
        private void UpdateSmash(float dt, Vector3 lp)
        {
            float hitAt = rig.Length(L8Rig.ATTACK) * rig.ImpactFrac;
            rig.Pose(L8Rig.ATTACK, stT <= 0.9f ? hitAt * (stT / 0.9f) : hitAt + (stT - 0.9f), dt);
            if (!released && stT >= 0.9f)
            {
                released = true;
                Level3Bridge.HurtTeam(form == 0 ? 8 : 11, new Vector3(lp.x, 0f, lp.z + 0.6f), 0.3f);
                L5Fx.Puff(new Vector3(lp.x, 0.2f, lp.z + 1f), 14, 1.2f, 1.8f, Level8Citadel.Smoke, 1.2f);
                Level8Citadel.Shake(0.45f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieAttack(lp);
            }
            if (stT >= 1.7f) { st = St.Idle; stT = 0f; attackCd = 0.25f; }
        }

        private Transform Strip(float x, float lz)
        {
            var go = L5Art.Prim(PrimitiveType.Quad, null, "L8_RiftWarn", Vector3.zero, Vector3.one, Level8Citadel.Warn, Quaternion.Euler(90f, 0f, 0f));
            L5Art.NoShadow(go);
            float len = Mathf.Max(4f, transform.position.z - lz + 2f);
            go.transform.position = new Vector3(x, 0.05f, transform.position.z - len * 0.5f);
            go.transform.localScale = new Vector3(2f, len, 1f);
            return go.transform;
        }

        private void Pulse(Transform w)
            => w.localScale = new Vector3(2f * (0.85f + 0.15f * Mathf.Abs(Mathf.Sin(stT * 12f))), w.localScale.y, 1f);

        private void HideWarns()
        {
            if (warnA != null) Destroy(warnA.gameObject);
            if (warnB != null) Destroy(warnB.gameObject);
            warnA = warnB = null;
        }

        // ── form 1 falls... ──
        private void UpdateFall(float dt)
        {
            rig.Pose(L8Rig.DEATH, stT, dt);
            if (stT > 1.2f && Time.frameCount % 2 == 0)
                L5Fx.Puff(transform.position + new Vector3(Random.Range(-1.5f, 1.5f), 0.3f, Random.Range(-1f, 1f)), 2, 0.5f, 2.6f, Level8Citadel.Void, 0.9f);
            if (stT < 2.8f) return;
            L2Explosion.Spawn(transform.position + Vector3.up * 1.5f, 4f, false);
            Impact(3f);
            maxHp = hp = hp2;
            float lz = Level2Arena.LeaderZ;
            transform.position = new Vector3(0f, 0f, lz + 14f);
            BuildForm(1);
            visual.localPosition = new Vector3(0f, -height * 1.05f, 0f);
            st = St.Rise;
            stT = 0f;
            Level8Citadel.Pop("IT IS NOT OVER!");
            MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
        }

        // ── ...and rises again ──
        private void UpdateRise(float dt, Vector3 lp)
        {
            float k = Mathf.Clamp01(stT / 1.5f);
            visual.localPosition = new Vector3(Mathf.Sin(stT * 40f) * 0.08f * (1f - k), -height * 1.05f * (1f - k) * (1f - k), 0f);
            rig.Pose(L8Rig.ROAR, Mathf.Max(0f, stT - 0.6f), dt);
            if (Time.frameCount % 2 == 0)
                L5Fx.Puff(transform.position + new Vector3(Random.Range(-2f, 2f), 0.2f, Random.Range(-1.5f, 1.5f)), 3, 0.5f, 3f, k < 0.6f ? Level8Citadel.Smoke : Level8Citadel.Void, 1.1f);
            if (stT < 3f) { Level8Citadel.Shake(0.07f); return; }
            visual.localPosition = Vector3.zero;
            hud.gameObject.SetActive(true);
            st = St.Idle;
            stT = 0f;
            step = 0;
            attackCd = 0.6f;
            Level8Citadel.Pop("DEMON OVERLORD");
        }

        // ── the end ──
        private bool burst;
        private float burstT;
        private void UpdateDead(float dt)
        {
            if (shield != null) { Destroy(shield.gameObject); shield = null; }
            rig.Pose(L8Rig.DEATH, stT * 0.85f, dt);
            rig.Tint(Color.Lerp(Color.white, new Color(2.6f, 1.8f, 2.8f), Mathf.Clamp01(stT / 3f)));
            burstT -= dt;
            if (burstT <= 0f && stT < 3f)
            {
                burstT = 0.28f;
                Vector3 c = transform.position + new Vector3(Random.Range(-1.8f, 1.8f), Random.Range(0.4f, 3f), Random.Range(-1.6f, 0.6f));
                L2Explosion.Spawn(c, 1.8f, true);
                L5Fx.Grains(c, 16, 7f, Level8Citadel.Void, 0.18f);
                Level8Citadel.Shake(0.2f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(c);
            }
            if (!burst && stT >= 3f)
            {
                burst = true;
                L2Explosion.Spawn(transform.position + Vector3.up * 2f, 6f, false);
                Impact(4f);
                visual.gameObject.SetActive(false);
            }
            if (stT > 4.5f) Destroy(gameObject);
        }
    }
}
