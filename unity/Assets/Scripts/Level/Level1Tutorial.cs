using UnityEngine;
using UnityEngine.UI;
using TMPro;
using MobControl.Combat;
using MobControl.UI;

namespace MobControl.Level
{
    /// <summary>
    /// Light first-play guide for Level 1 (only until it has been completed once). It never stops or slows the game,
    /// it only points: a bouncing arrow over the first barrel ("BREAK IT!"), then over the first "+1" gates
    /// ("+1 = MORE SOLDIERS!"). If the squad is off to the side, a second arrow next to the squad shows which way
    /// to swipe. Each hint disappears as soon as the player does it (or after a few seconds).
    /// The "swipe left / right to start" prompt is the existing one in ZombieRunnerUIManager.
    /// </summary>
    public class Level1Tutorial : MonoBehaviour
    {
        private const string PREF_DONE = "L1_TUTORIAL_DONE";
        private const float PHASE_MAX_SHOWN = 12f;   // a hint the player ignores goes away on its own
        private const float MAX_TARGET_DIST = 16f;   // only point at things already close enough to see

        private static Level1Tutorial s_inst;

        private enum Phase { Barrel, Gain, Done }
        private Phase phase;
        private float phaseShown;
        private Level1Barrel barrel;
        private int gainBaseline = -1;

        private Canvas canvas;
        private CanvasGroup group;
        private RectTransform arrow, sideArrow, labelRt;
        private TextMeshProUGUI label;
        private float alpha;

        private static Sprite s_arrowSprite;
        private static TMP_FontAsset s_font;

        /// <summary>Level 1 started: show the guide unless it was already completed.</summary>
        public static void Begin()
        {
            Stop();
            if (PlayerPrefs.GetInt(PREF_DONE, 0) != 0) return;
            s_inst = new GameObject("Level1_Tutorial").AddComponent<Level1Tutorial>();
        }

        /// <summary>Any other level: remove the guide.</summary>
        public static void Stop()
        {
            if (s_inst != null) Destroy(s_inst.gameObject);
            s_inst = null;
        }

        private void OnDestroy() { if (s_inst == this) s_inst = null; }

        private void Awake()
        {
            BuildUI();
            phase = Phase.Barrel;
        }

        private void Update()
        {
            var ui = ZombieRunnerUIManager.Instance;
            var leader = PlayerRunnerController.Instance;
            bool live = ui != null && leader != null && PowerStripManager.IsActive &&
                        ui.CurrentState == ZombieRunnerUIManager.ScreenState.Gameplay &&
                        !ui.IsModalOpen && !ui.IsWaitingForFirstSwipe && !leader.IsWaitingToStart && !leader.IsDead;

            bool show = false;
            Vector3 target = Vector3.zero;
            float targetHalfW = 0.5f;

            if (live)
            {
                Vector3 lp = leader.transform.position;
                if (phase == Phase.Barrel)
                {
                    if (barrel == null) barrel = Level1Barrel.NearestAhead(lp.z);
                    if (barrel == null || barrel.IsBroken) NextPhase();
                    else if (barrel.transform.position.z - lp.z < MAX_TARGET_DIST)
                    {
                        show = true;
                        target = barrel.transform.position + Vector3.up * 1.1f;
                        targetHalfW = barrel.Length * 0.5f;
                        label.text = "BREAK IT!";
                    }
                }
                if (phase == Phase.Gain)
                {
                    var ps = PowerStripManager.Instance;
                    if (gainBaseline < 0) gainBaseline = ps.GainsCollected;
                    if (ps.GainsCollected > gainBaseline) NextPhase();
                    else if (ps.TryGetNextGainTile(lp, out Vector3 tp, out float hw) && tp.z - lp.z < MAX_TARGET_DIST)
                    {
                        show = true;
                        target = tp + Vector3.up * 1.3f;
                        targetHalfW = hw;
                        label.text = "+1 = MORE SOLDIERS!";
                    }
                }

                if (show)
                {
                    phaseShown += Time.deltaTime;
                    if (phaseShown > PHASE_MAX_SHOWN) { NextPhase(); show = false; }
                }

                if (show) show = PlaceArrows(target, targetHalfW, lp);
            }

            alpha = Mathf.MoveTowards(alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 5f);
            group.alpha = alpha;

            if (phase == Phase.Done && alpha <= 0f) Destroy(gameObject);
        }

        private void NextPhase()
        {
            phaseShown = 0f;
            if (phase == Phase.Barrel) { phase = Phase.Gain; gainBaseline = -1; }
            else if (phase == Phase.Gain)
            {
                phase = Phase.Done;
                PlayerPrefs.SetInt(PREF_DONE, 1);
                PlayerPrefs.Save();
            }
        }

        /// <summary>Arrow bouncing over the target; side arrow by the squad when it is not lined up.</summary>
        private bool PlaceArrows(Vector3 target, float halfW, Vector3 leaderPos)
        {
            Camera cam = Camera.main;
            if (cam == null) return false;
            Vector3 sp = cam.WorldToScreenPoint(target);
            if (sp.z <= 0f) return false;

            float k = canvas.scaleFactor;
            float t = Time.unscaledTime;
            float bob = (24f + Mathf.Sin(t * 6f) * 14f) * k;
            arrow.position = new Vector3(sp.x, sp.y + bob + arrow.sizeDelta.y * 0.5f * k, 0f);
            labelRt.position = new Vector3(sp.x, sp.y + bob + (arrow.sizeDelta.y + 40f) * k, 0f);

            float dx = target.x - leaderPos.x;
            bool offLine = Mathf.Abs(dx) > halfW + 0.25f;
            sideArrow.gameObject.SetActive(offLine);
            if (offLine)
            {
                float dir = Mathf.Sign(dx);
                Vector3 lsp = cam.WorldToScreenPoint(leaderPos + Vector3.up * 0.8f);
                float push = (110f + Mathf.Sin(t * 7f) * 18f) * k;
                sideArrow.position = new Vector3(lsp.x + dir * push, lsp.y, 0f);
                sideArrow.localRotation = Quaternion.Euler(0f, 0f, dir > 0f ? 90f : -90f);   // sprite points down
            }
            return true;
        }

        // ───────────────────────── UI ─────────────────────────

        private void BuildUI()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;
            group = gameObject.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            group.alpha = 0f;

            arrow = MakeArrow("Arrow", new Vector2(130f, 160f));
            sideArrow = MakeArrow("SideArrow", new Vector2(90f, 110f));
            sideArrow.gameObject.SetActive(false);

            var lgo = new GameObject("Label");
            lgo.transform.SetParent(transform, false);
            label = lgo.AddComponent<TextMeshProUGUI>();
            label.enabled = false;
            if (s_font == null)
                s_font = Resources.Load<TMP_FontAsset>("Fonts & Materials/Fredoka-Bold SDF") ?? Resources.Load<TMP_FontAsset>("Fredoka-Bold SDF");
            if (s_font != null) label.font = s_font;
            label.fontSize = 54f;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.raycastTarget = false;
            label.outlineWidth = 0.22f;
            label.outlineColor = new Color32(20, 30, 60, 255);
            label.text = "";
            label.enabled = true;
            labelRt = label.rectTransform;
            labelRt.sizeDelta = new Vector2(900f, 80f);
        }

        private RectTransform MakeArrow(string name, Vector2 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var img = go.AddComponent<Image>();
            img.sprite = ArrowSprite();
            img.color = new Color(1f, 1f, 1f, 0.8f);   // soft translucent white, like a hint not a wall
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.sizeDelta = size;
            return rt;
        }

        /// <summary>Downward arrow drawn in code (no texture asset, UI shader is never stripped).</summary>
        private static Sprite ArrowSprite()
        {
            if (s_arrowSprite != null) return s_arrowSprite;
            const int W = 128, H = 160, HEAD = 76;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var px = new Color32[W * H];
            const float cx = (W - 1) * 0.5f;
            for (int y = 0; y < H; y++)
            {
                // y = 0 is the bottom (the arrow tip)
                float half = y < HEAD ? (W * 0.5f - 2f) * (y / (float)HEAD) : (y < H - 4 ? 22f : 0f);
                for (int x = 0; x < W; x++)
                {
                    float a = Mathf.Clamp01(half - Mathf.Abs(x - cx) + 0.5f);
                    // darker rim so it reads on bright roads
                    float rim = Mathf.Clamp01(half - Mathf.Abs(x - cx) - 5f);
                    byte c = (byte)Mathf.Lerp(120f, 255f, rim);
                    px[y * W + x] = new Color32(c, c, c, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            s_arrowSprite = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
            return s_arrowSprite;
        }
    }
}
