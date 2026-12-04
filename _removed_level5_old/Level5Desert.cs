using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using TMPro;
using MobControl.Combat;
using MobControl.Crowd;
using MobControl.UI;

namespace MobControl.Level
{
    /// <summary>
    /// Level 5 ("Sandstorm / Dune Titan"):
    /// - Desert road, rolling sand dunes &amp; cliffs, dynamic sandstorm fog gusts.
    /// - Part 1 hazards &amp; pickups: Quicksand patches (sink soldiers), Rolling Dune Boulders,
    ///   Boss-teaser Sand Hands rising from the sand, and Water Tank Drums filling the Water Power meter.
    /// - Part 2 Boss ("Dune Titan"): stone-armored sand colossus with glowing orange eyes, shedding sand,
    ///   whirlwind Teleport, dodgeable Sand Wave slams, Quicksand Heal, half-HP eyeless Clones,
    ///   Water-to-Mud 2x damage weakness, and crumble-into-sand clear-sky ending.
    /// </summary>
    public static class Level5Desert
    {
        public static readonly Vector3 CAMERA_OFFSET = new Vector3(0f, 9.2f, -6.6f);
        public static readonly Vector3 CAMERA_ROTATION = new Vector3(36.0f, 0f, 0f);
        public const float CAMERA_FIT_HALF_WIDTH = 3.65f;
        public const float RUN_LATERAL_SPEED = 0.96f;
        public const float HOLD_LATERAL_SPEED = 0.72f;

        public static bool IsActive { get; private set; }
        public static float WaterPower { get; private set; }
        public static float StormIntensity { get; private set; } = 0.42f;
        public static bool InBossFight { get; set; }

        private static Texture2D s_floorTex;
        private static Material s_floorMat;
        private static L5DesertHud s_hud;

        public static void SetActive(bool on)
        {
            IsActive = on;
            if (on)
            {
                WaterPower = 0f;
                InBossFight = false;
                StormIntensity = 0.42f;
                EnsureHud();
            }
            else
            {
                ResetRun();
                DestroyHud();
            }
        }

        public static void ResetRun()
        {
            WaterPower = 0f;
            InBossFight = false;
            StormIntensity = 0.42f;
            L5Quicksand.ClearRegistry();
            L5RollingBoulder.ClearRegistry();
            L5SandHand.ClearRegistry();
            L5WaterDrum.ClearRegistry();
            L5SandWave.ClearRegistry();
            L5DuneClone.ClearAll();
            L5DuneBoss.ClearAll();
            if (s_hud != null) s_hud.Sync(WaterPower, StormIntensity, false);
        }

        public static void AddWaterPower(float delta)
        {
            WaterPower = Mathf.Clamp01(WaterPower + delta);
            if (s_hud != null) s_hud.Sync(WaterPower, StormIntensity, InBossFight);
        }

        public static void SetStorm(float intensity01)
        {
            StormIntensity = Mathf.Clamp01(intensity01);
            NewRoadBuilder.SetDesertStormIntensity(StormIntensity);
            if (s_hud != null) s_hud.Sync(WaterPower, StormIntensity, InBossFight);
        }

        public static void TryReleaseWaterBlast()
        {
            if (!IsActive || !InBossFight || !L5DuneBoss.Alive) return;
            if (WaterPower < 0.34f) return;

            float power = WaterPower;
            WaterPower = 0f;
            if (s_hud != null) s_hud.Sync(WaterPower, StormIntensity, InBossFight);

            Vector3 origin = PlayerRunnerController.Instance != null
                ? PlayerRunnerController.Instance.transform.position + Vector3.up * 0.9f
                : Vector3.up * 0.9f;
            float mudDur = Mathf.Lerp(2.4f, 3.6f, power);
            L5AquaWave.Launch(origin, mudDur);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayGatePass();
        }

        public static L5DesertHud RefreshHud()
        {
            if (IsActive) EnsureHud();
            return s_hud;
        }

        private static void EnsureHud()
        {
            if (s_hud != null) return;
            var ui = ZombieRunnerUIManager.Instance;
            Transform parent = ui != null ? ui.GameplayHudRoot : null;
            if (parent == null) return;
            s_hud = L5DesertHud.Attach(parent);
            s_hud.Sync(WaterPower, StormIntensity, InBossFight);
        }

        private static void DestroyHud()
        {
            if (s_hud != null)
            {
                UnityEngine.Object.Destroy(s_hud.gameObject);
                s_hud = null;
            }
        }

        public static Material FloorMaterial
        {
            get
            {
                if (s_floorMat != null) return s_floorMat;
                if (s_floorTex == null) s_floorTex = BuildDesertRoadTexture();
                Shader sh = Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit");
                s_floorMat = new Material(sh) { name = "M_L5_DesertRoad" };
                s_floorMat.mainTexture = s_floorTex;
                if (s_floorMat.HasProperty("_Glossiness")) s_floorMat.SetFloat("_Glossiness", 0.08f);
                if (s_floorMat.HasProperty("_Metallic")) s_floorMat.SetFloat("_Metallic", 0.02f);
                return s_floorMat;
            }
        }

        private static Texture2D BuildDesertRoadTexture()
        {
            const int S = 256;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, true)
            {
                name = "T_L5_DesertRoad",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };
            Color32 sandBase = new Color32(214, 168, 102, 255);
            Color32 sandRipple = new Color32(196, 149, 86, 255);
            Color32 sandTrack = new Color32(174, 128, 70, 255);
            Color32 pebble = new Color32(150, 110, 62, 255);

            var pixels = new Color32[S * S];
            for (int y = 0; y < S; y++)
            {
                float vWave = Mathf.Sin(y / (float)S * Mathf.PI * 6f);
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)(S - 1);
                    float wave = Mathf.Sin((u * 8f) + vWave * 0.6f);
                    Color32 c = wave > 0.25f ? sandRipple : sandBase;

                    if (u < 0.07f || u > 0.93f) c = sandTrack;
                    else if (Mathf.Abs(u - 0.30f) < 0.02f || Mathf.Abs(u - 0.70f) < 0.02f) c = sandTrack;
                    else if (((x * 13 + y * 29) % 53) == 0) c = pebble;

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
                // Outer continuous sand dune slopes rising softly on left/right edges
                L5Art.NoShadow(Level2Arena.Box(root, s < 0 ? "L5_DuneNearL" : "L5_DuneNearR",
                    new Vector3(s * 5.2f, 0.35f, segLen * 0.5f), new Vector3(4.2f, 1.4f, segLen),
                    L5Art.SandDune, Quaternion.Euler(0f, 0f, s * 16f)));

                L5Art.NoShadow(Level2Arena.Box(root, s < 0 ? "L5_DuneFarL" : "L5_DuneFarR",
                    new Vector3(s * 8.8f, 1.65f, segLen * 0.5f), new Vector3(5.6f, 3.6f, segLen),
                    L5Art.SandRidge, Quaternion.Euler(0f, 0f, s * 22f)));

                // Sandstone curb edge blending road into dunes
                L5Art.NoShadow(Level2Arena.Box(root, "L5_SandShoulder",
                    new Vector3(s * 3.45f, 0.06f, segLen * 0.5f), new Vector3(0.55f, 0.14f, segLen), L5Art.SandStone));

                // Desert cliff rock boulders perched along the dune ridges
                for (int r = 0; r < 3; r++)
                {
                    float rz = segLen * (0.16f + r * 0.33f);
                    float rx = s * (4.85f + (r % 2) * 1.15f);
                    var rock = L5Art.PlaceCliffRock(root, new Vector3(rx, 0.55f, rz), 2.1f + (r % 2) * 0.9f, rz * 37f);
                    if (rock != null) L5Art.NoShadow(rock);
                }
            }
        }
    }

    /// <summary>
    /// Sleek HUD overlay mounted inside gameplayHudPanel for Sandstorm Mist + Water Power Meter + Release Button.
    /// </summary>
    public class L5DesertHud : MonoBehaviour
    {
        private Image mistImg, waterFill, btnBg;
        private TextMeshProUGUI waterLabel, btnLabel;
        private Button splashBtn;
        private float currentMistAlpha;

        public static L5DesertHud Attach(Transform hudParent)
        {
            var go = new GameObject("Level5_SandstormHUD");
            go.transform.SetParent(hudParent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var hud = go.AddComponent<L5DesertHud>();

            // Sandstorm hazy wind vignette (non-blocking)
            var mistGo = new GameObject("SandstormMist");
            mistGo.transform.SetParent(go.transform, false);
            var mrt = mistGo.AddComponent<RectTransform>();
            mrt.anchorMin = Vector2.zero;
            mrt.anchorMax = Vector2.one;
            mrt.offsetMin = Vector2.zero;
            mrt.offsetMax = Vector2.zero;
            hud.mistImg = mistGo.AddComponent<Image>();
            hud.mistImg.raycastTarget = false;
            hud.mistImg.color = new Color(0.86f, 0.68f, 0.42f, 0.12f);

            // Water Power pill on bottom-right side (clear of top HUD and center controls)
            var meterGo = new GameObject("WaterPowerMeter");
            meterGo.transform.SetParent(go.transform, false);
            var mRt = meterGo.AddComponent<RectTransform>();
            mRt.anchorMin = new Vector2(1f, 0.25f);
            mRt.anchorMax = new Vector2(1f, 0.25f);
            mRt.pivot = new Vector2(1f, 0.5f);
            mRt.anchoredPosition = new Vector2(-18f, 0f);
            mRt.sizeDelta = new Vector2(180f, 118f);

            var panelBg = meterGo.AddComponent<Image>();
            panelBg.color = new Color(0.06f, 0.14f, 0.24f, 0.84f);
            panelBg.raycastTarget = false;

            var titleGo = new GameObject("WaterTitle");
            titleGo.transform.SetParent(meterGo.transform, false);
            var tRt = titleGo.AddComponent<RectTransform>();
            tRt.anchorMin = new Vector2(0f, 0.64f);
            tRt.anchorMax = new Vector2(1f, 0.96f);
            tRt.offsetMin = new Vector2(8f, 0f);
            tRt.offsetMax = new Vector2(-8f, 0f);
            hud.waterLabel = titleGo.AddComponent<TextMeshProUGUI>();
            hud.waterLabel.alignment = TextAlignmentOptions.Center;
            hud.waterLabel.fontSize = 18;
            hud.waterLabel.fontStyle = FontStyles.Bold;
            hud.waterLabel.color = new Color(0.45f, 0.92f, 1f, 1f);
            hud.waterLabel.raycastTarget = false;
            hud.waterLabel.text = "WATER 0%";

            var barBgGo = new GameObject("BarBg");
            barBgGo.transform.SetParent(meterGo.transform, false);
            var bRt = barBgGo.AddComponent<RectTransform>();
            bRt.anchorMin = new Vector2(0.08f, 0.44f);
            bRt.anchorMax = new Vector2(0.92f, 0.60f);
            bRt.offsetMin = Vector2.zero;
            bRt.offsetMax = Vector2.zero;
            var barBgImg = barBgGo.AddComponent<Image>();
            barBgImg.color = new Color(0.08f, 0.10f, 0.16f, 1f);
            barBgImg.raycastTarget = false;

            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(barBgGo.transform, false);
            var fRt = fillGo.AddComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = new Vector2(0f, 1f);
            fRt.offsetMin = Vector2.zero;
            fRt.offsetMax = Vector2.zero;
            hud.waterFill = fillGo.AddComponent<Image>();
            hud.waterFill.color = new Color(0.14f, 0.80f, 1f, 1f);
            hud.waterFill.raycastTarget = false;

            var btnGo = new GameObject("SplashButton");
            btnGo.transform.SetParent(meterGo.transform, false);
            var btnRt = btnGo.AddComponent<RectTransform>();
            btnRt.anchorMin = new Vector2(0.08f, 0.08f);
            btnRt.anchorMax = new Vector2(0.92f, 0.40f);
            btnRt.offsetMin = Vector2.zero;
            btnRt.offsetMax = Vector2.zero;
            hud.btnBg = btnGo.AddComponent<Image>();
            hud.btnBg.color = new Color(0.18f, 0.30f, 0.42f, 0.85f);
            hud.splashBtn = btnGo.AddComponent<Button>();
            hud.splashBtn.onClick.AddListener(Level5Desert.TryReleaseWaterBlast);

            var blGo = new GameObject("Text");
            blGo.transform.SetParent(btnGo.transform, false);
            var blRt = blGo.AddComponent<RectTransform>();
            blRt.anchorMin = Vector2.zero;
            blRt.anchorMax = Vector2.one;
            blRt.offsetMin = Vector2.zero;
            blRt.offsetMax = Vector2.zero;
            hud.btnLabel = blGo.AddComponent<TextMeshProUGUI>();
            hud.btnLabel.alignment = TextAlignmentOptions.Center;
            hud.btnLabel.fontSize = 15;
            hud.btnLabel.fontStyle = FontStyles.Bold;
            hud.btnLabel.color = Color.white;
            hud.btnLabel.raycastTarget = false;
            hud.btnLabel.text = "CHARGE DRUMS";

            return hud;
        }

        public void Sync(float water01, float storm01, bool inBoss)
        {
            if (waterFill != null)
                waterFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(water01), 1f);
            if (waterLabel != null)
                waterLabel.text = $"WATER {Mathf.RoundToInt(water01 * 100f)}%";

            bool ready = inBoss && water01 >= 0.34f;
            if (splashBtn != null) splashBtn.interactable = ready;
            if (btnBg != null)
                btnBg.color = ready ? new Color(0.10f, 0.72f, 0.96f, 1f) : new Color(0.20f, 0.28f, 0.36f, 0.80f);
            if (btnLabel != null)
                btnLabel.text = ready ? "RELEASE WATER!" : (inBoss ? "NO WATER" : "SAVE FOR BOSS");

            currentMistAlpha = Mathf.Lerp(0f, 0.34f, storm01);
        }

        private void Update()
        {
            if (mistImg != null)
            {
                float gust = 1f + 0.14f * Mathf.Sin(Time.time * 4.5f);
                mistImg.color = new Color(0.86f, 0.67f, 0.42f, Mathf.Clamp01(currentMistAlpha * gust));
            }
            if (splashBtn != null && splashBtn.interactable && btnBg != null)
            {
                float p = 0.85f + 0.15f * Mathf.Sin(Time.time * 7f);
                btnBg.transform.localScale = new Vector3(p, p, 1f);
            }
            else if (btnBg != null && btnBg.transform.localScale != Vector3.one)
            {
                btnBg.transform.localScale = Vector3.one;
            }
        }
    }

    public static class L5Art
    {
        private static Material s_sandDune, s_sandRidge, s_sandStone, s_quicksandDark, s_quicksandRim;
        private static Material s_waterBlue, s_waterCap, s_sandSkin, s_mudSkin, s_eyeOrange, s_warnRed, s_cliffMat;
        private static GameObject s_cliffPrefab;
        private static Vector3 s_cliffNativeSize = Vector3.one;

        public static Material SandDune => s_sandDune ?? (s_sandDune = Level2Arena.Lit("M_L5_SandDune", new Color(0.86f, 0.68f, 0.40f), 0.06f, 0f));
        public static Material SandRidge => s_sandRidge ?? (s_sandRidge = Level2Arena.Lit("M_L5_SandRidge", new Color(0.78f, 0.58f, 0.32f), 0.05f, 0f));
        public static Material SandStone => s_sandStone ?? (s_sandStone = Level2Arena.Lit("M_L5_SandStone", new Color(0.64f, 0.47f, 0.28f), 0.12f, 0.04f));
        public static Material QuicksandDark => s_quicksandDark ?? (s_quicksandDark = Level2Arena.Lit("M_L5_QuickDark", new Color(0.46f, 0.33f, 0.18f), 0.18f, 0f));
        public static Material QuicksandRim => s_quicksandRim ?? (s_quicksandRim = Level2Arena.Lit("M_L5_QuickRim", new Color(0.68f, 0.49f, 0.26f), 0.10f, 0f));
        public static Material WaterBlue => s_waterBlue ?? (s_waterBlue = Emissive("M_L5_WaterBlue", new Color(0.10f, 0.62f, 0.96f), new Color(0.08f, 0.52f, 0.90f) * 0.45f));
        public static Material WaterCap => s_waterCap ?? (s_waterCap = Level2Arena.Lit("M_L5_WaterCap", new Color(0.85f, 0.95f, 1.0f), 0.55f, 0.35f));
        public static Material EyeOrange => s_eyeOrange ?? (s_eyeOrange = Emissive("M_L5_EyeOrange", new Color(1.0f, 0.52f, 0.05f), new Color(1.0f, 0.48f, 0.04f) * 2.5f));
        public static Material WarnRed => s_warnRed ?? (s_warnRed = Level2Arena.Unlit("M_L5_Warn", new Color(1.0f, 0.42f, 0.08f, 0.42f), true));

        public static Material Emissive(string name, Color baseCol, Color emission)
        {
            Shader sh = Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(sh) { name = name, color = baseCol };
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.32f);
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission);
            return m;
        }

        public static Material GetSandMonsterMaterial()
        {
            if (s_sandSkin != null) return s_sandSkin;
            var set = Level1Monsters.LoadMixamo("GreenMonster");
            s_sandSkin = set != null && set.material != null
                ? new Material(set.material)
                : new Material(Shader.Find("Standard"));
            s_sandSkin.name = "M_L5_SandTitanSkin";
            s_sandSkin.mainTexture = null;
            s_sandSkin.color = new Color(0.84f, 0.65f, 0.36f, 1f);
            if (s_sandSkin.HasProperty("_Glossiness")) s_sandSkin.SetFloat("_Glossiness", 0.08f);
            if (s_sandSkin.HasProperty("_Metallic")) s_sandSkin.SetFloat("_Metallic", 0.02f);
            s_sandSkin.EnableKeyword("_EMISSION");
            if (s_sandSkin.HasProperty("_EmissionColor")) s_sandSkin.SetColor("_EmissionColor", new Color(0.22f, 0.14f, 0.05f));
            return s_sandSkin;
        }

        public static Material GetMudMonsterMaterial()
        {
            if (s_mudSkin != null) return s_mudSkin;
            s_mudSkin = new Material(GetSandMonsterMaterial()) { name = "M_L5_MudTitanSkin" };
            s_mudSkin.color = new Color(0.28f, 0.21f, 0.13f, 1f);
            if (s_mudSkin.HasProperty("_Glossiness")) s_mudSkin.SetFloat("_Glossiness", 0.78f);
            if (s_mudSkin.HasProperty("_EmissionColor")) s_mudSkin.SetColor("_EmissionColor", Color.black);
            return s_mudSkin;
        }

        public static GameObject PlaceCliffRock(Transform parent, Vector3 localPos, float sizeMeters, float rotY)
        {
            if (s_cliffPrefab == null)
            {
                s_cliffPrefab = Resources.Load<GameObject>("Nature/CliffRock_V2");
                if (s_cliffPrefab != null)
                {
                    Bounds b = new Bounds();
                    bool has = false;
                    foreach (var mf in s_cliffPrefab.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (mf.sharedMesh == null) continue;
                        if (!has) { b = mf.sharedMesh.bounds; has = true; }
                        else b.Encapsulate(mf.sharedMesh.bounds);
                    }
                    if (has && b.size.y > 0.001f) s_cliffNativeSize = b.size;
                }
                Texture2D tex = Resources.Load<Texture2D>("Nature/CliffRock_V2_textures/base_color");
                if (tex != null)
                {
                    s_cliffMat = new Material(Shader.Find("Standard")) { name = "M_L5_DesertRock", mainTexture = tex };
                    s_cliffMat.color = new Color(0.95f, 0.74f, 0.50f);
                }
            }
            if (s_cliffPrefab == null)
                return Level2Arena.Box(parent, "L5_RockFb", localPos, Vector3.one * sizeMeters, SandStone, Quaternion.Euler(12f, rotY, 8f));

            var go = UnityEngine.Object.Instantiate(s_cliffPrefab, parent);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, rotY, 0f);
            float scale = sizeMeters / Mathf.Max(0.05f, s_cliffNativeSize.y);
            go.transform.localScale = Vector3.one * scale;
            Material useMat = s_cliffMat ?? SandStone;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = useMat;
            return go;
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

        public static ParticleSystem AttachSandShedder(Transform parent, Vector3 localPos, float rate, float radius, Color col)
        {
            var psGo = new GameObject("SandShedder");
            psGo.transform.SetParent(parent, false);
            psGo.transform.localPosition = localPos;
            var ps = psGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.maxParticles = 32;
            main.startLifetime = 0.85f;
            main.startSpeed = 0.8f;
            main.startSize = 0.16f;
            main.gravityModifier = 1.4f;
            main.startColor = col;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.rateOverTime = rate;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = radius;

            var ren = ps.GetComponent<ParticleSystemRenderer>();
            ren.shadowCastingMode = ShadowCastingMode.Off;
            ren.receiveShadows = false;
            ren.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { color = col };
            return ps;
        }
    }

    public class L5Course : MonoBehaviour
    {
        public static L5Course Build(float worldStartZ = 0f)
        {
            var go = new GameObject("L5_Course");
            go.transform.position = new Vector3(0f, 0f, worldStartZ);
            return go.AddComponent<L5Course>();
        }

        private void Update()
        {
            if (!Level2Arena.Running || Level2Arena.RoadSpeed <= 0f) return;
            transform.position += Vector3.back * (Level2Arena.RoadSpeed * Time.deltaTime);
        }
    }

    public class L5TileDrift : MonoBehaviour
    {
        public float speed = 1.65f;

        public static L5TileDrift Attach(Transform target, float speed)
        {
            var d = target.gameObject.AddComponent<L5TileDrift>();
            d.speed = speed;
            return d;
        }

        private void Update()
        {
            if (!Level2Arena.Marching || !Level2Arena.Running || Level2Arena.RoadSpeed > 0.05f) return;
            transform.position += Vector3.back * (speed * Time.deltaTime);
        }
    }

    /// <summary>
    /// Swirling quicksand vortex patch: pulls overlapping squad soldiers downward and disappears them
    /// (and heals the Dune Titan when it stands here!).
    /// </summary>
    public class L5Quicksand : MonoBehaviour
    {
        private static readonly List<L5Quicksand> s_all = new List<L5Quicksand>();

        private float radius, sinkAcc;
        private Transform innerRing, outerRing;

        public static void ClearRegistry() => s_all.Clear();

        public static bool AnyContains(Vector3 worldPos)
        {
            for (int i = 0; i < s_all.Count; i++)
            {
                var q = s_all[i];
                if (q == null) continue;
                Vector3 qp = q.transform.position;
                if (Vector2.Distance(new Vector2(qp.x, qp.z), new Vector2(worldPos.x, worldPos.z)) <= q.radius + 0.55f)
                    return true;
            }
            return false;
        }

        public static bool TryPickArenaPatch(float minWorldZ, out Vector3 worldPos)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var q = s_all[i];
                if (q != null && q.transform.position.z >= minWorldZ)
                {
                    worldPos = q.transform.position;
                    worldPos.y = 0f;
                    return true;
                }
            }
            worldPos = Vector3.zero;
            return false;
        }

        public static L5Quicksand Build(Transform parent, Vector3 localPos, float radius = 1.20f)
        {
            var go = new GameObject("L5_Quicksand");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var q = go.AddComponent<L5Quicksand>();
            q.radius = radius;

            var outer = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            UnityEngine.Object.Destroy(outer.GetComponent<Collider>());
            outer.transform.SetParent(go.transform, false);
            outer.transform.localPosition = new Vector3(0f, 0.014f, 0f);
            outer.transform.localScale = new Vector3(radius * 2f, 0.012f, radius * 2f);
            outer.GetComponent<Renderer>().sharedMaterial = L5Art.QuicksandRim;
            L5Art.NoShadow(outer);
            q.outerRing = outer.transform;

            var inner = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            UnityEngine.Object.Destroy(inner.GetComponent<Collider>());
            inner.transform.SetParent(go.transform, false);
            inner.transform.localPosition = new Vector3(0f, 0.022f, 0f);
            inner.transform.localScale = new Vector3(radius * 1.3f, 0.012f, radius * 1.3f);
            inner.GetComponent<Renderer>().sharedMaterial = L5Art.QuicksandDark;
            L5Art.NoShadow(inner);
            q.innerRing = inner.transform;

            L5Art.NoShadow(Level2Arena.Box(go.transform, "SwirlBar", new Vector3(0f, 0.028f, 0f), new Vector3(radius * 1.4f, 0.012f, 0.14f), L5Art.SandDune));

            var lbl = Level2Arena.Label(go.transform, new Vector3(0f, 0.06f, -radius * 0.55f), new Vector2(2.2f, 0.5f),
                "QUICKSAND", new Color(1f, 0.72f, 0.25f, 1f), new Color32(25, 16, 8, 255));
            lbl.fontSize = 3.2f;
            lbl.transform.localRotation = Quaternion.Euler(65f, 0f, 0f);

            s_all.Add(q);
            return q;
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (innerRing != null) innerRing.Rotate(Vector3.up * (90f * Time.deltaTime), Space.Self);
            if (outerRing != null)
            {
                float p = 1f + 0.06f * Mathf.Sin(Time.time * 4f);
                outerRing.localScale = new Vector3(radius * 2f * p, 0.012f, radius * 2f * p);
            }

            if (!Level2Arena.Running || !Level5Desert.IsActive) return;

            Vector3 wp = transform.position;
            float lz = Level2Arena.LeaderZ;
            if (Mathf.Abs(wp.z - lz) <= radius)
            {
                float overlap = Level3Bridge.SquadOverlap(wp.x - radius, wp.x + radius);
                if (overlap > 0.10f)
                {
                    sinkAcc += Time.deltaTime;
                    if (sinkAcc >= 0.42f)
                    {
                        sinkAcc = 0f;
                        Vector3 at = new Vector3(wp.x, 0.05f, lz);
                        Level5SunkEffect.Spawn(at);
                        Level3Bridge.HurtTeam(1, at, 0.12f);
                        ZombieRunnerUIManager.Instance?.ShowMultiplierPop("QUICKSAND!");
                    }
                }
                else
                {
                    sinkAcc = Mathf.Max(0f, sinkAcc - Time.deltaTime);
                }
            }
        }
    }

    /// <summary>Visual feedback of a soldier sinking smoothly into sand when claimed by Quicksand.</summary>
    public class Level5SunkEffect : MonoBehaviour
    {
        private float t;
        public static void Spawn(Vector3 at)
        {
            var go = new GameObject("L5_SinkingSoldier");
            go.transform.position = at;
            L5Art.NoShadow(Level2Arena.Box(go.transform, "Helm", new Vector3(0f, 0.65f, 0f), new Vector3(0.32f, 0.30f, 0.32f), L5Art.WaterBlue));
            L5Art.NoShadow(Level2Arena.Box(go.transform, "Shoulders", new Vector3(0f, 0.32f, 0f), new Vector3(0.45f, 0.45f, 0.30f), L5Art.SandDune));
            go.AddComponent<Level5SunkEffect>();
        }
        private void Update()
        {
            t += Time.deltaTime * 2.2f;
            transform.position += Vector3.down * (1.25f * Time.deltaTime);
            transform.localScale = Vector3.one * Mathf.Max(0.1f, 1f - t);
            if (t >= 1f) Destroy(gameObject);
        }
    }

    /// <summary>
    /// Side dune boulders that tumble down into road lanes when approached.
    /// </summary>
    public class L5RollingBoulder : MonoBehaviour
    {
        private static readonly List<L5RollingBoulder> s_all = new List<L5RollingBoulder>();
        private Transform visual;
        private int hp = 12;
        private float startX, targetLaneX, tDrop;
        private bool triggered, hitDone;

        public static void ClearRegistry() => s_all.Clear();

        public static L5RollingBoulder Build(Transform parent, float localZ, int fromSideSign, float targetLaneX)
        {
            var go = new GameObject("L5_RollingBoulder");
            go.transform.SetParent(parent, false);
            float sx = fromSideSign * 5.9f;
            go.transform.localPosition = new Vector3(sx, 2.4f, localZ);
            var b = go.AddComponent<L5RollingBoulder>();
            b.startX = sx;
            b.targetLaneX = targetLaneX;

            var vis = L5Art.PlaceCliffRock(go.transform, Vector3.zero, 1.55f, fromSideSign * 45f);
            if (vis != null)
            {
                L5Art.NoShadow(vis);
                b.visual = vis.transform;
            }
            s_all.Add(b);
            return b;
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (!Level2Arena.Running || !Level5Desert.IsActive) return;

            float lz = Level2Arena.LeaderZ;
            Vector3 wp = transform.position;
            if (!triggered && wp.z <= lz + 24f) triggered = true;
            if (!triggered) return;

            if (visual != null) visual.Rotate(new Vector3(-320f, 0f, Mathf.Sign(startX) * 280f) * Time.deltaTime, Space.Self);

            if (tDrop < 1f)
            {
                tDrop = Mathf.Min(1f, tDrop + Time.deltaTime * 1.15f);
                float k = Mathf.SmoothStep(0f, 1f, tDrop);
                float curX = Mathf.Lerp(startX, targetLaneX, k);
                float curY = Mathf.Lerp(2.4f, 0.68f, tDrop * tDrop);
                transform.localPosition = new Vector3(curX, curY, transform.localPosition.z);
            }
            else if (Level2Arena.RoadSpeed <= 0.05f)
            {
                transform.position += Vector3.back * (2.6f * Time.deltaTime);
            }

            if (!hitDone && Mathf.Abs(transform.position.z - lz) <= 0.90f)
            {
                float overlap = Level3Bridge.SquadOverlap(transform.position.x - 0.8f, transform.position.x + 0.8f);
                if (overlap > 0.12f)
                {
                    hitDone = true;
                    Vector3 at = transform.position;
                    Level3Bridge.HurtTeam(3, at, 0.28f);
                    L2Debris.Spawn(at, new Color(0.76f, 0.56f, 0.30f), 0.20f, 7f);
                    MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(at);
                    Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.28f);
                    Destroy(gameObject);
                }
            }
            else if (transform.position.z < lz - 8f)
            {
                Destroy(gameObject);
            }
        }
    }

    /// <summary>
    /// Boss Teaser hazard during the Run phase: giant sand hand erupts from below ground to grab 2-3 soldiers.
    /// Can also be blasted apart by focused gunfire!
    /// </summary>
    public class L5SandHand : MonoBehaviour
    {
        private static readonly List<L5SandHand> s_all = new List<L5SandHand>();

        private Transform handRoot;
        private readonly Transform[] fingers = new Transform[5];
        private int hp;
        private float riseT, closeT;
        private bool risen, grabbed, dead;

        public static void ClearRegistry() => s_all.Clear();

        public static L5SandHand Build(Transform parent, Vector3 localPos, int hp)
        {
            var go = new GameObject("L5_SandHand");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var h = go.AddComponent<L5SandHand>();
            h.hp = Mathf.Max(10, hp);

            // Warning sand tremor ring
            var ring = Level2Arena.Box(go.transform, "TremorRing", new Vector3(0f, 0.025f, 0f), new Vector3(2.2f, 0.02f, 2.2f), L5Art.WarnRed);
            L5Art.NoShadow(ring);

            var hr = new GameObject("HandRoot");
            hr.transform.SetParent(go.transform, false);
            hr.transform.localPosition = new Vector3(0f, -1.6f, 0f);
            h.handRoot = hr.transform;

            // Wrist + broad palm + orange glowing rune on palm
            L5Art.NoShadow(Level2Arena.Box(hr.transform, "Wrist", new Vector3(0f, 0.35f, 0f), new Vector3(0.75f, 0.85f, 0.55f), L5Art.SandDune));
            L5Art.NoShadow(Level2Arena.Box(hr.transform, "Palm", new Vector3(0f, 0.95f, 0f), new Vector3(1.15f, 0.72f, 0.42f), L5Art.SandStone));
            L5Art.NoShadow(Level2Arena.Box(hr.transform, "Rune", new Vector3(0f, 0.95f, -0.22f), new Vector3(0.32f, 0.32f, 0.06f), L5Art.EyeOrange));

            float[] fx = { -0.52f, -0.26f, 0f, 0.26f, 0.52f };
            for (int i = 0; i < 5; i++)
            {
                var fGo = new GameObject("Finger" + i);
                fGo.transform.SetParent(hr.transform, false);
                fGo.transform.localPosition = new Vector3(fx[i], 1.28f, 0f);
                fGo.transform.localRotation = Quaternion.Euler(14f, 0f, (i - 2) * -8f);
                L5Art.NoShadow(Level2Arena.Box(fGo.transform, "Digit", new Vector3(0f, 0.42f, 0f), new Vector3(0.20f, 0.85f, 0.22f), L5Art.SandDune));
                h.fingers[i] = fGo.transform;
            }

            s_all.Add(h);
            return h;
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            if (s_all.Count == 0 || !Level5Desert.IsActive) return false;
            float reach = Mathf.Max(0.45f, step * 1.15f + 0.65f);
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var h = s_all[i];
                if (h == null || h.dead || !h.risen || h.grabbed) continue;
                Vector3 wp = h.transform.position;
                if (Mathf.Abs(p.x - wp.x) > 0.85f) continue;
                if (Mathf.Abs(p.z - wp.z) > reach) continue;
                if (p.y < 0.05f || p.y > 2.2f) continue;

                BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.4f, 1.7f), wp.z - 0.3f));
                h.hp -= Mathf.Max(1, damage);
                if (h.hp <= 0)
                {
                    h.dead = true;
                    L2Debris.Spawn(wp + Vector3.up * 0.9f, new Color(0.84f, 0.65f, 0.36f), 0.18f, 5.5f);
                    Destroy(h.gameObject);
                }
                return true;
            }
            return false;
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (dead || !Level2Arena.Running) return;

            float lz = Level2Arena.LeaderZ;
            Vector3 wp = transform.position;
            if (!risen && wp.z <= lz + 16.5f) risen = true;
            if (!risen) return;

            if (riseT < 1f && !grabbed)
            {
                riseT = Mathf.Min(1f, riseT + Time.deltaTime * 2.4f);
                if (handRoot != null)
                    handRoot.localPosition = new Vector3(0f, Mathf.Lerp(-1.6f, 0.05f, Mathf.SmoothStep(0f, 1f, riseT)), 0f);
            }

            if (!grabbed && Mathf.Abs(wp.z - lz) <= 1.25f)
            {
                float overlap = Level3Bridge.SquadOverlap(wp.x - 0.9f, wp.x + 0.9f);
                if (overlap > 0.1f)
                {
                    grabbed = true;
                    closeT = 0f;
                    Level3Bridge.HurtTeam(3, wp, 0.25f);
                    SmashFx.Spawn(wp, 1.3f, 3);
                    ZombieRunnerUIManager.Instance?.ShowMultiplierPop("SAND HAND AMBUSH!");
                }
            }

            if (grabbed)
            {
                closeT += Time.deltaTime * 2.5f;
                for (int i = 0; i < 5; i++)
                    if (fingers[i] != null)
                        fingers[i].localRotation = Quaternion.Euler(Mathf.Lerp(14f, 75f, Mathf.Clamp01(closeT)), 0f, 0f);
                if (closeT > 0.5f && handRoot != null)
                    handRoot.localPosition += Vector3.down * (2.6f * Time.deltaTime);
                if (closeT >= 1.5f) Destroy(gameObject);
            }
        }
    }

    /// <summary>
    /// Shootable Blue Water Tank Drum filling Level5Desert.WaterPower when popped!
    /// </summary>
    public class L5WaterDrum : MonoBehaviour
    {
        private static readonly List<L5WaterDrum> s_all = new List<L5WaterDrum>();
        private int hp;
        private float flash;
        private Renderer rend;
        private MaterialPropertyBlock mpb;
        private TextMeshPro lbl;

        public static void ClearRegistry() => s_all.Clear();

        public static L5WaterDrum Spawn(Transform parent, Vector3 localPos, int hits = 6)
        {
            var go = new GameObject("L5_WaterDrum");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var d = go.AddComponent<L5WaterDrum>();
            d.hp = Mathf.Max(3, hits);
            d.mpb = new MaterialPropertyBlock();

            var cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            UnityEngine.Object.Destroy(cyl.GetComponent<Collider>());
            cyl.transform.SetParent(go.transform, false);
            cyl.transform.localPosition = new Vector3(0f, 0.72f, 0f);
            cyl.transform.localScale = new Vector3(0.95f, 0.70f, 0.95f);
            d.rend = cyl.GetComponent<Renderer>();
            d.rend.sharedMaterial = L5Art.WaterBlue;
            L5Art.NoShadow(cyl);

            L5Art.NoShadow(Level2Arena.Box(go.transform, "BandTop", new Vector3(0f, 1.15f, 0f), new Vector3(1.00f, 0.14f, 1.00f), L5Art.WaterCap));
            L5Art.NoShadow(Level2Arena.Box(go.transform, "BandBot", new Vector3(0f, 0.25f, 0f), new Vector3(1.00f, 0.14f, 1.00f), L5Art.WaterCap));

            d.lbl = Level2Arena.Label(go.transform, new Vector3(0f, 1.75f, 0f), new Vector2(2.0f, 0.55f),
                "WATER", new Color(0.35f, 0.95f, 1f, 1f), new Color32(8, 22, 40, 255));
            d.lbl.fontSize = 4.2f;
            d.lbl.gameObject.AddComponent<L3FaceCamera>();

            s_all.Add(d);
            return d;
        }

        public static bool TryBulletHit(Vector3 p, float step)
        {
            if (s_all.Count == 0 || !Level5Desert.IsActive) return false;
            float reach = Mathf.Max(0.45f, step * 1.15f + 0.5f);
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var d = s_all[i];
                if (d == null) continue;
                Vector3 wp = d.transform.position;
                if (Mathf.Abs(p.x - wp.x) > 0.65f || Mathf.Abs(p.z - wp.z) > reach || p.y > 1.7f) continue;

                BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.35f, 1.25f), wp.z - 0.35f));
                d.OnShot();
                return true;
            }
            return false;
        }

        private void OnShot()
        {
            hp--;
            flash = 1f;
            if (hp <= 0)
            {
                Vector3 wp = transform.position + Vector3.up * 0.7f;
                Level5Desert.AddWaterPower(0.36f);
                L2Debris.Spawn(wp, new Color(0.18f, 0.86f, 1.0f), 0.20f, 7f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayGatePass();
                ZombieRunnerUIManager.Instance?.ShowMultiplierPop("WATER +36%!");
                Destroy(gameObject);
            }
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (flash > 0f && rend != null)
            {
                flash = Mathf.Max(0f, flash - Time.deltaTime * 8f);
                mpb.SetColor("_EmissionColor", new Color(0.55f, 0.96f, 1f) * flash);
                rend.SetPropertyBlock(mpb);
            }
        }
    }

    /// <summary>Aqua wave unleashed onto the Dune Titan when player uses Water Power!</summary>
    public class L5AquaWave : MonoBehaviour
    {
        private float mudDur, z, targetZ;
        private bool hit;

        public static void Launch(Vector3 origin, float mudDuration)
        {
            var go = new GameObject("L5_AquaWave");
            go.transform.position = new Vector3(0f, 0.45f, origin.z);
            var w = go.AddComponent<L5AquaWave>();
            w.mudDur = mudDuration;
            w.z = origin.z;
            w.targetZ = L5DuneBoss.Position.z;
            L5Art.NoShadow(Level2Arena.Box(go.transform, "WaveBody", Vector3.zero, new Vector3(4.8f, 0.85f, 1.1f), L5Art.WaterBlue));
            L5Art.NoShadow(Level2Arena.Box(go.transform, "Foam", new Vector3(0f, 0.45f, 0.3f), new Vector3(4.9f, 0.25f, 0.45f), L5Art.WaterCap));
        }

        private void Update()
        {
            targetZ = L5DuneBoss.Alive ? L5DuneBoss.Position.z : targetZ;
            z += 28f * Time.deltaTime;
            transform.position = new Vector3(0f, 0.45f, z);
            if (!hit && z >= targetZ - 0.8f)
            {
                hit = true;
                L5DuneBoss.ApplyWaterMud(mudDur);
                L2Debris.Spawn(new Vector3(L5DuneBoss.Position.x, 1.4f, targetZ), new Color(0.18f, 0.86f, 1f), 0.22f, 8f);
                Destroy(gameObject);
            }
        }
    }

    /// <summary>Rolling wall of sand launched down a lane by Dune Titan's slam.</summary>
    public class L5SandWave : MonoBehaviour
    {
        private static readonly List<L5SandWave> s_all = new List<L5SandWave>();
        private float halfW, speed;
        private bool hitDone;

        public static void ClearRegistry() => s_all.Clear();

        public static L5SandWave Spawn(Vector3 worldPos, float width = 2.4f, float speed = 6.5f)
        {
            var go = new GameObject("L5_SandWave");
            go.transform.position = worldPos;
            var w = go.AddComponent<L5SandWave>();
            w.halfW = width * 0.5f;
            w.speed = speed;

            L5Art.NoShadow(Level2Arena.Box(go.transform, "Crest", new Vector3(0f, 0.65f, 0f), new Vector3(width, 1.25f, 0.90f), L5Art.SandDune));
            L5Art.NoShadow(Level2Arena.Box(go.transform, "Base", new Vector3(0f, 0.25f, -0.3f), new Vector3(width * 1.05f, 0.48f, 1.15f), L5Art.SandStone));
            L5Art.NoShadow(Level2Arena.Box(go.transform, "WarnStreak", new Vector3(0f, 0.03f, -6.5f), new Vector3(width, 0.015f, 13.0f), L5Art.WarnRed));
            s_all.Add(w);
            return w;
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (!Level2Arena.Running) return;
            transform.position += Vector3.back * (speed * Time.deltaTime);

            float lz = Level2Arena.LeaderZ;
            Vector3 wp = transform.position;
            if (!hitDone && wp.z <= lz + 0.55f && wp.z >= lz - 0.55f)
            {
                float overlap = Level3Bridge.SquadOverlap(wp.x - halfW, wp.x + halfW);
                if (overlap > 0.12f)
                {
                    hitDone = true;
                    Level3Bridge.HurtTeam(Mathf.Max(3, Mathf.RoundToInt(overlap * 5.5f)), wp, 0.28f);
                    SmashFx.Spawn(wp, 1.6f, 3);
                }
            }
            if (wp.z < lz - 5f) Destroy(gameObject);
        }
    }

    /// <summary>Half-HP Sand Clones of Dune Titan — sculpted sand bodies WITHOUT glowing orange eyes.</summary>
    public class L5DuneClone : MonoBehaviour
    {
        private static readonly List<L5DuneClone> s_all = new List<L5DuneClone>();
        private int hp;
        private float walkSpeed, flash, attackCd, deathT;
        private bool dead;
        private MonsterRig rig;
        private readonly List<Renderer> rends = new List<Renderer>(4);
        private MaterialPropertyBlock mpb;

        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
                if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        public static void Spawn(Transform parent, Vector3 worldPos, int hp, float speed)
        {
            var go = new GameObject("L5_SandClone");
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            go.transform.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up);
            var c = go.AddComponent<L5DuneClone>();
            c.hp = Mathf.Max(20, hp);
            c.walkSpeed = speed;
            c.mpb = new MaterialPropertyBlock();

            L5DuneBoss.BuildMixamoSandBody("GreenMonster", 1.85f, false, false, go.transform, out c.rig, c.rends, null, out _);
            s_all.Add(c);
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            if (s_all.Count == 0 || !Level5Desert.IsActive) return false;
            float reach = Mathf.Max(0.45f, step * 1.15f + 0.6f);
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var c = s_all[i];
                if (c == null || c.dead) continue;
                Vector3 wp = c.transform.position;
                if (Mathf.Abs(p.x - wp.x) > 0.72f || Mathf.Abs(p.z - wp.z) > reach || p.y > 2.0f) continue;

                BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.35f, 1.5f), wp.z - 0.35f));
                c.TakeDamage(Mathf.Max(1, damage));
                return true;
            }
            return false;
        }

        public static void BlastNear(Vector3 at, float r)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
                if (s_all[i] != null && !s_all[i].dead && Vector2.Distance(new Vector2(s_all[i].transform.position.x, s_all[i].transform.position.z), new Vector2(at.x, at.z)) <= r + 1f)
                    s_all[i].TakeDamage(s_all[i].hp);
        }

        private void TakeDamage(int dmg)
        {
            if (dead) return;
            hp -= dmg;
            flash = 1f;
            if (hp <= 0)
            {
                dead = true;
                deathT = 0f;
                if (rig != null) rig.Die();
                L2Debris.Spawn(transform.position + Vector3.up * 0.9f, new Color(0.84f, 0.65f, 0.36f), 0.16f, 5f);
            }
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (!Level2Arena.Running) return;
            if (flash > 0f)
            {
                flash = Mathf.Max(0f, flash - Time.deltaTime * 8f);
                mpb.SetColor("_EmissionColor", new Color(0.95f, 0.85f, 0.5f) * flash);
                for (int i = 0; i < rends.Count; i++) if (rends[i] != null) rends[i].SetPropertyBlock(mpb);
            }
            if (dead)
            {
                deathT += Time.deltaTime;
                if (deathT >= 1.1f) Destroy(gameObject);
                return;
            }
            float stopZ = Level2Arena.LeaderZ + 1.15f;
            if (transform.position.z > stopZ) transform.position += Vector3.back * (walkSpeed * Time.deltaTime);
            else
            {
                attackCd -= Time.deltaTime;
                if (attackCd <= 0f)
                {
                    attackCd = 1.4f;
                    if (rig != null) rig.Punch();
                    Level3Bridge.HurtTeam(2, transform.position, 0.2f);
                }
            }
        }
    }

    /// <summary>
    /// Dune Titan ("रेत दैत्य"): sand-skinned colossus with stone armor slabs, glowing orange eyes,
    /// falling sand particles, Whirlwind Teleport, Sand Wave slam, Half-HP Clones, Quicksand Heal,
    /// Water-Power Mud Weakness (2x damage!), and Crumble-into-Sandpile ending.
    /// </summary>
    public class L5DuneBoss : MonoBehaviour
    {
        private static L5DuneBoss s_active;
        private enum Phase { Active, TeleportingOut, Reforming, Dead }

        private Phase phase = Phase.Active;
        private int hp, maxHp;
        private float walkSpeed, mudTimer, roarTimer, tpCooldown, waveCooldown, healTickAcc, flash, stateT;
        private bool clonesSpawned;
        private Vector3 tpTargetPos;
        private GameObject tpVortexObj;
        private Transform fillBar, visualHolder;
        private Vector3 fillFullScale;
        private TextMeshPro hpText;
        private MonsterRig rig;
        private ParticleSystem sandPs;
        private readonly List<Renderer> skinRends = new List<Renderer>(4);
        private readonly List<GameObject> eyes = new List<GameObject>(2);
        private MaterialPropertyBlock mpb;

        public static bool Alive => s_active != null && s_active.phase != Phase.Dead;
        public static Vector3 Position => s_active != null ? s_active.transform.position : Vector3.zero;
        public bool IsMudded => mudTimer > 0f;

        public static void ClearAll()
        {
            if (s_active != null)
            {
                if (s_active.tpVortexObj != null) Destroy(s_active.tpVortexObj);
                Destroy(s_active.gameObject);
            }
            s_active = null;
        }

        public static void ApplyWaterMud(float duration)
        {
            if (s_active == null || s_active.phase == Phase.Dead) return;
            s_active.EnterMud(duration);
        }

        public static L5DuneBoss Spawn(Transform parent, Vector3 worldPos, int hp, float walkSpeed)
        {
            ClearAll();
            var go = new GameObject("L5_DuneTitan");
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            go.transform.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up);

            var b = go.AddComponent<L5DuneBoss>();
            b.hp = b.maxHp = Mathf.Max(500, hp);
            b.walkSpeed = Mathf.Max(0.45f, walkSpeed);
            b.roarTimer = 1.15f;
            b.tpCooldown = 6.5f;
            b.waveCooldown = 3.2f;
            b.mpb = new MaterialPropertyBlock();

            b.visualHolder = BuildMixamoSandBody("GreenMonster", 3.30f, true, true, go.transform,
                out b.rig, b.skinRends, b.eyes, out b.sandPs)?.transform;

            var uiRoot = new GameObject("BossHpUi");
            uiRoot.transform.SetParent(go.transform, false);
            uiRoot.transform.localPosition = new Vector3(0f, 3.95f, 0f);
            uiRoot.AddComponent<L3FaceCamera>();

            L5Art.NoShadow(Level2Arena.Box(uiRoot.transform, "Bg", new Vector3(0f, -0.22f, 0f), new Vector3(2.4f, 0.24f, 0.04f), L5Art.QuicksandDark));
            var bar = Level2Arena.Box(uiRoot.transform, "Fill", new Vector3(0f, -0.22f, -0.03f), new Vector3(2.3f, 0.16f, 0.04f), L5Art.EyeOrange);
            L5Art.NoShadow(bar);
            b.fillBar = bar.transform;
            b.fillFullScale = bar.transform.localScale;

            b.hpText = Level2Arena.Label(uiRoot.transform, new Vector3(0f, 0.14f, -0.03f), new Vector2(3.6f, 0.75f),
                "DUNE TITAN · " + hp, new Color(1f, 0.72f, 0.20f, 1f), new Color32(25, 16, 8, 255));
            b.hpText.fontSize = 5.0f;

            s_active = b;
            return b;
        }

        public static GameObject BuildMixamoSandBody(string modelName, float height, bool attachArmor, bool glowingEyes,
            Transform parent, out MonsterRig rig, List<Renderer> skinRends, List<GameObject> eyesOut, out ParticleSystem sandPs)
        {
            rig = null;
            sandPs = null;

            var set = Level1Monsters.LoadMixamo(modelName);
            if (set == null || set.character == null) return null;

            Material sandMat = L5Art.GetSandMonsterMaterial();
            var holder = new GameObject("L5_SandModel");
            holder.transform.SetParent(parent, false);

            var model = UnityEngine.Object.Instantiate(set.character, holder.transform);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;

            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mats = new Material[smr.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = sandMat;
                smr.sharedMaterials = mats;
                smr.shadowCastingMode = ShadowCastingMode.On;
                smr.receiveShadows = false;
                smr.quality = SkinQuality.Bone2;
                Bounds eb = smr.localBounds; eb.Expand(1.8f); smr.localBounds = eb;
                if (skinRends != null) skinRends.Add(smr);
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

            AnimationClip slamClip = null;
            foreach (var clip in Resources.LoadAll<AnimationClip>(Level1Monsters.ROOT + "Mixamo/" + modelName + "/Slam"))
                if (clip != null && !clip.name.StartsWith("__preview__")) { slamClip = clip; break; }
            AnimationClip roarClip = null;
            foreach (var clip in Resources.LoadAll<AnimationClip>(Level1Monsters.ROOT + "Mixamo/" + modelName + "/Roar"))
                if (clip != null && !clip.name.StartsWith("__preview__")) { roarClip = clip; break; }

            rig = holder.AddComponent<MonsterRig>();
            rig.Setup(anim, roarClip ?? set.idle, set.walk, slamClip ?? set.punch, set.death);

            if (attachArmor && anim.isHuman)
            {
                AttachRockSlab(anim, HumanBodyBones.UpperChest, new Vector3(0f, 0.05f, 0.18f), new Vector3(0.45f, 0.35f, 0.25f));
                AttachRockSlab(anim, HumanBodyBones.LeftUpperArm, new Vector3(-0.08f, 0.06f, 0f), new Vector3(0.32f, 0.28f, 0.32f));
                AttachRockSlab(anim, HumanBodyBones.RightUpperArm, new Vector3(0.08f, 0.06f, 0f), new Vector3(0.32f, 0.28f, 0.32f));
                AttachRockSlab(anim, HumanBodyBones.LeftLowerArm, new Vector3(-0.05f, 0.05f, 0.05f), new Vector3(0.24f, 0.26f, 0.24f));
                AttachRockSlab(anim, HumanBodyBones.RightLowerArm, new Vector3(0.05f, 0.05f, 0.05f), new Vector3(0.24f, 0.26f, 0.24f));
            }

            if (glowingEyes)
            {
                Transform headBone = anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
                if (headBone != null)
                {
                    float boneInv = 1f / Mathf.Max(0.001f, Mathf.Abs(headBone.lossyScale.x));
                    var eyeL = Level2Arena.Box(headBone, "EyeL", new Vector3(-0.08f * boneInv, 0.06f * boneInv, 0.14f * boneInv), Vector3.one * (0.10f * boneInv), L5Art.EyeOrange);
                    var eyeR = Level2Arena.Box(headBone, "EyeR", new Vector3(0.08f * boneInv, 0.06f * boneInv, 0.14f * boneInv), Vector3.one * (0.10f * boneInv), L5Art.EyeOrange);
                    L5Art.NoShadow(eyeL);
                    L5Art.NoShadow(eyeR);
                    if (eyesOut != null) { eyesOut.Add(eyeL); eyesOut.Add(eyeR); }
                }
                else
                {
                    var eyeL = Level2Arena.Box(holder.transform, "EyeL", new Vector3(-0.18f, height * 0.86f, 0.38f), Vector3.one * 0.16f, L5Art.EyeOrange);
                    var eyeR = Level2Arena.Box(holder.transform, "EyeR", new Vector3(0.18f, height * 0.86f, 0.38f), Vector3.one * 0.16f, L5Art.EyeOrange);
                    L5Art.NoShadow(eyeL);
                    L5Art.NoShadow(eyeR);
                    if (eyesOut != null) { eyesOut.Add(eyeL); eyesOut.Add(eyeR); }
                }
            }

            if (attachArmor)
                sandPs = L5Art.AttachSandShedder(holder.transform, new Vector3(0f, height * 0.52f, 0f), 26f, 0.75f, new Color(0.90f, 0.72f, 0.38f, 0.9f));

            return holder;
        }

        private static void AttachRockSlab(Animator anim, HumanBodyBones bone, Vector3 offset, Vector3 size)
        {
            Transform bt = anim.GetBoneTransform(bone);
            if (bt == null) return;
            float inv = 1f / Mathf.Max(0.001f, Mathf.Abs(bt.lossyScale.x));
            var slab = L5Art.PlaceCliffRock(bt, offset * inv, size.x * inv, 35f);
            if (slab != null) L5Art.NoShadow(slab);
        }

        private void EnterMud(float duration)
        {
            mudTimer = Mathf.Max(mudTimer, duration);
            if (phase == Phase.TeleportingOut || phase == Phase.Reforming)
            {
                // Cancel teleport mid-whirlwind cleanly!
                phase = Phase.Active;
                SetVisible(true);
                if (tpVortexObj != null) { Destroy(tpVortexObj); tpVortexObj = null; }
            }

            Material mudMat = L5Art.GetMudMonsterMaterial();
            for (int i = 0; i < skinRends.Count; i++)
                if (skinRends[i] != null) skinRends[i].sharedMaterial = mudMat;
            for (int i = 0; i < eyes.Count; i++)
                if (eyes[i] != null) eyes[i].SetActive(false);
            if (sandPs != null) sandPs.Stop();

            ZombieRunnerUIManager.Instance?.ShowMultiplierPop("MUDDED! 2X DAMAGE!");
            RefreshHpUi();
        }

        private void ExitMud()
        {
            Material sandMat = L5Art.GetSandMonsterMaterial();
            for (int i = 0; i < skinRends.Count; i++)
                if (skinRends[i] != null) skinRends[i].sharedMaterial = sandMat;
            for (int i = 0; i < eyes.Count; i++)
                if (eyes[i] != null) eyes[i].SetActive(true);
            if (sandPs != null) sandPs.Play();
            RefreshHpUi();
        }

        private void SetVisible(bool on)
        {
            if (visualHolder != null) visualHolder.gameObject.SetActive(on);
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            var b = s_active;
            if (b == null || b.phase != Phase.Active || !Level5Desert.IsActive) return false;
            Vector3 bp = b.transform.position;
            if (Mathf.Abs(p.x - bp.x) > 1.25f || Mathf.Abs(p.z - bp.z) > 1.05f + step || p.y > 3.55f) return false;

            BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.6f, 2.8f), bp.z - 0.65f));
            int finalDmg = b.IsMudded ? Mathf.Max(2, damage * 2) : Mathf.Max(1, damage);
            b.TakeDamage(finalDmg);
            return true;
        }

        public static void BlastNear(Vector3 at, float radius)
        {
            var b = s_active;
            if (b == null || b.phase == Phase.Dead || !Level5Desert.IsActive) return;
            if (Vector2.Distance(new Vector2(b.transform.position.x, b.transform.position.z), new Vector2(at.x, at.z)) <= radius + 1.4f)
                b.TakeDamage(Mathf.Max(80, Mathf.CeilToInt(b.maxHp * 0.10f)));
        }

        private void TakeDamage(int dmg)
        {
            if (phase == Phase.Dead) return;
            hp = Mathf.Max(0, hp - dmg);
            flash = 1f;
            RefreshHpUi();

            if (!clonesSpawned && hp > 0 && hp <= maxHp / 2)
            {
                clonesSpawned = true;
                SpawnSandClones();
            }

            if (hp <= 0)
            {
                phase = Phase.Dead;
                stateT = 0f;
                if (tpVortexObj != null) { Destroy(tpVortexObj); tpVortexObj = null; }
                SetVisible(true);
                if (rig != null) rig.Die();
                L5DuneClone.ClearAll();

                // Spawn spreading golden sand mound where Dune Titan crumbles
                Vector3 at = transform.position;
                var mound = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(mound.GetComponent<Collider>());
                mound.name = "L5_SandPile";
                mound.transform.position = new Vector3(at.x, 0.05f, at.z);
                mound.transform.localScale = new Vector3(3.4f, 0.85f, 3.0f);
                mound.GetComponent<Renderer>().sharedMaterial = L5Art.SandDune;
                L5Art.NoShadow(mound);

                L2Debris.Spawn(at + Vector3.up * 1.4f, new Color(0.88f, 0.68f, 0.36f), 0.25f, 7.5f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieDie(true, at, true);
                Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.42f);
            }
        }

        private void SpawnSandClones()
        {
            ZombieRunnerUIManager.Instance?.ShowMultiplierPop("CLONES! SHOOT GLOWING EYES!");
            MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
            float cz = Mathf.Max(Level2Arena.LeaderZ + 8f, transform.position.z - 1.5f);
            int cloneHp = Mathf.Clamp(maxHp / 8, 55, 420);
            Transform p = transform.parent;
            L5DuneClone.Spawn(p, new Vector3(-1.85f, 0f, cz), cloneHp, 1.05f);
            L5DuneClone.Spawn(p, new Vector3(0f, 0f, cz - 0.8f), cloneHp, 1.05f);
            L5DuneClone.Spawn(p, new Vector3(1.85f, 0f, cz), cloneHp, 1.05f);
        }

        private void RefreshHpUi()
        {
            if (hpText != null) hpText.text = (IsMudded ? "MUDDED 2X · " : "DUNE TITAN · ") + hp;
            if (fillBar != null)
            {
                float ratio = Mathf.Clamp01(hp / (float)maxHp);
                fillBar.localScale = new Vector3(fillFullScale.x * ratio, fillFullScale.y, fillFullScale.z);
                fillBar.localPosition = new Vector3(-(1f - ratio) * fillFullScale.x * 0.5f, fillBar.localPosition.y, fillBar.localPosition.z);
            }
        }

        private void OnDestroy()
        {
            if (tpVortexObj != null) Destroy(tpVortexObj);
            if (s_active == this) s_active = null;
        }

        private void Update()
        {
            if (!Level2Arena.Running) return;

            if (flash > 0f)
            {
                flash = Mathf.Max(0f, flash - Time.deltaTime * 8f);
                mpb.SetColor("_EmissionColor", (IsMudded ? new Color(0.25f, 0.55f, 0.85f) : new Color(1f, 0.72f, 0.25f)) * flash);
                for (int i = 0; i < skinRends.Count; i++) if (skinRends[i] != null) skinRends[i].SetPropertyBlock(mpb);
            }

            if (phase == Phase.Dead)
            {
                stateT += Time.deltaTime;
                if (visualHolder != null)
                    visualHolder.localPosition = new Vector3(0f, -Mathf.Clamp01(stateT / 1.4f) * 2.8f, 0f);
                if (stateT >= 1.65f) Destroy(gameObject);
                return;
            }

            if (mudTimer > 0f)
            {
                mudTimer -= Time.deltaTime;
                if (mudTimer <= 0f) ExitMud();
            }

            if (roarTimer > 0f) { roarTimer -= Time.deltaTime; return; }

            if (phase == Phase.TeleportingOut)
            {
                stateT += Time.deltaTime;
                if (tpVortexObj != null) tpVortexObj.transform.Rotate(Vector3.up * (420f * Time.deltaTime), Space.Self);
                if (stateT >= 1.35f)
                {
                    transform.position = tpTargetPos;
                    if (tpVortexObj != null) { Destroy(tpVortexObj); tpVortexObj = null; }
                    SetVisible(true);
                    phase = Phase.Active;
                    L2Debris.Spawn(tpTargetPos + Vector3.up * 0.8f, new Color(0.86f, 0.68f, 0.38f), 0.18f, 5f);
                }
                return;
            }

            // Heal when standing over Quicksand (blocked while Mudded!)
            if (!IsMudded && L5Quicksand.AnyContains(transform.position) && hp < maxHp)
            {
                healTickAcc += Time.deltaTime;
                if (healTickAcc >= 0.45f)
                {
                    healTickAcc = 0f;
                    int healAmt = Mathf.Max(15, Mathf.RoundToInt(maxHp * 0.025f));
                    hp = Mathf.Min(maxHp, hp + healAmt);
                    RefreshHpUi();
                    L2Debris.Spawn(transform.position + Vector3.up * 0.4f, new Color(1f, 0.85f, 0.2f), 0.14f, 3.5f);
                }
            }

            // Walk / Teleport / Sand Wave cooldowns
            float curWalk = IsMudded ? walkSpeed * 0.35f : walkSpeed;
            float stopZ = Level2Arena.LeaderZ + 3.0f;
            if (transform.position.z > stopZ)
                transform.position += Vector3.back * (curWalk * Time.deltaTime);

            if (!IsMudded)
            {
                tpCooldown -= Time.deltaTime;
                if (tpCooldown <= 0f && transform.position.z > Level2Arena.LeaderZ + 5.5f)
                {
                    tpCooldown = 7.5f;
                    StartTeleport();
                    return;
                }
            }

            waveCooldown -= Time.deltaTime;
            if (waveCooldown <= 0f)
            {
                waveCooldown = IsMudded ? 6.0f : 4.2f;
                if (rig != null) rig.Punch();
                float waveZ = transform.position.z - 1.2f;
                L5SandWave.Spawn(new Vector3(transform.position.x, 0f, waveZ), 2.35f, IsMudded ? 4.4f : 6.6f);
            }
        }

        private void StartTeleport()
        {
            phase = Phase.TeleportingOut;
            stateT = 0f;
            SetVisible(false);

            float[] lanes = { -1.80f, 0f, 1.80f };
            float chosenX = lanes[UnityEngine.Random.Range(0, lanes.Length)];
            if (Mathf.Abs(chosenX - transform.position.x) < 0.4f) chosenX = (transform.position.x > 0f) ? -1.80f : 1.80f;
            float targetZ = Mathf.Clamp(transform.position.z + UnityEngine.Random.Range(-1.5f, 2.5f), Level2Arena.LeaderZ + 8.5f, Level2Arena.LeaderZ + 20f);
            if (UnityEngine.Random.value < 0.45f && L5Quicksand.TryPickArenaPatch(Level2Arena.LeaderZ + 5.0f, out Vector3 patchPos))
            {
                chosenX = patchPos.x;
                targetZ = patchPos.z;
            }
            tpTargetPos = new Vector3(chosenX, 0f, targetZ);

            // Spawn spinning sand vortex on ground showing exact destination
            tpVortexObj = new GameObject("L5_TeleportVortex");
            tpVortexObj.transform.position = new Vector3(chosenX, 0.05f, targetZ);
            var ring = Level2Arena.Box(tpVortexObj.transform, "Swirl1", Vector3.zero, new Vector3(2.2f, 0.14f, 0.38f), L5Art.EyeOrange);
            var ring2 = Level2Arena.Box(tpVortexObj.transform, "Swirl2", Vector3.zero, new Vector3(0.38f, 0.14f, 2.2f), L5Art.SandDune);
            L5Art.NoShadow(ring);
            L5Art.NoShadow(ring2);
        }
    }
}
