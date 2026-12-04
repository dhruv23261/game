using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace MobControl.Level
{
    /// <summary>
    /// Free CC0 characters (Quaternius via Poly Pizza) baked by scripts/bake_polypizza.py into
    /// Resources/ArmyRun/Baked/&lt;Name&gt;.bytes — no glTF package needed.
    ///
    ///   Zombie     the horde (walk + run cycles, ~1.7k tris, drawn with GPU instancing)
    ///   Orc        the Brute (green) and the Master Tyrant (red tint): Idle / Walk / Punch / Weapon / Death
    ///   BlueDemon  the giant ally: Idle / Walk / Punch / Weapon / Death / Wave (HELP!)
    ///   SnowPine   forest beside the road
    ///
    /// Textured Sketchfab models (CC-BY-4.0, see CREDITS.md) baked by scripts/bake_glb.js into the ARB2 format
    /// (UVs + one texture per material in Baked/Tex/):
    ///   Cyclops       the giant ally (skinned: Idle / Walk / Punch / Weapon / Death / Wave)
    ///   GreenMonster  the Brute in the middle of the level (static mesh → ArmyStaticRig animates it)
    ///   RedDevil      the Master Tyrant final boss (static mesh → ArmyStaticRig)
    ///
    /// Every animation frame is a pre-skinned mesh; playing a clip = swapping meshes (no skinning cost).
    /// ARB1 colours are vertex colours drawn by ArmyRun/VertexColorLit (one draw call per model); if that shader
    /// is unavailable the model falls back to one Standard material per colour.
    /// </summary>
    public static class ArmyRunBakedModels
    {
        public const string FOLDER = "ArmyRun/Baked/";
        public const string SHADER = "ArmyRun/Shaders/ArmyVertexColorLit";
        public const string TEX_SHADER = "ArmyRun/Shaders/ArmyTexturedLit";
        // Material assets with "Enable GPU Instancing" ON. Graphics Settings strip unused instancing variants in
        // builds; runtime-made materials don't count, so without these the instanced horde drew NOTHING on phones.
        public const string VC_MAT = "ArmyRun/Materials/M_ArmyVertexColorInstanced";
        public const string TEX_MAT = "ArmyRun/Materials/M_ArmyTexturedInstanced";

        public sealed class Model
        {
            public string name;
            public string[] clipNames;
            public float[] durations;
            public bool[] loops;
            public Mesh[][] frames;          // [clip][frame]
            public Material[] materials;     // 1 (vertex colour) or one per colour (fallback)
            public int Clip(string n)
            {
                for (int i = 0; i < clipNames.Length; i++) if (clipNames[i] == n) return i;
                return -1;
            }
            /// <summary>Mesh of clip c at time t (seconds); loops or holds the last frame.</summary>
            public Mesh Sample(int c, float t)
            {
                var fr = frames[c];
                if (fr.Length == 1 || durations[c] <= 0f) return fr[0];
                float k = t / durations[c];
                int i = loops[c] ? (int)(Mathf.Repeat(k, 1f) * fr.Length) % fr.Length
                                 : Mathf.Clamp(Mathf.FloorToInt(k * (fr.Length - 1) + 0.5f), 0, fr.Length - 1);
                return fr[i];
            }
        }

        private static readonly Dictionary<string, Model> s_cache = new Dictionary<string, Model>();
        private static Shader s_shader;
        private static bool s_shaderChecked;

        public static bool Has(string name) => Load(name) != null;

        public static Model Load(string name)
        {
            if (s_cache.TryGetValue(name, out var cached)) return cached;
            Model m = null;
            var ta = Resources.Load<TextAsset>(FOLDER + name);
            if (ta != null)
            {
                try { m = Parse(name, ta.bytes); }
                catch (System.Exception e) { Debug.LogWarning($"[ArmyRun] baked model {name} failed to load: {e.Message}"); m = null; }
            }
            s_cache[name] = m;
            return m;
        }

        private static Shader VertexColorShader()
        {
            if (!s_shaderChecked)
            {
                s_shaderChecked = true;
                s_shader = Resources.Load<Shader>(SHADER);
                if (s_shader != null && !s_shader.isSupported) s_shader = null;
            }
            return s_shader;
        }

        private static Model Parse(string name, byte[] bytes)
        {
            using (var br = new BinaryReader(new MemoryStream(bytes)))
            {
                string magic = new string(br.ReadChars(4));
                bool v2 = magic == "ARB2";
                bool v3 = magic == "ARB3";                      // ARB1 + one RGBA colour per vertex (crowd zombies)
                if (magic != "ARB1" && !v2 && !v3) throw new System.Exception("bad header");
                float posScale = v2 ? br.ReadSingle() / 16000f : 1f / 16000f;
                int matCount = br.ReadInt32();
                var cols = new Color[matCount];
                var texNames = new string[matCount];
                bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
                for (int i = 0; i < matCount; i++)
                {
                    var c = new Color(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                    cols[i] = linear ? c.linear : c;
                    if (v2) texNames[i] = System.Text.Encoding.UTF8.GetString(br.ReadBytes(br.ReadInt32()));
                }
                int vc = br.ReadInt32();
                Color[] perVertex = null;
                if (v3)
                {
                    perVertex = new Color[vc];
                    for (int v = 0; v < vc; v++)
                    {
                        var c = new Color(br.ReadByte() / 255f, br.ReadByte() / 255f, br.ReadByte() / 255f, br.ReadByte() / 255f);
                        perVertex[v] = linear ? c.linear : c;
                    }
                }
                Vector2[] uvs = null;
                if (v2)
                {
                    uvs = new Vector2[vc];
                    for (int v = 0; v < vc; v++) uvs[v] = new Vector2(br.ReadSingle(), br.ReadSingle());
                }
                var subIdx = new int[matCount][];
                var vertCol = new Color[vc];
                int total = 0;
                for (int s = 0; s < matCount; s++)
                {
                    int n = br.ReadInt32();
                    var idx = new int[n];
                    for (int k = 0; k < n; k++) { idx[k] = br.ReadInt32(); vertCol[idx[k]] = cols[s]; }
                    subIdx[s] = idx;
                    total += n;
                }
                if (perVertex != null) vertCol = perVertex;

                Shader vcs = v2 ? null : VertexColorShader();   // textured models: one material per texture
                bool useVc = vcs != null;
                int[] allIdx = null;
                if (useVc)
                {
                    allIdx = new int[total];
                    int o = 0;
                    foreach (var a in subIdx) { System.Array.Copy(a, 0, allIdx, o, a.Length); o += a.Length; }
                }

                int clipCount = br.ReadInt32();
                var m = new Model
                {
                    name = name, clipNames = new string[clipCount], durations = new float[clipCount],
                    loops = new bool[clipCount], frames = new Mesh[clipCount][]
                };
                var pos = new Vector3[vc];
                var nor = new Vector3[vc];
                for (int c = 0; c < clipCount; c++)
                {
                    int ln = br.ReadInt32();
                    m.clipNames[c] = System.Text.Encoding.UTF8.GetString(br.ReadBytes(ln));
                    m.durations[c] = br.ReadSingle();
                    m.loops[c] = br.ReadByte() != 0;
                    int fc = br.ReadInt32();
                    m.frames[c] = new Mesh[fc];
                    for (int f = 0; f < fc; f++)
                    {
                        for (int v = 0; v < vc; v++) pos[v] = new Vector3(br.ReadInt16(), br.ReadInt16(), br.ReadInt16()) * posScale;
                        for (int v = 0; v < vc; v++) nor[v] = new Vector3(br.ReadSByte(), br.ReadSByte(), br.ReadSByte()) / 127f;
                        var mesh = new Mesh { name = $"{name}_{m.clipNames[c]}_{f}" };
                        if (vc > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                        mesh.SetVertices(pos);
                        mesh.SetNormals(nor);
                        if (uvs != null) mesh.SetUVs(0, uvs);
                        if (useVc)
                        {
                            mesh.SetColors(vertCol);
                            mesh.SetTriangles(allIdx, 0, false);
                        }
                        else
                        {
                            mesh.subMeshCount = matCount;
                            for (int s = 0; s < matCount; s++) mesh.SetTriangles(subIdx[s], s, false);
                        }
                        mesh.RecalculateBounds();
                        mesh.bounds = new Bounds(mesh.bounds.center, mesh.bounds.size * 1.3f);   // animated: generous bounds
                        mesh.UploadMeshData(!(clipCount == 1 && fc == 1));   // static props stay readable (combined into tiles)
                        m.frames[c][f] = mesh;
                    }
                }

                if (useVc)
                {
                    var baseMat = Resources.Load<Material>(VC_MAT);
                    var mat = baseMat != null ? new Material(baseMat) : new Material(vcs);
                    mat.name = "Baked_" + name; mat.enableInstancing = true; mat.color = Color.white;
                    m.materials = new[] { mat };
                }
                else
                {
                    m.materials = new Material[matCount];
                    Shader std = Shader.Find("Standard");
                    Shader texSh = v2 ? Resources.Load<Shader>(TEX_SHADER) : null;
                    if (texSh != null && !texSh.isSupported) texSh = null;
                    for (int s = 0; s < matCount; s++)
                    {
                        Texture2D tex = v2 && !string.IsNullOrEmpty(texNames[s]) ? Resources.Load<Texture2D>(FOLDER + "Tex/" + texNames[s]) : null;
                        var texBase = tex != null && texSh != null ? Resources.Load<Material>(TEX_MAT) : null;
                        var mat = texBase != null ? new Material(texBase) : new Material(tex != null && texSh != null ? texSh : std);
                        mat.name = $"Baked_{name}_{s}"; mat.color = cols[s]; mat.enableInstancing = true;
                        if (tex != null) mat.mainTexture = tex;
                        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.25f);
                        m.materials[s] = mat;
                    }
                }
                return m;
            }
        }

        /// <summary>
        /// Inactive character template: root (ArmyBakedRig) → "Body" (MeshFilter + MeshRenderer, scaled to 'height').
        /// Faces +Z, feet on 0. tint multiplies all colours (Master Tyrant = red Orc). Null if not baked.
        /// </summary>
        public static GameObject BuildCharacterTemplate(string name, float height, Transform parent, Color tint)
        {
            var model = Load(name);
            if (model == null) return null;
            var tmpl = new GameObject(name + "_BakedTemplate");
            tmpl.SetActive(false);
            tmpl.transform.SetParent(parent, false);
            var body = new GameObject("Body");
            body.transform.SetParent(tmpl.transform, false);
            body.transform.localScale = Vector3.one * height;
            var mf = body.AddComponent<MeshFilter>();
            int idle = model.Clip("Idle");
            mf.sharedMesh = model.frames[idle >= 0 ? idle : 0][0];
            var mr = body.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var mats = new Material[model.materials.Length];
            for (int i = 0; i < mats.Length; i++)
            {
                if (tint == Color.white) { mats[i] = model.materials[i]; continue; }
                mats[i] = new Material(model.materials[i]) { name = model.materials[i].name + "_Tint" };
                mats[i].color = model.materials[i].color * tint;
            }
            mr.sharedMaterials = mats;
            if (model.frames.Length == 1 && model.frames[0].Length == 1)
            {
                // one static pose (Green Monster / Red Devil): limb rig in the shader + body motion
                var srig = tmpl.AddComponent<ArmyStaticRig>();
                srig.body = body.transform;
                srig.rend = mr;
                srig.limbs = LimbRigConfig.For(name);   // real leg / arm motion on the GPU
            }
            else
            {
                var rig = tmpl.AddComponent<ArmyBakedRig>();
                rig.modelName = name;
                rig.body = mf;
            }
            return tmpl;
        }
    }

    /// <summary>
    /// Where the limbs of a skeleton-less model are (object space, height 1, facing +Z) and how far they may
    /// bend before the mesh stretches. Measured from the baked meshes (front / side silhouettes).
    /// </summary>
    public sealed class LimbRigConfig
    {
        public float hipY, hipZ, shoulderY, shoulderZ, armInLo, armInHi, armLoY, armMinY;
        public float legSwing = 26f, armSwing = 22f, punchArm = 70f, slamArmUp = 140f, slamArmDown = 55f, slamLeanBack = 10f, slamLeanFwd = 18f;

        public static LimbRigConfig For(string model)
        {
            switch (model)
            {
                // short legs, long gorilla arms hanging next to the belly: the swing comes mostly from the torso
                case "GreenMonster":
                    return new LimbRigConfig { hipY = 0.21f, hipZ = 0f, shoulderY = 0.69f, shoulderZ = -0.05f, armInLo = 0.235f, armInHi = 0.2f, armLoY = 0.15f, armMinY = 0f,
                                               legSwing = 22f, armSwing = 20f, punchArm = 42f, slamArmUp = 30f, slamArmDown = 40f, slamLeanBack = 14f, slamLeanFwd = 24f };
                case "RedDevil":
                    return new LimbRigConfig { hipY = 0.36f, hipZ = 0f, shoulderY = 0.68f, shoulderZ = 0f, armInLo = 0.18f, armInHi = 0.17f, armLoY = 0.40f, armMinY = 0.37f,
                                               legSwing = 30f, armSwing = 25f, punchArm = 85f, slamArmUp = 150f, slamArmDown = 60f, slamLeanBack = 10f, slamLeanFwd = 20f };
                default: return null;
            }
        }
    }

    /// <summary>
    /// Rig for a baked model with ONE static pose (no skeleton). With a <see cref="LimbRigConfig"/> it really
    /// walks: legs step, arms swing opposite, the upper body leans — bent on the GPU by ArmyRun/TexturedLit
    /// (angles go in through a MaterialPropertyBlock, no extra meshes or memory). Punch = one arm thrown forward
    /// with a torso lunge; Slam = arms up / lean back during the telegraph, then crash forward with a squash;
    /// HELP = arms waving; Death = arms fly out while the body topples backwards and sinks.
    /// Without a config it falls back to moving the whole body. Same API as the other rigs.
    /// </summary>
    public class ArmyStaticRig : ArmyRigBase
    {
        public Transform body;
        public Renderer rend;
        public LimbRigConfig limbs;

        private Vector3 baseScale, basePos;
        private float phase, walk, punchT = -1f, slamT = -1f, slamDur = 1f, dieT = -1f;
        private bool punchRight = true;
        private Vector3 lastOwn, lastParent;
        private bool hasLast, init;
        private MaterialPropertyBlock mpb;

        private const float PUNCH_TIME = 0.42f, SLAM_STRIKE = 0.2f, SLAM_HOLD = 0.32f, DIE_TIME = 0.9f;

        private static readonly int ID_RIG = Shader.PropertyToID("_RigOn"), ID_HIPY = Shader.PropertyToID("_HipY"), ID_HIPZ = Shader.PropertyToID("_HipZ"),
            ID_SHY = Shader.PropertyToID("_ShoulderY"), ID_SHZ = Shader.PropertyToID("_ShoulderZ"), ID_AILO = Shader.PropertyToID("_ArmInLo"),
            ID_AIHI = Shader.PropertyToID("_ArmInHi"), ID_ALOY = Shader.PropertyToID("_ArmLoY"), ID_AMINY = Shader.PropertyToID("_ArmMinY"),
            ID_LEGL = Shader.PropertyToID("_LegL"), ID_LEGR = Shader.PropertyToID("_LegR"), ID_ARML = Shader.PropertyToID("_ArmL"),
            ID_ARMR = Shader.PropertyToID("_ArmR"), ID_SPINE = Shader.PropertyToID("_Spine");

        public override void Punch() { if (dieT < 0f && punchT < 0f && slamT < 0f) { punchT = 0f; punchRight = !punchRight; } }
        public override void Slam(float windup) { if (dieT < 0f) { slamT = 0f; punchT = -1f; slamDur = Mathf.Max(0.3f, windup); } }
        public override void Die() { dieT = 0f; punchT = slamT = -1f; }

        private void Init()
        {
            if (init || body == null) return;
            baseScale = body.localScale; basePos = body.localPosition;
            if (rend == null) rend = body.GetComponent<Renderer>();
            init = true;
        }

        private void OnEnable() { hasLast = false; phase = Random.value * 6f; Init(); }

        // LateUpdate: runs after the level's hit-flash code, which may reset the renderer's property block
        private void LateUpdate()
        {
            if (body == null) return;
            Init();
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // WORLD movement (XZ): a monster standing on the scrolling road is walking toward the army, so it must step
            Vector3 own = transform.position; own.y = 0f; Vector3 par = Vector3.zero;
            float speed = hasLast ? (own - lastOwn).magnitude / dt : 0f;
            lastOwn = own; lastParent = par; hasLast = true;
            walk = Mathf.MoveTowards(walk, (forceWalk || speed > 0.15f) && dieT < 0f ? 1f : 0f, dt * 4f);
            phase += dt * Mathf.Lerp(2.0f, 6.2f, walk);   // stride rate

            bool rigged = limbs != null;
            float h = baseScale.y;
            float pitch = 0f, roll = 0f, lift = 0f, fwd = 0f, sy = 1f, sxz = 1f;
            float legL = 0f, legR = 0f, armL = 0f, armR = 0f, spine = 0f;

            // ── idle breathing + walk cycle ──
            float br = Mathf.Sin(phase) * 0.012f * (1f - walk);
            sy += br; sxz -= br * 0.5f;
            float step = Mathf.Sin(phase);
            if (rigged)
            {
                float ls = limbs.legSwing * walk, asw = limbs.armSwing * walk;
                legL = step * ls; legR = -step * ls;
                armL = -step * asw + Mathf.Sin(phase) * 3f * (1f - walk); armR = step * asw + Mathf.Sin(phase + 0.6f) * 3f * (1f - walk);
                spine = 5f * walk;
                lift += Mathf.Abs(Mathf.Cos(phase)) * 0.025f * h * walk;          // body rises as the legs pass under it
                roll += step * 2.5f * walk;
            }
            else
            {
                lift += Mathf.Abs(step) * 0.035f * h * walk;
                roll += step * 5f * walk;
                pitch += 6f * walk;
            }

            if (helpPose && dieT < 0f)
            {
                float w = Mathf.Sin(Time.time * 7f);
                if (rigged) { armL = 70f + w * 25f; armR = 70f - w * 25f; }
                else roll += w * 7f;
                lift += Mathf.Abs(w) * 0.03f * h;
            }

            // ── punch: one arm thrown forward, torso lunges with it ──
            if (punchT >= 0f)
            {
                punchT += dt;
                float k = punchT / PUNCH_TIME;
                float a = Mathf.Clamp01(k < 0.3f ? k / 0.3f : 1f - (k - 0.3f) / 0.7f);
                if (rigged)
                {
                    if (punchRight) armR = Mathf.Lerp(armR, limbs.punchArm, a); else armL = Mathf.Lerp(armL, limbs.punchArm, a);
                    spine += 12f * a;
                    roll += (punchRight ? -4f : 4f) * a;
                    fwd += 0.06f * h * a;
                }
                else { pitch += 16f * a; fwd += 0.12f * h * a; }
                if (punchT >= PUNCH_TIME) punchT = -1f;
            }

            // ── slam: wind up during the red-circle telegraph, then crash down ──
            if (slamT >= 0f)
            {
                slamT += dt;
                if (slamT < slamDur)
                {
                    float k = Mathf.SmoothStep(0f, 1f, slamT / slamDur);
                    if (rigged)
                    {
                        armL = Mathf.Lerp(armL, limbs.slamArmUp, k); armR = Mathf.Lerp(armR, limbs.slamArmUp, k);
                        spine -= limbs.slamLeanBack * k;
                        legL = Mathf.Lerp(legL, 8f, k); legR = Mathf.Lerp(legR, -6f, k);   // braced stance
                    }
                    else pitch -= 14f * k;
                    lift += 0.05f * h * k; sy += 0.05f * k;
                }
                else
                {
                    float s = slamT - slamDur;
                    float strike = Mathf.Clamp01(s / SLAM_STRIKE);
                    float hold = 1f - Mathf.Clamp01((s - SLAM_STRIKE) / SLAM_HOLD);
                    float k = s < SLAM_STRIKE ? strike : hold;
                    if (rigged)
                    {
                        float arm = s < SLAM_STRIKE ? Mathf.Lerp(limbs.slamArmUp, limbs.slamArmDown, strike) : Mathf.Lerp(armL, limbs.slamArmDown, hold);
                        armL = armR = arm;
                        spine += (s < SLAM_STRIKE ? Mathf.Lerp(-limbs.slamLeanBack, limbs.slamLeanFwd, strike) : limbs.slamLeanFwd * hold);
                        legL = 10f * k; legR = -8f * k;
                    }
                    else pitch += 24f * k;
                    sy -= 0.1f * k; sxz += 0.07f * k; fwd += 0.08f * h * k;
                    if (s > SLAM_STRIKE + SLAM_HOLD) slamT = -1f;
                }
            }

            // ── death: arms fly out, topples backwards, sinks ──
            if (dieT >= 0f)
            {
                dieT += dt;
                float k = Mathf.Clamp01(dieT / DIE_TIME);
                pitch = Mathf.Lerp(pitch, -85f, k * k);
                lift = -Mathf.Max(0f, dieT - DIE_TIME) * 0.6f * h;
                roll = Mathf.Lerp(roll, 8f, k);
                if (rigged) { armL = Mathf.Lerp(armL, 75f, k); armR = Mathf.Lerp(armR, 95f, k); legL = Mathf.Lerp(legL, 25f, k); legR = Mathf.Lerp(legR, 10f, k); spine *= 1f - k; }
            }

            body.localRotation = Quaternion.Euler(pitch, 0f, roll);   // +X rotation tips the top toward +Z: +pitch leans forward
            body.localPosition = basePos + new Vector3(0f, lift, fwd);
            body.localScale = new Vector3(baseScale.x * sxz, baseScale.y * sy, baseScale.z * sxz);

            if (rigged && rend != null)
            {
                if (mpb == null) mpb = new MaterialPropertyBlock();
                rend.GetPropertyBlock(mpb);                       // keep the hit-flash tint the level may have set
                mpb.SetFloat(ID_RIG, 1f);
                mpb.SetFloat(ID_HIPY, limbs.hipY); mpb.SetFloat(ID_HIPZ, limbs.hipZ);
                mpb.SetFloat(ID_SHY, limbs.shoulderY); mpb.SetFloat(ID_SHZ, limbs.shoulderZ);
                mpb.SetFloat(ID_AILO, limbs.armInLo); mpb.SetFloat(ID_AIHI, limbs.armInHi);
                mpb.SetFloat(ID_ALOY, limbs.armLoY); mpb.SetFloat(ID_AMINY, limbs.armMinY);
                mpb.SetFloat(ID_LEGL, legL * Mathf.Deg2Rad); mpb.SetFloat(ID_LEGR, legR * Mathf.Deg2Rad);
                mpb.SetFloat(ID_ARML, armL * Mathf.Deg2Rad); mpb.SetFloat(ID_ARMR, armR * Mathf.Deg2Rad);
                mpb.SetFloat(ID_SPINE, spine * Mathf.Deg2Rad);
                rend.SetPropertyBlock(mpb);
            }
        }
    }

    /// <summary>
    /// Plays baked clips on a character by swapping meshes. Same API as the hand-built rig:
    /// walks when it (or its parent) moves or forceWalk is set, idles otherwise, Punch() / Slam(windup)
    /// (club swing: wind-up lasts the slam telegraph, hits as the circle lands), Die(), helpPose = Wave.
    /// </summary>
    public class ArmyBakedRig : ArmyRigBase
    {
        public string modelName;
        public MeshFilter body;
        public float walkSpeedScale = 1f;

        private ArmyRunBakedModels.Model model;
        private int cIdle, cWalk, cPunch, cWeapon, cDeath, cWave;
        private float t, actionT = -1f, slamDur = 1f, dieT = -1f;
        private int action = -1;                 // clip index of a one-shot (punch / weapon)
        private Vector3 lastOwn, lastParent;
        private bool hasLast;
        private float walkBlend;

        private const float SLAM_STRIKE = 0.3f;

        private void Awake()
        {
            model = ArmyRunBakedModels.Load(modelName);
            if (body == null) body = GetComponentInChildren<MeshFilter>();
            if (model == null) { enabled = false; return; }
            cIdle = model.Clip("Idle"); cWalk = model.Clip("Walk"); cPunch = model.Clip("Punch");
            cWeapon = model.Clip("Weapon"); cDeath = model.Clip("Death"); cWave = model.Clip("Wave");
            if (cIdle < 0) cIdle = 0;
            if (cWalk < 0) cWalk = cIdle;
            t = Random.value * 2f;
        }

        public override void Punch()
        {
            if (dieT >= 0f || cPunch < 0 || action >= 0) return;
            action = cPunch; actionT = 0f;
        }

        public override void Slam(float windup)
        {
            if (dieT >= 0f) return;
            action = cWeapon >= 0 ? cWeapon : cPunch;
            actionT = 0f;
            slamDur = Mathf.Max(0.3f, windup);
        }

        public override void Die() { dieT = 0f; action = -1; }

        private void OnEnable() { hasLast = false; }

        private void Update()
        {
            if (model == null || body == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            t += dt;

            Vector3 own = transform.localPosition, par = transform.parent != null ? transform.parent.localPosition : Vector3.zero;
            float speed = hasLast ? ((own - lastOwn).magnitude + (par - lastParent).magnitude) / dt : 0f;
            lastOwn = own; lastParent = par; hasLast = true;
            walkBlend = Mathf.MoveTowards(walkBlend, (forceWalk || speed > 0.15f) ? 1f : 0f, dt * 4f);

            Mesh mesh;
            if (dieT >= 0f && cDeath >= 0)
            {
                dieT += dt;
                mesh = model.Sample(cDeath, dieT);
            }
            else if (action >= 0)
            {
                actionT += dt;
                float dur = model.durations[action];
                float clipTime;
                if (action == cWeapon && slamDur > 0f && dur > 0f)
                {
                    // wind-up stretched over the telegraph (first 55 % of the swing), strike in SLAM_STRIKE seconds
                    if (actionT < slamDur) clipTime = dur * 0.55f * (actionT / slamDur);
                    else clipTime = dur * (0.55f + 0.45f * Mathf.Clamp01((actionT - slamDur) / SLAM_STRIKE));
                    if (actionT > slamDur + SLAM_STRIKE + 0.15f) action = -1;
                }
                else
                {
                    clipTime = actionT;
                    if (actionT >= dur) action = -1;
                }
                mesh = action >= 0 ? model.Sample(action, clipTime) : model.Sample(cIdle, t);
            }
            else if (helpPose && cWave >= 0) mesh = model.Sample(cWave, t);
            else if (walkBlend > 0.5f) mesh = model.Sample(cWalk, t * walkSpeedScale);
            else mesh = model.Sample(cIdle, t);

            if (body.sharedMesh != mesh) body.sharedMesh = mesh;
        }
    }
}
