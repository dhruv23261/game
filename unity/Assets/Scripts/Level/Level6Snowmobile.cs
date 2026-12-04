using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MobControl.Level
{
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  LEVEL 6 INTRO — SNOW JET SKIS. The squad races in on snow jet skis, launches off a snow ramp, bails
    //  out with a flip and lands guns up; the empty jet skis fly on and crash into the roadside snowbanks —
    //  and that crash sets off the avalanche. Driven by ZombieRoadWaveSpawner.L6SnowmobileDrop (cinematic).
    //  Meshy models Resources/Level6/JetSkiA + JetSkiB (primitive snowmobile fallback). Faces +Z.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class L6Snowmobile
    {
        // Meshy jet ski: models + how they sit (tuned to the generated meshes)
        private static readonly string[] MODELS = { "JetSkiA", "JetSkiB" };
        private const float MODEL_LENGTH = 2.5f;      // nose to tail, metres
        // Meshy OBJs point their nose down -X; Unity's OBJ import mirrors X, so the nose is +X → turn -90 to face +Z
        private const float MODEL_YAW = -90f;
        // seat top (rider's feet) per model at MODEL_LENGTH: A = red jet ski on skis + track (taller), B = orange on long skis
        private static readonly float[] MODEL_SEAT_Y = { 0.86f, 0.66f };
        private static readonly float[] MODEL_SEAT_Z = { -0.25f, -0.15f };
        private const float PRIM_SEAT_Y = 0.86f, PRIM_SEAT_Z = -0.15f;
        private static bool s_usedModel;

        /// <summary>Rider feet height / position on the seat of jet ski number <paramref name="i"/>.</summary>
        public static float SeatY(int i) => s_usedModel ? MODEL_SEAT_Y[i % MODELS.Length] : PRIM_SEAT_Y;
        public static float SeatZ(int i) => s_usedModel ? MODEL_SEAT_Z[i % MODELS.Length] : PRIM_SEAT_Z;

        private static readonly Color[] BODY = {
            new Color(0.92f, 0.16f, 0.12f), new Color(1f, 0.55f, 0.08f), new Color(0.12f, 0.5f, 0.95f), new Color(0.98f, 0.82f, 0.1f) };
        private static readonly Material[] s_body = new Material[BODY.Length];
        private static Material s_dark, s_chrome, s_light, s_glass;
        private static readonly List<GameObject> s_all = new List<GameObject>();

        public static Color BodyColor(int i) => s_usedModel ? BODY[i % MODELS.Length] : BODY[((i % BODY.Length) + BODY.Length) % BODY.Length];

        private static Material Body(int i)
        {
            i = ((i % BODY.Length) + BODY.Length) % BODY.Length;
            return s_body[i] != null ? s_body[i] : (s_body[i] = Level2Arena.Lit("M_L6_Sled" + i, BODY[i], 0.55f, 0.15f));
        }
        private static Material Dark => s_dark != null ? s_dark : (s_dark = Level2Arena.Lit("M_L6_SledDark", new Color(0.1f, 0.1f, 0.12f), 0.3f, 0.2f));
        private static Material Chrome => s_chrome != null ? s_chrome : (s_chrome = Level2Arena.Lit("M_L6_SledChrome", new Color(0.7f, 0.74f, 0.8f), 0.8f, 0.7f));
        private static Material LampMat => s_light != null ? s_light : (s_light = Level2Arena.Unlit("M_L6_SledLight", new Color(1f, 0.97f, 0.8f)));
        private static Material Glass => s_glass != null ? s_glass : (s_glass = Level2Arena.Unlit("M_L6_SledGlass", new Color(0.6f, 0.85f, 1f, 0.45f)));

        /// <summary>A snowmobile in world space (destroyed by ClearAll unless it was parented to the course).</summary>
        public static Transform Build(Vector3 worldPos, int colorIndex)
        {
            var root = new GameObject("L6_Snowmobile");
            root.transform.position = worldPos;
            Transform t = root.transform;
            s_all.Add(root);
            if (L6Art.Place(MODELS[colorIndex % MODELS.Length], t, Vector3.zero, MODEL_LENGTH, MODEL_YAW, true) != null)
            {
                s_usedModel = true;
                return t;
            }
            s_usedModel = false;
            Material body = Body(colorIndex);

            L5Art.Prim(PrimitiveType.Cube, t, "Track", new Vector3(0f, 0.26f, -0.4f), new Vector3(0.62f, 0.32f, 1.35f), Dark);
            L5Art.Prim(PrimitiveType.Cube, t, "Body", new Vector3(0f, 0.56f, 0.1f), new Vector3(0.92f, 0.4f, 1.55f), body);
            L5Art.Prim(PrimitiveType.Cube, t, "Nose", new Vector3(0f, 0.6f, 0.98f), new Vector3(0.86f, 0.3f, 0.62f), body, Quaternion.Euler(22f, 0f, 0f));
            L5Art.Prim(PrimitiveType.Cube, t, "Stripe", new Vector3(0f, 0.77f, 0.15f), new Vector3(0.94f, 0.06f, 1.2f), Chrome);
            L5Art.Prim(PrimitiveType.Cube, t, "Seat", new Vector3(0f, 0.8f, -0.42f), new Vector3(0.5f, 0.16f, 1.0f), Dark);
            L5Art.Prim(PrimitiveType.Cube, t, "Shield", new Vector3(0f, 0.98f, 0.62f), new Vector3(0.72f, 0.4f, 0.04f), Glass, Quaternion.Euler(-28f, 0f, 0f));
            L5Art.Prim(PrimitiveType.Cylinder, t, "Bar", new Vector3(0f, 0.98f, 0.38f), new Vector3(0.05f, 0.38f, 0.05f), Chrome, Quaternion.Euler(0f, 0f, 90f));
            L5Art.Prim(PrimitiveType.Sphere, t, "Lamp", new Vector3(0f, 0.68f, 1.24f), new Vector3(0.26f, 0.16f, 0.1f), LampMat);
            for (int s = -1; s <= 1; s += 2)
            {
                L5Art.Prim(PrimitiveType.Cube, t, "Ski", new Vector3(s * 0.42f, 0.04f, 0.78f), new Vector3(0.13f, 0.05f, 1.25f), Chrome);
                L5Art.Prim(PrimitiveType.Cube, t, "SkiTip", new Vector3(s * 0.42f, 0.13f, 1.47f), new Vector3(0.13f, 0.05f, 0.3f), Chrome, Quaternion.Euler(-40f, 0f, 0f));
                L5Art.Prim(PrimitiveType.Cylinder, t, "Strut", new Vector3(s * 0.42f, 0.24f, 0.78f), new Vector3(0.06f, 0.2f, 0.06f), Dark);
            }
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                r.receiveShadows = false;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            return t;
        }

        /// <summary>A heap of snow on the roadside: what the empty sleds crash into.</summary>
        public static void Snowbank(Transform parent, Vector3 localPos, float size)
        {
            var root = new GameObject("L6_Snowbank").transform;
            root.SetParent(parent, false);
            root.localPosition = localPos;
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Sphere, root, "Heap", new Vector3(0f, 0f, 0f), new Vector3(2.6f, 1.5f, 3.2f) * size, L6Art.SnowBright));
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Sphere, root, "Heap2", new Vector3(0.5f, 0f, 1.1f) * size, new Vector3(1.8f, 1.1f, 1.9f) * size, L6Art.Snow));
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Sphere, root, "Heap3", new Vector3(-0.4f, 0f, -1.2f) * size, new Vector3(1.6f, 0.9f, 1.7f) * size, L6Art.SnowBright));
        }

        /// <summary>The snow ramp the sleds launch from (top edge = the lip at localPos, rising toward +Z).</summary>
        public static void Ramp(Transform parent, Vector3 lipLocal, float width, float height, float length)
        {
            var root = new GameObject("L6_SledRamp").transform;
            root.SetParent(parent, false);
            root.localPosition = lipLocal;
            float ang = Mathf.Atan2(height, length) * Mathf.Rad2Deg;
            float slope = Mathf.Sqrt(height * height + length * length);
            // a thick slab tilted so its top face runs from the ground (back) up to the lip
            var slab = L5Art.Prim(PrimitiveType.Cube, root, "Slope", new Vector3(0f, height * 0.5f - 0.3f, -length * 0.5f),
                                  new Vector3(width, 0.6f, slope), L6Art.SnowBright, Quaternion.Euler(-ang, 0f, 0f));
            L5Art.NoShadow(slab);
            for (int s = -1; s <= 1; s += 2)
                L5Art.NoShadow(L5Art.Prim(PrimitiveType.Sphere, root, "Side", new Vector3(s * (width * 0.5f + 0.2f), 0f, -length * 0.45f),
                                          new Vector3(0.9f, height * 1.6f, length * 1.1f), L6Art.Snow));
        }

        // ── cinematic camera: SmoothCameraFollow is switched off while the intro flies the camera ──
        private static MobControl.Core.SmoothCameraFollow s_follow;
        private static Camera s_cam;
        private static Vector3 s_camPos;
        private static Quaternion s_camRot;
        private static float s_camFov;

        public static void TakeCamera(Camera cam, MobControl.Core.SmoothCameraFollow follow)
        {
            if (cam == null) return;
            s_cam = cam;
            s_camPos = cam.transform.position;
            s_camRot = cam.transform.rotation;
            s_camFov = cam.fieldOfView;
            if (follow != null && follow.enabled) { follow.enabled = false; s_follow = follow; }
        }

        public static void ReleaseCamera()
        {
            if (s_follow != null) { s_follow.enabled = true; s_follow = null; }
            s_cam = null;
        }

        // ── cinema bars (black letterbox top + bottom), 0 = gone, 1 = in ──
        private static GameObject s_barsRoot;
        private static RectTransform s_barTop, s_barBottom;
        private static UnityEngine.UI.Image s_fade;
        private static float s_barsK, s_fadeA;

        /// <summary>User: intros play FULL SCREEN — no black letterbox bars. Kept as a no-op so every intro still calls it.</summary>
        public static void CinemaBars(float k)
        {
            s_barsK = 0f;
            RefreshOverlay();
        }

        /// <summary>Full-screen black (0 = clear, 1 = black): cuts between a far-away intro shot and the gameplay view.</summary>
        public static void Fade(float a)
        {
            s_fadeA = a;
            RefreshOverlay();
        }

        private static void RefreshOverlay()
        {
            if (s_barsK <= 0.001f && s_fadeA <= 0.001f)
            {
                if (s_barsRoot != null) s_barsRoot.SetActive(false);
                return;
            }
            if (s_barsRoot == null)
            {
                s_barsRoot = new GameObject("L6_CinemaBars");
                var canvas = s_barsRoot.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 450;
                s_barTop = Bar("Top", 1f);
                s_barBottom = Bar("Bottom", 0f);
                var f = Bar("Fade", 0f);
                f.anchorMin = Vector2.zero; f.anchorMax = Vector2.one;
                s_fade = f.GetComponent<UnityEngine.UI.Image>();
            }
            s_barsRoot.SetActive(true);
            float h = 0.11f * Mathf.SmoothStep(0f, 1f, s_barsK);         // share of screen height per bar
            s_barTop.anchorMin = new Vector2(0f, 1f - h); s_barTop.anchorMax = Vector2.one;
            s_barBottom.anchorMin = Vector2.zero; s_barBottom.anchorMax = new Vector2(1f, h);
            s_fade.color = new Color(0f, 0f, 0f, Mathf.Clamp01(s_fadeA));
            s_fade.enabled = s_fadeA > 0.001f;   // a clear full-screen image still costs a full-screen draw
        }

        private static RectTransform Bar(string name, float y)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(s_barsRoot.transform, false);
            var img = go.AddComponent<UnityEngine.UI.Image>();
            img.color = Color.black;
            img.raycastTarget = false;
            var rt = (RectTransform)go.transform;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        /// <summary>Everything the intro took is given back (also when it is cut short by a restart / leaving the level).</summary>
        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Object.Destroy(s_all[i]);
            s_all.Clear();
            if (s_cam != null) { s_cam.transform.position = s_camPos; s_cam.transform.rotation = s_camRot; s_cam.fieldOfView = s_camFov; }
            ReleaseCamera();
            if (s_barsRoot != null) Object.Destroy(s_barsRoot);
            s_barsRoot = null;
            s_barsK = s_fadeA = 0f;
            MobControl.UI.ZombieRunnerUIManager.IntroPlaying = false;
        }
    }
}
