using UnityEngine;
using UnityEngine.UI;

namespace MobControl.Crowd
{
    /// <summary>
    /// Red screen-edge flash when an enemy gets into the team's base (Level 1). Stronger when no soldiers were
    /// left to take the hit and the leader himself got hurt. One overlay canvas, built on first use.
    /// </summary>
    public class BaseBreachFlash : MonoBehaviour
    {
        private static BaseBreachFlash s_instance;
        private Image img;
        private float alpha;

        public static void Pulse(float strength)
        {
            if (s_instance == null) Build();
            if (s_instance == null) return;
            s_instance.alpha = Mathf.Max(s_instance.alpha, Mathf.Clamp01(strength));
        }

        private static void Build()
        {
            var go = new GameObject("L1_BaseBreachFlash");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 900;
            s_instance = go.AddComponent<BaseBreachFlash>();

            var imgGo = new GameObject("Edge");
            imgGo.transform.SetParent(go.transform, false);
            var rt = imgGo.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            s_instance.img = imgGo.AddComponent<Image>();
            s_instance.img.sprite = Sprite.Create(EdgeTexture(), new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f));
            s_instance.img.raycastTarget = false;
            s_instance.img.color = new Color(1f, 0f, 0f, 0f);
        }

        /// <summary>Transparent centre, red towards the edges (a vignette).</summary>
        private static Texture2D EdgeTexture()
        {
            const int N = 64;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "L1_BreachEdge" };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = Mathf.Abs(x - (N - 1) * 0.5f) / ((N - 1) * 0.5f);
                    float dy = Mathf.Abs(y - (N - 1) * 0.5f) / ((N - 1) * 0.5f);
                    float d = Mathf.Max(dx, dy);
                    byte a = (byte)(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, d)) * 255f);
                    px[y * N + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        private void Update()
        {
            if (img == null) return;
            alpha = Mathf.MoveTowards(alpha, 0f, Time.unscaledDeltaTime * 1.6f);
            img.color = new Color(1f, 0.05f, 0.05f, alpha);
            img.enabled = alpha > 0.005f;
        }

        private void OnDestroy() { if (s_instance == this) s_instance = null; }
    }
}
