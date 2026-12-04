using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace MobControl.Level
{
    /// <summary>
    /// Mixamo-rigged big characters (auto-rigged on mixamo.com, "Mutant" animation set, FBX for Unity, 30 fps):
    ///
    ///   Resources/ArmyRun/Mixamo/&lt;Name&gt;/Character.fbx   skinned mesh + skeleton (+ breathing idle)
    ///                                     Walk.fbx        Mutant Walking (in place)
    ///                                     Punch.fbx       Mutant Punch
    ///                                     Slam.fbx        Mutant Jump Attack
    ///                                     Death.fbx       Mutant Dying
    ///                                     Roar.fbx        Mutant Roaring (HELP / taunt pose)
    ///
    /// GreenMonster = the Brute, RedDevil = the Master Tyrant, ZombieBoss = the desert Level 1 boss
    /// (Character = Walking, Slam = Hell Slammer, Punch = Run Jump Attack; Death / Roar borrowed from the Soldier).
    /// Textures come from Baked/Tex (same UV layout).
    /// </summary>
    public static class ArmyRunMixamo
    {
        public const string FOLDER = "ArmyRun/Mixamo/";

        public static GameObject TryBuildTemplate(string name, float targetHeight, Transform parent)
        {
            var prefab = Resources.Load<GameObject>(FOLDER + name + "/Character");
            if (prefab == null) return null;
            AnimationClip idle = Clip(name, "Character"), walk = Clip(name, "Walk");
            if (idle == null && walk == null) return null;

            var tmpl = new GameObject(name + "_MixamoTemplate");
            tmpl.SetActive(false);
            tmpl.transform.SetParent(parent, false);

            var model = Object.Instantiate(prefab, tmpl.transform);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;

            // our lit, two-sided textured material (hit flashes tint its _Color through a property block)
            Material mat = BuildMaterial(name);
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (mat != null)
                {
                    var mats = new Material[smr.sharedMaterials.Length];
                    for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                    smr.sharedMaterials = mats;
                }
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Bounds eb = smr.localBounds;
                eb.Expand(1.8f);
                smr.localBounds = eb;
                smr.updateWhenOffscreen = false;
            }

            // height + feet on 0 + centred, measured in the bind pose
            tmpl.SetActive(true);
            Bounds b = ArmyRunModels.MeasureBounds(model);
            tmpl.SetActive(false);
            if (b.size.y > 1e-4f)
            {
                float s = targetHeight / b.size.y;
                model.transform.localScale *= s;
                Vector3 c = tmpl.transform.InverseTransformPoint(b.center);
                Vector3 min = tmpl.transform.InverseTransformPoint(b.min);
                model.transform.localPosition = new Vector3(-c.x * s, -min.y * s, -c.z * s);
            }

            var anim = model.GetComponentInChildren<Animator>(true);
            if (anim == null) anim = model.AddComponent<Animator>();
            anim.applyRootMotion = false;
            anim.runtimeAnimatorController = null;           // the rig drives it through a PlayableGraph
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            var rig = tmpl.AddComponent<ArmyMixamoRig>();
            rig.animator = anim;
            rig.idle = idle ?? walk;
            rig.walk = walk ?? idle;
            rig.punch = Clip(name, "Punch");
            rig.slam = Clip(name, "Slam");
            // same Mixamo skeleton names → the soldier's Dying / Taunt clips drive any rig that lacks its own
            rig.death = Clip(name, "Death") ?? Clip("Soldier", "Death");
            rig.roar = Clip(name, "Roar") ?? Clip("Soldier", "Roar");
            return tmpl;
        }

        private static AnimationClip Clip(string model, string file)
        {
            foreach (var c in Resources.LoadAll<AnimationClip>(FOLDER + model + "/" + file))
                if (c != null && !c.name.StartsWith("__preview__")) return c;
            return null;
        }

        public static Material BuildMaterial(string name)
        {
            Texture2D tex = Resources.Load<Texture2D>(ArmyRunBakedModels.FOLDER + "Tex/" + name);
            if (tex == null) return null;
            var baseMat = Resources.Load<Material>(ArmyRunBakedModels.TEX_MAT);
            Shader sh = Resources.Load<Shader>(ArmyRunBakedModels.TEX_SHADER);
            Material m = baseMat != null ? new Material(baseMat) : sh != null && sh.isSupported ? new Material(sh) : new Material(Shader.Find("Standard"));
            m.name = "Mixamo_" + name;
            m.mainTexture = tex;
            m.color = Color.white;
            // Meshy normal map (same UV atlas) when present: surface detail of the original high-poly model
            var normal = Resources.Load<Texture2D>(ArmyRunBakedModels.FOLDER + "Tex/" + name + "_Normal");
            if (normal != null && m.HasProperty("_BumpMap")) m.SetTexture("_BumpMap", normal);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.25f);
            return m;
        }
    }

    /// <summary>
    /// Plays the Mixamo clips through a PlayableGraph with short cross-fades — same API as the other big rigs:
    /// walks while moving (world XZ, so standing on the scrolling road counts) or forceWalk, idles otherwise,
    /// Punch() = one punch, Slam(windup) = jump attack whose wind-up is stretched over the red-circle telegraph,
    /// Die() = death clip (holds the last frame), helpPose = roar loop.
    /// </summary>
    public class ArmyMixamoRig : ArmyRigBase
    {
        public Animator animator;
        public AnimationClip idle, walk, punch, slam, death, roar;

        private enum S { Idle, Walk, Punch, Slam, Death, Roar }
        private const int N = 6;
        private const float FADE = 0.18f, SLAM_HIT = 0.45f;   // jump attack lands ~45 % into the clip

        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private readonly AnimationClipPlayable[] clips = new AnimationClipPlayable[N];
        private readonly AnimationClip[] src = new AnimationClip[N];
        private readonly float[] weight = new float[N];
        private S state = S.Idle, baseState = S.Idle;
        private float stateT, slamDur = 1f;
        private Vector3 lastPos;
        private bool hasLast, built;

        public override void Punch()
        {
            if (state == S.Death || state == S.Slam || state == S.Punch || src[(int)S.Punch] == null) return;   // long attacks finish first
            Enter(S.Punch);
        }

        public override void Slam(float windup)
        {
            if (state == S.Death || src[(int)S.Slam] == null) return;
            slamDur = Mathf.Max(0.3f, windup);
            Enter(S.Slam);
        }

        public override void Die()
        {
            if (src[(int)S.Death] == null) { enabled = false; return; }
            Enter(S.Death);
        }

        private void Build()
        {
            if (built || animator == null) return;
            src[(int)S.Idle] = idle; src[(int)S.Walk] = walk; src[(int)S.Punch] = punch;
            src[(int)S.Slam] = slam; src[(int)S.Death] = death; src[(int)S.Roar] = roar;
            graph = PlayableGraph.Create("ArmyMixamoRig_" + name);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, N);
            for (int i = 0; i < N; i++)
            {
                var c = src[i] != null ? src[i] : idle;
                clips[i] = AnimationClipPlayable.Create(graph, c);
                clips[i].SetApplyFootIK(false);
                graph.Connect(clips[i], 0, mixer, i);
                mixer.SetInputWeight(i, 0f);
            }
            AnimationPlayableOutput.Create(graph, "Anim", animator).SetSourcePlayable(mixer);
            weight[(int)S.Idle] = 1f;
            mixer.SetInputWeight((int)S.Idle, 1f);
            clips[(int)S.Idle].SetTime(Random.value * Len(S.Idle));
            graph.Play();
            built = true;
        }

        private float Len(S s) { var c = src[(int)s]; return c != null ? Mathf.Max(0.05f, c.length) : 1f; }

        private void Enter(S s)
        {
            Build();
            if (!built) return;
            state = s; stateT = 0f;
            clips[(int)s].SetTime(0);
        }

        private void OnEnable() { hasLast = false; Build(); }

        private void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }

        private void LateUpdate()
        {
            if (!built) { Build(); if (!built) return; }
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // locomotion from real world movement (a brute standing on the scrolling road walks toward you)
            Vector3 p = transform.position; p.y = 0f;
            float speed = hasLast ? (p - lastPos).magnitude / dt : 0f;
            lastPos = p; hasLast = true;
            baseState = helpPose && src[(int)S.Roar] != null ? S.Roar : (forceWalk || speed > 0.15f) ? S.Walk : S.Idle;
            if (state == S.Idle || state == S.Walk || state == S.Roar) { if (state != baseState) { state = baseState; stateT = 0f; } }

            stateT += dt;
            int cur = (int)state;
            switch (state)
            {
                case S.Idle: case S.Walk: case S.Roar:
                    Advance(cur, dt, true);
                    break;
                case S.Punch:
                    Advance(cur, dt * 1.25f, false);
                    if (clips[cur].GetTime() >= Len(state)) state = baseState;
                    break;
                case S.Slam:
                {
                    // wind-up (first SLAM_HIT of the clip) lasts exactly the telegraph, then the smash plays at normal speed
                    float len = Len(S.Slam);
                    float t = (float)clips[cur].GetTime();
                    float rate = t < len * SLAM_HIT ? (len * SLAM_HIT) / slamDur : 1.1f;
                    Advance(cur, dt * rate, false);
                    if (clips[cur].GetTime() >= len) state = baseState;
                    break;
                }
                case S.Death:
                    Advance(cur, dt, false);
                    if (clips[cur].GetTime() > Len(S.Death)) clips[cur].SetTime(Len(S.Death));   // stay down
                    break;
            }

            // cross-fade every input toward the active one
            float step = dt / FADE;
            float sum = 0f;
            for (int i = 0; i < N; i++)
            {
                weight[i] = Mathf.MoveTowards(weight[i], i == (int)state ? 1f : 0f, step);
                sum += weight[i];
            }
            for (int i = 0; i < N; i++) mixer.SetInputWeight(i, sum > 0f ? weight[i] / sum : (i == (int)state ? 1f : 0f));
            // background loops keep ticking so blending out of them looks natural
            for (int i = 0; i < N; i++) if (i != cur && weight[i] > 0f && (i == (int)S.Idle || i == (int)S.Walk || i == (int)S.Roar)) Advance(i, dt, true);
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
}
