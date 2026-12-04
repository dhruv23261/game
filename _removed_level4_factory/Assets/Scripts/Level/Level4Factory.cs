using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using TMPro;
using MobControl.Combat;
using MobControl.Crowd;

namespace MobControl.Level
{
    /// <summary>
    /// Level 4 ("Factory Conveyor") — enclosed industrial hall visuals, single-use hydraulic
    /// crusher press, rolling security armory shutter, sweeping laser hazards, and real sculpted
    /// Mixamo Level 4 enemies (L4MutantWalker &amp; L4FactoryBoss with molten magma armor + Slam/Roar).
    /// Zero ending exit gates and minimal shadow casters for crisp 60 FPS mobile performance.
    /// </summary>
    public static class Level4Factory
    {
        public static readonly Vector3 CAMERA_OFFSET = new Vector3(0f, 8.6f, -6.8f);
        public static readonly Vector3 CAMERA_ROTATION = new Vector3(34.0f, 0f, 0f);
        public const float CAMERA_FIT_HALF_WIDTH = 3.65f;
        public const float RUN_LATERAL_SPEED = 1.0f;    // = Level 3
        public const float HOLD_LATERAL_SPEED = 0.6f;   // = Level 3

        public static bool IsActive { get; private set; }

        private static Texture2D s_floorTex;
        private static Material s_floorMat;

        public static void SetActive(bool on)
        {
            IsActive = on;
            if (!on) ResetRun();
        }

        public static void ResetRun()
        {
            L4Crusher.ClearRegistry();
            L4SecurityShutter.ClearRegistry();
            L4LaserSweeper.ClearRegistry();
            L4MutantWalker.ClearAll();
            L4FactoryBoss.ClearAll();
            L4FoundryPortal.ClearAll();
        }

        public static Material FloorMaterial
        {
            get
            {
                if (s_floorMat != null) return s_floorMat;
                if (s_floorTex == null) s_floorTex = BuildFloorTexture();
                Shader sh = Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit");
                s_floorMat = new Material(sh) { name = "M_L4_FactoryFloor" };
                s_floorMat.mainTexture = s_floorTex;
                if (s_floorMat.HasProperty("_Glossiness")) s_floorMat.SetFloat("_Glossiness", 0.26f);
                if (s_floorMat.HasProperty("_Metallic")) s_floorMat.SetFloat("_Metallic", 0.28f);
                return s_floorMat;
            }
        }

        private static Texture2D BuildFloorTexture()
        {
            const int S = 256;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, true)
            {
                name = "T_L4_FactoryFloor",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };
            Color32 baseSlate = new Color32(42, 47, 56, 255);
            Color32 beltBed = new Color32(31, 35, 43, 255);
            Color32 seam = new Color32(23, 26, 32, 255);
            Color32 speck = new Color32(55, 62, 74, 255);
            Color32 hazYellow = new Color32(232, 178, 22, 255);
            Color32 hazBlack = new Color32(28, 30, 35, 255);
            Color32 guideLine = new Color32(198, 206, 214, 255);

            var pixels = new Color32[S * S];
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)(S - 1);
                    Color32 c = (u > 0.31f && u < 0.69f) ? beltBed : baseSlate;

                    if ((x % 64) <= 1 || (y % 64) <= 1) c = seam;
                    else if (((x + y) % 16 == 0) && ((x - y) & 15) == 0) c = speck;

                    if ((Mathf.Abs(u - 0.295f) < 0.011f || Mathf.Abs(u - 0.705f) < 0.011f) && ((y / 16) % 2 == 0))
                        c = guideLine;

                    if (u < 0.055f || u > 0.945f)
                        c = (((x + y) / 14) % 2 == 0) ? hazYellow : hazBlack;

                    pixels[y * S + x] = c;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(true, true);
            return tex;
        }

        public static void BuildSegmentSides(Transform root, float segLen)
        {
            if (root == null) return;
            for (int s = -1; s <= 1; s += 2)
            {
                L4Art.NoShadow(Level2Arena.Box(root, s < 0 ? "L4_CurbL" : "L4_CurbR",
                    new Vector3(s * 3.46f, 0.16f, segLen * 0.5f), new Vector3(0.34f, 0.32f, segLen), L4Art.SteelMid));
                L4Art.NoShadow(Level2Arena.Box(root, "L4_Trim",
                    new Vector3(s * 3.44f, 0.34f, segLen * 0.5f), new Vector3(0.28f, 0.05f, segLen), L4Art.HazardYellow));
                L4Art.NoShadow(Level2Arena.Box(root, "L4_ShellWall",
                    new Vector3(s * 4.40f, 3.05f, segLen * 0.5f), new Vector3(0.28f, 6.1f, segLen), L4Art.WallSlate));

                for (int b = 0; b < 2; b++)
                {
                    float bayZ = segLen * (0.25f + b * 0.50f);
                    L4Art.NoShadow(L4Art.PlaceSized("Level4/Wall/Wall", root,
                        new Vector3(s * 3.92f, 2.65f, bayZ), new Vector3(segLen * 0.48f, 5.20f, 0.36f), s > 0f ? -90f : 90f));
                    L4Art.NoShadow(Level2Arena.Box(root, "L4_StripLight",
                        new Vector3(s * 3.18f, 5.08f, bayZ), new Vector3(0.16f, 0.10f, 4.2f), L4Art.CeilingGlow));
                }

                for (int k = 0; k < 2; k++)
                {
                    float cz = k * (segLen * 0.5f) + 0.35f;
                    L4Art.NoShadow(Level2Arena.Box(root, "L4_Col",
                        new Vector3(s * 3.65f, 2.85f, cz), new Vector3(0.32f, 5.70f, 0.42f), L4Art.SteelDark));
                    L4Art.NoShadow(Level2Arena.Box(root, "L4_Haunch",
                        new Vector3(s * 3.24f, 5.38f, cz), new Vector3(1.15f, 0.24f, 0.34f), L4Art.SteelDark,
                        Quaternion.Euler(0f, 0f, s * 22f)));
                }

                L4Art.NoShadow(Level2Arena.Box(root, "L4_CraneRail",
                    new Vector3(s * 3.58f, 4.35f, segLen * 0.5f), new Vector3(0.24f, 0.32f, segLen), L4Art.HazardYellow));
                L4Art.NoShadow(Level2Arena.Box(root, "L4_Pipe",
                    new Vector3(s * 3.74f, 4.86f, segLen * 0.5f), new Vector3(0.22f, 0.22f, segLen), L4Art.Pipe));
            }
        }

        public static void BuildGantryBridge(Transform parent, float localZ, string signText)
        {
            if (parent == null) return;
            L4Art.NoShadow(Level2Arena.Box(parent, "L4_GantryBeam",
                new Vector3(0f, 4.55f, localZ), new Vector3(7.9f, 0.48f, 0.95f), L4Art.SteelDark));
            L4Art.NoShadow(Level2Arena.Box(parent, "L4_GantryStripe",
                new Vector3(0f, 4.30f, localZ - 0.49f), new Vector3(7.6f, 0.14f, 0.05f), L4Art.HazardYellow));

            if (!string.IsNullOrEmpty(signText))
            {
                L4Art.NoShadow(Level2Arena.Box(parent, "L4_GantrySign",
                    new Vector3(0f, 4.62f, localZ - 0.52f), new Vector3(3.4f, 0.58f, 0.08f), L4Art.SteelMid));
                var lbl = Level2Arena.Label(parent, new Vector3(0f, 4.62f, localZ - 0.58f), new Vector2(3.3f, 0.54f),
                    signText, new Color(1f, 0.88f, 0.25f, 1f), new Color32(10, 12, 16, 255));
                L4Text.Style(lbl, L4Text.GoldTop, L4Text.GoldBottom, 5f);
            }
        }
    }

    public static class L4Art
    {
        private static readonly Dictionary<string, GameObject> s_prefabs = new Dictionary<string, GameObject>();
        private static readonly Dictionary<string, Texture2D> s_textures = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Material> s_modelMats = new Dictionary<string, Material>();
        private static readonly Dictionary<string, Vector3> s_nativeSizes = new Dictionary<string, Vector3>();

        private static Material s_wallSlate, s_steelDark, s_steelMid, s_hazardYellow, s_pipe, s_ceilingGlow;
        private static Material s_beltRubber, s_beltChevron, s_furnaceGlow, s_dangerPad, s_exitRed, s_laserRed, s_shutterRib, s_cyberCyan;
        private static Material s_mutantMat, s_bossMat;

        public static Material WallSlate => s_wallSlate ?? (s_wallSlate = Level2Arena.Lit("M_L4_WallSlate", new Color(0.14f, 0.16f, 0.20f), 0.12f, 0.20f));
        public static Material SteelDark => s_steelDark ?? (s_steelDark = Level2Arena.Lit("M_L4_SteelDark", new Color(0.18f, 0.20f, 0.25f), 0.35f, 0.55f));
        public static Material SteelMid => s_steelMid ?? (s_steelMid = Level2Arena.Lit("M_L4_SteelMid", new Color(0.32f, 0.36f, 0.42f), 0.40f, 0.45f));
        public static Material HazardYellow => s_hazardYellow ?? (s_hazardYellow = Level2Arena.Lit("M_L4_HazardYellow", new Color(0.95f, 0.72f, 0.08f), 0.32f, 0.15f));
        public static Material Pipe => s_pipe ?? (s_pipe = Level2Arena.Lit("M_L4_Pipe", new Color(0.42f, 0.26f, 0.18f), 0.28f, 0.50f));
        public static Material BeltRubber => s_beltRubber ?? (s_beltRubber = Level2Arena.Lit("M_L4_BeltRubber", new Color(0.10f, 0.11f, 0.13f), 0.10f, 0.05f));
        public static Material ShutterRib => s_shutterRib ?? (s_shutterRib = Level2Arena.Lit("M_L4_Shutter", new Color(0.42f, 0.46f, 0.52f), 0.42f, 0.58f));

        public static Material CeilingGlow => s_ceilingGlow ?? (s_ceilingGlow = Emissive("M_L4_CeilingGlow", new Color(0.84f, 0.95f, 1.0f), new Color(0.70f, 0.90f, 1.0f) * 1.4f));
        public static Material BeltChevron => s_beltChevron ?? (s_beltChevron = Emissive("M_L4_BeltChevron", new Color(1.0f, 0.74f, 0.15f), new Color(0.95f, 0.65f, 0.08f) * 1.15f));
        public static Material FurnaceGlow => s_furnaceGlow ?? (s_furnaceGlow = Emissive("M_L4_FurnaceGlow", new Color(0.92f, 0.32f, 0.08f), new Color(1.0f, 0.38f, 0.06f) * 1.6f));
        public static Material DangerPad => s_dangerPad ?? (s_dangerPad = Level2Arena.Unlit("M_L4_DangerPad", new Color(1.0f, 0.20f, 0.10f, 0.34f), true));
        public static Material ExitRed => s_exitRed ?? (s_exitRed = Emissive("M_L4_ExitRed", new Color(0.95f, 0.18f, 0.16f), new Color(0.95f, 0.12f, 0.12f) * 1.4f));
        public static Material LaserRed => s_laserRed ?? (s_laserRed = Emissive("M_L4_LaserRed", new Color(1.0f, 0.18f, 0.18f), new Color(1.0f, 0.15f, 0.15f) * 2.1f));
        public static Material CyberCyan => s_cyberCyan ?? (s_cyberCyan = Emissive("M_L4_CyberCyan", new Color(0.18f, 0.92f, 1.0f), new Color(0.15f, 0.85f, 1.0f) * 1.8f));

        public static Material Emissive(string name, Color baseCol, Color emission)
        {
            Shader sh = Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(sh) { name = name, color = baseCol };
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.35f);
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission);
            return m;
        }

        public static void NoShadow(GameObject go)
        {
            if (go == null) return;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        private static GameObject LoadPrefab(string path, out Material mat, out Vector3 nativeSize)
        {
            if (!s_prefabs.TryGetValue(path, out GameObject prefab))
            {
                prefab = Resources.Load<GameObject>(path);
                s_prefabs[path] = prefab;

                Texture2D tex = Resources.Load<Texture2D>(path + "_Mat0");
                s_textures[path] = tex;
                if (tex != null)
                {
                    Shader sh = Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit");
                    var m = new Material(sh) { name = "M_" + path, mainTexture = tex };
                    if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.28f);
                    if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.25f);
                    m.EnableKeyword("_EMISSION");
                    if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
                    s_modelMats[path] = m;
                }

                Vector3 sz = Vector3.one;
                if (prefab != null)
                {
                    Bounds b = new Bounds();
                    bool has = false;
                    foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (mf.sharedMesh == null) continue;
                        if (!has) { b = mf.sharedMesh.bounds; has = true; }
                        else b.Encapsulate(mf.sharedMesh.bounds);
                    }
                    if (has && b.size.x > 0.001f && b.size.y > 0.001f && b.size.z > 0.001f) sz = b.size;
                }
                s_nativeSizes[path] = sz;
            }
            s_modelMats.TryGetValue(path, out mat);
            s_nativeSizes.TryGetValue(path, out nativeSize);
            return prefab;
        }

        public static GameObject PlaceSized(string path, Transform parent, Vector3 localPos, Vector3 targetMeters, float rotY)
        {
            GameObject prefab = LoadPrefab(path, out Material mat, out Vector3 native);
            if (prefab == null) return null;
            var go = UnityEngine.Object.Instantiate(prefab, parent);
            go.name = prefab.name;
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, rotY, 0f);
            go.transform.localScale = new Vector3(
                targetMeters.x / Mathf.Max(0.01f, native.x),
                targetMeters.y / Mathf.Max(0.01f, native.y),
                targetMeters.z / Mathf.Max(0.01f, native.z));
            if (mat != null)
            {
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                    r.sharedMaterial = mat;
            }
            return go;
        }

        private static AnimationClip LoadMixamoClip(string model, string clipFile)
        {
            foreach (var c in Resources.LoadAll<AnimationClip>(Level1Monsters.ROOT + "Mixamo/" + model + "/" + clipFile))
                if (c != null && !c.name.StartsWith("__preview__")) return c;
            return null;
        }

        /// <summary>
        /// Builds an authentic sculpted Mixamo 3D monster with Level 4 industrial/molten skinning
        /// and Slam/Roar/Walk/Death PlayableGraph animations (no blocky cube characters).
        /// </summary>
        public static GameObject BuildMixamoMonster(string modelName, float height, bool isBoss, Transform parent,
            out MonsterRig rig, List<Renderer> renderers)
        {
            rig = null;
            var set = Level1Monsters.LoadMixamo(modelName);
            if (set == null || set.character == null) return null;

            Material customMat = GetCustomSkin(modelName, set.material, isBoss);

            var holder = new GameObject("L4_" + modelName);
            if (parent != null)
            {
                holder.transform.SetParent(parent, false);
                Vector3 ls = parent.lossyScale;
                holder.transform.localScale = new Vector3(
                    1f / Mathf.Max(0.001f, Mathf.Abs(ls.x)),
                    1f / Mathf.Max(0.001f, Mathf.Abs(ls.y)),
                    1f / Mathf.Max(0.001f, Mathf.Abs(ls.z)));
            }

            var model = UnityEngine.Object.Instantiate(set.character, holder.transform);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;

            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (customMat != null)
                {
                    var mats = new Material[smr.sharedMaterials.Length];
                    for (int i = 0; i < mats.Length; i++) mats[i] = customMat;
                    smr.sharedMaterials = mats;
                }
                smr.shadowCastingMode = ShadowCastingMode.On;
                smr.receiveShadows = false;
                smr.quality = SkinQuality.Bone2;
                Bounds eb = smr.localBounds; eb.Expand(1.8f); smr.localBounds = eb;
                if (renderers != null) renderers.Add(smr);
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

            AnimationClip idleClip = isBoss ? (LoadMixamoClip(modelName, "Roar") ?? set.idle) : set.idle;
            AnimationClip slamClip = LoadMixamoClip(modelName, "Slam") ?? set.punch;

            rig = holder.AddComponent<MonsterRig>();
            rig.Setup(anim, idleClip, set.walk, slamClip, set.death);
            return holder;
        }

        private static Material GetCustomSkin(string modelName, Material baseMat, bool isBoss)
        {
            if (isBoss)
            {
                if (s_bossMat != null) return s_bossMat;
                s_bossMat = baseMat != null ? new Material(baseMat) : new Material(Shader.Find("Standard"));
                s_bossMat.name = "M_L4_MoltenBoss";
                s_bossMat.color = new Color(0.55f, 0.42f, 0.38f, 1f);
                if (s_bossMat.HasProperty("_Metallic")) s_bossMat.SetFloat("_Metallic", 0.45f);
                if (s_bossMat.HasProperty("_Glossiness")) s_bossMat.SetFloat("_Glossiness", 0.50f);
                s_bossMat.EnableKeyword("_EMISSION");
                Texture2D lava = Resources.Load<Texture2D>("Textures/tex_molten_lava");
                if (lava != null && s_bossMat.HasProperty("_EmissionMap")) s_bossMat.SetTexture("_EmissionMap", lava);
                if (s_bossMat.HasProperty("_EmissionColor")) s_bossMat.SetColor("_EmissionColor", new Color(1.0f, 0.34f, 0.05f) * 0.70f);
                return s_bossMat;
            }
            else
            {
                if (s_mutantMat != null) return s_mutantMat;
                s_mutantMat = baseMat != null ? new Material(baseMat) : new Material(Shader.Find("Standard"));
                s_mutantMat.name = "M_L4_ToxicMutant";
                s_mutantMat.color = new Color(0.45f, 0.85f, 0.92f, 1f);
                if (s_mutantMat.HasProperty("_Metallic")) s_mutantMat.SetFloat("_Metallic", 0.32f);
                if (s_mutantMat.HasProperty("_Glossiness")) s_mutantMat.SetFloat("_Glossiness", 0.44f);
                s_mutantMat.EnableKeyword("_EMISSION");
                if (s_mutantMat.HasProperty("_EmissionColor")) s_mutantMat.SetColor("_EmissionColor", new Color(0.05f, 0.30f, 0.28f));
                return s_mutantMat;
            }
        }
    }

    /// <summary>
    /// Level 4 text look: two-tone vertex gradient, thick dark outline and a soft drop shadow, so gates, signs and
    /// HP counters read clearly over the busy factory floor (the plain labels are flat single colour).
    /// </summary>
    public static class L4Text
    {
        public static readonly Color GoldTop = new Color(1f, 0.97f, 0.72f), GoldBottom = new Color(1f, 0.66f, 0.08f);
        public static readonly Color CyanTop = new Color(0.85f, 1f, 1f), CyanBottom = new Color(0.12f, 0.78f, 1f);
        public static readonly Color RedTop = new Color(1f, 0.88f, 0.8f), RedBottom = new Color(1f, 0.42f, 0.32f);
        public static readonly Color GreenTop = new Color(0.94f, 1f, 0.9f), GreenBottom = new Color(0.55f, 1f, 0.5f);
        public static readonly Color BlueTop = new Color(1f, 1f, 1f), BlueBottom = new Color(0.72f, 0.88f, 1f);
        public static readonly Color GreyTop = new Color(0.82f, 0.85f, 0.9f), GreyBottom = new Color(0.5f, 0.54f, 0.6f);

        public static TextMeshPro Style(TextMeshPro t, Color top, Color bottom, float spacing = 2.5f)
        {
            if (t == null) return null;
            t.color = Color.white;
            t.enableVertexGradient = true;
            t.colorGradient = new VertexGradient(top, top, bottom, bottom);
            t.characterSpacing = spacing;
            t.fontStyle = FontStyles.Bold;
            t.outlineWidth = 0.28f;
            var m = t.fontMaterial;   // per-label instance (only a handful per level)
            if (m != null && m.HasProperty(ShaderUtilities.ID_UnderlayColor))
            {
                m.EnableKeyword(ShaderUtilities.Keyword_Underlay);
                m.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.65f));
                m.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.45f);
                m.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.6f);
                m.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.3f);
            }
            return t;
        }

        public static void Recolor(TextMeshPro t, Color top, Color bottom)
        {
            if (t != null) t.colorGradient = new VertexGradient(top, top, bottom, bottom);
        }

        /// <summary>"CAPTION" small on top, the value big underneath.</summary>
        public static string Stack(string caption, string big) => "<size=50%>" + caption + "</size>\n" + big;
        /// <summary>The value big on top, "CAPTION" small underneath (gates).</summary>
        public static string Under(string big, string caption) => big + "\n<size=42%>" + caption + "</size>";
    }

    public class L4Course : MonoBehaviour
    {
        public static L4Course Build(float worldStartZ = 0f)
        {
            var go = new GameObject("L4_Course");
            go.transform.position = new Vector3(0f, 0f, worldStartZ);
            return go.AddComponent<L4Course>();
        }

        private void Update()
        {
            if (!Level2Arena.Running || Level2Arena.RoadSpeed <= 0f) return;
            transform.position += Vector3.back * (Level2Arena.RoadSpeed * Time.deltaTime);
        }
    }

    public class L4TileDrift : MonoBehaviour
    {
        public bool armed;
        public float speed = 1.35f;

        public static L4TileDrift Attach(Transform target, float speed, bool startArmed)
        {
            var d = target.gameObject.AddComponent<L4TileDrift>();
            d.speed = speed;
            d.armed = startArmed;
            return d;
        }

        private void Update()
        {
            if (!armed || !Level2Arena.Marching || !Level2Arena.Running) return;
            if (Level2Arena.RoadSpeed > 0.05f) return;
            transform.position += Vector3.back * (speed * Time.deltaTime);
        }
    }

    public class L4Sink : MonoBehaviour
    {
        private Vector3 targetLocalPos, startLocalPos;
        private float delay, duration, elapsed;
        private bool started;

        public static void Add(Transform target, Vector3 delta, float delay, float duration)
        {
            if (target == null) return;
            var s = target.gameObject.AddComponent<L4Sink>();
            s.startLocalPos = target.localPosition;
            s.targetLocalPos = target.localPosition + delta;
            s.delay = Mathf.Max(0f, delay);
            s.duration = Mathf.Max(0.15f, duration);
        }

        private void Update()
        {
            elapsed += Time.deltaTime;
            if (elapsed < delay) return;
            if (!started) { started = true; startLocalPos = transform.localPosition; }
            float k = Mathf.Clamp01((elapsed - delay) / duration);
            transform.localPosition = Vector3.Lerp(startLocalPos, targetLocalPos, k * k);
            if (k >= 1f) Destroy(gameObject);
        }
    }

    public class L4Belt : MonoBehaviour
    {
        private readonly List<Transform> chevrons = new List<Transform>(14);
        private float zMin, zMax, scrollSpeed;

        public static L4Belt Build(Transform parent, float localZ0, float localZ1, float halfWidth, float speed)
        {
            var go = new GameObject("L4_Belt");
            go.transform.SetParent(parent, false);
            var b = go.AddComponent<L4Belt>();
            b.zMin = localZ0;
            b.zMax = localZ1;
            b.scrollSpeed = Mathf.Max(0.4f, speed * 1.15f);

            float len = Mathf.Max(2f, localZ1 - localZ0);
            float midZ = (localZ0 + localZ1) * 0.5f;

            const float STEP = 2.45f;
            for (float z = localZ0; z < localZ1 - 0.4f; z += STEP)
            {
                float seg = Mathf.Min(STEP - 0.05f, localZ1 - z);
                L4Art.NoShadow(L4Art.PlaceSized("Level4/Conveyor/Conveyor", go.transform,
                    new Vector3(0f, -0.075f, z + seg * 0.5f), new Vector3(halfWidth * 2.15f, 0.18f, seg), 0f));
            }

            L4Art.NoShadow(Level2Arena.Box(go.transform, "BeltSurface",
                new Vector3(0f, 0.012f, midZ), new Vector3(halfWidth * 1.82f, 0.012f, len), L4Art.BeltRubber));

            for (int s = -1; s <= 1; s += 2)
            {
                L4Art.NoShadow(Level2Arena.Box(go.transform, s < 0 ? "RailL" : "RailR",
                    new Vector3(s * (halfWidth + 0.08f), 0.085f, midZ), new Vector3(0.14f, 0.16f, len), L4Art.SteelDark));
                L4Art.NoShadow(Level2Arena.Box(go.transform, "RailLip",
                    new Vector3(s * (halfWidth + 0.08f), 0.175f, midZ), new Vector3(0.11f, 0.03f, len), L4Art.HazardYellow));
            }

            int count = Mathf.Clamp(Mathf.RoundToInt(len / 2.2f), 4, 14);
            float pitch = len / count;
            for (int i = 0; i < count; i++)
            {
                float cz = localZ0 + (i + 0.5f) * pitch;
                var chevRoot = new GameObject("Chevron");
                chevRoot.transform.SetParent(go.transform, false);
                chevRoot.transform.localPosition = new Vector3(0f, 0.022f, cz);
                L4Art.NoShadow(Level2Arena.Box(chevRoot.transform, "L", new Vector3(-halfWidth * 0.25f, 0f, 0.12f),
                    new Vector3(halfWidth * 0.52f, 0.008f, 0.10f), L4Art.BeltChevron, Quaternion.Euler(0f, 24f, 0f)));
                L4Art.NoShadow(Level2Arena.Box(chevRoot.transform, "R", new Vector3(halfWidth * 0.25f, 0f, 0.12f),
                    new Vector3(halfWidth * 0.52f, 0.008f, 0.10f), L4Art.BeltChevron, Quaternion.Euler(0f, -24f, 0f)));
                b.chevrons.Add(chevRoot.transform);
            }

            return b;
        }

        private void Update()
        {
            if (chevrons.Count == 0 || !Level2Arena.Running) return;
            float dz = scrollSpeed * Time.deltaTime;
            float span = zMax - zMin;
            for (int i = 0; i < chevrons.Count; i++)
            {
                Vector3 p = chevrons[i].localPosition;
                p.z -= dz;
                if (p.z < zMin) p.z += span;
                chevrons[i].localPosition = p;
            }
        }
    }

    public class L4FoundryPortal : MonoBehaviour
    {
        private static readonly List<L4FoundryPortal> s_all = new List<L4FoundryPortal>();
        private Renderer beaconL, beaconR;
        private MaterialPropertyBlock mpb;
        private bool bossAlert;

        public static void ClearAll() => s_all.Clear();

        public static L4FoundryPortal Build(Transform parent, float localZ, string label)
        {
            var go = new GameObject("L4_FoundryPortal");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0f, localZ);
            var p = go.AddComponent<L4FoundryPortal>();
            p.mpb = new MaterialPropertyBlock();

            for (int s = -1; s <= 1; s += 2)
            {
                L4Art.NoShadow(Level2Arena.Box(go.transform, "Pillar", new Vector3(s * 1.56f, 1.65f, 0f), new Vector3(0.56f, 3.30f, 1.35f), L4Art.SteelDark));
                L4Art.NoShadow(Level2Arena.Box(go.transform, "PillarBumper", new Vector3(s * 1.56f, 0.70f, -0.68f), new Vector3(0.52f, 1.35f, 0.06f), L4Art.HazardYellow));
            }
            L4Art.NoShadow(Level2Arena.Box(go.transform, "Header", new Vector3(0f, 3.25f, 0f), new Vector3(3.75f, 0.85f, 1.40f), L4Art.SteelMid));
            L4Art.NoShadow(Level2Arena.Box(go.transform, "HeaderTrim", new Vector3(0f, 2.86f, -0.71f), new Vector3(3.68f, 0.14f, 0.06f), L4Art.HazardYellow));

            if (!string.IsNullOrEmpty(label))
            {
                var sign = Level2Arena.Label(go.transform, new Vector3(0f, 3.28f, -0.75f), new Vector2(3.3f, 0.56f),
                    label, new Color(1f, 0.86f, 0.22f, 1f), new Color32(10, 12, 16, 255));
                L4Text.Style(sign, L4Text.GoldTop, L4Text.GoldBottom, 5f);
            }

            var bL = Level2Arena.Box(go.transform, "BeaconL", new Vector3(-1.55f, 3.75f, -0.45f), new Vector3(0.28f, 0.24f, 0.28f), L4Art.ExitRed);
            var bR = Level2Arena.Box(go.transform, "BeaconR", new Vector3(1.55f, 3.75f, -0.45f), new Vector3(0.28f, 0.24f, 0.28f), L4Art.ExitRed);
            L4Art.NoShadow(bL);
            L4Art.NoShadow(bR);
            p.beaconL = bL.GetComponent<Renderer>();
            p.beaconR = bR.GetComponent<Renderer>();

            L4Art.NoShadow(Level2Arena.Box(go.transform, "FurnaceBack", new Vector3(0f, 1.45f, 0.65f), new Vector3(2.58f, 2.85f, 0.12f), L4Art.FurnaceGlow));

            s_all.Add(p);
            return p;
        }

        public void SetBossAlert(bool on) => bossAlert = on;

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (beaconL == null || beaconR == null) return;
            float speed = bossAlert ? 11f : 3.5f;
            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.time * speed);
            Color em = bossAlert
                ? Color.Lerp(new Color(0.95f, 0.12f, 0.05f), new Color(1f, 0.65f, 0.05f), pulse) * (1.2f + pulse * 1.4f)
                : new Color(1f, 0.35f, 0.08f) * (0.4f + pulse * 0.9f);
            mpb.SetColor("_EmissionColor", em);
            beaconL.SetPropertyBlock(mpb);
            beaconR.SetPropertyBlock(mpb);
        }
    }

    public class L4SecurityShutter : MonoBehaviour
    {
        private static readonly List<L4SecurityShutter> s_all = new List<L4SecurityShutter>();

        private float x0, x1;
        private int hp, maxHp;
        private bool opened;
        private float openT, flash;
        private Transform doorPanel, labelRoot;
        private TextMeshPro hpText;
        private Transform fillBar;
        private Vector3 fillFullScale;
        private Renderer doorRend;
        private MaterialPropertyBlock mpb;
        private Action onOpened;

        public bool IsOpen => opened;

        public static void ClearRegistry() => s_all.Clear();

        public static L4SecurityShutter Build(Transform parent, float localZ, float localX0, float localX1, int hp, Action onOpened)
        {
            var go = new GameObject("L4_SecurityShutter");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0f, localZ);
            var s = go.AddComponent<L4SecurityShutter>();
            s.x0 = Mathf.Min(localX0, localX1);
            s.x1 = Mathf.Max(localX0, localX1);
            s.hp = s.maxHp = Mathf.Max(15, hp);
            s.onOpened = onOpened;
            s.mpb = new MaterialPropertyBlock();

            float cx = (s.x0 + s.x1) * 0.5f;
            float w = Mathf.Max(1.0f, s.x1 - s.x0);

            L4Art.NoShadow(Level2Arena.Box(go.transform, "JambL", new Vector3(s.x0, 1.08f, 0f), new Vector3(0.20f, 2.16f, 0.34f), L4Art.SteelDark));
            L4Art.NoShadow(Level2Arena.Box(go.transform, "JambR", new Vector3(s.x1, 1.08f, 0f), new Vector3(0.20f, 2.16f, 0.34f), L4Art.SteelDark));
            L4Art.NoShadow(Level2Arena.Box(go.transform, "Hood", new Vector3(cx, 2.24f, 0f), new Vector3(w + 0.32f, 0.32f, 0.44f), L4Art.HazardYellow));

            var door = new GameObject("Door");
            door.transform.SetParent(go.transform, false);
            door.transform.localPosition = new Vector3(cx, 1.02f, 0f);
            s.doorPanel = door.transform;

            var plate = Level2Arena.Box(door.transform, "Plate", Vector3.zero, new Vector3(w - 0.14f, 1.98f, 0.18f), L4Art.ShutterRib);
            L4Art.NoShadow(plate);
            s.doorRend = plate.GetComponent<Renderer>();

            for (int r = -1; r <= 1; r++)
                L4Art.NoShadow(Level2Arena.Box(door.transform, "Rib", new Vector3(0f, r * 0.45f, -0.10f), new Vector3(w - 0.22f, 0.08f, 0.05f), L4Art.SteelDark));
            L4Art.NoShadow(Level2Arena.Box(door.transform, "HazardFoot", new Vector3(0f, -0.82f, -0.10f), new Vector3(w - 0.18f, 0.26f, 0.06f), L4Art.HazardYellow));

            var lbl = new GameObject("HpUi");
            lbl.transform.SetParent(go.transform, false);
            lbl.transform.localPosition = new Vector3(cx, 2.65f, -0.22f);
            lbl.AddComponent<L3FaceCamera>();
            s.labelRoot = lbl.transform;

            L4Art.NoShadow(Level2Arena.Box(lbl.transform, "BarBg", new Vector3(0f, -0.24f, 0f), new Vector3(1.55f, 0.16f, 0.04f), L4Art.SteelDark));
            var bar = Level2Arena.Box(lbl.transform, "BarFill", new Vector3(0f, -0.24f, -0.025f), new Vector3(1.48f, 0.10f, 0.04f), L4Art.HazardYellow);
            L4Art.NoShadow(bar);
            s.fillBar = bar.transform;
            s.fillFullScale = bar.transform.localScale;

            s.hpText = Level2Arena.Label(lbl.transform, new Vector3(0f, 0.14f, -0.03f), new Vector2(2.2f, 0.7f),
                L4Text.Stack("ARMORY", s.hp.ToString()), Color.white, new Color32(10, 12, 16, 255));
            L4Text.Style(s.hpText, L4Text.GoldTop, L4Text.GoldBottom);

            s_all.Add(s);
            return s;
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            if (s_all.Count == 0 || !Level4Factory.IsActive) return false;
            float reach = Mathf.Max(0.45f, step * 1.15f + 0.35f);
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var s = s_all[i];
                if (s == null || s.opened) continue;
                Vector3 wp = s.transform.position;
                float wx0 = wp.x + s.x0, wx1 = wp.x + s.x1;
                if (p.x < wx0 - 0.15f || p.x > wx1 + 0.15f || p.y > 2.35f) continue;
                if (Mathf.Abs(p.z - wp.z) > reach) continue;

                Vector3 sparkPos = new Vector3(p.x, Mathf.Clamp(p.y, 0.45f, 1.85f), wp.z - 0.18f);
                BulletImpactFx.Emit(sparkPos);
                s.ApplyDamage(Mathf.Max(1, damage), sparkPos);
                return true;
            }
            return false;
        }

        public static void BlastNear(Vector3 at, float radius)
        {
            if (s_all.Count == 0 || !Level4Factory.IsActive) return;
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var s = s_all[i];
                if (s == null || s.opened) continue;
                Vector3 wp = s.transform.position;
                float cx = wp.x + (s.x0 + s.x1) * 0.5f;
                float dist = Vector2.Distance(new Vector2(cx, wp.z), new Vector2(at.x, at.z));
                if (dist <= radius + 1.1f)
                    s.ApplyDamage(Mathf.Max(20, Mathf.CeilToInt(s.maxHp * 0.48f)), new Vector3(cx, 1.0f, wp.z - 0.15f));
            }
        }

        private void ApplyDamage(int dmg, Vector3 hitPos)
        {
            if (opened) return;
            hp = Mathf.Max(0, hp - dmg);
            flash = 1f;

            if (hp <= 0)
            {
                opened = true;
                openT = 0f;
                if (labelRoot != null) labelRoot.gameObject.SetActive(false);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(hitPos);
                L2Explosion.Spawn(hitPos, 1.6f, true);
                L2Debris.Spawn(hitPos, new Color(0.95f, 0.72f, 0.12f), 0.18f, 6f);
                Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.22f);
                try { onOpened?.Invoke(); } catch (Exception ex) { Debug.LogWarning($"[L4SecurityShutter] onOpened error: {ex.Message}"); }
                return;
            }

            if (hpText != null) hpText.text = L4Text.Stack("ARMORY", hp.ToString());
            if (fillBar != null)
            {
                float ratio = Mathf.Clamp01(hp / (float)maxHp);
                fillBar.localScale = new Vector3(fillFullScale.x * ratio, fillFullScale.y, fillFullScale.z);
                fillBar.localPosition = new Vector3(-(1f - ratio) * fillFullScale.x * 0.5f, fillBar.localPosition.y, fillBar.localPosition.z);
            }
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (flash > 0f && doorRend != null)
            {
                flash = Mathf.Max(0f, flash - Time.deltaTime * 8f);
                mpb.SetColor("_EmissionColor", new Color(1f, 0.80f, 0.35f) * (flash * 0.9f));
                doorRend.SetPropertyBlock(mpb);
            }
            if (opened && openT < 1f && doorPanel != null)
            {
                openT = Mathf.Min(1f, openT + Time.deltaTime * 3.0f);
                float k = 1f - (1f - openT) * (1f - openT);
                doorPanel.localPosition = new Vector3((x0 + x1) * 0.5f, Mathf.Lerp(1.02f, 2.25f, k), 0f);
                doorPanel.localScale = new Vector3(1f, Mathf.Lerp(1f, 0.08f, k), 1f);
                if (openT >= 1f) doorPanel.gameObject.SetActive(false);
            }
        }
    }

    public class L4LaserSweeper : MonoBehaviour
    {
        private static readonly List<L4LaserSweeper> s_all = new List<L4LaserSweeper>();
        private Transform head;
        private float minX, maxX, speed, phase, halfBeamW;
        private float hitCooldown;

        public static void ClearRegistry() => s_all.Clear();

        public static L4LaserSweeper Build(Transform parent, float localZ, float halfBeamWidth = 1.45f, float sweepSpeed = 1.65f, float phase = 0f)
        {
            var go = new GameObject("L4_LaserSweeper");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0f, localZ);
            var s = go.AddComponent<L4LaserSweeper>();
            s.halfBeamW = Mathf.Clamp(halfBeamWidth, 0.8f, 1.8f);
            s.minX = -2.85f + s.halfBeamW;
            s.maxX = 2.85f - s.halfBeamW;
            s.speed = sweepSpeed;
            s.phase = phase;

            for (int k = -1; k <= 1; k += 2)
                L4Art.NoShadow(Level2Arena.Box(go.transform, "Pylon", new Vector3(k * 3.18f, 0.95f, 0f), new Vector3(0.32f, 1.90f, 0.42f), L4Art.SteelDark));
            L4Art.NoShadow(Level2Arena.Box(go.transform, "TopTrack", new Vector3(0f, 1.82f, 0f), new Vector3(6.4f, 0.16f, 0.22f), L4Art.SteelMid));

            var h = new GameObject("Head");
            h.transform.SetParent(go.transform, false);
            s.head = h.transform;

            L4Art.NoShadow(Level2Arena.Box(h.transform, "Nozzle", new Vector3(0f, 1.72f, 0f), new Vector3(0.45f, 0.34f, 0.34f), L4Art.HazardYellow));
            L4Art.NoShadow(Level2Arena.Box(h.transform, "LaserLow", new Vector3(0f, 0.42f, 0f), new Vector3(s.halfBeamW * 2f, 0.12f, 0.12f), L4Art.LaserRed));
            L4Art.NoShadow(Level2Arena.Box(h.transform, "LaserHigh", new Vector3(0f, 0.92f, 0f), new Vector3(s.halfBeamW * 2f, 0.12f, 0.12f), L4Art.LaserRed));
            L4Art.NoShadow(Level2Arena.Box(h.transform, "EmitterL", new Vector3(-s.halfBeamW, 0.65f, 0f), new Vector3(0.18f, 1.35f, 0.18f), L4Art.SteelDark));
            L4Art.NoShadow(Level2Arena.Box(h.transform, "EmitterR", new Vector3(s.halfBeamW, 0.65f, 0f), new Vector3(0.18f, 1.35f, 0.18f), L4Art.SteelDark));

            s_all.Add(s);
            return s;
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (head == null) return;
            float t = Mathf.Sin(Time.time * speed + phase) * 0.5f + 0.5f;
            float cxLocal = Mathf.Lerp(minX, maxX, t);
            head.localPosition = new Vector3(cxLocal, 0f, 0f);

            if (hitCooldown > 0f) { hitCooldown -= Time.deltaTime; return; }
            if (!Level2Arena.Running || !Level4Factory.IsActive) return;

            Vector3 wp = transform.position;
            float wz = wp.z;
            float wx = wp.x + cxLocal;
            if (Mathf.Abs(Level2Arena.LeaderZ - wz) <= 0.72f)
            {
                float overlap = Level3Bridge.SquadOverlap(wx - halfBeamW, wx + halfBeamW);
                if (overlap > 0.12f)
                {
                    hitCooldown = 0.45f;
                    Vector3 at = new Vector3(wx, 0.6f, wz);
                    Level3Bridge.HurtTeam(Mathf.Max(2, Mathf.RoundToInt(overlap * 4.5f)), at, 0.25f);
                    L2Explosion.Spawn(at, 0.9f, true);
                    MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(at);
                }
            }
        }
    }

    public class L4Crusher : MonoBehaviour
    {
        private static readonly List<L4Crusher> s_all = new List<L4Crusher>();
        private enum State { Idle, Slamming, HoldDown, Lifting, Done }

        private State state = State.Idle;
        private bool armed = true, retired;
        private int hitsRemaining;
        private float halfW, stateT;
        private float restY = 2.65f, slamY = 0.88f, gantryY = 4.45f;
        private float flash, punch;

        private Transform press, pistonShaft, warnPad;
        private TextMeshPro label;
        private Renderer beaconRend;
        private readonly List<Renderer> pressRends = new List<Renderer>(4);
        private MaterialPropertyBlock pressMpb, padMpb;

        public static void ClearRegistry() => s_all.Clear();

        public static L4Crusher Build(Transform parent, float localZ, float localX, float width, bool shootToSlam,
            int hits, float period = 0f, float startDelay = 0f, bool startArmed = true, float rearmCooldown = 0f)
        {
            var go = new GameObject("L4_Crusher");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(localX, 0f, localZ);
            var c = go.AddComponent<L4Crusher>();
            c.halfW = Mathf.Max(0.55f, width * 0.5f);
            c.hitsRemaining = Mathf.Max(8, hits);
            c.armed = startArmed;
            c.pressMpb = new MaterialPropertyBlock();
            c.padMpb = new MaterialPropertyBlock();

            float legX = c.halfW + 0.16f;
            L4Art.NoShadow(Level2Arena.Box(go.transform, "LegL", new Vector3(-legX, c.gantryY * 0.5f, 0f), new Vector3(0.18f, c.gantryY, 0.24f), L4Art.SteelDark));
            L4Art.NoShadow(Level2Arena.Box(go.transform, "LegR", new Vector3(legX, c.gantryY * 0.5f, 0f), new Vector3(0.18f, c.gantryY, 0.24f), L4Art.SteelDark));
            L4Art.NoShadow(Level2Arena.Box(go.transform, "TopCap", new Vector3(0f, c.gantryY, 0f), new Vector3(width + 0.56f, 0.32f, 0.65f), L4Art.SteelMid));

            var beacon = Level2Arena.Box(go.transform, "Beacon", new Vector3(0f, c.gantryY + 0.24f, -0.30f), new Vector3(0.28f, 0.20f, 0.28f), L4Art.CyberCyan);
            L4Art.NoShadow(beacon);
            c.beaconRend = beacon.GetComponent<Renderer>();

            var shaft = Level2Arena.Box(go.transform, "Piston", new Vector3(0f, (c.gantryY + c.restY) * 0.5f, 0f),
                new Vector3(0.32f, 1.5f, 0.32f), L4Art.SteelMid);
            L4Art.NoShadow(shaft);
            c.pistonShaft = shaft.transform;

            var pad = Level2Arena.Box(go.transform, "WarnPad", new Vector3(0f, 0.025f, 0f), new Vector3(width, 0.014f, 3.60f), L4Art.DangerPad);
            L4Art.NoShadow(pad);
            c.warnPad = pad.transform;

            var pressGo = new GameObject("Press");
            pressGo.transform.SetParent(go.transform, false);
            pressGo.transform.localPosition = new Vector3(0f, c.restY, 0f);
            c.press = pressGo.transform;

            GameObject model = L4Art.PlaceSized("Level4/Crusher/Crusher", c.press, Vector3.zero,
                new Vector3(width, 1.62f, 1.85f), 0f);
            if (model != null)
            {
                L4Art.NoShadow(model);
                model.GetComponentsInChildren(true, c.pressRends);
            }
            else
            {
                var fb = Level2Arena.Box(c.press, "PressBox", Vector3.zero, new Vector3(width, 1.4f, 1.7f), L4Art.HazardYellow);
                L4Art.NoShadow(fb);
                c.pressRends.Add(fb.GetComponent<Renderer>());
            }

            c.label = Level2Arena.Label(c.press, new Vector3(0f, 0.05f, -0.98f), new Vector2(2.6f, 0.95f),
                "", Color.white, new Color32(10, 12, 16, 255));
            c.label.gameObject.AddComponent<L3FaceCamera>();
            L4Text.Style(c.label, L4Text.CyanTop, L4Text.CyanBottom);
            if (!startArmed)
            {
                c.label.text = L4Text.Stack("LOCKED", "STANDBY");
                L4Text.Recolor(c.label, L4Text.GreyTop, L4Text.GreyBottom);
            }
            else c.label.text = L4Text.Stack("SHOOT TO SLAM", c.hitsRemaining.ToString());
            c.SyncPiston();

            s_all.Add(c);
            return c;
        }

        /// <summary>Unlocks the press when the squad reaches its station (before that bullets pass through it, so it
        /// can't be wasted from far away during the approach).</summary>
        public void Arm()
        {
            if (retired || armed) return;
            armed = true;
            punch = 1f;
            if (label != null)
            {
                label.text = L4Text.Stack("SHOOT TO SLAM", hitsRemaining.ToString());
                L4Text.Recolor(label, L4Text.CyanTop, L4Text.CyanBottom);
            }
        }

        public void Retire()
        {
            retired = true;
            state = State.Done;
            if (warnPad != null) warnPad.gameObject.SetActive(false);
        }

        public static bool TryBulletHit(Vector3 p, float step)
        {
            if (s_all.Count == 0 || !Level4Factory.IsActive) return false;
            float reach = Mathf.Max(0.45f, step * 1.15f + 0.85f);
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var c = s_all[i];
                if (c == null || c.retired || !c.armed || c.state != State.Idle || c.hitsRemaining <= 0) continue;
                Vector3 wp = c.transform.position;
                if (Mathf.Abs(p.x - wp.x) > c.halfW + 0.15f) continue;
                if (Mathf.Abs(p.z - wp.z) > reach) continue;
                if (p.y < 0.25f || p.y > 4.25f) continue;

                float pressY = c.press != null ? c.press.position.y : c.restY;
                Vector3 sparkPos = new Vector3(p.x, Mathf.Clamp(p.y, pressY - 0.72f, pressY + 0.72f), wp.z - 0.88f);
                BulletImpactFx.Emit(sparkPos);
                c.OnShot();
                return true;
            }
            return false;
        }

        private void OnShot()
        {
            hitsRemaining = Mathf.Max(0, hitsRemaining - 1);
            flash = 1f;
            punch = 1f;

            if (label != null)
            {
                label.text = hitsRemaining > 0 ? L4Text.Stack("SHOOT TO SLAM", hitsRemaining.ToString()) : "SLAM!";
                if (hitsRemaining <= 0) L4Text.Recolor(label, L4Text.RedTop, L4Text.RedBottom);
            }
            if (hitsRemaining <= 0)
            {
                state = State.Slamming;
                stateT = 0f;
            }
        }

        private void SyncPiston()
        {
            if (pistonShaft == null || press == null) return;
            float pressTop = press.localPosition.y + 0.55f;
            float len = Mathf.Max(0.25f, gantryY - pressTop);
            pistonShaft.localPosition = new Vector3(0f, pressTop + len * 0.5f, 0f);
            pistonShaft.localScale = new Vector3(0.30f, len, 0.30f);
        }

        private void DoImpact()
        {
            Vector3 wp = transform.position;
            Vector3 at = new Vector3(wp.x, 0.1f, wp.z);
            float r = Mathf.Max(halfW + 0.95f, 2.65f);

            int crushed = HordeCrowd.Instance != null ? HordeCrowd.Instance.KillInRadius(at, r) : 0;
            bool crushedMutant = L4MutantWalker.CrusherSlamAt(at, halfW + 0.75f, 2.35f);
            L4FactoryBoss.CrusherSlamAt(at, halfW + 0.75f, 2.35f);

            L2Explosion.Spawn(at + Vector3.up * 0.25f, 2.5f, false);
            L2Debris.Spawn(at + Vector3.up * 0.3f, new Color(0.95f, 0.72f, 0.15f), 0.18f, 6.8f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(at);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.36f);

            if (crushed > 0 || crushedMutant)
            {
                string msg = crushed >= 8 ? $"MEGA CRUSH! x{crushed}" : "HYDRAULIC CRUSH!";
                MobControl.UI.ZombieRunnerUIManager.Instance?.ShowMultiplierPop(msg);
                PowerStripManager.Instance?.AddReserve(crushed >= 12 ? 6 : 3);
            }
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (press == null || !Level2Arena.Running) return;

            if (flash > 0f)
            {
                flash = Mathf.Max(0f, flash - Time.deltaTime * 8.5f);
                pressMpb.SetColor("_EmissionColor", new Color(1f, 0.82f, 0.28f) * (flash * 1.1f));
                for (int i = 0; i < pressRends.Count; i++)
                    if (pressRends[i] != null) pressRends[i].SetPropertyBlock(pressMpb);
            }

            if (punch > 0f && label != null)
            {
                punch = Mathf.Max(0f, punch - Time.deltaTime * 7f);
                label.transform.localScale = Vector3.one * (1f + 0.18f * punch);
            }

            if (retired || state == State.Done) return;

            switch (state)
            {
                case State.Slamming:
                    stateT = Mathf.Min(1f, stateT + Time.deltaTime * 8.5f);
                    press.localPosition = new Vector3(0f, Mathf.Lerp(restY, slamY, stateT * stateT), 0f);
                    if (stateT >= 1f)
                    {
                        DoImpact();
                        state = State.HoldDown;
                        stateT = 0f;
                    }
                    break;

                case State.HoldDown:
                    stateT += Time.deltaTime;
                    if (stateT >= 0.45f)
                    {
                        state = State.Lifting;
                        stateT = 0f;
                    }
                    break;

                case State.Lifting:
                    stateT = Mathf.Min(1f, stateT + Time.deltaTime * 1.55f);
                    press.localPosition = new Vector3(0f, Mathf.Lerp(slamY, gantryY - 0.85f, Mathf.SmoothStep(0f, 1f, stateT)), 0f);
                    if (stateT >= 1f)
                    {
                        state = State.Done;
                        if (warnPad != null) warnPad.gameObject.SetActive(false);
                        if (label != null) label.text = "";
                    }
                    break;
            }

            if (beaconRend != null)
            {
                Color bCol = hitsRemaining > 0 ? new Color(0.18f, 0.90f, 1f) : new Color(0.25f, 0.28f, 0.32f);
                padMpb.SetColor("_EmissionColor", bCol);
                beaconRend.SetPropertyBlock(padMpb);
            }

            SyncPiston();
        }
    }

    /// <summary>
    /// Sculpted Mixamo 3D elite monster ("CYBER MUTANT") using GreenMonster rig + Slam/Walk/Death clips
    /// and a dark toxic-cyber glowing metallic finish.
    /// </summary>
    public class L4MutantWalker : MonoBehaviour
    {
        private static readonly List<L4MutantWalker> s_all = new List<L4MutantWalker>();

        private int hp, maxHp;
        private float walkSpeed, heightM, stunTimer, attackTimer, flash, deathT;
        private bool dead;
        private MonsterRig rig;
        private Transform fillBar;
        private Vector3 fillFullScale;
        private TextMeshPro hpText;
        private readonly List<Renderer> rends = new List<Renderer>(4);
        private MaterialPropertyBlock mpb;

        public static int AliveCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < s_all.Count; i++)
                    if (s_all[i] != null && !s_all[i].dead) n++;
                return n;
            }
        }

        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
                if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        public static L4MutantWalker Spawn(Transform parent, Vector3 localPos, int hp, float walkSpeed, float heightM = 2.25f)
        {
            var go = new GameObject("L4_CyberMutant");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up);

            var m = go.AddComponent<L4MutantWalker>();
            m.hp = m.maxHp = Mathf.Max(30, hp);
            m.walkSpeed = Mathf.Max(0.45f, walkSpeed);
            m.heightM = heightM;
            m.mpb = new MaterialPropertyBlock();

            if (L4Art.BuildMixamoMonster("GreenMonster", heightM, false, go.transform, out m.rig, m.rends) == null)
                L4Art.NoShadow(Level2Arena.Box(go.transform, "Fallback", new Vector3(0f, heightM * 0.5f, 0f), new Vector3(0.9f, heightM, 0.8f), L4Art.CyberCyan));

            var uiGo = new GameObject("MutantHp");
            uiGo.transform.SetParent(go.transform, false);
            uiGo.transform.localPosition = new Vector3(0f, heightM + 0.55f, 0f);
            uiGo.AddComponent<L3FaceCamera>();

            L4Art.NoShadow(Level2Arena.Box(uiGo.transform, "Bg", new Vector3(0f, -0.18f, 0f), new Vector3(1.50f, 0.16f, 0.04f), L4Art.SteelDark));
            var bar = Level2Arena.Box(uiGo.transform, "Fill", new Vector3(0f, -0.18f, -0.025f), new Vector3(1.42f, 0.10f, 0.04f), L4Art.CyberCyan);
            L4Art.NoShadow(bar);
            m.fillBar = bar.transform;
            m.fillFullScale = bar.transform.localScale;

            m.hpText = Level2Arena.Label(uiGo.transform, new Vector3(0f, 0.10f, -0.025f), new Vector2(2.3f, 0.55f),
                "<size=62%>MUTANT</size>  " + m.hp, Color.white, new Color32(10, 12, 16, 255));
            L4Text.Style(m.hpText, L4Text.CyanTop, L4Text.CyanBottom);

            s_all.Add(m);
            return m;
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            if (s_all.Count == 0 || !Level4Factory.IsActive) return false;
            float reach = Mathf.Max(0.45f, step * 1.15f + 0.65f);
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var m = s_all[i];
                if (m == null || m.dead) continue;
                Vector3 wp = m.transform.position;
                if (Mathf.Abs(p.x - wp.x) > 0.82f) continue;
                if (Mathf.Abs(p.z - wp.z) > reach) continue;
                if (p.y < 0.05f || p.y > m.heightM + 0.3f) continue;

                Vector3 sparkPos = new Vector3(p.x, Mathf.Clamp(p.y, 0.4f, m.heightM * 0.85f), wp.z - 0.45f);
                BulletImpactFx.Emit(sparkPos);
                m.TakeDamage(Mathf.Max(1, damage));
                return true;
            }
            return false;
        }

        public static void BlastNear(Vector3 at, float radius)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var m = s_all[i];
                if (m == null || m.dead) continue;
                float dist = Vector2.Distance(new Vector2(m.transform.position.x, m.transform.position.z), new Vector2(at.x, at.z));
                if (dist <= radius + 1.2f)
                {
                    m.stunTimer = Mathf.Max(m.stunTimer, 0.65f);
                    m.TakeDamage(Mathf.Max(30, Mathf.CeilToInt(m.maxHp * 0.50f)));
                }
            }
        }

        public static bool CrusherSlamAt(Vector3 crusherPos, float halfW, float halfD)
        {
            bool hitAny = false;
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var m = s_all[i];
                if (m == null || m.dead) continue;
                Vector3 wp = m.transform.position;
                if (Mathf.Abs(wp.x - crusherPos.x) <= halfW + 0.65f && Mathf.Abs(wp.z - crusherPos.z) <= halfD + 0.65f)
                {
                    hitAny = true;
                    m.TakeDamage(m.maxHp);
                }
            }
            return hitAny;
        }

        private void TakeDamage(int dmg)
        {
            if (dead) return;
            hp = Mathf.Max(0, hp - dmg);
            flash = 1f;

            if (hpText != null) hpText.text = "<size=62%>MUTANT</size>  " + hp;
            if (fillBar != null)
            {
                float ratio = Mathf.Clamp01(hp / (float)maxHp);
                fillBar.localScale = new Vector3(fillFullScale.x * ratio, fillFullScale.y, fillFullScale.z);
                fillBar.localPosition = new Vector3(-(1f - ratio) * fillFullScale.x * 0.5f, fillBar.localPosition.y, fillBar.localPosition.z);
            }

            if (hp <= 0)
            {
                dead = true;
                deathT = 0f;
                if (rig != null) rig.Die();
                Vector3 pos = transform.position + Vector3.up * (heightM * 0.5f);
                L2Explosion.Spawn(pos, 1.6f, true);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieDie(false, pos, true);
            }
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (!Level2Arena.Running) return;

            if (flash > 0f)
            {
                flash = Mathf.Max(0f, flash - Time.deltaTime * 8f);
                mpb.SetColor("_EmissionColor", new Color(0.85f, 0.98f, 1.0f) * (flash * 0.75f));
                for (int i = 0; i < rends.Count; i++)
                    if (rends[i] != null) rends[i].SetPropertyBlock(mpb);
            }

            if (dead)
            {
                deathT += Time.deltaTime;
                if (deathT >= 1.75f) Destroy(gameObject);
                return;
            }

            if (stunTimer > 0f) { stunTimer -= Time.deltaTime; return; }

            float stopZ = Level2Arena.LeaderZ + 1.25f;
            // riding the course while the squad walks: it plants itself in front of the squad instead of sliding
            // past it and punching the team from behind
            if (transform.position.z < stopZ - 0.02f)
                transform.position = new Vector3(transform.position.x, transform.position.y, stopZ);
            if (transform.position.z > stopZ + 0.02f)
            {
                if (Level2Arena.RoadSpeed <= 0.05f)
                    transform.position += Vector3.back * (walkSpeed * Time.deltaTime);
            }
            else
            {
                attackTimer -= Time.deltaTime;
                if (attackTimer <= 0f)
                {
                    attackTimer = 1.35f;
                    if (rig != null) rig.Punch();
                    Vector3 smashPos = new Vector3(transform.position.x, 0.2f, Level2Arena.LeaderZ + 0.35f);
                    Level3Bridge.HurtTeam(3, smashPos, 0.28f);
                    SmashFx.Spawn(smashPos, 1.4f, 3);
                }
            }
        }
    }

    /// <summary>
    /// Final Boss ("MOLTEN TITAN"): sculpted RedDevil Mixamo 3D rig with glowing volcanic lava veins,
    /// dramatic Roar.fbx intro animation, Slam.fbx ground shockwaves, and Death.fbx collapse.
    /// </summary>
    public class L4FactoryBoss : MonoBehaviour
    {
        private static L4FactoryBoss s_active;

        private int hp, maxHp;
        private float walkSpeed, stunTimer, roarTimer, attackCooldown, flash, deathT;
        private bool dead;
        private MonsterRig rig;
        private Transform fillBar;
        private Vector3 fillFullScale;
        private TextMeshPro hpText;
        private readonly List<Renderer> rends = new List<Renderer>(4);
        private MaterialPropertyBlock mpb;

        public static bool Alive => s_active != null && !s_active.dead;

        public static void ClearAll()
        {
            if (s_active != null) Destroy(s_active.gameObject);
            s_active = null;
        }

        public static L4FactoryBoss Spawn(Transform parent, Vector3 worldPos, int hp, float walkSpeed)
        {
            ClearAll();
            var go = new GameObject("L4_MoltenTitanBoss");
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            go.transform.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up);

            var b = go.AddComponent<L4FactoryBoss>();
            b.hp = b.maxHp = Mathf.Max(450, hp);
            b.walkSpeed = Mathf.Max(0.45f, walkSpeed);
            b.roarTimer = 1.20f; // Performs Mixamo Roar clip right after spawning before marching!
            b.mpb = new MaterialPropertyBlock();

            const float BOSS_H = 3.30f;
            if (L4Art.BuildMixamoMonster("RedDevil", BOSS_H, true, go.transform, out b.rig, b.rends) == null)
                L4Art.NoShadow(Level2Arena.Box(go.transform, "FallbackBoss", new Vector3(0f, BOSS_H * 0.5f, 0f), new Vector3(1.5f, BOSS_H, 1.2f), L4Art.FurnaceGlow));

            var uiRoot = new GameObject("BossHpUi");
            uiRoot.transform.SetParent(go.transform, false);
            uiRoot.transform.localPosition = new Vector3(0f, BOSS_H + 0.65f, 0f);
            uiRoot.AddComponent<L3FaceCamera>();

            L4Art.NoShadow(Level2Arena.Box(uiRoot.transform, "HpBg", new Vector3(0f, -0.22f, 0f), new Vector3(2.40f, 0.24f, 0.04f), L4Art.SteelDark));
            var bar = Level2Arena.Box(uiRoot.transform, "HpFill", new Vector3(0f, -0.22f, -0.03f), new Vector3(2.30f, 0.16f, 0.04f), L4Art.ExitRed);
            L4Art.NoShadow(bar);
            b.fillBar = bar.transform;
            b.fillFullScale = bar.transform.localScale;

            b.hpText = Level2Arena.Label(uiRoot.transform, new Vector3(0f, 0.14f, -0.03f), new Vector2(3.5f, 0.75f),
                "<size=60%>MOLTEN TITAN</size>  " + hp, Color.white, new Color32(10, 12, 16, 255));
            L4Text.Style(b.hpText, L4Text.GoldTop, L4Text.GoldBottom, 3f);

            s_active = b;
            return b;
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            var b = s_active;
            if (b == null || b.dead || !Level4Factory.IsActive) return false;
            Vector3 bp = b.transform.position;
            if (Mathf.Abs(p.x - bp.x) > 1.25f) return false;
            if (Mathf.Abs(p.z - bp.z) > 1.05f + step) return false;
            if (p.y < 0.05f || p.y > 3.55f) return false;

            Vector3 sparkPos = new Vector3(p.x, Mathf.Clamp(p.y, 0.6f, 2.8f), bp.z - 0.65f);
            BulletImpactFx.Emit(sparkPos);
            b.TakeDamage(Mathf.Max(1, damage));
            return true;
        }

        public static void BlastNear(Vector3 at, float radius)
        {
            var b = s_active;
            if (b == null || b.dead || !Level4Factory.IsActive) return;
            float dist = Vector2.Distance(new Vector2(b.transform.position.x, b.transform.position.z), new Vector2(at.x, at.z));
            if (dist <= radius + 1.45f)
            {
                b.stunTimer = Mathf.Max(b.stunTimer, 0.70f);
                b.TakeDamage(Mathf.Max(90, Mathf.CeilToInt(b.maxHp * 0.14f)));
            }
        }

        public static bool CrusherSlamAt(Vector3 crusherPos, float halfW, float halfD)
        {
            var b = s_active;
            if (b == null || b.dead || !Level4Factory.IsActive) return false;
            Vector3 bp = b.transform.position;
            if (Mathf.Abs(bp.x - crusherPos.x) > halfW + 0.65f) return false;
            if (Mathf.Abs(bp.z - crusherPos.z) > halfD + 0.75f) return false;

            int crushDmg = Mathf.Max(140, Mathf.CeilToInt(b.maxHp * 0.22f));
            b.stunTimer = Mathf.Max(b.stunTimer, 1.45f);
            b.TakeDamage(crushDmg);
            MobControl.UI.ZombieRunnerUIManager.Instance?.ShowMultiplierPop($"HYDRAULIC CRUSH! -{crushDmg}");
            return true;
        }

        private void TakeDamage(int dmg)
        {
            if (dead) return;
            hp = Mathf.Max(0, hp - dmg);
            flash = 1.0f;

            if (hpText != null) hpText.text = "<size=60%>MOLTEN TITAN</size>  " + hp;
            if (fillBar != null)
            {
                float ratio = Mathf.Clamp01(hp / (float)maxHp);
                fillBar.localScale = new Vector3(fillFullScale.x * ratio, fillFullScale.y, fillFullScale.z);
                fillBar.localPosition = new Vector3(-(1f - ratio) * fillFullScale.x * 0.5f, fillBar.localPosition.y, fillBar.localPosition.z);
            }

            if (hp <= 0)
            {
                dead = true;
                deathT = 0f;
                if (rig != null) rig.Die();
                Vector3 pos = transform.position + Vector3.up * 1.6f;
                MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieDie(true, pos, true);
                L2Explosion.Spawn(pos, 3.0f, false);
                L2Debris.Spawn(pos, new Color(1.0f, 0.42f, 0.12f), 0.24f, 8.0f);
                Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.45f);
            }
        }

        private void OnDestroy()
        {
            if (s_active == this) s_active = null;
        }

        private void Update()
        {
            if (!Level2Arena.Running) return;

            if (flash > 0f)
            {
                flash = Mathf.Max(0f, flash - Time.deltaTime * 7f);
                mpb.SetColor("_EmissionColor", Color.Lerp(new Color(1.0f, 0.34f, 0.05f) * 0.70f, new Color(1f, 0.85f, 0.45f) * 1.15f, flash));
                for (int i = 0; i < rends.Count; i++)
                    if (rends[i] != null) rends[i].SetPropertyBlock(mpb);
            }

            if (dead)
            {
                deathT += Time.deltaTime;
                if (deathT >= 1.85f) Destroy(gameObject);
                return;
            }

            if (roarTimer > 0f) { roarTimer -= Time.deltaTime; return; }
            if (stunTimer > 0f) { stunTimer -= Time.deltaTime; return; }

            float stopZ = Level2Arena.LeaderZ + 1.65f;
            if (transform.position.z > stopZ)
            {
                Vector3 p = transform.position;
                p.z = Mathf.Max(stopZ, p.z - walkSpeed * Time.deltaTime);
                p.x = Mathf.Sin(Time.time * 0.85f) * 0.40f;
                transform.position = p;
            }
            else
            {
                attackCooldown -= Time.deltaTime;
                if (attackCooldown <= 0f)
                {
                    attackCooldown = 1.55f;
                    if (rig != null) rig.Punch(); // Plays Slam.fbx ground smash!
                    Vector3 smashPos = new Vector3(transform.position.x, 0.2f, Level2Arena.LeaderZ + 0.4f);
                    Level3Bridge.HurtTeam(4, smashPos, 0.35f);
                    SmashFx.Spawn(smashPos, 2.0f, 4);
                }
            }
        }
    }
}
