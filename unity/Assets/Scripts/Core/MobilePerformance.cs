using UnityEngine;

namespace MobControl.Core
{
    /// <summary>
    /// Phone performance (all levels). Runs once before the first scene loads, then keeps an eye on the frame rate.
    ///
    ///  • Render at ~720p instead of the panel's native 1080p–1440p (GPU fill is the main cost on phones).
    ///  • 60 fps target, no vsync wait.
    ///  • No per-pixel point lights: the fire / lava / wreck point lights made every nearby object render once more
    ///    per light (forward rendering). They still tint things as cheap vertex lights.
    ///  • Cheap shadows: hard, low resolution, one cascade, only near the squad.
    ///  • 2-bone skinning, no anisotropic filtering / soft particles / realtime reflection probes.
    ///  • Release builds don't format or print info logs (each Debug.Log with a stack trace costs a lot on phones).
    ///  • Camera: no HDR buffer, no MSAA.
    ///  • ADAPTIVE: if the game still runs under ~48 fps for a few seconds, it steps down once at a time —
    ///    shadows off → 630p → 540p — so weak phones become smooth instead of stuttering.
    /// </summary>
    public static class MobilePerformance
    {
        private const int TARGET_SHORT_SIDE = 720;
        public static bool Active { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Apply()
        {
            if (!Application.isMobilePlatform) return;
            Active = true;

            int w = Screen.width, h = Screen.height;
            SetShortSide(TARGET_SHORT_SIDE);

            Application.targetFrameRate = 60;
            MobControl.Crowd.HordeCrowd.LodDistance = 11f;
            QualitySettings.vSyncCount = 0;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;

            QualitySettings.pixelLightCount = 0;
            QualitySettings.shadows = ShadowQuality.HardOnly;
            QualitySettings.shadowResolution = ShadowResolution.Low;
            QualitySettings.shadowCascades = 1;
            QualitySettings.shadowDistance = 14f;
            QualitySettings.shadowProjection = ShadowProjection.CloseFit;
            QualitySettings.skinWeights = SkinWeights.TwoBones;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
            QualitySettings.softParticles = false;
            QualitySettings.realtimeReflectionProbes = false;
            QualitySettings.antiAliasing = 0;
            QualitySettings.particleRaycastBudget = 16;
            QualitySettings.asyncUploadTimeSlice = 4;
            // half-resolution textures: the wrecks / brute / zombie woman use 2K-4K maps that a 720p screen can't
            // show anyway; halving them cuts GPU memory bandwidth a lot (UI sprites have no mips: unaffected)
            QualitySettings.globalTextureMipmapLimit = 1;

            if (!Debug.isDebugBuild) Debug.unityLogger.filterLogType = LogType.Warning;   // errors/warnings still reported
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            Application.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);

            var go = new GameObject("[AdaptivePerformance]");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<AdaptivePerformance>();

            Debug.Log($"[MobilePerformance] {w}x{h} -> {Screen.width}x{Screen.height} (render), {SystemInfo.graphicsDeviceType}, instancing={SystemInfo.supportsInstancing}");
        }

        private static int s_nativeW, s_nativeH;

        /// <summary>Renders at <paramref name="shortSide"/> pixels on the short screen side (never above native).</summary>
        public static void SetShortSide(int shortSide)
        {
            if (s_nativeW == 0) { s_nativeW = Screen.width; s_nativeH = Screen.height; }
            int nativeShort = Mathf.Min(s_nativeW, s_nativeH);
            if (nativeShort <= shortSide) return;
            float k = shortSide / (float)nativeShort;
            Screen.SetResolution(Mathf.RoundToInt(s_nativeW * k), Mathf.RoundToInt(s_nativeH * k), FullScreenMode.FullScreenWindow);
        }

        /// <summary>Turns on GPU instancing for every material under <paramref name="root"/>: the levels are built from
        /// hundreds of cubes sharing a handful of materials, which then draw in a few batches instead of one call each.</summary>
        public static void EnableInstancing(GameObject root)
        {
            if (root == null || !SystemInfo.supportsInstancing) return;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    EnableInstancing(mats[i]);
            }
        }

        /// <summary>Road scenery (trees, rocks, wrecks, rails, walls): batched, and on phones it casts no shadows
        /// (the shadow pass drew every high-poly wreck a second time). The squad and monsters keep theirs.</summary>
        public static void PrepareScenery(GameObject root)
        {
            EnableInstancing(root);
            if (!Active || root == null) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public static void EnableInstancing(Material m)
        {
            // Standard only: its instancing variant ships with the build. Other shaders can lose theirs to variant
            // stripping, and then the object draws nothing on the phone.
            if (m != null && !m.enableInstancing && SystemInfo.supportsInstancing && m.shader != null && m.shader.name == "Standard")
                m.enableInstancing = true;
        }
    }

    /// <summary>Watches the real frame rate during play and lowers quality one step at a time when it stays low.</summary>
    public class AdaptivePerformance : MonoBehaviour
    {
        private const float LOW_FPS = 48f;
        private const float WINDOW = 2.5f;      // seconds averaged
        private const float SETTLE = 5f;        // after a change (or start) wait this long before judging again

        private int step;                        // 0 = full, 1 = no shadows, 2 = 630p, 3 = 540p
        private float windowT, settleT = SETTLE, camCheckT;
        private int frames;

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            camCheckT -= dt;
            if (camCheckT <= 0f)
            {
                camCheckT = 1f;
                var cam = Camera.main;
                if (cam != null && (cam.allowHDR || cam.allowMSAA)) { cam.allowHDR = false; cam.allowMSAA = false; }
            }

            if (step >= 3) return;
            // paused / menus / loading hitches don't count
            if (Time.timeScale < 0.01f || dt > 0.25f) { windowT = 0f; frames = 0; return; }
            if (settleT > 0f) { settleT -= dt; return; }

            windowT += dt;
            frames++;
            if (windowT < WINDOW) return;
            float fps = frames / windowT;
            windowT = 0f;
            frames = 0;
            if (fps >= LOW_FPS) return;

            step++;
            settleT = SETTLE;
            switch (step)
            {
                case 1: QualitySettings.shadows = ShadowQuality.Disable; MobControl.Crowd.HordeCrowd.LodDistance = 7f; break;
                case 2: MobilePerformance.SetShortSide(630); break;
                case 3: MobilePerformance.SetShortSide(540); break;
            }
            Debug.LogWarning($"[AdaptivePerformance] {fps:F0} fps -> quality step {step}");
        }
    }
}
