using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace MobControl.UI
{
    /// <summary>
    /// Static picture shown the instant a level is launched (map Play, Replay, Next, Restart), so the road, props and
    /// monsters being built never pop in front of the player. Once the level is set up and has rendered a few frames
    /// the picture fades away and the live level is underneath.
    ///
    /// The picture is a snapshot of that same level: the first time a level sits on its "swipe to start" screen the
    /// game saves a screenshot of it (persistentDataPath), and every later launch shows that image — so the fade is
    /// from a photo of the level to the level itself. Until a snapshot exists the splash banner is used.
    /// Persists across scene reloads (DontDestroyOnLoad), so Replay / Next stay covered through the reload.
    /// </summary>
    public class LevelCover : MonoBehaviour
    {
        private const float MIN_SHOWN = 0.55f;        // never just flash
        private const int READY_FRAMES = 4;           // rendered frames after set-up before revealing
        private const float FADE = 0.4f;
        private const float FAILSAFE = 15f;           // never stuck covering the game
        private const float SNAPSHOT_DELAY = 0.8f;    // idle on the swipe screen this long before the photo
        private const string PREF_VER = "LevelCoverVer_";

        public static readonly bool Enabled = false;   // switched off (user): no splash when a level opens
        private static LevelCover s_inst;
        public static bool IsUp => s_inst != null && s_inst.up;

        private Canvas canvas;
        private CanvasGroup group;
        private Image bg, picture;
        private AspectRatioFitter fitter;
        private TextMeshProUGUI title;
        private bool up;
        private int level;
        private float shownAt;
        private Coroutine revealRoutine;

        private int snapshotLevel = -1;   // level waiting for its photo (this run)
        private float idleOnSwipe;
        private readonly Dictionary<int, Sprite> cache = new Dictionary<int, Sprite>();

        private static LevelCover Ensure()
        {
            if (s_inst != null) return s_inst;
            var go = new GameObject("[LevelCover]");
            DontDestroyOnLoad(go);
            s_inst = go.AddComponent<LevelCover>();
            return s_inst;
        }

        /// <summary>Cover the screen right now with the picture of <paramref name="levelNumber"/>.</summary>
        public static void Show(int levelNumber)
        {
            // user: no cover / splash picture on any level — levels open straight onto the live, already-built scene
            if (!Enabled) return;
            var c = Ensure();
            if (c.up && c.level == levelNumber && c.revealRoutine == null) return;   // already covering (reload)
            if (c.revealRoutine != null) { c.StopCoroutine(c.revealRoutine); c.revealRoutine = null; }
            c.level = levelNumber;
            c.up = true;
            c.shownAt = Time.unscaledTime;
            c.ApplyPicture(levelNumber);
            c.group.alpha = 1f;
            c.group.blocksRaycasts = true;
            c.canvas.enabled = true;
        }

        /// <summary>The level is built: reveal it once it has rendered a few frames.</summary>
        public static void LevelReady(int levelNumber)
        {
            if (!Enabled) return;
            var c = Ensure();
            c.snapshotLevel = c.NeedsSnapshot(levelNumber) ? levelNumber : -1;
            c.idleOnSwipe = 0f;
            if (!c.up) return;
            if (c.revealRoutine != null) c.StopCoroutine(c.revealRoutine);
            c.revealRoutine = c.StartCoroutine(c.Reveal());
        }

        /// <summary>Drop the cover immediately (left gameplay some other way).</summary>
        public static void HideNow()
        {
            if (s_inst == null) return;
            if (s_inst.revealRoutine != null) { s_inst.StopCoroutine(s_inst.revealRoutine); s_inst.revealRoutine = null; }
            s_inst.SetHidden();
        }

        private void Awake()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 2000;   // above the main UI canvas (999)
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();   // swallows taps while covering
            group = gameObject.AddComponent<CanvasGroup>();

            bg = NewImage("Bg", transform);
            bg.color = new Color(0.04f, 0.05f, 0.09f, 1f);
            Stretch(bg.rectTransform);

            picture = NewImage("Picture", transform);
            Stretch(picture.rectTransform);
            fitter = picture.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;   // fill the screen, crop the rest

            var tgo = new GameObject("Title");
            tgo.transform.SetParent(transform, false);
            title = tgo.AddComponent<TextMeshProUGUI>();
            title.enabled = false;
            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/Fredoka-Bold SDF") ?? Resources.Load<TMP_FontAsset>("Fredoka-Bold SDF");
            if (font != null) title.font = font;
            title.fontSize = 96f;
            title.alignment = TextAlignmentOptions.Center;
            title.color = Color.white;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.outlineWidth = 0.22f;
            title.outlineColor = new Color32(15, 20, 45, 255);
            title.raycastTarget = false;
            title.enabled = true;
            var trt = title.rectTransform;
            trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 0.2f);
            trt.sizeDelta = new Vector2(1000f, 140f);

            SetHidden();
        }

        private void OnDestroy() { if (s_inst == this) s_inst = null; }

        private void ApplyPicture(int levelNumber)
        {
            Sprite s = LoadSnapshot(levelNumber);
            bool isSnapshot = s != null;
            if (s == null) s = Resources.Load<Sprite>("ZombieSplashBanner");
            if (s == null)
            {
                var t = Resources.Load<Texture2D>("ZombieSplashBanner");
                if (t != null) s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f));
            }
            picture.sprite = s;
            picture.enabled = s != null;
            if (s != null) fitter.aspectRatio = s.rect.width / Mathf.Max(1f, s.rect.height);
            // the snapshot already shows the level's HUD title; the banner gets a plain "LEVEL N"
            title.gameObject.SetActive(!isSnapshot);
            title.text = levelNumber == 8 ? "BOSS" : "LEVEL " + levelNumber;
        }

        private IEnumerator Reveal()
        {
            for (int i = 0; i < READY_FRAMES; i++) yield return null;
            while (Time.unscaledTime - shownAt < MIN_SHOWN) yield return null;
            float t = 0f;
            while (t < FADE)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / FADE);
                group.alpha = 1f - k * k * (3f - 2f * k);
                yield return null;
            }
            revealRoutine = null;
            SetHidden();
        }

        private void SetHidden()
        {
            up = false;
            group.alpha = 0f;
            group.blocksRaycasts = false;
            canvas.enabled = false;
        }

        private void Update()
        {
            // a launch that never reported ready (error / left the level): don't hide the game forever
            if (up && revealRoutine == null && Time.unscaledTime - shownAt > FAILSAFE)
                revealRoutine = StartCoroutine(Reveal());

            // photograph the level the first time it sits idle on its swipe-to-start screen
            if (snapshotLevel < 0 || up) return;
            var ui = ZombieRunnerUIManager.Instance;
            if (ui == null || ui.CurrentState != ZombieRunnerUIManager.ScreenState.Gameplay || !ui.IsWaitingForFirstSwipe || ui.IsModalOpen)
            {
                if (ui == null || ui.CurrentState != ZombieRunnerUIManager.ScreenState.Gameplay || !ui.IsWaitingForFirstSwipe)
                    snapshotLevel = -1;   // run started / left: try again on the next launch
                idleOnSwipe = 0f;
                return;
            }
            idleOnSwipe += Time.unscaledDeltaTime;
            if (idleOnSwipe >= SNAPSHOT_DELAY)
            {
                int lvl = snapshotLevel;
                snapshotLevel = -1;
                StartCoroutine(TakeSnapshot(lvl));
            }
        }

        // ───────────────────────── snapshots ─────────────────────────

        private static string SnapshotPath(int levelNumber) =>
            Path.Combine(Application.persistentDataPath, "level_cover_" + levelNumber + ".jpg");

        /// <summary>Saved for this app version and this screen size? (new builds re-photograph, art may have changed)</summary>
        private static string SnapshotKey() => Application.version + "_" + Screen.width + "x" + Screen.height;

        private bool NeedsSnapshot(int levelNumber) =>
            PlayerPrefs.GetString(PREF_VER + levelNumber, "") != SnapshotKey() || !File.Exists(SnapshotPath(levelNumber));

        private Sprite LoadSnapshot(int levelNumber)
        {
            if (NeedsSnapshot(levelNumber)) return null;
            if (cache.TryGetValue(levelNumber, out Sprite s) && s != null) return s;
            try
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGB24, false);
                if (!tex.LoadImage(File.ReadAllBytes(SnapshotPath(levelNumber)), true)) { Destroy(tex); return null; }
                s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
                cache[levelNumber] = s;
                return s;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[LevelCover] snapshot load failed: " + e.Message);
                return null;
            }
        }

        private IEnumerator TakeSnapshot(int levelNumber)
        {
            yield return new WaitForEndOfFrame();
            var ui = ZombieRunnerUIManager.Instance;
            if (up || ui == null || !ui.IsWaitingForFirstSwipe) yield break;   // the run started meanwhile
            Texture2D tex = null;
            try
            {
                // read the finished frame (the ScreenCapture module is not included in this project)
                tex = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0, false);
                tex.Apply(false, false);
                File.WriteAllBytes(SnapshotPath(levelNumber), tex.EncodeToJPG(80));
                PlayerPrefs.SetString(PREF_VER + levelNumber, SnapshotKey());
                PlayerPrefs.Save();
                tex.Apply(false, true);   // keep it (GPU only) as this session's cover
                if (cache.TryGetValue(levelNumber, out Sprite old) && old != null) { Destroy(old.texture); Destroy(old); }
                cache[levelNumber] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[LevelCover] snapshot failed: " + e.Message);
                if (tex != null) Destroy(tex);
            }
        }

        // ───────────────────────── helpers ─────────────────────────

        private static Image NewImage(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.raycastTarget = true;
            return img;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
