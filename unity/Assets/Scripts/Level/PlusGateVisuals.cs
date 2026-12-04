using UnityEngine;
using TMPro;

namespace MobControl.Level
{
    /// <summary>
    /// Mob-Control-style "+N" gate for the Level 1 power lane, built to match the reference ad:
    /// a glossy translucent blue (orange for big values) rounded panel with a thick white frame, standing between
    /// two grey metal posts with blue brackets, and a big white "+N" with a dark outline.
    ///
    /// The panel art is generated once at runtime (anti-aliased signed-distance rounded rectangle, gradient,
    /// gloss band) so it stays crisp at any resolution without new texture assets. Unlit, double-sided
    /// (Sprites/Default, always included in builds) so the sunset light can't wash the colours out.
    /// </summary>
    public static class PlusGateVisuals
    {
        public const float PANEL_W = 1.04f;
        public const float PANEL_H = 0.66f;
        public const float PANEL_BOTTOM = 0.16f;
        public const float LEAN_DEG = 12f;     // leans back toward the high chase camera

        public sealed class Parts
        {
            public Transform root;
            public Transform pivot;            // panel hinge (bottom edge): the panel falls back through it on pickup
            public Renderer panel;
            public TextMeshPro label;
        }

        private static Material s_blue, s_orange, s_blueWide, s_orangeWide, s_red, s_redWide, s_post, s_bracketBlue, s_bracketOrange, s_bracketRed;
        private static TMP_FontAsset s_font;
        private static Material s_standardBase;

        public static Parts Build(Transform parent, Vector3 localPos, int value, float width = PANEL_W)
        {
            EnsureAssets();
            bool big = value >= 5 || (value > 0 && width > PANEL_W * 1.5f);   // full-lane banner gates are GOLDEN (ad)
            bool minus = value < 0;   // red "-N" gate: costs soldiers
            bool wide = width > PANEL_W * 1.5f;
            float W = width;
            float H = wide ? PANEL_H * 1.45f : PANEL_H;   // the full-lane "+4" gate of the ad is a big banner

            var root = new GameObject(minus ? $"PowerTile_{value}" : $"PowerTile_+{value}").transform;
            root.SetParent(parent, false);
            root.localPosition = localPos;

            // Posts (grey metal) with brackets holding the panel
            float postX = W * 0.5f + 0.035f;
            float postH = PANEL_BOTTOM + H + 0.06f;
            for (int s = -1; s <= 1; s += 2)
            {
                Box(root, "Post", new Vector3(s * postX, postH * 0.5f, 0.02f), new Vector3(0.07f, postH, 0.07f), s_post);
                Box(root, "Foot", new Vector3(s * postX, 0.02f, 0.02f), new Vector3(0.16f, 0.04f, 0.2f), s_post);
                Box(root, "Bracket", new Vector3(s * (postX - 0.02f), PANEL_BOTTOM + H * 0.5f, 0.0f),
                    new Vector3(0.11f, H * 0.55f, 0.06f), minus ? s_bracketRed : (big ? s_bracketOrange : s_bracketBlue));
            }

            // Panel on a hinge at its bottom edge
            var pivot = new GameObject("Hinge").transform;
            pivot.SetParent(root, false);
            pivot.localPosition = new Vector3(0f, PANEL_BOTTOM, 0f);
            pivot.localRotation = Quaternion.Euler(LEAN_DEG, 0f, 0f);

            var panelGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            panelGo.name = "Panel";
            Object.Destroy(panelGo.GetComponent<Collider>());
            panelGo.transform.SetParent(pivot, false);
            panelGo.transform.localPosition = new Vector3(0f, H * 0.5f, 0f);
            panelGo.transform.localScale = new Vector3(W, H, 1f);
            var pr = panelGo.GetComponent<MeshRenderer>();
            pr.sharedMaterial = minus ? (wide ? s_redWide : s_red) : wide ? (big ? s_orangeWide : s_blueWide) : (big ? s_orange : s_blue);
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;

            // "+N": auto-sized into a fixed world rect → always big and sharp
            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(pivot, false);
            labelGo.transform.localPosition = new Vector3(0f, H * 0.5f, -0.02f);
            var tmp = labelGo.AddComponent<TextMeshPro>();
            if (s_font != null) tmp.font = s_font;
            tmp.rectTransform.sizeDelta = new Vector2(W * 0.78f, H * 0.72f);
            tmp.text = minus ? value.ToString() : "+" + value;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 0.5f;
            tmp.fontSizeMax = 30f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.characterSpacing = -2f;
            tmp.color = Color.white;
            tmp.outlineWidth = 0.32f;
            tmp.outlineColor = minus ? new Color32(90, 0, 0, 255) : big ? new Color32(110, 40, 0, 255) : new Color32(10, 28, 80, 255);

            return new Parts { root = root, pivot = pivot, panel = pr, label = tmp };
        }


        public static void SetPanelAlpha(Renderer panel, MaterialPropertyBlock mpb, float a)
        {
            if (panel == null) return;
            panel.GetPropertyBlock(mpb);
            mpb.SetColor("_Color", new Color(1f, 1f, 1f, a));
            panel.SetPropertyBlock(mpb);
        }

        private static Transform Box(Transform parent, string name, Vector3 pos, Vector3 scale, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        // ───────────────────────── assets ─────────────────────────

        private static void EnsureAssets()
        {
            if (s_blue != null) return;

            s_font = Resources.Load<TMP_FontAsset>("Fonts & Materials/Fredoka-Bold SDF");
            if (s_font == null) s_font = TMP_Settings.defaultFontAsset;

            Shader sprite = Shader.Find("Sprites/Default");
            s_blue = PanelMaterial(sprite, "M_PlusGate_Blue",
                top: new Color(0.42f, 0.74f, 1.00f), bottom: new Color(0.10f, 0.42f, 0.95f), frame: new Color(0.96f, 0.99f, 1f));
            s_orange = PanelMaterial(sprite, "M_PlusGate_Orange",
                top: new Color(1.00f, 0.80f, 0.30f), bottom: new Color(1.00f, 0.50f, 0.05f), frame: new Color(1f, 0.98f, 0.88f));
            // wide banner versions (full-lane gates): same art, wider texture so the rounded corners stay round
            s_blueWide = PanelMaterial(sprite, "M_PlusGate_BlueWide",
                top: new Color(0.42f, 0.74f, 1.00f), bottom: new Color(0.10f, 0.42f, 0.95f), frame: new Color(0.96f, 0.99f, 1f), texW: 640, texH: 166);
            s_orangeWide = PanelMaterial(sprite, "M_PlusGate_OrangeWide",
                top: new Color(1.00f, 0.80f, 0.30f), bottom: new Color(1.00f, 0.50f, 0.05f), frame: new Color(1f, 0.98f, 0.88f), texW: 640, texH: 166);
            s_red = PanelMaterial(sprite, "M_PlusGate_Red",
                top: new Color(1.00f, 0.42f, 0.40f), bottom: new Color(0.85f, 0.06f, 0.08f), frame: new Color(1f, 0.93f, 0.93f));
            s_redWide = PanelMaterial(sprite, "M_PlusGate_RedWide",
                top: new Color(1.00f, 0.42f, 0.40f), bottom: new Color(0.85f, 0.06f, 0.08f), frame: new Color(1f, 0.93f, 0.93f), texW: 640, texH: 166);

            var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            s_standardBase = probe.GetComponent<MeshRenderer>().sharedMaterial;
            Object.Destroy(probe);
            s_post = Lit("M_PlusGate_Post", new Color(0.36f, 0.39f, 0.45f), 0.7f, 0.6f);
            s_bracketBlue = Lit("M_PlusGate_BracketBlue", new Color(0.16f, 0.48f, 1f), 0.5f, 0.1f);
            s_bracketOrange = Lit("M_PlusGate_BracketOrange", new Color(1f, 0.55f, 0.08f), 0.5f, 0.1f);
            s_bracketRed = Lit("M_PlusGate_BracketRed", new Color(0.9f, 0.1f, 0.1f), 0.5f, 0.1f);
        }

        private static Material Lit(string name, Color c, float gloss, float metal)
        {
            var m = s_standardBase != null ? new Material(s_standardBase) : new Material(Shader.Find("Standard"));
            m.name = name;
            m.color = c;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            return m;
        }

        private static readonly System.Collections.Generic.Dictionary<string, Material> s_custom =
            new System.Collections.Generic.Dictionary<string, Material>();

        /// <summary>
        /// Extra gate art in other colours (Level 2): same rounded panel, own gradient, more opaque fill so the
        /// colour reads strong over the road. Cached by name. Level 1's own gates never use this.
        /// </summary>
        public static Material CustomPanel(string name, Color top, Color bottom, Color frame, bool wide, float fillAlpha = 0.95f)
        {
            if (s_custom.TryGetValue(name, out var m) && m != null) return m;
            var tex = MakePanelTexture(top, bottom, frame, wide ? 640 : 320, wide ? 166 : 204, fillAlpha, 0.12f);
            m = new Material(Shader.Find("Sprites/Default")) { name = name, mainTexture = tex, color = Color.white };
            s_custom[name] = m;
            return m;
        }

        private static Material PanelMaterial(Shader sprite, string name, Color top, Color bottom, Color frame, int texW = 320, int texH = 204)
        {
            var tex = MakePanelTexture(top, bottom, frame, texW, texH);
            Material m = sprite != null ? new Material(sprite) : new Material(s_standardBase);
            m.name = name;
            m.mainTexture = tex;
            m.color = Color.white;
            return m;
        }

        /// <summary>Rounded-rect gate art: gradient fill (slightly see-through), gloss band, thick white frame, soft inner shade.</summary>
        private static Texture2D MakePanelTexture(Color top, Color bottom, Color frame, int W, int H, float fillAlpha = 0.86f, float glossAmount = 0.22f)
        {
            const float radius = 30f, border = 15f, inset = 3f;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            var px = new Color32[W * H];
            float hx = W * 0.5f - inset, hy = H * 0.5f - inset;
            for (int y = 0; y < H; y++)
            {
                float v = y / (float)(H - 1);                  // 0 bottom … 1 top
                for (int x = 0; x < W; x++)
                {
                    float qx = Mathf.Abs(x + 0.5f - W * 0.5f) - (hx - radius);
                    float qy = Mathf.Abs(y + 0.5f - H * 0.5f) - (hy - radius);
                    float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
                    float d = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;   // <0 inside

                    float shape = Mathf.Clamp01(0.5f - d);                           // AA outer edge
                    float inFill = Mathf.Clamp01(-(d + border) + 0.5f);              // 1 inside the frame

                    // fill: vertical gradient, darker near the frame, gloss band on the upper part
                    Color fill = Color.Lerp(bottom, top, Mathf.SmoothStep(0f, 1f, v));
                    float edgeShade = Mathf.Clamp01(1f - (-(d + border)) / 18f);     // 1 right at the frame
                    fill = Color.Lerp(fill, fill * 0.72f, edgeShade * 0.6f);
                    float gloss = Mathf.SmoothStep(0.55f, 0.95f, v) * glossAmount;
                    fill = Color.Lerp(fill, Color.white, gloss);
                    fill.a = fillAlpha;

                    // frame: white with a light inner rim and a darker outer lip
                    Color fr = frame;
                    float outerLip = Mathf.Clamp01(1f - (-d) / 3.5f);
                    fr = Color.Lerp(fr, fr * 0.78f, outerLip * 0.7f);
                    fr.a = 1f;

                    Color c = Color.Lerp(fr, fill, inFill);
                    c.a *= shape;
                    px[y * W + x] = c;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }
    }
}
