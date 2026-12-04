using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using MobControl.Crowd;

namespace MobControl.Level
{
    /// <summary>
    /// Level 1 big monsters, re-using the project's own Mixamo-rigged models (Resources/Level1/Mixamo):
    ///   Brute  — GreenMonster (walk / punch / death) → mid-level mini boss
    ///   Tyrant — RedDevil     (walk / punch / death) → final boss
    /// The small horde keeps the original HQ Meshy zombies (no re-skin).
    /// A <see cref="MonsterSkin"/> sits on a normal pooled zombie (MobUnit, collider, AI untouched): it hides the
    /// zombie's own renderers and draws the big model instead, so gameplay code doesn't change at all.
    /// Materials are the regular Standard (PBR) shader with the full 2K texture, shadows on.
    /// </summary>
    public enum MonsterKind { Brute, Tyrant }

    public static class Level1Monsters
    {
        public const string ROOT = "Level1/";

        public sealed class MixamoSet
        {
            public GameObject character;
            public AnimationClip idle, walk, punch, death;
            public Material material;
        }

        private static readonly Dictionary<string, MixamoSet> s_mixamo = new Dictionary<string, MixamoSet>();
        private static Material s_standardBase;

        public static MixamoSet LoadMixamo(string name)
        {
            if (s_mixamo.TryGetValue(name, out var cached)) return cached;
            MixamoSet set = null;
            var prefab = Resources.Load<GameObject>(ROOT + "Mixamo/" + name + "/Character");
            if (prefab != null)
            {
                set = new MixamoSet
                {
                    character = prefab,
                    idle = Clip(name, "Character"),
                    walk = Clip(name, "Walk"),
                    punch = Clip(name, "Punch") ?? Clip(name, "Slam"),
                    death = Clip(name, "Death"),
                    material = BuildMaterial(name)
                };
                if (set.walk == null) set.walk = set.idle;
                if (set.idle == null) set.idle = set.walk;
                if (set.walk == null) set = null;
            }
            s_mixamo[name] = set;
            return set;
        }

        private static AnimationClip Clip(string model, string file)
        {
            foreach (var c in Resources.LoadAll<AnimationClip>(ROOT + "Mixamo/" + model + "/" + file))
                if (c != null && !c.name.StartsWith("__preview__")) return c;
            return null;
        }

        /// <summary>Standard PBR material (cloned from the built-in default material, which always ships) + 2K albedo.</summary>
        private static Material BuildMaterial(string name)
        {
            Texture2D tex = Resources.Load<Texture2D>(ROOT + "Tex/" + name);
            if (tex == null) return null;
            if (s_standardBase == null)
            {
                var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                s_standardBase = probe.GetComponent<MeshRenderer>().sharedMaterial;
                Object.Destroy(probe);
            }
            var m = s_standardBase != null ? new Material(s_standardBase) : new Material(Shader.Find("Standard"));
            m.name = "L1_Monster_" + name;
            m.mainTexture = tex;
            m.color = Color.white;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.32f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            return m;
        }

        /// <summary>World bounds of the renderers under root, skinned meshes measured in bind pose.</summary>
        public static Bounds MeasureBounds(GameObject root, bool includeDisabled)
        {
            var rends = root.GetComponentsInChildren<Renderer>(true);
            bool any = false;
            Bounds b = new Bounds(root.transform.position, Vector3.zero);
            foreach (var r in rends)
            {
                if (r == null || (!includeDisabled && !r.enabled)) continue;
                Bounds wb;
                if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null)
                {
                    Bounds lb = smr.sharedMesh.bounds;
                    Vector3 c = smr.transform.TransformPoint(lb.center);
                    Vector3 s = smr.transform.lossyScale;
                    Vector3 e = new Vector3(lb.extents.x * Mathf.Abs(s.x), lb.extents.y * Mathf.Abs(s.y), lb.extents.z * Mathf.Abs(s.z));
                    wb = new Bounds(c, e * 2f);
                }
                else wb = r.bounds;
                if (!any) { b = wb; any = true; } else b.Encapsulate(wb);
            }
            return b;
        }
    }

    /// <summary>
    /// Re-skins a pooled zombie as a big monster. Add with <see cref="Apply"/> right after spawning; it rebuilds
    /// itself if the pooled object comes back as a different kind. On death the body is left behind to play the
    /// death clip and sink away.
    /// </summary>
    public class MonsterSkin : MonoBehaviour
    {
        public MonsterKind Kind { get; private set; }
        /// <summary>Death clip length of this monster's last death (0 = no rig, nothing to watch).</summary>
        public float LastDeathSeconds { get; private set; }

        private MobUnit unit;
        private Animator originalAnimator;
        private GameObject visual;
        private float height;
        private MonsterRig rig;

        private Renderer[] visualRenderers;
        private MaterialPropertyBlock mpb;
        private float flash;
        private static readonly int ID_COLOR = Shader.PropertyToID("_Color");

        public float VisualHeight => height;

        public static MonsterSkin Apply(GameObject zombie, MonsterKind kind, float height)
        {
            if (zombie == null) return null;
            var skin = zombie.GetComponent<MonsterSkin>();
            if (skin == null) skin = zombie.AddComponent<MonsterSkin>();
            skin.Build(kind, height);
            return skin;
        }

        private void Build(MonsterKind kind, float targetHeight)
        {
            if (visual != null && Kind == kind && Mathf.Approximately(height, targetHeight)) { ResetVisualState(); return; }
            if (visual != null) Destroy(visual);
            Kind = kind;
            height = targetHeight;

            if (unit == null)
            {
                unit = GetComponent<MobUnit>();
                if (unit != null)
                {
                    unit.OnMobHealthChanged += OnHealthChanged;
                    unit.OnMobDied += OnDied;
                }
            }

            GameObject v = BuildMixamo(kind == MonsterKind.Brute ? "GreenMonster" : "RedDevil");
            if (v == null) return;   // model missing: keep the original zombie look
            visual = v;
            HideOriginal();
            visualRenderers = visual.GetComponentsInChildren<Renderer>(true);
        }

        private void HideOriginal()
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r.transform.IsChildOf(visual.transform)) continue;
                r.enabled = false;   // old body + its little health bar: the big HP number replaces it
            }
            foreach (var c in GetComponentsInChildren<Canvas>(true)) if (c != null) c.enabled = false;
            originalAnimator = GetComponent<Animator>();
            if (originalAnimator != null) originalAnimator.cullingMode = AnimatorCullingMode.CullCompletely;
        }

        private GameObject BuildMixamo(string name)
        {
            return BuildBody(name, height, transform, out rig);
        }

        /// <summary>
        /// Big Mixamo monster body under <paramref name="parent"/> (or in the world when null): holder at 1:1 metres,
        /// model scaled to <paramref name="height"/>, feet on the ground, walk/punch/death rig attached.
        /// Also used on its own for the giants marching with the red army in the left lane.
        /// </summary>
        public static GameObject BuildBody(string name, float height, Transform parent, out MonsterRig rig)
        {
            rig = null;
            var set = Level1Monsters.LoadMixamo(name);
            if (set == null) return null;

            var holder = new GameObject("L1_" + name + "Body");
            if (parent != null)
            {
                holder.transform.SetParent(parent, false);
                Vector3 ls = parent.lossyScale;
                holder.transform.localScale = new Vector3(1f / Mathf.Max(0.001f, Mathf.Abs(ls.x)),
                                                          1f / Mathf.Max(0.001f, Mathf.Abs(ls.y)),
                                                          1f / Mathf.Max(0.001f, Mathf.Abs(ls.z)));   // holder = 1:1 metres
            }

            var model = Object.Instantiate(set.character, holder.transform);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (set.material != null)
                {
                    var mats = new Material[smr.sharedMaterials.Length];
                    for (int i = 0; i < mats.Length; i++) mats[i] = set.material;
                    smr.sharedMaterials = mats;
                }
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                smr.receiveShadows = true;
                smr.quality = SkinQuality.Bone4;
                Bounds eb = smr.localBounds; eb.Expand(1.8f); smr.localBounds = eb;
            }

            Bounds b = Level1Monsters.MeasureBounds(model, true);
            if (b.size.y > 1e-4f)
            {
                float s = height / b.size.y;
                model.transform.localScale *= s;
                Vector3 c = holder.transform.InverseTransformPoint(b.center);
                Vector3 min = holder.transform.InverseTransformPoint(b.min);
                model.transform.localPosition = new Vector3(-c.x * s, -min.y * s, -c.z * s);
            }

            var anim = model.GetComponentInChildren<Animator>(true);
            if (anim == null) anim = model.AddComponent<Animator>();
            anim.applyRootMotion = false;
            anim.runtimeAnimatorController = null;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            rig = holder.AddComponent<MonsterRig>();
            rig.Setup(anim, set.idle, set.walk, set.punch, set.death);
            return holder;
        }

        private void ResetVisualState()
        {
            flash = 0f;
            if (visual != null && !visual.activeSelf) visual.SetActive(true);
            if (rig != null) rig.ResetToWalk();
        }

        private void OnEnable()
        {
            charging = false;   // the spawner re-arms it (EnableCharge) after each spawn
            pendingImpact = 0f;
            if (visual == null && unit != null) Build(Kind, height);   // body was left behind as a corpse last life
            else ResetVisualState();
        }

        private void OnHealthChanged(int current, int max) => flash = 1f;

        private void OnDied(MobUnit u)
        {
            if (visual == null) return;
            var corpse = visual;
            visual = null;
            rig = null;
            corpse.transform.SetParent(null, true);
            var r = corpse.GetComponent<MonsterRig>();
            float deathLen = r != null ? r.DeathLength : 0f;
            LastDeathSeconds = deathLen;
            if (r != null) r.Die();
            // keep the body until the whole death clip has played and it has sunk away
            Destroy(corpse, Mathf.Max(2.6f, deathLen + 1.8f));
        }

        private void OnDestroy()
        {
            if (unit != null)
            {
                unit.OnMobHealthChanged -= OnHealthChanged;
                unit.OnMobDied -= OnDied;
            }
        }

        // ── Charge mode (Level 1 giants): run straight at the team and keep smashing it ──
        // MobUnit's own walk/bite is switched off for these (speed 0, damage 0): it used to stop in front of the
        // team without doing anything. Here the giant closes in fast and every smash kills soldiers.
        private bool charging;
        private float chargeSpeed;
        private int smashDamage;
        private float nextSmash;
        private const float SMASH_COOLDOWN = 1.1f;

        /// <summary>X offset from the team this giant aims for, so a group of 2-3 stands side by side (no stacking).</summary>
        private float chargeOffsetX;

        public void EnableCharge(float speed, int damagePerSmash, float offsetX = 0f)
        {
            charging = true;
            chargeOffsetX = offsetX;
            chargeSpeed = speed;
            smashDamage = Mathf.Max(1, damagePerSmash);
            nextSmash = 0f;
            pendingImpact = 0f;
            if (unit != null) unit.SetStats(0f, unit.MaxHealth, 0);
            // grows in where it appears up the road instead of popping in
            if (visual != null) { growBase = visual.transform.localScale; growT = 0f; visual.transform.localScale = growBase * 0.01f; }
        }

        private void UpdateCharge()
        {
            var ui = MobControl.UI.ZombieRunnerUIManager.Instance;
            var leader = MobControl.Combat.PlayerRunnerController.Instance;
            if (leader == null || leader.IsDead || (unit != null && unit.IsDead)) return;
            if (ui != null && (ui.CurrentState != MobControl.UI.ZombieRunnerUIManager.ScreenState.Gameplay ||
                               !ui.IsGameActive || ui.IsModalOpen || ui.IsWaitingForFirstSwipe)) return;

            Vector3 to = leader.transform.position + new Vector3(chargeOffsetX, 0f, 0f) - transform.position;
            to.y = 0f;
            // REAL distance to the team decides when it stops and smashes. (Bug fixed: it used to measure to the
            // barricade end while beside the barricade, so it stopped ~10 m away and punched the air.)
            float dist = to.magnitude;
            // stay in its own lane while the barricade is beside it, then cut across the open area at the team
            float aheadZ = transform.position.z - leader.transform.position.z;
            if (aheadZ > Level1Lanes.DIVIDER_START_Z + 0.5f) to = Vector3.back * dist;
            // stops at the FRONT of the squad (not inside it) and smashes from there
            float reach = 1.3f + height * 0.2f;
            if (to.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to.normalized, Vector3.up), Time.deltaTime * 8f);

            // a smash that was wound up lands now (the fist hits the ground mid-animation)
            if (pendingImpact > 0f && Time.time >= pendingImpact)
            {
                pendingImpact = 0f;
                LandSmash(leader);
            }

            if (dist > reach)
            {
                if (pendingImpact > 0f) return;   // finishing a swing: don't slide forward
                // far up the road it strides in quicker so it arrives; near the fight it lumbers slowly
                float speed = chargeSpeed;   // same slow walk all the way (the far-away rush read as running)
                float step = Mathf.Min(speed * Time.deltaTime, dist - reach);
                transform.position += to.normalized * step;
                return;
            }

            if (Time.time < nextSmash || pendingImpact > 0f) return;
            nextSmash = Time.time + SMASH_COOLDOWN;
            if (rig != null) rig.Punch();
            pendingImpact = Time.time + SMASH_WINDUP;
            MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieGroan();
        }

        private float pendingImpact;
        private float growT = 1f;
        private Vector3 growBase = Vector3.one;
        private const float SMASH_WINDUP = 0.45f;       // punch clip: fist comes down ~0.45 s in
        private const float CHARGE_RUSH_Z = 30f;         // farther than this from the team = walking in from the distance
        private const float CHARGE_RUSH_SPEED = 3.6f;   // still far up the road (small, in the haze)

        /// <summary>The smash hits: soldiers are lost (with a visible pop at the front of the squad), ground shockwave, big shake.</summary>
        private void LandSmash(MobControl.Combat.PlayerRunnerController leader)
        {
            if (leader == null || leader.IsDead || (unit != null && unit.IsDead)) return;
            int left = smashDamage;
            if (PowerStripManager.IsActive) left = PowerStripManager.Instance.AbsorbHits(smashDamage);
            else while (left > 0 && leader.DeductSquadMember()) left--;
            // no soldiers left to take the blow: a giant's smash on the player is brutal (2 smashes = down)
            if (left > 0) leader.TakeDamage(Mathf.Max(left, Mathf.CeilToInt(leader.MaxHealth * 0.5f)));

            // impact point: just in front of the monster, on the squad's front line
            Vector3 fwd = transform.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.back;
            Vector3 hit = transform.position + fwd.normalized * (0.6f + height * 0.18f);
            hit.y = 0.05f;
            // soldiers flying off at the impact (one pop per soldier lost, spread over the front line)
            for (int k = 0; k < Mathf.Min(smashDamage, 6); k++)
                leader.SpawnMemberLostEffect(hit + new Vector3(Random.Range(-0.9f, 0.9f), 0.5f, Random.Range(-0.5f, 0.5f)));
            SmashFx.Spawn(hit, 0.9f + height * 0.25f, smashDamage);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieAttack(transform.position);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(hit);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.28f);
        }

        private void Update()
        {
            if (visual == null) return;
            if (charging) UpdateCharge();
            if (growT < 1f && visual != null)
            {
                growT = Mathf.Min(1f, growT + Time.deltaTime / 0.7f);
                visual.transform.localScale = growBase * Mathf.Max(0.01f, Mathf.SmoothStep(0f, 1f, growT));
            }

            if (rig != null && originalAnimator != null && originalAnimator.isActiveAndEnabled &&
                originalAnimator.runtimeAnimatorController != null && originalAnimator.GetBool("isAttacking"))
                rig.Punch();

            if (visualRenderers != null && flash > 0f)
            {
                flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime * 6f);
                if (mpb == null) mpb = new MaterialPropertyBlock();
                Color c = Color.Lerp(Color.white, new Color(1.9f, 1.9f, 1.9f, 1f), flash);
                foreach (var r in visualRenderers)
                {
                    if (r == null) continue;
                    r.GetPropertyBlock(mpb);
                    mpb.SetColor(ID_COLOR, c);
                    r.SetPropertyBlock(mpb);
                }
            }
        }
    }

    /// <summary>Plays Mixamo clips through a PlayableGraph (no AnimatorController asset needed): walk / punch / death.</summary>
    public class MonsterRig : MonoBehaviour
    {
        private enum S { Idle = 0, Walk = 1, Punch = 2, Death = 3 }
        private const int N = 4;
        private const float FADE = 0.18f;

        private Animator animator;
        private readonly AnimationClip[] src = new AnimationClip[N];
        private readonly AnimationClipPlayable[] clips = new AnimationClipPlayable[N];
        private readonly float[] weight = new float[N];
        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private bool built;
        private S state = S.Walk;
        private Vector3 lastPos;
        private bool hasLast;
        private float sinkT = -1f;
        private float walkRate = 1f;

        public void Setup(Animator anim, AnimationClip idle, AnimationClip walk, AnimationClip punch, AnimationClip death)
        {
            animator = anim;
            src[(int)S.Idle] = idle; src[(int)S.Walk] = walk; src[(int)S.Punch] = punch; src[(int)S.Death] = death;
            Build();
        }

        private void Build()
        {
            if (built || animator == null || src[(int)S.Walk] == null) return;
            graph = PlayableGraph.Create("L1MonsterRig_" + name);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, N);
            for (int i = 0; i < N; i++)
            {
                var c = src[i] != null ? src[i] : src[(int)S.Walk];
                clips[i] = AnimationClipPlayable.Create(graph, c);
                clips[i].SetApplyFootIK(false);
                graph.Connect(clips[i], 0, mixer, i);
                mixer.SetInputWeight(i, 0f);
            }
            AnimationPlayableOutput.Create(graph, "Anim", animator).SetSourcePlayable(mixer);
            weight[(int)S.Walk] = 1f;
            mixer.SetInputWeight((int)S.Walk, 1f);
            clips[(int)S.Walk].SetTime(Random.value * Len(S.Walk));
            graph.Play();
            built = true;
        }

        private float Len(S s) { var c = src[(int)s]; return c != null ? Mathf.Max(0.05f, c.length) : 1f; }
        /// <summary>Length of the death clip (0 when the rig isn't built: the body just disappears).</summary>
        public float DeathLength => built ? Len(S.Death) : 0f;

        public void ResetToWalk() { state = S.Walk; sinkT = -1f; hasLast = false; }

        public void Punch()
        {
            if (!built || state == S.Death || state == S.Punch || src[(int)S.Punch] == null) return;
            state = S.Punch;
            clips[(int)S.Punch].SetTime(0);
        }

        public void Die()
        {
            if (!built) { Destroy(gameObject); return; }
            state = S.Death;
            clips[(int)S.Death].SetTime(0);
            sinkT = 0f;
        }

        private void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }

        private void LateUpdate()
        {
            if (!built) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (state == S.Idle || state == S.Walk)
            {
                Vector3 p = transform.position; p.y = 0f;
                float speed = hasLast ? (p - lastPos).magnitude / dt : 1f;
                lastPos = p; hasLast = true;
                state = speed > 0.1f ? S.Walk : S.Idle;
                // stride faster when it moves faster (the brute charges in at ~4.4 m/s): no foot sliding
                walkRate = Mathf.Lerp(walkRate, Mathf.Clamp(speed / 2.4f, 0.6f, 2.0f), dt * 4f);
            }

            int cur = (int)state;
            switch (state)
            {
                case S.Idle: Advance(cur, dt, true); break;
                case S.Walk: Advance(cur, dt * walkRate, true); break;
                case S.Punch:
                    Advance(cur, dt * 1.2f, false);
                    if (clips[cur].GetTime() >= Len(S.Punch)) state = S.Walk;
                    break;
                case S.Death:
                    Advance(cur, dt, false);
                    if (clips[cur].GetTime() > Len(S.Death)) clips[cur].SetTime(Len(S.Death));
                    sinkT += dt;
                    if (sinkT > Mathf.Max(1.6f, Len(S.Death) + 0.3f)) transform.position += Vector3.down * dt * 1.5f;
                    var road = EndlessRoadManager.Instance;   // the corpse slides back with the scrolling road
                    if (road != null) transform.position += Vector3.back * road.CurrentRoadSpeed * dt;
                    break;
            }

            float step = dt / FADE, sum = 0f;
            for (int i = 0; i < N; i++) { weight[i] = Mathf.MoveTowards(weight[i], i == cur ? 1f : 0f, step); sum += weight[i]; }
            for (int i = 0; i < N; i++) mixer.SetInputWeight(i, sum > 0f ? weight[i] / sum : (i == cur ? 1f : 0f));
            for (int i = 0; i < N; i++) if (i != cur && weight[i] > 0f && (i == (int)S.Idle || i == (int)S.Walk)) Advance(i, dt, true);
            graph.Evaluate(0f);
        }

        private void Advance(int i, float dt, bool loop)
        {
            double t = clips[i].GetTime() + dt;
            float len = Len((S)i);
            if (loop && t > len) t %= len;
            clips[i].SetTime(t);
        }
    }

    /// <summary>
    /// Giant's smash landing: an expanding ground shockwave ring, a dust burst and a red "-N" pop over the squad,
    /// so every hit is obvious (reserve soldiers are lost without a visible body).
    /// </summary>
    public class SmashFx : MonoBehaviour
    {
        private static Material s_ring, s_dust;
        private Transform ring;
        private Renderer ringR;
        private TMPro.TextMeshPro label;
        private float t, radius;
        private MaterialPropertyBlock mpb;
        private const float LIFE = 0.9f;

        private static float s_nextAt;

        public static void Spawn(Vector3 at, float radius, int lost)
        {
            // each one builds a ring, a particle system and a text: when hits pile up, one every 0.3 s is enough
            if (Time.time < s_nextAt && Time.time > s_nextAt - 1f) return;
            s_nextAt = Time.time + 0.3f;
            var go = new GameObject("L1_SmashFx");
            go.transform.position = at;
            go.AddComponent<SmashFx>().Init(radius, lost);
        }

        private void Init(float r, int lost)
        {
            radius = r;
            if (s_ring == null)
            {
                Shader sprite = Shader.Find("Sprites/Default");
                s_ring = new Material(sprite) { name = "M_L1_SmashRing", color = Color.white };
                s_dust = new Material(sprite) { name = "M_L1_SmashDust", color = Color.white };
            }

            // shockwave: a thin flat cylinder that grows and fades
            var c = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            c.name = "Ring";
            Destroy(c.GetComponent<Collider>());
            ring = c.transform;
            ring.SetParent(transform, false);
            ring.localScale = new Vector3(0.2f, 0.01f, 0.2f);
            ringR = c.GetComponent<MeshRenderer>();
            ringR.sharedMaterial = s_ring;
            ringR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mpb = new MaterialPropertyBlock();

            // dust + debris burst
            var ps = gameObject.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.3f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.78f, 0.7f, 0.58f, 0.9f), new Color(0.55f, 0.5f, 0.45f, 0.7f));
            main.gravityModifier = 0.9f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 0; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 26) });
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Hemisphere; sh.radius = 0.5f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var pr = GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = s_dust;
            ps.Play();

            // red "-N" pop
            var tGo = new GameObject("Lost");
            tGo.transform.SetParent(transform, false);
            tGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            label = tGo.AddComponent<TMPro.TextMeshPro>();
            var font = Level2Arena.Font;   // cached
            if (font != null) label.font = font;
            label.fontSize = 6f;
            label.fontStyle = TMPro.FontStyles.Bold;
            label.alignment = TMPro.TextAlignmentOptions.Center;
            label.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            label.color = new Color(1f, 0.25f, 0.2f);
            label.outlineWidth = 0.25f;
            label.outlineColor = new Color32(60, 0, 0, 255);
            label.text = "-" + lost;
            var cam = Camera.main;
            if (cam != null) tGo.transform.rotation = cam.transform.rotation;

            Destroy(gameObject, 1.2f);
        }

        private void Update()
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / LIFE);
            if (ring != null)
            {
                float d = Mathf.Lerp(0.2f, radius * 2f, 1f - (1f - k) * (1f - k));   // fast out, slow end
                ring.localScale = new Vector3(d, 0.01f, d);
                mpb.SetColor("_Color", new Color(1f, 0.85f, 0.6f, 0.75f * (1f - k)));
                ringR.SetPropertyBlock(mpb);
            }
            if (label != null)
            {
                label.transform.localPosition = new Vector3(0f, 1.6f + k * 1.2f, 0f);
                label.transform.localScale = Vector3.one * (k < 0.15f ? Mathf.Lerp(0.4f, 1.25f, k / 0.15f) : Mathf.Lerp(1.25f, 1f, (k - 0.15f) / 0.85f));
                var c = label.color; c.a = 1f - Mathf.Clamp01((k - 0.6f) / 0.4f); label.color = c;
            }
        }
    }
}
